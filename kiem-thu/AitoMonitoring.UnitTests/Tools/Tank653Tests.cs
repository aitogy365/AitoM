using AitoMonitoring.Domain.Tools;

namespace AitoMonitoring.UnitTests.Tools;

/// <summary>Lún bồn chứa API 653 Phụ lục B (chủ dự án 28/11/2026): số điểm đo 12.5.2, đường cosin tối ưu + Si/Smax (B.3.2), lún mép Be/Bew (B.3.4), lún cục bộ đáy 0,37R (B.3.3).</summary>
public sealed class Tank653Tests
{
    private const double Ft = 0.3048, In = 0.0254;

    [Fact]
    public void SoDiemDo_ToiThieu_Theo1252()
    {
        Assert.Equal(8, Tank653.Plan(10).ShellMin);                     // bồn nhỏ: tối thiểu 8
        var p = Tank653.Plan(138 * Ft);                                  // 138 ft → N ≥ 13,8 → 14
        Assert.Equal(14, p.ShellMin);
        Assert.True(p.ShellSpacingM <= 32 * Ft);
        Assert.Equal(0, p.Radii % 2);
        Assert.True(p.RadialSpacingM <= 10 * Ft + 1e-9);
        Assert.Equal(p.Radii * p.PointsPerRadius + 1, p.BottomPoints);
    }

    /// <summary>Lún đều + nghiêng phẳng thuần: cosin khớp tuyệt đối (R² = 1), Ui = Si = 0, mọi điểm đạt.</summary>
    [Fact]
    public void NghiengPhang_KhopCosinTuyetDoi()
    {
        var pts = Enumerable.Range(0, 12).Select(i => new TkShellPoint($"S{i + 1}", i * 30.0, 10.0 - 0.020 - 0.015 * Math.Cos((i * 30.0 - 40) * Math.PI / 180))).ToList();
        var r = Tank653.Evaluate(pts, null, null, new TkOptions(30, 15));
        Assert.NotNull(r.Cosine);
        Assert.True(r.Cosine!.R2 > 0.999999);
        Assert.Equal(0.015, r.Cosine.AmpM, 6);
        Assert.Equal(40, r.Cosine.LowDirDeg, 3);                         // điểm thấp nhất ở hướng 40°
        Assert.All(r.Points, x => Assert.True(Math.Abs(x.SiMm) < 1e-6 && x.Ok));
        Assert.Equal("PASS", r.Verdict);
    }

    /// <summary>Lún lệch cục bộ tại một điểm: Si = Ui − ½(Ui−1 + Ui+1) lớn nhất ở điểm đó; Smax = L²·Y·11/(2·E·H).</summary>
    [Fact]
    public void LunLech_SiVaSmax()
    {
        var pts = Enumerable.Range(0, 12).Select(i => new TkShellPoint($"S{i + 1}", i * 30.0, 10.0 - 0.01 * Math.Cos(i * 30.0 * Math.PI / 180) - (i == 5 ? 0.060 : 0))).ToList();
        var o = new TkOptions(30, 15, RemoveWorst: false);
        var r = Tank653.Evaluate(pts, null, null, o);
        var s6 = r.Points.Single(x => x.Point == "S6");
        Assert.Equal(s6.Point, r.Points.MaxBy(x => Math.Abs(x.SiMm))!.Point);
        var l = 15 * 30 * Math.PI / 180;
        Assert.Equal(l * l * 206.8 * 11 / (2 * 199_948 * 15) * 1000, s6.SmaxMm, 6);
        var u = r.Points.ToDictionary(x => x.Point, x => x.UiMm);
        Assert.Equal(u["S6"] - 0.5 * (u["S5"] + u["S7"]), s6.SiMm, 9);
        Assert.False(s6.Ok);                                              // 60 mm lệch cục bộ > Smax ≈ 43 mm
        Assert.Equal("FAIL", r.Verdict);
    }

    /// <summary>R² &lt; 0,9 → bỏ tối đa 2 điểm xấu nhất khỏi khớp (như Leica Cyclone 3DR), điểm bị bỏ vẫn có Ui, Si.</summary>
    [Fact]
    public void R2Thap_BoHaiDiemXauNhat()
    {
        var pts = Enumerable.Range(0, 16).Select(i => new TkShellPoint($"S{i + 1}", i * 22.5,
            10.0 - 0.02 * Math.Cos(i * 22.5 * Math.PI / 180) + (i == 3 ? 0.03 : i == 11 ? -0.025 : 0))).ToList();
        var r = Tank653.Evaluate(pts, null, null, new TkOptions(40, 18));
        Assert.True(r.Cosine!.R2All < 0.9);
        Assert.Equal(["S12", "S4"], r.Cosine.Removed.Order(StringComparer.Ordinal));
        Assert.True(r.Cosine.R2 > r.Cosine.R2All);
        Assert.Equal(14, r.Cosine.Used);
        Assert.Equal(2, r.Points.Count(x => x.Removed));
    }

    [Fact]
    public void DoLun_TheoCaoDoBanDau()
    {
        var pts = Enumerable.Range(0, 8).Select(i => new TkShellPoint($"S{i + 1}", null, 5.0 + 0.001 * i - 0.010, 5.0 + 0.001 * i)).ToList();
        var r = Tank653.Evaluate(pts, null, null, new TkOptions(15, 12));
        Assert.True(r.BySettlement);
        Assert.All(r.Points, x => Assert.Equal(-10, x.SettleMm!.Value, 6));
        Assert.Equal(-0.010, r.Cosine!.A0M, 9);
        Assert.Equal(45, r.Points[1].AngleDeg, 9);                       // không nhập góc → chia đều 360/8
    }

    /// <summary>Đề luyện thi API 653 câu 19: phồng đáy đường kính 30 in → R = 1,25 ft, BB = 0,37·R = 0,463 in.</summary>
    [Fact]
    public void LunCucBoDay_037R()
    {
        var r = Tank653.Evaluate([], null, [new TkBulge("B1", 15 * In, 10), new TkBulge("B2", 15 * In, 12.5)], new TkOptions(30, 15));
        Assert.Equal(0.4625 * 25.4, r.Bulges[0].AllowMm, 6);
        Assert.True(r.Bulges[0].Ok);
        Assert.False(r.Bulges[1].Ok);                                     // 12,5 mm > 11,75 mm
    }

    /// <summary>Lún mép: Bew/Be theo hướng mối hàn; ≥ 75 % giới hạn và &gt; 2 in → kiểm tra MT/PT; chưa tra đồ thị → cần xem xét.</summary>
    [Fact]
    public void LunMep_BewBe()
    {
        var r = Tank653.Evaluate([], [
            new TkEdge("E1", 0, 1.8, 40, true, 100),
            new TkEdge("E2", 90, 1.8, 80, false, 100),
            new TkEdge("E3", 180, 1.8, 120, true, 100),
            new TkEdge("E4", 270, 1.8, 30, false)], null, new TkOptions(30, 15));
        Assert.Equal(["Bew", "Be", "Bew", "Be"], r.Edges.Select(x => x.Kind));
        Assert.Equal(["OK", "INSPECT", "OVER", "NO_LIMIT"], r.Edges.Select(x => x.Code));
        Assert.Equal("FAIL", r.Verdict);
        var r2 = Tank653.Evaluate([], [new TkEdge("E4", 270, 1.8, 30, false)], null, new TkOptions(30, 15));
        Assert.Equal("REVIEW", r2.Verdict);
    }

    [Fact]
    public void LoiNhapLieu()
    {
        Assert.Throws<ToolException>(() => Tank653.Evaluate([], null, null, new TkOptions(30, 15)));
        Assert.Throws<ToolException>(() => Tank653.Evaluate([new("A", 0, 1), new("B", null, 1), new("C", 90, 1), new("D", 180, 1)], null, null, new TkOptions(30, 15)));
        Assert.Throws<ToolException>(() => Tank653.Evaluate([], null, null, new TkOptions(0, 15)));
    }

    /// <summary>Độ thẳng đứng/độ tròn (tài liệu Plumbness &amp; Roundness): API 653 H/100 ≤ 5 in, API 650 H/200; dung sai bán kính theo D; số trạm ISO 7507-2.</summary>
    [Fact]
    public void ThangDung_DoTron()
    {
        Assert.Equal(8, Tank653.MinStations(15)); Assert.Equal(12, Tank653.MinStations(30)); Assert.Equal(16, Tank653.MinStations(36.58)); Assert.Equal(39, Tank653.MinStations(120));   // bảng ISO 36 nhưng khoảng cách ≤ 32 ft cần 39
        Assert.Equal(13, Tank653.RadiusTolMm(10)); Assert.Equal(19, Tank653.RadiusTolMm(36.58)); Assert.Equal(25, Tank653.RadiusTolMm(60)); Assert.Equal(32, Tank653.RadiusTolMm(80));
        TkShapeReading[] rd = [
            new("A", 0, 0.3, 500, 18.29), new("A", 0, 7.0, 520), new("A", 0, 14.0, 560),   // nghiêng ra 60 mm, R đỉnh lệch +60 mm
            new("B", 90, 0.3, 450), new("B", 90, 14.0, 455)];                                // dùng R danh định 18,29
        var r = Tank653.Evaluate([], null, null, new TkOptions(36.58, 14.63), rd);
        var sh = r.Shape!;
        Assert.Equal(127, sh.PlumbLimitMm, 6);                                                   // min(14 630/100, 5 in = 127 mm)
        Assert.Equal(60, sh.Stations[0].PlumbMm, 9);
        Assert.True(sh.Stations[0].PlumbOk);
        Assert.False(sh.Stations[0].RoundOk);
        Assert.Equal(60, sh.Stations[0].Levels[^1].DevRMm, 6);
        Assert.True(sh.Stations[1].RoundOk && sh.Stations[1].PlumbOk);
        Assert.Equal("FAIL", r.Verdict);
        var n = Tank653.Evaluate([], null, null, new TkOptions(36.58, 14.63, NewConstruction: true), rd).Shape!;
        Assert.Equal(73.15, n.PlumbLimitMm, 6);                                                  // H/200
    }
}
