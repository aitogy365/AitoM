using AitoGSM.Domain.Alarms;

namespace AitoGSM.UnitTests.Alarms;

/// <summary>
/// RS-03: điều kiện hồi phục (vùng trễ «Clear») phải so với ĐẠI LƯỢNG CỦA CHÍNH CẤP ĐANG MỞ (tốc độ cho RATE, chênh baseline cho BASELINE_DELTA…),
/// không phải giá trị tuyệt đối hay tốc độ của cấp khác; cấp đang mở chưa tính được (thiếu số liệu) thì KHÔNG tự hồi phục (ALM-SRS-36).
/// Ngưỡng là DỮ LIỆU THỬ.
/// </summary>
public sealed class ClearQuantityTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 22, 0, 0, 0, TimeSpan.Zero);
    private static ThresholdLevel L(string code, int rank, string cmp, double limit, ThresholdCondition? clear = null, string kind = ThresholdKinds.Absolute) =>
        new(code, rank, code, kind, [new(cmp, limit)], 1, false, clear, 1);
    private static AlarmInput X(double v, int min) => new("k" + min, 1, T0.AddMinutes(min), T0.AddMinutes(min).AddSeconds(4), v, "mm", "VALID", true, null, null);

    [Fact] // Cấp RATE «> 1 mm/h», hồi phục «< 0,5 mm/h»; giá trị tuyệt đối 12 mm, tốc độ đã về 0,2 mm/h → hồi phục
    public void Rate_HoiPhucTheoTocDo_KhongTheoGiaTriTuyetDoi()
    {
        ThresholdLevel[] lv = [L("Y", 1, ">", 1, new("<", 0.5), ThresholdKinds.Rate)];
        var v = ThresholdEngine.Evaluate(X(12, 60), "mm", lv, previous: X(11.8, 0));
        Assert.True(ThresholdEngine.ClearSatisfied(lv[0], v));
    }

    [Fact] // Cấp 1 RATE, cấp 2 ABSOLUTE «> 50» hồi phục «< 45»: số đo 48 (vùng trễ) nhưng tốc độ 2 mm/h vượt cấp 1 → KHÔNG được hạ cấp 2
    public void TronLoai_KhongLayTocDoCapKhacSoVoiClear()
    {
        ThresholdLevel[] lv = [L("Y", 1, ">", 1, kind: ThresholdKinds.Rate), L("R", 2, ">", 50, new("<", 45))];
        var v = ThresholdEngine.Evaluate(X(48, 60), "mm", lv, previous: X(46, 0));
        Assert.Equal((AlarmStates.Active, 1), (v.State, v.Rank));
        Assert.False(ThresholdEngine.ClearSatisfied(lv[1], v));
    }

    [Fact] // Cấp đang mở RATE không tính được (không có số trước) → kết quả NORMAL nhờ cấp ABSOLUTE, nhưng không được tự hồi phục cấp RATE
    public void CapDangMoKhongTinhDuoc_KhongTuHoiPhuc()
    {
        ThresholdLevel[] lv = [L("Y", 1, ">", 50), L("R", 2, ">", 2, kind: ThresholdKinds.Rate)];
        var v = ThresholdEngine.Evaluate(X(40, 60), "mm", lv);
        Assert.Equal(AlarmStates.Normal, v.State);
        Assert.False(ThresholdEngine.ClearSatisfied(lv[1], v));
    }

    [Fact] // Hành vi cũ giữ nguyên cho ABSOLUTE thuần
    public void Absolute_VungTre_NhuCu()
    {
        ThresholdLevel[] lv = [L("Y", 1, ">", 100, new("<", 90))];
        Assert.False(ThresholdEngine.ClearSatisfied(lv[0], ThresholdEngine.Evaluate(X(95, 0), "mm", lv)));
        Assert.True(ThresholdEngine.ClearSatisfied(lv[0], ThresholdEngine.Evaluate(X(85, 0), "mm", lv)));
    }
}
