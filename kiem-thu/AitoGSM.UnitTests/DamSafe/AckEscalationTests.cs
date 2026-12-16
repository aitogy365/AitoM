using AitoGSM.Domain.Alarms;
using AitoGSM.Domain.DamSafe;

namespace AitoGSM.UnitTests.DamSafe;

/// <summary>
/// Hồi quy lỗi A3 (Báo cáo kiểm tra độc lập 16/12/2026, S1): hạn tiếp nhận cố định, bậc người nhận 1–3, quá hạn phải hiện.
/// Kịch bản gốc: PZ-B3 Đỏ chưa tiếp nhận nhiều ngày, escalationLevel = 380, dueAt bị đẩy liên tục → "Quá hạn: 0".
/// Mốc theo hồ sơ giao diện 4.1: mở 14/11 10:00, hạn Đỏ 30 phút → 10:30; bậc 2 lúc 10:30; bậc 3 lúc 11:30.
/// </summary>
public sealed class AckEscalationTests
{
    private static readonly DateTimeOffset Mo = new(2026, 11, 14, 3, 0, 0, TimeSpan.Zero); // 10:00 UTC+7
    private static readonly DateTimeOffset Han = Mo.AddMinutes(30);

    [Fact] public void TruocHan_Bac1() => Assert.Equal(0, AckEscalation.LevelAt(Han, Han.AddSeconds(-1)));
    [Fact] public void DungHan_Bac2() => Assert.Equal(1, AckEscalation.LevelAt(Han, Han));
    [Fact] public void QuaHan59Phut_VanBac2() => Assert.Equal(1, AckEscalation.LevelAt(Han, Han.AddMinutes(59)));
    [Fact] public void QuaHan1Gio_Bac3() => Assert.Equal(2, AckEscalation.LevelAt(Han, Han.AddHours(1)));

    [Fact] // 31 ngày sau vẫn chỉ bậc 3 – không cộng dồn mỗi lượt quét
    public void Quahan31Ngay_KhongVuotBac3() => Assert.Equal(AckEscalation.MaxLevel, AckEscalation.LevelAt(Han, Han.AddDays(31)));

    [Fact]
    public void QuaHan_PhaiHien()
    {
        var now = new DateTimeOffset(2026, 12, 16, 0, 27, 0, TimeSpan.Zero);
        Assert.True(AckEscalation.IsOverdue(EventStatus.New, Han, now));
        Assert.True(AckEscalation.IsOverdue(EventStatus.Reopened, Han, now));
        Assert.False(AckEscalation.IsOverdue(EventStatus.Acknowledged, Han, now)); // đã tiếp nhận thì không còn "quá hạn tiếp nhận"
        Assert.False(AckEscalation.IsOverdue(EventStatus.New, null, now));
        Assert.False(AckEscalation.IsOverdue(EventStatus.New, now.AddMinutes(1), now));
    }

    [Fact]
    public void MocBac_TheoHoSo41()
    {
        Assert.Equal(Han, AckEscalation.LevelStartsAt(Han, 1));               // bậc 2: 10:30
        Assert.Equal(Han.AddHours(1), AckEscalation.LevelStartsAt(Han, 2));   // bậc 3: 11:30
    }

    [Fact] // AckMinutes là tùy chọn và được kiểm tra miền giá trị
    public void HanTiepNhanCuaCap_KiemTra()
    {
        ThresholdLevel L(int? ack) => new("RED", 1, "Đỏ", ThresholdKinds.Absolute, [new(">", 340)], AckMinutes: ack);
        Assert.Empty(ThresholdEngine.Validate("kPa", [L(30)]));
        Assert.Empty(ThresholdEngine.Validate("kPa", [L(null)]));
        Assert.NotEmpty(ThresholdEngine.Validate("kPa", [L(0)]));
        Assert.NotEmpty(ThresholdEngine.Validate("kPa", [L(8 * 24 * 60)]));
    }
}
