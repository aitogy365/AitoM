using AitoMonitoring.Domain.Alarms;

namespace AitoMonitoring.UnitTests.Alarms;

/// <summary>ALM-R01: máy tính ngưỡng + vòng đời. Số ngưỡng dưới đây là DỮ LIỆU THỬ, không phải ngưỡng vận hành.</summary>
public sealed class ThresholdEngineTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 24, 6, 0, 0, TimeSpan.Zero);
    private static ThresholdLevel L(string code, int rank, string cmp, double limit, int n = 1, bool imm = false, ThresholdCondition? clear = null, int nc = 1, string kind = ThresholdKinds.Absolute) =>
        new(code, rank, code, kind, [new(cmp, limit)], n, imm, clear, nc);
    private static readonly ThresholdLevel[] YR = [L("YELLOW", 1, ">", 250), L("RED", 2, ">", 300)];
    private static AlarmInput X(double? v, string q = "VALID", string? unit = "kPa", bool clock = true, string key = "r", int min = 0, Guid? cal = null) =>
        new(key, 1, T0.AddMinutes(min), T0.AddMinutes(min).AddSeconds(4), v, unit, q, clock, cal, null);

    // ---- 16 ca tham chiếu (03_Ma_kiem_chung/test_threshold_reference.py)
    [Fact] public void Normal() => Assert.Equal(AlarmStates.Normal, ThresholdEngine.Evaluate(X(240), "kPa", YR).State);
    [Fact] public void Yellow() => Assert.Equal("YELLOW", ThresholdEngine.Evaluate(X(251), "kPa", YR).Level);
    [Fact] public void Red_UuTienCapCao() => Assert.Equal("RED", ThresholdEngine.Evaluate(X(301), "kPa", YR).Level); // ALM-TC-029
    [Fact] public void BienStrict() => Assert.Equal(AlarmStates.Normal, ThresholdEngine.Evaluate(X(250), "kPa", YR).State); // ALM-TC-005
    [Fact] public void BienInclusive() => Assert.Equal("YELLOW", ThresholdEngine.Evaluate(X(250), "kPa", [L("YELLOW", 1, ">=", 250)]).Level);
    [Fact] public void NguongDuoi() => Assert.Equal("YELLOW", ThresholdEngine.Evaluate(X(9, unit: "m"), "m", [L("YELLOW", 1, "<", 10)]).Level); // ALM-TC-006
    [Fact] public void Suspect() => Assert.Equal(AlarmStates.InsufficientData, ThresholdEngine.Evaluate(X(400, "SUSPECT"), "kPa", YR).State); // ALM-TC-016
    [Fact] public void Invalid() => Assert.Equal(AlarmStates.InsufficientData, ThresholdEngine.Evaluate(X(400, "INVALID"), "kPa", YR).State); // ALM-TC-015
    [Fact] public void SaiDonVi() => Assert.Equal(AlarmStates.InsufficientData, ThresholdEngine.Evaluate(X(400, unit: "m"), "kPa", YR).State); // ALM-TC-009
    [Fact] public void KhongDonVi() => Assert.Equal(AlarmStates.InsufficientData, ThresholdEngine.Evaluate(X(400, unit: null), "kPa", YR).State); // ALM-TC-018
    [Fact] public void KhongQuyTac() => Assert.Equal(AlarmStates.NotConfigured, ThresholdEngine.Evaluate(X(400), "kPa", []).State); // ALM-TC-012
    [Fact] public void DongHoSai() => Assert.Equal(AlarmStates.InsufficientData, ThresholdEngine.Evaluate(X(400, clock: false), "kPa", YR).State); // ALM-TC-017
    [Fact] public void KhongPhaiSo() => Assert.Equal(AlarmStates.InsufficientData, ThresholdEngine.Evaluate(X(double.NaN), "kPa", YR).State);
    [Fact] public void KhongCoSo_KhongTao0() => Assert.Equal(AlarmStates.InsufficientData, ThresholdEngine.Evaluate(X(null), "kPa", YR).State); // ALM-TC-021

    [Fact] // ALM-TC-007/008: hai phía phát hiện cả thấp và cao; miền đảo bị từ chối
    public void HaiPhia()
    {
        ThresholdLevel two = new("YELLOW", 1, "Vàng", ThresholdKinds.Absolute, [new("<", 10), new(">", 20)]);
        Assert.Equal("YELLOW", ThresholdEngine.Evaluate(X(9, unit: "m"), "m", [two]).Level);
        Assert.Equal("YELLOW", ThresholdEngine.Evaluate(X(21, unit: "m"), "m", [two]).Level);
        Assert.Equal(AlarmStates.Normal, ThresholdEngine.Evaluate(X(15, unit: "m"), "m", [two]).State);
        Assert.NotEmpty(ThresholdEngine.Validate("m", [new("YELLOW", 1, "Vàng", ThresholdKinds.Absolute, [new("<", 20), new(">", 10)])]));
    }

    [Fact] // ALM-TC-001/002: thứ tự đúng chiều; cấu hình đảo chiều bị từ chối
    public void CauHinh_DaoChieu()
    {
        Assert.Empty(ThresholdEngine.Validate("kPa", YR));
        Assert.Contains(ThresholdEngine.Validate("kPa", [L("YELLOW", 1, ">", 300), L("RED", 2, ">", 250)]), e => e.Contains("đảo chiều"));
        Assert.Contains(ThresholdEngine.Validate("m", [L("YELLOW", 1, "<", 5), L("RED", 2, "<", 10)]), e => e.Contains("đảo chiều"));
        Assert.NotEmpty(ThresholdEngine.Validate("kPa", [L("YELLOW", 1, "=>", 1)]));
        Assert.NotEmpty(ThresholdEngine.Validate("kPa", []));
    }

    // ---- tốc độ & baseline
    [Fact] // ALM-TC-027/028
    public void TocDo_KhongXuyenHieuChuan_KhongDt0()
    {
        var c1 = Guid.NewGuid();
        Assert.Equal(10, ThresholdEngine.Rate(X(110, min: 60, cal: c1), X(100, cal: c1))!.Value, 9);
        Assert.Null(ThresholdEngine.Rate(X(110, min: 60, cal: Guid.NewGuid()), X(100, cal: c1)));
        Assert.Null(ThresholdEngine.Rate(X(110, cal: c1), X(100, cal: c1)));
        Assert.Equal(AlarmStates.InsufficientData, ThresholdEngine.Evaluate(X(110), "kPa", [L("Y", 1, ">", 5, kind: ThresholdKinds.Rate)]).State);
    }

    [Fact]
    public void Baseline_Delta()
    {
        ThresholdLevel[] lv = [L("Y", 1, ">", 5, kind: ThresholdKinds.BaselineDelta)];
        Assert.Equal("Y", ThresholdEngine.Evaluate(X(106), "kPa", lv, baseline: 100).Level);
        Assert.Equal(AlarmStates.InsufficientData, ThresholdEngine.Evaluate(X(106), "kPa", lv).State); // chưa có baseline đã duyệt
    }

    // ---- vòng đời
    private static Transition? Run(EpisodeState s, ThresholdLevel[] lv, double? v, string q = "VALID") => EpisodeTracker.Step(s, ThresholdEngine.Evaluate(X(v, q), "kPa", lv), lv);

    [Fact] // ALM-TC-030/032: N=2 cần hai mẫu hợp lệ liên tiếp; chưa đủ không ACTIVE
    public void XacNhan_N2()
    {
        ThresholdLevel[] lv = [L("YELLOW", 1, ">", 250, n: 2)];
        var s = new EpisodeState();
        Assert.Null(Run(s, lv, 260));
        Assert.Equal(new Transition(0, 1), Run(s, lv, 261));
    }

    [Fact] // ALM-TC-015/031 (mẫu không hợp lệ ngắt chuỗi); trùng mẫu do tầng lưu trữ chặn (khóa duy nhất)
    public void MauKhongHopLe_NgatChuoi()
    {
        ThresholdLevel[] lv = [L("YELLOW", 1, ">", 250, n: 2)];
        var s = new EpisodeState();
        Run(s, lv, 260); Run(s, lv, 400, "INVALID");
        Assert.Null(Run(s, lv, 262));
        Assert.NotNull(Run(s, lv, 263));
    }

    [Fact] // ALM-TC-033: cấp immediate phát ngay dù N lớn
    public void Immediate()
    {
        ThresholdLevel[] lv = [L("YELLOW", 1, ">", 250, n: 3), L("RED", 2, ">", 300, n: 3, imm: true)];
        var s = new EpisodeState();
        Assert.Equal(new Transition(0, 2), Run(s, lv, 310));
    }

    [Fact] // ALM-TC-034: hồi phục có vùng trễ – phải xuống dưới mức clear đủ số mẫu
    public void HoiPhuc_VungTre()
    {
        ThresholdLevel[] lv = [L("YELLOW", 1, ">", 250, clear: new("<", 240), nc: 2)];
        var s = new EpisodeState();
        Run(s, lv, 260);
        Assert.Null(Run(s, lv, 245)); // dưới ngưỡng nhưng chưa vào vùng clear
        Assert.Null(Run(s, lv, 235)); // 1/2
        Assert.Equal(new Transition(1, 0), Run(s, lv, 230));
    }

    [Fact] // ALM-TC-035: mất dữ liệu/INSUFFICIENT không tự CLEARED
    public void MatDuLieu_KhongTuDong()
    {
        var s = new EpisodeState();
        Run(s, YR, 310);
        Assert.Null(Run(s, YR, null));
        Assert.Null(Run(s, YR, 100, "SUSPECT"));
        Assert.Equal(2, s.OpenRank);
    }

    [Fact] // Đỏ → Vàng → Bình thường
    public void HaCap()
    {
        var s = new EpisodeState();
        Run(s, YR, 310);
        Assert.Equal(new Transition(2, 1), Run(s, YR, 260));
        Assert.Equal(new Transition(1, 0), Run(s, YR, 200));
    }
}
