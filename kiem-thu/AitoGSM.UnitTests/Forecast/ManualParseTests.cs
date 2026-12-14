using AitoMonitoring.Domain.Forecast;

namespace AitoMonitoring.UnitTests.Forecast;

/// <summary>F3 – đọc số / ngày của bảng nhập tay mẫu Việt Nam (G1-DOT1/02 F3-2, F3-3): không đoán.</summary>
public sealed class ManualParseTests
{
    private static readonly TimeZoneInfo Vn = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");

    [Theory]
    [InlineData("12,345", ",", 12.345)]
    [InlineData("-0,5", ",", -0.5)]
    [InlineData("−3,25", ",", -3.25)]
    [InlineData("12.345", ".", 12.345)]
    [InlineData(" 1 234,5 ", ",", 1234.5)]
    [InlineData("1e-3", ".", 0.001)]
    public void So_TheoKhaiBao(string s, string dec, double expected) => Assert.Equal(expected, ManualParse.Number(s, dec), 12);

    [Theory]
    [InlineData("1.234", ",")]
    [InlineData("1,234", ".")]
    [InlineData("1.234,5", ",")]
    public void So_MoHo_BaoLoi(string s, string dec) => Assert.Equal("AMBIGUOUS_NUMBER", Assert.Throws<ForecastException>(() => ManualParse.Number(s, dec)).Code);

    [Fact]
    public void So_ChuaKhaiBao_HoacRong_HoacSai()
    {
        Assert.Equal("DECIMAL_NOT_DECLARED", Assert.Throws<ForecastException>(() => ManualParse.Number("1", "")).Code);
        Assert.Equal("EMPTY", Assert.Throws<ForecastException>(() => ManualParse.Number("  ", ",")).Code);
        Assert.Equal("INVALID_NUMBER", Assert.Throws<ForecastException>(() => ManualParse.Number("12,3,4", ",")).Code);
        Assert.Equal("INVALID_NUMBER", Assert.Throws<ForecastException>(() => ManualParse.Number("abc", ",")).Code);
    }

    [Fact]
    public void Ngay_DMY_KhongDoanMMdd_TheoMuiGioDuAn()
    {
        var t = ManualParse.Time("03/04/2026", ManualParse.DateDmy, Vn);
        Assert.Equal(new DateTimeOffset(2026, 4, 2, 17, 0, 0, TimeSpan.Zero), t); // 03/04 = 3 tháng 4, 00:00 giờ VN = 17:00 UTC hôm trước
        Assert.Equal(new DateTimeOffset(2026, 4, 3, 1, 30, 0, TimeSpan.Zero), ManualParse.Time("03/04/2026 08:30", ManualParse.DateDmy, Vn));
        Assert.Equal(new DateTimeOffset(2026, 4, 3, 1, 30, 0, TimeSpan.Zero), ManualParse.Time("3-4-2026 8:30", ManualParse.DateDmy, Vn));
        Assert.Equal("INVALID_DATE", Assert.Throws<ForecastException>(() => ManualParse.Time("13/13/2026", ManualParse.DateDmy, Vn)).Code);
        Assert.Equal("INVALID_DATE", Assert.Throws<ForecastException>(() => ManualParse.Time("2026-04-03", ManualParse.DateDmy, Vn)).Code);
        Assert.Equal("DATE_FORMAT_NOT_DECLARED", Assert.Throws<ForecastException>(() => ManualParse.Time("03/04/2026", "", Vn)).Code);
    }

    [Fact]
    public void Ngay_ISO_CoMuiGio()
    {
        Assert.Equal(new DateTimeOffset(2026, 4, 3, 1, 30, 0, TimeSpan.Zero), ManualParse.Time("2026-04-03T08:30:00+07:00", ManualParse.DateIso, Vn));
        Assert.Equal(new DateTimeOffset(2026, 4, 3, 8, 30, 0, TimeSpan.Zero), ManualParse.Time("2026-04-03T08:30:00Z", ManualParse.DateIso, Vn));
        Assert.Equal(new DateTimeOffset(2026, 4, 3, 1, 30, 0, TimeSpan.Zero), ManualParse.Time("2026-04-03 08:30", ManualParse.DateIso, Vn));
    }

    [Fact]
    public void MaMau_OnDinh_VaPhienBanSua()
    {
        var m = Guid.Parse("01a21b14-8c2f-7d4d-8e0b-a684d0b6224c");
        var t = new DateTimeOffset(2026, 4, 3, 1, 30, 0, TimeSpan.Zero);
        Assert.Equal("M|01a21b148c2f7d4d8e0ba684d0b6224c|20260403T013000000", ManualParse.SampleId(m, t));
        Assert.Equal(ManualParse.SampleId(m, t.ToOffset(TimeSpan.FromHours(7))), ManualParse.SampleId(m, t));
        Assert.EndsWith("#rev2", ManualParse.SampleId(m, t, 2));
    }
}
