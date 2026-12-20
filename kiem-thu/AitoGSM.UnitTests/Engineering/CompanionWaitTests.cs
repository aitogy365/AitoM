using AitoGSM.Domain.Engineering;
using AitoGSM.Infrastructure.Engineering;
using AitoGSM.Infrastructure.TimeSeries;

namespace AitoGSM.UnitTests.Engineering;

/// <summary>
/// GL-SP (sự cố VPS 20/12/2026): tần số và nhiệt độ cùng mốc về hai lô khác nhau → lõi tính phải CHỜ đầu vào đi kèm (nhiệt độ / khí áp / dây phụ) tối đa
/// <see cref="EngineeringService.CompanionWait"/> rồi mới tính; quá hạn vẫn thiếu thì tính (UNAVAILABLE có lý do – thiếu thật, vd. nhiệt điện trở hỏng).
/// Watermark không được vượt qua số đo đang chờ.
/// </summary>
public sealed class CompanionWaitTests
{
    private static readonly DateTime Now = new(2026, 12, 20, 6, 0, 0, DateTimeKind.Utc);
    private static EngineInputRow Row(int minute, int persistedAgoSec) =>
        new(Guid.NewGuid(), new DateTime(2026, 12, 20, 5, 0, 0, DateTimeKind.Utc).AddMinutes(minute), "number", 2800, null, Now.AddSeconds(-persistedAgoSec));

    [Fact]
    public void ThieuNhietDo_MoiVe_Cho_QuaHan_Tinh_DuThiTinhNgay()
    {
        var complete = Row(0, 30); var young = Row(5, 40); var old = Row(10, 700);
        var have = new List<HashSet<DateTime>> { new() { complete.MeasuredAt } };   // chỉ mốc 0 có nhiệt độ
        var (ready, hold) = CompanionInputs.Split([complete, young, old], have, Now - EngineeringService.CompanionWait);
        Assert.Equal([complete, old], ready);              // mốc 5 chờ (về 40 s trước); mốc 10 thiếu đã 700 s > 10 phút → tính (UNAVAILABLE)
        Assert.Equal(young.PersistedAt, hold);
    }

    [Fact]
    public void KhongCanDauVaoDiKem_TinhHet()
    {
        var rows = new[] { Row(0, 1), Row(5, 1) }.ToList();
        var (ready, hold) = CompanionInputs.Split(rows, [], Now - EngineeringService.CompanionWait);
        Assert.Equal(rows, ready);
        Assert.Null(hold);
    }

    [Fact]
    public void NhieuDauVao_ThieuMot_VanCho()
    {
        var r = Row(0, 10);
        var (ready, hold) = CompanionInputs.Split([r], [new() { r.MeasuredAt }, new()], Now - EngineeringService.CompanionWait); // có nhiệt độ, thiếu dây phụ
        Assert.Empty(ready);
        Assert.Equal(r.PersistedAt, hold);
    }

    [Theory]
    [InlineData(true, null, 0, true)]                    // bù nhiệt → cần nhiệt độ
    [InlineData(false, null, 0, false)]                  // không bù nhiệt → không chờ
    [InlineData(false, BarometricModes.UnventedDelta, 0, true)]
    [InlineData(false, null, 2, true)]                   // dây phụ (IPI / load cell nhiều dây)
    public void DauVaoCanCho_TheoThamSoCongThuc(bool tempCorr, string? baro, int extras, bool any)
    {
        var p = new FormulaParameters(OutputKinds.Pressure, tempCorr, BarometricMode: baro, BarometerMeasurementId: baro is null ? null : Guid.NewGuid(),
            Extras: extras == 0 ? null : [.. Enumerable.Range(1, extras).Select(i => new FormulaExtra($"S{i}", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()))]);
        var needs = CompanionInputs.Needed(p, Guid.NewGuid());
        Assert.Equal(any, needs.Count > 0);
        if (extras > 0) Assert.Equal(extras + (tempCorr ? extras + 1 : 0), needs.Count);
    }
}
