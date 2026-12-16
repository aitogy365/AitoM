using System.Text;
using System.Globalization;
using System.Text.RegularExpressions;

namespace AitoGSM.Contracts.Devices;

/// <summary>Một dòng số đo "MES" của ACE ADL-200A: kênh, loại cảm biến số, giờ thiết bị (địa phương, không múi giờ), giá trị nguyên như thiết bị gửi.</summary>
public sealed record AceReading(int Channel, int Type, DateTime DeviceLocal, decimal Raw, string Line);

/// <summary>Kết quả phân tích: dòng MES hợp lệ, mã NAK (nếu có), dòng không hiểu / sai địa chỉ (giữ làm bằng chứng).</summary>
public sealed record AceParsed(IReadOnlyList<AceReading> Readings, string? Nak, IReadOnlyList<string> Unknown);

/// <summary>Một giá trị nguồn đã quy đổi từ dòng MES (chưa phải giá trị kỹ thuật).</summary>
public sealed record AceValue(int Channel, string Dimension, string Unit, double Value, DateTime DeviceLocal, string Line);

/// <summary>
/// Giao thức ACE Instrument ADL-200A – tài liệu "ADL-200A Specifications, Commands / Protocol" (Documents/rfcode/ACE).
/// Lệnh <c>&gt;&gt;?1,{logger},MEA;</c>; phản hồi mỗi số đo một dòng <c>&lt;&lt;!01,{logger},MES:kênh,loại,yy/MM/dd,HH:mm:ss,giá trị;</c>.
/// Đơn vị theo bảng "Main Functions": loại 1 dây rung ×0,01 Hz · 2 điện áp ×0,1 mV · 3 cầu FSG µV · 4 MPI (chưa hỗ trợ) · 5–7 điện trở Ω.
/// Dùng CHUNG cho máy chủ (gateway USR-M300 / WECON gửi nguyên văn dòng MES) và máy thu thập (đọc thẳng RS-485 – B1, duyệt 26/11/2026)
/// → hai đường cho cùng một kết quả.
/// </summary>
public static partial class AceAdl200a
{
    public const string DeviceType = "ACE_ADL200A";
    public const string ProfileCode = "ACE_ADL200A_R01";
    /// <summary>Tài liệu: "Controller: fixed at 1"; logger 1–7 đặt bằng DIP 3–5.</summary>
    public const int Controller = 1, MaxLogger = 7, Channels = 16;
    /// <summary>Chu kỳ đo nhỏ nhất khi đọc qua gateway (chủ dự án 25/11: "5 phút là nhanh nhất").</summary>
    public const int MinPollSeconds = 300;
    /// <summary>Đại lượng lấy về mặc định khi khai báo datalogger dây rung (chủ dự án 25/11): CHỈ tần số (Hz) + nhiệt độ (°C).</summary>
    public static readonly string[] DefaultDimensions = ["frequency", "temperature"];
    public static readonly string[] AllDimensions = ["frequency", "temperature", "voltage"];

    /// <summary>
    /// Thermistor 3 kΩ (25 °C) – Steinhart-Hart T = 1/(A + B·lnR + C·(lnR)³) − 273,2; A = 1,4051·10⁻³, B = 2,369·10⁻⁴, C = 1,019·10⁻⁷
    /// (BGK-4500SV/SVR Installation and Operation Manual Rev. A 2025 – thermistor 3 kΩ của cảm biến dây rung). Tài liệu ACE chỉ ghi "Thermistor 3K",
    /// không cho hằng số → cho phép ghi đè theo datalogger (thermistorA/B/C) khi hãng xác nhận.
    /// </summary>
    public const double ThA = 1.4051e-3, ThB = 2.369e-4, ThC = 1.019e-7;

    // N5 (R04, 16/12/2026): ký tự kết thúc ';' BẮT BUỘC – giao thức ASCII không có checksum, khung bị cắt (mất ';') không được đọc thành số sai
    [GeneratedRegex(@"^<<!(\d+),(\d+),MES:(\d+),(\d+),(\d\d)/(\d\d)/(\d\d),(\d\d):(\d\d):(\d\d),\s*([+-]?\d+(?:\.\d+)?)\s*;$", RegexOptions.CultureInvariant)]
    private static partial Regex MesRe();
    [GeneratedRegex(@"^<<!(\d+),(\d+),NAK:(\w+);$", RegexOptions.CultureInvariant)]
    private static partial Regex NakRe();
    /// <summary>N5: điểm bắt đầu khung – tách khung ghép đôi trên cùng một dòng ("…;&lt;&lt;!…;").</summary>
    [GeneratedRegex(@"(?=<<!)", RegexOptions.CultureInvariant)]
    private static partial Regex FrameStart();

    public static string Command(int logger, string cmd = "MEA") => $">>?{Controller},{logger},{cmd};\r";

    /// <summary>Phân tích các dòng phản hồi; chỉ nhận dòng đúng bộ điều khiển 1 và đúng logger đã hỏi.</summary>
    public static AceParsed Parse(IEnumerable<string> lines, int logger)
    {
        var readings = new List<AceReading>();
        var unknown = new List<string>();
        string? nak = null;
        foreach (var l0 in lines)
            foreach (var raw in l0.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                         .SelectMany(x => FrameStart().Split(x)).Select(x => x.Trim()).Where(x => x.Length > 0))
            {
                var m = MesRe().Match(raw);
                if (m.Success)
                {
                    int G(int i) => int.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture);
                    if (G(1) != Controller || G(2) != logger || G(3) is < 1 or > Channels) { unknown.Add(raw); continue; }
                    DateTime t;
                    try { t = new DateTime(2000 + G(5), G(6), G(7), G(8), G(9), G(10), DateTimeKind.Unspecified); }
                    catch (ArgumentOutOfRangeException) { unknown.Add(raw); continue; }
                    readings.Add(new AceReading(G(3), G(4), t,
                        decimal.Parse(m.Groups[11].Value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture), raw));
                    continue;
                }
                var n = NakRe().Match(raw);
                if (n.Success && int.Parse(n.Groups[2].Value, CultureInfo.InvariantCulture) == logger) { nak = n.Groups[3].Value; continue; }
                unknown.Add(raw);
            }
        return new(readings, nak, unknown);
    }

    /// <summary>
    /// Quy đổi một dòng MES thành giá trị nguồn. null kèm lý do khi không công bố số (không bao giờ thay bằng 0):
    /// NO_SIGNAL (tần số 0 – đứt dây/không cảm biến), RESISTANCE_ONLY (khai cảm biến nhiệt khác thermistor 3K), UNSUPPORTED_TYPE (MPI).
    /// </summary>
    public static (AceValue? Value, string? Note) Convert(AceReading r, string temperatureSensor = "THERMISTOR_3K", double a = ThA, double b = ThB, double c = ThC)
    {
        switch (r.Type)
        {
            case 1:
                return r.Raw <= 0 ? (null, "NO_SIGNAL") : (new AceValue(r.Channel, "frequency", "Hz", (double)(r.Raw * 0.01m), r.DeviceLocal, r.Line), null);
            case 2:
                return (new AceValue(r.Channel, "voltage", "V", (double)(r.Raw * 0.1m) / 1000.0, r.DeviceLocal, r.Line), null);
            case 3:
                return (new AceValue(r.Channel, "voltage", "V", (double)r.Raw / 1e6, r.DeviceLocal, r.Line), null);
            case >= 5 and <= 7:
            {
                if (temperatureSensor != "THERMISTOR_3K") return (null, "RESISTANCE_ONLY");
                var ohm = (double)r.Raw;
                if (!(ohm > 0)) return (null, "NO_SIGNAL");
                var ln = Math.Log(ohm);
                var t = 1.0 / (a + b * ln + c * ln * ln * ln) - 273.2;
                return double.IsFinite(t) ? (new AceValue(r.Channel, "temperature", "°C", t, r.DeviceLocal, r.Line), null) : (null, "INVALID_RESISTANCE");
            }
            default:
                return (null, "UNSUPPORTED_TYPE");
        }
    }

    /// <summary>
    /// Ghép các mẩu byte nhận được (cổng COM đọc từng phần – một dòng có thể bị cắt) thành dòng. Phản hồi ACE kết thúc bằng ";"
    /// (thường kèm CR/LF); nhiều dòng dính liền ";&lt;&lt;!" cũng tách đúng.
    /// </summary>
    public class LineAssembler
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
    public static string SetDate(int logger, DateTime local) => Command(logger, string.Create(CultureInfo.InvariantCulture, $"SDD:{local:yy},{local:MM},{local:dd}"));
    public static string SetTime(int logger, DateTime local) => Command(logger, string.Create(CultureInfo.InvariantCulture, $"STT:{local:HH},{local:mm},{local:ss}"));
    /// <summary>Phản hồi "&lt;&lt;!01,{logger},ACK;" của đúng logger.</summary>
    public static bool IsAck(IEnumerable<string> lines, int logger) =>
        lines.Any(l => l.StartsWith("<<!", StringComparison.Ordinal) && (l.Contains($",{logger:00},ACK", StringComparison.Ordinal) || l.Contains($",{logger},ACK", StringComparison.Ordinal)));
    /// <summary>Chỉnh giờ khi lệch quá ngưỡng (QĐ 25/11: &gt; 2 s là lệch).</summary>
    public const int ClockSyncThresholdSeconds = 2;
}
