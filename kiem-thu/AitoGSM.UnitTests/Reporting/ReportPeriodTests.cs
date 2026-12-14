using AitoMonitoring.Domain.Reporting;

namespace AitoMonitoring.UnitTests.Reporting;

/// <summary>Reporting R01 – tính kỳ và tên tệp (REP-B2-001…005, REP-B5-002, REPORTING_RULES A/C).</summary>
public sealed class ReportPeriodTests
{
    private const string Vn = "Asia/Ho_Chi_Minh";
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 5, 0, 0, TimeSpan.Zero); // 12:00 giờ VN

    [Fact] // Tháng 11/2026 đang diễn ra: [01/11 00:00 VN, 01/12 00:00 VN), chốt tại thời điểm hiện tại
    public void Thang_DangDienRa()
    {
        var p = ReportPeriod.Resolve(PeriodTypes.Month, new(2026, 11, 24), null, Vn, Now);
        Assert.Equal(new DateTimeOffset(2026, 10, 31, 17, 0, 0, TimeSpan.Zero), p.StartUtc);
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 17, 0, 0, TimeSpan.Zero), p.EndUtc);
        Assert.Equal((Now, false, "Tháng 11/2026"), (p.CutoffUtc, p.Complete, p.Label));
    }

    [Fact] // Tuần bắt đầu Thứ Hai (24/11/2026 là Thứ Ba)
    public void Tuan_ThuHai()
    {
        var p = ReportPeriod.Resolve(PeriodTypes.Week, new(2026, 11, 24), null, Vn, Now);
        Assert.Equal((new DateOnly(2026, 11, 23), new DateOnly(2026, 11, 30)), (p.StartLocal, p.EndLocalExclusive));
        Assert.Equal(DayOfWeek.Monday, p.StartLocal.DayOfWeek);
    }

    [Fact]
    public void Quy_Nam_Ngay_DaKetThuc()
    {
        Assert.Equal((new DateOnly(2026, 10, 1), new DateOnly(2027, 1, 1)), ResolveLocal(PeriodTypes.Quarter, new(2026, 11, 5)));
        Assert.Equal((new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 1)), ResolveLocal(PeriodTypes.Year, new(2026, 6, 5)));
        var d = ReportPeriod.Resolve(PeriodTypes.Day, new(2026, 11, 20), null, Vn, Now);
        Assert.True(d.Complete);
        Assert.Equal(d.EndUtc, d.CutoffUtc);
    }

    [Fact] // Tùy chọn: Đến ngày bao gồm cả ngày; Từ sau Đến bị chặn
    public void TuyChon()
    {
        var p = ReportPeriod.Resolve(PeriodTypes.Custom, new(2026, 11, 1), new DateOnly(2026, 11, 10), Vn, Now);
        Assert.Equal(new DateOnly(2026, 11, 11), p.EndLocalExclusive);
        Assert.Throws<PeriodException>(() => ReportPeriod.Resolve(PeriodTypes.Custom, new(2026, 11, 10), new DateOnly(2026, 11, 1), Vn, Now));
        Assert.Throws<PeriodException>(() => ReportPeriod.Resolve(PeriodTypes.Custom, new(2026, 11, 10), null, Vn, Now));
        Assert.Throws<PeriodException>(() => ReportPeriod.Resolve(PeriodTypes.Month, new(2027, 1, 1), null, Vn, Now)); // kỳ tương lai
    }

    [Fact] // Múi giờ có giờ mùa hè: ngày đổi giờ dài 23 giờ – không giả định 24 giờ (A.7)
    public void MuiGio_DoiGio()
    {
        var p = ReportPeriod.Resolve(PeriodTypes.Day, new(2026, 3, 29), null, "Europe/Berlin", Now);
        Assert.Equal(TimeSpan.FromHours(23), p.EndUtc - p.StartUtc);
    }

    [Theory] // tên tệp an toàn
    [InlineData("Báo cáo T11", "pdf", "Báo cáo T11.pdf")]
    [InlineData("../../etc/passwd", "pdf", "____etc_passwd.pdf")]
    [InlineData("a:b*c?.docx", "docx", "a_b_c_.docx")]
    [InlineData("CON", "xlsx", "_CON.xlsx")]
    [InlineData("   ", "pdf", "MacDinh.pdf")]
    public void TenTep(string? name, string ext, string expected) => Assert.Equal(expected, ReportPeriod.SafeFileName(name, "MacDinh", ext));

    private static (DateOnly, DateOnly) ResolveLocal(string t, DateOnly a)
    {
        var p = ReportPeriod.Resolve(t, a, null, Vn, Now.AddYears(2));
        return (p.StartLocal, p.EndLocalExclusive);
    }
}
