using AitoGSM.Domain.DataReview;

namespace AitoGSM.UnitTests.DataReview;

/// <summary>GD-v3 3.1 / 3.2: số mốc theo lịch đo (Mẫu hợp lệ x / y – n thiếu · n nghi vấn) và chuỗi hệ số hiệu chuẩn khi xuất.</summary>
public sealed class SeriesScheduleTests
{
    private static readonly DateTimeOffset From = new(2026, 11, 16, 8, 0, 0, TimeSpan.FromHours(7));

    [Fact] // hồ sơ v3 – 3.1: 30 ngày, chu kỳ 1 giờ → 720 mốc
    public void BaMuoiNgay_ChuKyMotGio_720Moc() => Assert.Equal(720, SeriesSchedule.Expected(From, From.AddDays(30), 3600, From.AddDays(31)));

    [Fact] // mốc tương lai chưa đến hạn không tính
    public void ChiTinhDenBayGio() => Assert.Equal(24, SeriesSchedule.Expected(From, From.AddDays(30), 3600, From.AddDays(1)));

    [Fact] // cảm biến mới nối giữa khoảng: tính từ lúc nối
    public void TinhTuLucNoi() => Assert.Equal(48, SeriesSchedule.Expected(From, From.AddDays(30), 3600, From.AddDays(30), From.AddDays(28)));

    [Theory]
    [InlineData(0)]
    [InlineData(-60)]
    public void ChuKyKhongHopLe_0(int cycle) => Assert.Equal(0, SeriesSchedule.Expected(From, From.AddDays(1), cycle, From.AddDays(2)));

    [Theory] // 720 dự kiến, nhận 719 (1 thiếu); thiết bị đo dày hơn lịch → không âm
    [InlineData(720, 719, 1)]
    [InlineData(720, 900, 0)]
    [InlineData(0, 0, 0)]
    public void Thieu(int expected, int received, int missing) => Assert.Equal(missing, SeriesSchedule.Missing(expected, received));

    [Fact]
    public void ToiDaMuoiNam() => Assert.True(SeriesSchedule.MaxRange >= TimeSpan.FromDays(3652) && SeriesSchedule.MaxRange < TimeSpan.FromDays(3660));

    [Fact] // hồ sơ v3 – 3.2 mục 42: hệ số dùng tại thời điểm đo, dấu chấm thập phân
    public void ChuoiHeSo() => Assert.Equal("CAL-0915: G=-0.1956; K=0.0012 · R0=2556.3 digit · T0=19.4 °C",
        SeriesSchedule.CalibrationText("CAL-0915", [new("G", -0.1956), new("K", 0.0012)], 2556.3, 19.4));

    [Fact]
    public void ChuoiHeSo_ThieuPhan() => Assert.Equal("G=0.5 · R0=1000 digit", SeriesSchedule.CalibrationText(null, [new("G", 0.5)], 1000, null));
}
