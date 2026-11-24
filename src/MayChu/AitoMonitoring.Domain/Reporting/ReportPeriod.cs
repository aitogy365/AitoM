using System.Globalization;

namespace AitoMonitoring.Domain.Reporting;

public static class PeriodTypes
{
    public const string Day = "DAY", Week = "WEEK", Month = "MONTH", Quarter = "QUARTER", Year = "YEAR", Custom = "CUSTOM";
    public static readonly string[] All = [Day, Week, Month, Quarter, Year, Custom];
}

/// <summary>Kỳ đã giải: [StartUtc, EndUtc) theo múi giờ dự án; CutoffUtc = min(EndUtc, thời điểm chốt) (REPORTING_RULES A).</summary>
public sealed record ResolvedPeriod(string Type, DateOnly StartLocal, DateOnly EndLocalExclusive, DateTimeOffset StartUtc, DateTimeOffset EndUtc,
    DateTimeOffset CutoffUtc, bool Complete, string Label, string TimeZone);

public sealed class PeriodException(string message) : Exception(message);

public static class ReportPeriod
{
    /// <summary>
    /// anchor: một ngày bất kỳ trong kỳ (Ngày/Tuần/Tháng/Quý/Năm); Tùy chọn dùng from/to (to BAO GỒM cả ngày → nửa đêm ngày kế tiếp).
    /// Đổi sang UTC SAU khi xác định mốc nửa đêm cục bộ – không giả định ngày 24 giờ (A.7). Tuần bắt đầu Thứ Hai (REP-B2-002).
    /// </summary>
    public static ResolvedPeriod Resolve(string type, DateOnly anchor, DateOnly? to, string timeZone, DateTimeOffset now)
    {
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var tz)) throw new PeriodException($"Múi giờ dự án không hợp lệ: {timeZone}");
        DateOnly s, e;
        string label;
        var vi = CultureInfo.GetCultureInfo("vi-VN");
        switch (type)
        {
            case PeriodTypes.Day: s = anchor; e = s.AddDays(1); label = $"Ngày {s:dd/MM/yyyy}"; break;
            case PeriodTypes.Week:
                s = anchor.AddDays(-(((int)anchor.DayOfWeek + 6) % 7)); e = s.AddDays(7);
                label = $"Tuần {ISOWeek.GetWeekOfYear(s.ToDateTime(TimeOnly.MinValue))}/{ISOWeek.GetYear(s.ToDateTime(TimeOnly.MinValue))} ({s:dd/MM} – {e.AddDays(-1):dd/MM/yyyy})"; break;
            case PeriodTypes.Month: s = new(anchor.Year, anchor.Month, 1); e = s.AddMonths(1); label = $"Tháng {s:MM/yyyy}"; break;
            case PeriodTypes.Quarter:
                s = new(anchor.Year, (anchor.Month - 1) / 3 * 3 + 1, 1); e = s.AddMonths(3); label = $"Quý {(anchor.Month - 1) / 3 + 1}/{anchor.Year}"; break;
            case PeriodTypes.Year: s = new(anchor.Year, 1, 1); e = s.AddYears(1); label = $"Năm {anchor.Year}"; break;
            case PeriodTypes.Custom:
                if (to is not { } t) throw new PeriodException("Kỳ tùy chọn cần Đến ngày.");
                if (t < anchor) throw new PeriodException("Từ ngày không được sau Đến ngày.");
                s = anchor; e = t.AddDays(1); label = $"Từ {s:dd/MM/yyyy} đến {t:dd/MM/yyyy}"; break;
            default: throw new PeriodException("Loại kỳ không hợp lệ.");
        }
        _ = vi;
        var startUtc = LocalMidnightUtc(s, tz); var endUtc = LocalMidnightUtc(e, tz);
        var cutoff = now < endUtc ? now : endUtc;
        if (cutoff <= startUtc) throw new PeriodException("Kỳ báo cáo chưa bắt đầu – chưa có dữ liệu để chốt.");
        return new(type, s, e, startUtc, endUtc, cutoff, now >= endUtc, label, timeZone);
    }

    public static DateTimeOffset LocalMidnightUtc(DateOnly d, TimeZoneInfo tz)
    {
        var local = d.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        if (tz.IsInvalidTime(local)) local = local.AddHours(1); // nửa đêm rơi vào giờ nhảy (DST) – lấy thời điểm hợp lệ đầu tiên
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, tz), TimeSpan.Zero);
    }

    /// <summary>Tên tệp an toàn (A.6, C.7): bỏ ký tự cấm, tên dành riêng, '..', dấu phân cách; đuôi do định dạng quyết định.</summary>
    public static string SafeFileName(string? requested, string fallback, string extension)
    {
        var name = string.IsNullOrWhiteSpace(requested) ? fallback : requested.Trim();
        if (name.EndsWith("." + extension, StringComparison.OrdinalIgnoreCase)) name = name[..^(extension.Length + 1)];
        var bad = Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
        var clean = new string(name.Select(ch => bad.Contains(ch) || char.IsControl(ch) ? '_' : ch).ToArray()).Replace("..", "_").Trim(' ', '.');
        if (clean.Length == 0) clean = fallback;
        if (clean.Length > 120) clean = clean[..120];
        var reserved = new[] { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "LPT1", "LPT2", "LPT3" };
        if (reserved.Contains(clean.Split('.')[0].ToUpperInvariant())) clean = "_" + clean;
        return $"{clean}.{extension}";
    }
}
