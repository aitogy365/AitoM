using AitoGSM.Domain.Alarms;

namespace AitoGSM.UnitTests.Alarms;

/// <summary>
/// WEB-17 (chủ dự án 21/12/2026: «cài ngưỡng cảnh báo để có nhiều trạng thái khác nhau ở nhiều cảm biến của dự án» giả lập).
/// Ngưỡng MẪU tính từ khoảng giá trị thật của từng cảm biến trong cửa sổ gần đây → trạng thái ổn định dù số liệu dao động theo chu kỳ.
/// </summary>
public sealed class DemoThresholdPlanTests
{
    private static readonly DateTimeOffset T = new(2026, 12, 21, 3, 0, 0, TimeSpan.Zero);
    private static Verdict Eval(IReadOnlyList<ThresholdLevel> levels, double v)
        => ThresholdEngine.Evaluate(new AlarmInput("k", 1, T, T, v, "kPa", "VALID", true, null, null), "kPa", levels);

    [Theory]
    [InlineData(DemoThresholdPlan.Red, "RED")]
    [InlineData(DemoThresholdPlan.Orange, "ORANGE")]
    [InlineData(DemoThresholdPlan.Yellow, "YELLOW")]
    public void MucVuot_LuonDungCapTrenCaKhoangDaoDong(string muc, string capMongDoi)
    {
        var levels = DemoThresholdPlan.Levels(muc, min: -16.8, max: -15.5)!;
        Assert.Empty(ThresholdEngine.Validate("kN", levels));
        foreach (var v in new[] { -16.8, -16.2, -15.5 }) Assert.Equal(capMongDoi, Eval(levels, v).Level);
    }

    [Fact]
    public void MucBinhThuong_KhongVuotTrenCaKhoangDaoDong()
    {
        var levels = DemoThresholdPlan.Levels(DemoThresholdPlan.Normal, min: 120, max: 380)!;
        Assert.Empty(ThresholdEngine.Validate("kPa", levels));
        foreach (var v in new[] { 120.0, 250, 380 }) Assert.Null(Eval(levels, v).Level);
        Assert.Equal(["YELLOW", "ORANGE", "RED"], levels.OrderBy(l => l.Rank).Select(l => l.Code));
    }

    [Fact]
    public void ChuaCauHinh_KhongTaoNguong()
        => Assert.Null(DemoThresholdPlan.Levels(DemoThresholdPlan.None, 0, 1));

    [Fact]
    public void KhoangHep_HoacGiaTriHang_VanCoNguongHopLe()
    {
        var levels = DemoThresholdPlan.Levels(DemoThresholdPlan.Yellow, min: 5, max: 5)!;
        Assert.Empty(ThresholdEngine.Validate("mm", levels));
        Assert.Equal("YELLOW", Eval(levels, 5).Level);
    }

    [Fact]
    public void PhanMuc_OnDinhTheoMa_VaCoDuNhieuTrangThai()
    {
        var codes = Enumerable.Range(1, 150).Select(i => $"MC{i % 5 + 1}-PZ{i:00}").ToList();
        Assert.Equal(codes.Select(DemoThresholdPlan.Category), codes.Select(DemoThresholdPlan.Category)); // ổn định – chạy lại ra cùng kết quả
        var dem = codes.GroupBy(DemoThresholdPlan.Category).ToDictionary(g => g.Key, g => g.Count());
        foreach (var m in new[] { DemoThresholdPlan.Red, DemoThresholdPlan.Orange, DemoThresholdPlan.Yellow, DemoThresholdPlan.None })
            Assert.InRange(dem.GetValueOrDefault(m), 3, 40);
        Assert.True(dem[DemoThresholdPlan.Normal] > codes.Count / 2, "phần lớn cảm biến phải ở trạng thái bình thường");
    }

    [Theory]
    [InlineData("GIALAP-DAP-DAT", true)]
    [InlineData("gialap-x", true)]
    [InlineData("THAC-BAC", false)]
    [InlineData("DA-01", false)]
    public void ChiChoPhepDuAnGiaLap(string code, bool ok) => Assert.Equal(ok, DemoThresholdPlan.IsSimulatedProject(code));
}
