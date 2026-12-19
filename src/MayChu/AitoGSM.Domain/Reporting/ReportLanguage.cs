using System.Globalization;

namespace AitoGSM.Domain.Reporting;

/// <summary>GD-5 (hồ sơ giao diện v3 – 3.3): ngôn ngữ báo cáo tổng hợp – VI (Tiếng Việt, mặc định) · EN (English) · BI (song ngữ «Việt / Anh»).</summary>
public static class ReportLanguage
{
    public const string Vi = "VI", En = "EN", Bilingual = "BI";

    public static string Normalize(string? lang) => lang?.Trim().ToUpperInvariant() switch { En => En, Bilingual => Bilingual, _ => Vi };

    public static string T(string lang, string vi, string en) => lang switch
    {
        En => en,
        Bilingual => vi == en ? vi : $"{vi} / {en}",
        _ => vi,
    };

    /// <summary>Tên kỳ tiếng Anh (cùng quy tắc với <see cref="ReportPeriod"/>: tuần ISO, kỳ tùy chọn tính đến hết ngày cuối).</summary>
    public static string PeriodLabelEn(string type, DateOnly start, DateOnly endExclusive)
    {
        var last = endExclusive.AddDays(-1);
        var d = start.ToDateTime(TimeOnly.MinValue);
        return type switch
        {
            PeriodTypes.Day => $"Day {start:dd/MM/yyyy}",
            PeriodTypes.Week => $"Week {ISOWeek.GetWeekOfYear(d)}/{ISOWeek.GetYear(d)} ({start:dd/MM} – {last:dd/MM/yyyy})",
            PeriodTypes.Month => $"Month {start:MM/yyyy}",
            PeriodTypes.Quarter => $"Q{(start.Month - 1) / 3 + 1}/{start.Year}",
            PeriodTypes.Year => $"Year {start.Year}",
            _ => $"From {start:dd/MM/yyyy} to {last:dd/MM/yyyy}",
        };
    }
}
