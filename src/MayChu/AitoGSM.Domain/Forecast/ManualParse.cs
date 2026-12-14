using System.Globalization;
using AitoMonitoring.Domain.Tools;

namespace AitoMonitoring.Domain.Forecast;

/// <summary>
/// Đọc số và ngày giờ của bảng nhập tay / Excel mẫu Việt Nam (F3; Asaoka ICD §8; ST §7):
/// người nhập KHAI BÁO dấu thập phân và kiểu ngày – không đoán. Số có cả dấu chấm lẫn dấu phẩy, hoặc dấu khác với khai báo → lỗi "mơ hồ".
/// Ngày giờ không có múi giờ hiểu theo múi giờ dự án rồi đổi sang UTC.
/// </summary>
public static class ManualParse
{
    public const string DecimalComma = ",", DecimalDot = ".";
    public const string DateDmy = "DMY", DateIso = "ISO";

    public static double Number(string? text, string decimalSep)
    {
        if (decimalSep is not (DecimalComma or DecimalDot)) throw new ForecastException("DECIMAL_NOT_DECLARED", Lx.T("Chưa khai báo dấu thập phân (dấu phẩy hoặc dấu chấm).", "The decimal separator is not declared (comma or dot)."));
        var s = (text ?? "").Trim().Replace('−', '-').Replace(" ", "").Replace(" ", "");
        if (s.Length == 0) throw new ForecastException("EMPTY", Lx.T("Ô trống.", "Empty cell."));
        var other = decimalSep == DecimalComma ? '.' : ',';
        if (s.Contains(other))
            throw new ForecastException("AMBIGUOUS_NUMBER", Lx.T($"Số \"{text}\" mơ hồ: đã khai báo dấu thập phân \"{decimalSep}\" nhưng có \"{other}\" (không đoán 1.234 hay 1,234).",
                $"The number \"{text}\" is ambiguous: the declared decimal separator is \"{decimalSep}\" but it contains \"{other}\" (1.234 vs 1,234 is not guessed)."));
        if (s.Count(c => c == decimalSep[0]) > 1) throw new ForecastException("INVALID_NUMBER", Lx.T($"Số không hợp lệ: \"{text}\".", $"Invalid number: \"{text}\"."));
        if (!double.TryParse(decimalSep == DecimalComma ? s.Replace(',', '.') : s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
                CultureInfo.InvariantCulture, out var v) || !double.IsFinite(v))
            throw new ForecastException("INVALID_NUMBER", Lx.T($"Số không hợp lệ: \"{text}\".", $"Invalid number: \"{text}\"."));
        return v;
    }

    /// <summary>DMY: dd/MM/yyyy [HH:mm[:ss]] (cho phép - hoặc . thay /); ISO: yyyy-MM-dd[THH:mm[:ss]][±hh:mm|Z].</summary>
    public static DateTimeOffset Time(string? text, string format, TimeZoneInfo tz)
    {
        var s = (text ?? "").Trim();
        if (s.Length == 0) throw new ForecastException("EMPTY", Lx.T("Thiếu ngày đo.", "Missing date."));
        string[] pats = format switch
        {
            DateDmy => ["dd/MM/yyyy", "d/M/yyyy", "dd/MM/yyyy HH:mm", "d/M/yyyy H:mm", "dd/MM/yyyy HH:mm:ss", "d/M/yyyy H:mm:ss"],
            DateIso => ["yyyy-MM-dd", "yyyy-MM-dd HH:mm", "yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss.FFF"],
            _ => throw new ForecastException("DATE_FORMAT_NOT_DECLARED", Lx.T("Chưa khai báo kiểu ngày (dd/MM/yyyy hoặc yyyy-MM-dd).", "The date format is not declared (dd/MM/yyyy or yyyy-MM-dd).")),
        };
        if (format == DateIso && DateTimeOffset.TryParseExact(s, ["yyyy-MM-dd'T'HH:mm:sszzz", "yyyy-MM-dd'T'HH:mmzzz", "yyyy-MM-dd'T'HH:mm:ss.FFFzzz", "yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFF'Z'"],
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var withOffset))
            return withOffset.ToUniversalTime();
        var norm = format == DateDmy ? s.Replace('-', '/').Replace('.', '/') : s;
        if (!DateTime.TryParseExact(norm, pats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
            throw new ForecastException("INVALID_DATE", Lx.T($"Ngày \"{text}\" không đúng kiểu {(format == DateDmy ? "dd/MM/yyyy [HH:mm]" : "yyyy-MM-dd [HH:mm]")}.",
                $"The date \"{text}\" does not match {(format == DateDmy ? "dd/MM/yyyy [HH:mm]" : "yyyy-MM-dd [HH:mm]")}."));
        return new DateTimeOffset(local, tz.GetUtcOffset(local)).ToUniversalTime();
    }

    /// <summary>Mã mẫu nhập tay: M|{phép đo}|{thời điểm UTC}[#rev{n}] – ổn định nên nhập lại cùng giá trị là idempotent; sửa = revision mới.</summary>
    public static string SampleId(Guid measurementId, DateTimeOffset measuredAt, int revision = 1) =>
        $"M|{measurementId:N}|{measuredAt.UtcDateTime:yyyyMMdd'T'HHmmssfff}" + (revision > 1 ? $"#rev{revision}" : "");
}
