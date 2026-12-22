using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using AitoGSM.Contracts.Devices;

namespace AitoGSM.Domain.Gateway;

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
    /// AR2 (R04): số mốc bị bỏ lỡ giữa lần hỏi cuối <paramref name="lastMarkUtc"/> và mốc kế tiếp sẽ hỏi <paramref name="nextMarkUtc"/>
    /// (vd. tiến trình thu nhận dừng / khởi động lại) – ghi MISSED_POLL để phân biệt với lỗi thiết bị. Các mốc cách nhau đúng một chu kỳ.
    /// </summary>
    public static (int Count, DateTime From, DateTime To) MissedMarks(DateTime lastMarkUtc, DateTime nextMarkUtc, int periodSeconds)
    {
        if (periodSeconds < 1) throw new ArgumentOutOfRangeException(nameof(periodSeconds));
        var gap = (nextMarkUtc - lastMarkUtc).Ticks;
        var p = TimeSpan.TicksPerSecond * (long)periodSeconds;
        var n = gap <= p ? 0 : (int)Math.Min(int.MaxValue, (gap - 1) / p);
        return n == 0 ? (0, default, default) : (n, lastMarkUtc.AddTicks(p), lastMarkUtc.AddTicks(p * n));
    }

    /// <summary>Ghép mẩu thành dòng ACE – dùng chung (AceAdl200a.LineAssembler).</summary>
    public sealed class LineAssembler : AceAdl200a.LineAssembler;

    /// <summary>Chuỗi số thứ tự riêng mỗi (chu kỳ, cổng, logger): sequence = số mốc kể từ 1970 → thiếu chu kỳ = MISSING_SEQUENCE; cùng mốc = cùng messageId (không trùng).</summary>
    public static string BootId(int pollSeconds, string port, int logger) => $"S{pollSeconds}{port}L{logger}";
    /// <summary>RS-10: chuỗi của một lần «Đo ngay» (theo giây đo).</summary>
    public static string ManualBootId(DateTime atUtc, string port, int logger) =>
        $"N{new DateTimeOffset(DateTime.SpecifyKind(atUtc, DateTimeKind.Utc)).ToUnixTimeSeconds()}{port}L{logger}";
    public static long Sequence(DateTime markUtc, int pollSeconds) => new DateTimeOffset(DateTime.SpecifyKind(markUtc, DateTimeKind.Utc)).ToUnixTimeSeconds() / pollSeconds;

    /// <summary>Bản tin telemetry (schema 1.0 + mở rộng ACE) cho MỘT logger tại một mốc – máy chủ tự dựng thay cho script gateway.</summary>
    /// <param name="manual">RS-10: «Đo ngay» – chuỗi riêng mỗi lần (bootId theo giây đo, sequence 1): không trùng messageId với mốc định kỳ cùng chu kỳ
    /// (trước: trùng → MESSAGE_ID_REUSED, số đo bị bỏ), không tạo «thiếu số thứ tự» giả; cùng giây (hỏi lại) vẫn cùng messageId.</param>
    public static JsonObject Envelope(string projectCode, string stationCode, string gatewayCode, DateTime markUtc, int pollSeconds, string port, int logger,
        string serial, IReadOnlyList<string> lines, int measureMs, string? errorCode, bool manual = false)
    {
        var boot = manual ? ManualBootId(markUtc, port, logger) : BootId(pollSeconds, port, logger);
        var seq = manual ? 1 : Sequence(markUtc, pollSeconds);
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

    // Đồng bộ giờ ADL-200A: dùng chung với máy thu thập – xem AceAdl200a (Contracts/Devices)
    public static DateTime? DeviceClock(IEnumerable<string> lines) => AceAdl200a.DeviceClock(lines);
    public static string SetDate(int logger, DateTime local) => AceAdl200a.SetDate(logger, local);
    public static string SetTime(int logger, DateTime local) => AceAdl200a.SetTime(logger, local);
    public static bool IsAck(IEnumerable<string> lines, int logger) => AceAdl200a.IsAck(lines, logger);
    /// <summary>RS-23: SDD và STT gửi riêng; ngày lúc gửi STT khác ngày đã gửi trong SDD (vắt qua 0 h) → phải gửi lại SDD với ngày mới.</summary>
    public static bool DateRolled(DateTime dateSentLocal, DateTime timeSentLocal) => dateSentLocal.Date != timeSentLocal.Date;
    public const int ClockSyncThresholdSeconds = AceAdl200a.ClockSyncThresholdSeconds;
}
