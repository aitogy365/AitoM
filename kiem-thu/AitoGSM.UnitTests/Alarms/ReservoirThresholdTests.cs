using AitoGSM.Domain.Alarms;

namespace AitoGSM.UnitTests.Alarms;

/// <summary>
/// GD-v3 4.2 – loại ngưỡng «Theo mực nước hồ» (RESERVOIR): ngưỡng là độ chênh so với GIÁ TRỊ CHUẨN nội suy tuyến tính theo mực nước hồ.
/// Bộ số DỮ LIỆU THỬ (không phải ngưỡng vận hành – cần kỹ sư chuyên ngành xác nhận bảng của từng công trình):
/// đầu đo đẩy nổi, giá trị chuẩn 300 kPa ở MNH 150 m, 380 kPa ở MNH 158 m (10 kPa/m); Vàng: chênh &gt; 20 kPa, Đỏ: chênh &gt; 40 kPa.
/// </summary>
public sealed class ReservoirThresholdTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 0, 0, 0, TimeSpan.Zero);
    private static readonly ReservoirPoint[] Curve = [new(150, 300), new(158, 380)];
    private static ThresholdLevel L(string code, int rank, double limit, ThresholdCondition? clear = null) =>
        new(code, rank, code, ThresholdKinds.Reservoir, [new(">", limit)], Clear: clear, ReservoirCurve: Curve);
    private static readonly ThresholdLevel[] YR = [L("YELLOW", 1, 20), L("RED", 2, 40, new("<", 35))];
    private static AlarmInput X(double v) => new("r", 1, T0, T0, v, "kPa", "VALID", true, null, null);

    [Theory] // nội suy tuyến tính, ngoài bảng lấy đầu bảng gần nhất
    [InlineData(150, 300)]
    [InlineData(154, 340)]
    [InlineData(157.5, 375)]
    [InlineData(140, 300)]
    [InlineData(170, 380)]
    public void NoiSuyGiaTriChuan(double h, double expected) => Assert.Equal(expected, ThresholdEngine.ReservoirExpected(Curve, h)!.Value, 9);

    [Fact] public void BangThieu_KhongNoiSuy() => Assert.Null(ThresholdEngine.ReservoirExpected([new(150, 300)], 150));

    [Fact] // MNH 154 m → chuẩn 340; số đo 365 → chênh 25 → Vàng
    public void Vang_TheoMucNuoc()
    {
        var v = ThresholdEngine.Evaluate(X(365), "kPa", YR, reservoirLevel: 154);
        Assert.Equal(("YELLOW", 25.0), (v.Level, v.Compared!.Value));
    }

    [Fact] // cùng số đo 365 nhưng hồ cao hơn (MNH 157 m → chuẩn 370) → không vượt
    public void CungSoDo_HoCao_KhongVuot() => Assert.Equal(AlarmStates.Normal, ThresholdEngine.Evaluate(X(365), "kPa", YR, reservoirLevel: 157).State);

    [Fact] // MNH 150 m → chuẩn 300; số đo 345 → chênh 45 → Đỏ
    public void Do_TheoMucNuoc() => Assert.Equal("RED", ThresholdEngine.Evaluate(X(345), "kPa", YR, reservoirLevel: 150).Level);

    [Fact] // không có mực nước hồ → không đủ căn cứ, KHÔNG hiện bình thường
    public void KhongCoMucNuoc_ChuaDuCanCu()
    {
        var v = ThresholdEngine.Evaluate(X(500), "kPa", YR);
        Assert.Equal(AlarmStates.InsufficientData, v.State);
        Assert.Contains("mực nước hồ", v.Reason);
    }

    [Fact] // hồi phục theo độ chênh: Đỏ hồi phục khi chênh < 35
    public void HoiPhucTheoDoChenh()
    {
        var red = YR[1];
        Assert.False(ThresholdEngine.ClearSatisfied(red, ThresholdEngine.Evaluate(X(337), "kPa", YR, reservoirLevel: 150))); // chênh 37 (Vàng) – chưa hồi phục
        Assert.True(ThresholdEngine.ClearSatisfied(red, ThresholdEngine.Evaluate(X(330), "kPa", YR, reservoirLevel: 150)));  // chênh 30
    }

    [Fact]
    public void KiemTraCauHinh()
    {
        Assert.Empty(ThresholdEngine.Validate("kPa", YR));
        Assert.Contains(ThresholdEngine.Validate("kPa", [L("YELLOW", 1, 20) with { ReservoirCurve = [new(150, 300)] }]), e => e.Contains("ít nhất 2 dòng"));
        Assert.Contains(ThresholdEngine.Validate("kPa", [L("YELLOW", 1, 20) with { ReservoirCurve = [new(150, 300), new(150, 310)] }]), e => e.Contains("tăng dần"));
        Assert.Contains(ThresholdEngine.Validate("kPa", [new ThresholdLevel("Y", 1, "Y", ThresholdKinds.Absolute, [new(">", 1)], ReservoirCurve: Curve)]), e => e.Contains("chỉ dùng cho loại RESERVOIR"));
    }

    [Fact] // mực nước gần nhất trước thời điểm đo, không cũ quá 24 giờ
    public void MucNuocTaiThoiDiemDo()
    {
        List<(DateTimeOffset, double)> s = [(T0.AddHours(-30), 150.0), (T0.AddHours(-2), 151.5), (T0.AddHours(1), 152.0)];
        Assert.Equal(151.5, ReservoirLookup.At(s, T0, TimeSpan.FromHours(24)));
        Assert.Null(ReservoirLookup.At(s[..1], T0, TimeSpan.FromHours(24)));
        Assert.Null(ReservoirLookup.At([], T0, TimeSpan.FromHours(24)));
    }
}
