using AitoGSM.Domain.Alarms;

namespace AitoGSM.UnitTests.Alarms;

/// <summary>
/// Hồi quy lỗi A1 (Báo cáo kiểm tra độc lập 16/12/2026, S1): một hàm độ mới dùng chung, theo chu kỳ khai báo.
/// Kịch bản gốc: số đo 07:00, kiểm tra 07:27, chu kỳ dự án 1 giờ → trước đây STALE (mặc định 300 s), đúng phải là FRESH.
/// </summary>
public sealed class DataFreshnessTests
{
    private static readonly DateTimeOffset Do = new(2026, 12, 16, 0, 0, 0, TimeSpan.Zero);      // 07:00 UTC+7
    private static readonly DateTimeOffset Xem = Do.AddMinutes(27);                              // 07:27 UTC+7

    [Fact] public void ChuKyDuAn1Gio_27Phut_LaFresh() =>
        Assert.Equal(DataFreshness.Fresh, DataFreshness.Of(Do, DataFreshness.CycleSeconds(null, 3600), Xem));

    [Fact] public void LoiCu_MacDinh300s_27Phut_LaStale() => // minh họa vì sao trước đây sai: dùng 300 s khi thiếu chu kỳ thiết bị
        Assert.Equal(DataFreshness.Stale, DataFreshness.Of(Do, 300, Xem));

    [Theory]
    [InlineData(300, 15 * 60, true)]       // 5 phút: còn mới đến đúng 15 phút
    [InlineData(300, 15 * 60 + 1, false)]
    [InlineData(3600, 3 * 3600, true)]     // 1 giờ: còn mới đến 3 giờ
    [InlineData(3600, 3 * 3600 + 1, false)]
    [InlineData(86400, 3 * 86400, true)]   // 1 ngày: còn mới đến 3 ngày
    [InlineData(86400, 3 * 86400 + 1, false)]
    public void TheoChuKy(int cycle, int ageSeconds, bool fresh) =>
        Assert.Equal(fresh ? DataFreshness.Fresh : DataFreshness.Stale, DataFreshness.Of(Do, cycle, Do.AddSeconds(ageSeconds)));

    [Fact] public void ChuaCoSoDo_LaNoData() => Assert.Equal(DataFreshness.NoData, DataFreshness.Of(null, 3600, Xem));

    [Fact] public void UuTien_ThietBi_RoiDuAn_RoiMacDinh()
    {
        Assert.Equal(600, DataFreshness.CycleSeconds(600, 3600));
        Assert.Equal(3600, DataFreshness.CycleSeconds(null, 3600));
        Assert.Equal(DataFreshness.DefaultCycleSeconds, DataFreshness.CycleSeconds(null, null));
        Assert.Equal(3600, DataFreshness.CycleSeconds(0, 3600)); // khai 0 = chưa khai
    }

    [Fact] public void ChuKyRatNgan_ToiThieu60s() => Assert.Equal(TimeSpan.FromMinutes(3), DataFreshness.MaxAge(5));
}
