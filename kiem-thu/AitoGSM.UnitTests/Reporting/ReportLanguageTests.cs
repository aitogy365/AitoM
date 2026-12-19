using AitoGSM.Domain.Reporting;

namespace AitoGSM.UnitTests.Reporting;

/// <summary>GD-5 (hồ sơ giao diện v3 – 3.3): ngôn ngữ báo cáo – Tiếng Việt / English / Song ngữ (Việt / Anh trên cùng dòng).</summary>
public sealed class ReportLanguageTests
{
    [Theory]
    [InlineData(null, "VI")]
    [InlineData("vi", "VI")]
    [InlineData("en", "EN")]
    [InlineData("BI", "BI")]
    [InlineData("fr", "VI")]
    public void ChuanHoa(string? input, string expected) => Assert.Equal(expected, ReportLanguage.Normalize(input));

    [Theory]
    [InlineData("VI", "Dự án", "Project", "Dự án")]
    [InlineData("EN", "Dự án", "Project", "Project")]
    [InlineData("BI", "Dự án", "Project", "Dự án / Project")]
    [InlineData("BI", "PDF", "PDF", "PDF")] // giống nhau thì không lặp
    public void Chu(string lang, string vi, string en, string expected) => Assert.Equal(expected, ReportLanguage.T(lang, vi, en));

    [Theory]
    [InlineData("DAY", "2026-09-15", "2026-09-16", "Day 15/09/2026")]
    [InlineData("MONTH", "2026-09-01", "2026-10-01", "Month 09/2026")]
    [InlineData("QUARTER", "2026-07-01", "2026-10-01", "Q3/2026")]
    [InlineData("YEAR", "2026-01-01", "2027-01-01", "Year 2026")]
    [InlineData("CUSTOM", "2026-09-03", "2026-09-11", "From 03/09/2026 to 10/09/2026")]
    [InlineData("WEEK", "2026-09-14", "2026-09-21", "Week 38/2026 (14/09 – 20/09/2026)")]
    public void TenKyTiengAnh(string type, string s, string e, string expected) =>
        Assert.Equal(expected, ReportLanguage.PeriodLabelEn(type, DateOnly.Parse(s), DateOnly.Parse(e)));
}
