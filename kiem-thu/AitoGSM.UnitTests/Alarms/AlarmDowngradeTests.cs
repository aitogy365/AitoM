using AitoGSM.Domain.Alarms;

namespace AitoGSM.UnitTests.Alarms;

/// <summary>
/// RS-01: hạ cấp (vd. Đỏ → Cam) khi số đo VẪN vượt cấp thấp hơn không được làm hồ sơ «hết vượt» (CLEARED) –
/// chỉ chuyển về 0 (Bình thường) mới hết vượt. Trước đây mọi chuyển cấp không tăng đều đóng hồ sơ.
/// </summary>
public sealed class AlarmDowngradeTests
{
    [Theory]
    [InlineData(2, 1, false)] // Đỏ → Vàng: vẫn vượt → hồ sơ giữ ACTIVE
    [InlineData(3, 2, false)]
    [InlineData(3, 1, false)]
    [InlineData(2, 0, true)]  // về Bình thường → hết vượt
    [InlineData(1, 0, true)]
    public void ChiVeBinhThuongMoiHetVuot(int from, int to, bool clears) =>
        Assert.Equal(clears, AlarmHandling.ClearsEpisode(from, to));
}
