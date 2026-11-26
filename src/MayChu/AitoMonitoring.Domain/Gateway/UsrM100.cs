using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AitoMonitoring.Domain.Gateway;

/// <summary>
/// Gateway USR-M100 bản 4G (PUSR) – QĐ chủ dự án 26/11/2026: không có quyền Lua trên WECON → MÁY CHỦ gửi lệnh ACE ADL-200A qua MQTT có TLS.
/// M100 chỉ "truyền trong suốt" (sổ tay USR-M100 V1.0.1 §3.1.5, §8.2.2, §8.3): byte nhận ở topic "down" của cổng → đẩy nguyên văn ra RS-485;
/// byte từ RS-485 → publish nguyên văn lên topic "up" của cổng. 2 cổng nối tiếp (COM1 = RS232/485, COM2 = RS485) → mỗi cổng một đường ACE ≤ 7 logger.
/// Bản tin đưa vào máy chủ dựng ĐÚNG schema gateway hiện có (deviceType ACE_ADL200A + dòng MES nguyên văn) → cùng chống trùng, ánh xạ, lõi tính.
/// </summary>
public static partial class UsrM100
{
    public const string Model = "USR-M100";
    public static readonly string[] Ports = ["COM1", "COM2"];
    /// <summary>Hỏi lại tối đa 1 lần trong cùng chu kỳ khi không trả lời / NAK (kế hoạch được duyệt 26/11).</summary>
    public const int Retries = 1;

    public static string UpTopic(string topicBase, string port) => $"{topicBase}/{port.ToLowerInvariant()}/up";
    public static string DownTopic(string topicBase, string port) => $"{topicBase}/{port.ToLowerInvariant()}/down";
    public static string WillTopic(string topicBase) => $"{topicBase}/will";

    /// <summary>Mốc kế tiếp (UTC) sau <paramref name="utc"/>: bội số chu kỳ theo giờ địa phương dự án (cùng quy ước MarkSelection / bộ thu).</summary>
    public static DateTime NextMark(DateTime utc, int periodSeconds, TimeZoneInfo zone)
    {
        if (periodSeconds < 1) throw new ArgumentOutOfRangeException(nameof(periodSeconds));
        var u = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        var off = zone.GetUtcOffset(u).Ticks;
        var p = TimeSpan.TicksPerSecond * (long)periodSeconds;
        var local = u.Ticks + off;
        return new DateTime((local / p + 1) * p - off, DateTimeKind.Utc);
    }

    /// <summary>
    /// Ghép các mẩu M100 gửi lên (M100 gom gói theo khoảng nghỉ ≤ 255 ms – một dòng có thể bị cắt) thành dòng. Phản hồi ACE kết thúc bằng ";"
    /// (thường kèm CR/LF); nhiều dòng dính liền ";&lt;&lt;!" cũng tách đúng.
    /// </summary>
    public sealed class LineAssembler
    {
        private readonly StringBuilder _buf = new();
        public int Bytes { get; private set; }
        public void Add(ReadOnlySpan<byte> data) { _buf.Append(Encoding.ASCII.GetString(data)); Bytes += data.Length; }
        public void Clear() { _buf.Clear(); Bytes = 0; }
        public IReadOnlyList<string> Lines()
        {
            var s = _buf.ToString().Replace(";<<!", ";\n<<!", StringComparison.Ordinal);
            return [.. s.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        }
        /// <summary>Đã có dòng NAK của logger (dừng chờ ngay).</summary>
        public bool HasNak => _buf.ToString().Contains(",NAK:", StringComparison.Ordinal);
    }

    /// <summary>Chuỗi số thứ tự riêng mỗi (chu kỳ, cổng, logger): sequence = số mốc kể từ 1970 → thiếu chu kỳ = MISSING_SEQUENCE; cùng mốc = cùng messageId (không trùng).</summary>
    public static string BootId(int pollSeconds, string port, int logger) => $"S{pollSeconds}{port}L{logger}";
    public static long Sequence(DateTime markUtc, int pollSeconds) => new DateTimeOffset(DateTime.SpecifyKind(markUtc, DateTimeKind.Utc)).ToUnixTimeSeconds() / pollSeconds;

    /// <summary>Bản tin telemetry (schema 1.0 + mở rộng ACE) cho MỘT logger tại một mốc – máy chủ tự dựng thay cho script gateway.</summary>
    public static JsonObject Envelope(string projectCode, string stationCode, string gatewayCode, DateTime markUtc, int pollSeconds, string port, int logger,
        string serial, IReadOnlyList<string> lines, int measureMs, string? errorCode)
    {
        var boot = BootId(pollSeconds, port, logger);
        var seq = Sequence(markUtc, pollSeconds);
        var comm = new JsonObject { ["status"] = errorCode is null ? "GOOD" : "ERROR" };
        if (errorCode is not null) comm["errorCode"] = errorCode;
        return new JsonObject
        {
            ["schemaVersion"] = "1.0", ["messageType"] = "telemetry", ["projectId"] = projectCode, ["stationId"] = stationCode, ["gatewayId"] = gatewayCode,
            ["gatewayModel"] = Model, ["bootId"] = boot, ["sequence"] = seq, ["messageId"] = $"{gatewayCode}-{boot}-{seq}",
            ["timestamp"] = DateTime.SpecifyKind(markUtc, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture),
            ["networkType"] = "4G", ["transportProtocol"] = "MQTT",
            ["devices"] = new JsonArray(new JsonObject
            {
                ["deviceId"] = serial, ["deviceType"] = AceAdl200a.DeviceType, ["slaveId"] = logger, ["port"] = port, ["measureMs"] = measureMs,
                ["communication"] = comm, ["lines"] = new JsonArray([.. lines.Take(200).Select(l => (JsonNode)(l.Length > 200 ? l[..200] : l))]), ["channels"] = new JsonArray(),
            }),
        };
    }

    // ------------------------------------------------------------------ đồng bộ giờ ADL-200A (QĐ 25/11: lệnh chỉnh giờ được mở có kiểm soát)
    [GeneratedRegex(@"GDD:(\d\d)[/,](\d\d)[/,](\d\d)", RegexOptions.CultureInvariant)]
    private static partial Regex GddRe();
    [GeneratedRegex(@"GTT:(\d\d)[:,](\d\d)[:,](\d\d)", RegexOptions.CultureInvariant)]
    private static partial Regex GttRe();

    /// <summary>Giờ hiện tại của logger từ phản hồi GDD + GTT (giờ địa phương, không múi giờ); null khi không đọc được.</summary>
    public static DateTime? DeviceClock(IEnumerable<string> lines)
    {
        var text = string.Join("\n", lines);
        var d = GddRe().Match(text); var t = GttRe().Match(text);
        if (!d.Success || !t.Success) return null;
        int G(Match m, int i) => int.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture);
        try { return new DateTime(2000 + G(d, 1), G(d, 2), G(d, 3), G(t, 1), G(t, 2), G(t, 3), DateTimeKind.Unspecified); }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    /// <summary>Lệnh đặt ngày/giờ theo tài liệu ACE: SDD:yy,MM,dd · STT:HH,mm,ss.</summary>
    public static string SetDate(int logger, DateTime local) => AceAdl200a.Command(logger, string.Create(CultureInfo.InvariantCulture, $"SDD:{local:yy},{local:MM},{local:dd}"));
    public static string SetTime(int logger, DateTime local) => AceAdl200a.Command(logger, string.Create(CultureInfo.InvariantCulture, $"STT:{local:HH},{local:mm},{local:ss}"));
    /// <summary>Phản hồi "&lt;&lt;!01,{logger},ACK;" của đúng logger.</summary>
    public static bool IsAck(IEnumerable<string> lines, int logger) =>
        lines.Any(l => l.StartsWith("<<!", StringComparison.Ordinal) && (l.Contains($",{logger:00},ACK", StringComparison.Ordinal) || l.Contains($",{logger},ACK", StringComparison.Ordinal)));
    /// <summary>Chỉnh giờ khi lệch quá ngưỡng (QĐ 25/11: &gt; 2 s là lệch).</summary>
    public const int ClockSyncThresholdSeconds = 2;
}
