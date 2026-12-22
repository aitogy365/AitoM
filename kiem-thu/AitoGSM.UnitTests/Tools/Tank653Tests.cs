using AitoGSM.Domain.Tools;

namespace AitoGSM.UnitTests.Tools;

/// <summary>Thẻ 1 API 653 – dự đoán lún đáy bồn bằng đường cosin tối ưu (chủ dự án 28/11/2026, rút gọn 04/12/2026): số điểm đo 12.5.2, đường cosin tối ưu + Si/Smax (B.3.2).</summary>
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
        var r = Tank653.Evaluate(pts, new TkOptions(30, 15));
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
        var r = Tank653.Evaluate(pts, o);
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
        var r = Tank653.Evaluate(pts, new TkOptions(40, 18));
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
        var r = Tank653.Evaluate(pts, new TkOptions(15, 12));
        Assert.True(r.BySettlement);
        Assert.All(r.Points, x => Assert.Equal(-10, x.SettleMm!.Value, 6));
        Assert.Equal(-0.010, r.Cosine!.A0M, 9);
        Assert.Equal(45, r.Points[1].AngleDeg, 9);                       // không nhập góc → chia đều 360/8
    }

    [Fact]
    public void LoiNhapLieu()
    {
        Assert.Throws<ToolException>(() => Tank653.Evaluate([], new TkOptions(30, 15)));
        Assert.Throws<ToolException>(() => Tank653.Evaluate([new("A", 0, 1), new("B", null, 1), new("C", 90, 1), new("D", 180, 1)], new TkOptions(30, 15)));
        Assert.Throws<ToolException>(() => Tank653.Evaluate([new("A", 0, 1)], new TkOptions(0, 15)));
    }

    [Fact]
    public void DungSaiBanKinh_SoTramToiThieu()
    {
        Assert.Equal(8, Tank653.MinStations(15)); Assert.Equal(12, Tank653.MinStations(30)); Assert.Equal(16, Tank653.MinStations(36.58)); Assert.Equal(39, Tank653.MinStations(120));
        Assert.Equal(13, Tank653.RadiusTolMm(10)); Assert.Equal(19, Tank653.RadiusTolMm(36.58)); Assert.Equal(25, Tank653.RadiusTolMm(60)); Assert.Equal(32, Tank653.RadiusTolMm(80));
    }

    /// <summary>TL-20: mốc dung sai bán kính API 650 7.5.3 theo foot: &lt; 40 ft ±½ in, 40–&lt;150 ft ±¾ in, 150–&lt;250 ft ±1 in, ≥ 250 ft ±1¼ in.</summary>
    [Fact]
    public void TL20_DungSaiBanKinh_MocTheoFoot()
    {
        Assert.Equal(13, Tank653.RadiusTolMm(12.1));                      // 39,7 ft < 40 ft
        Assert.Equal(19, Tank653.RadiusTolMm(40 * Ft));
        Assert.Equal(19, Tank653.RadiusTolMm(45.5));                      // 149,3 ft < 150 ft
        Assert.Equal(25, Tank653.RadiusTolMm(150 * Ft));
        Assert.Equal(25, Tank653.RadiusTolMm(76.0));                      // 249,3 ft < 250 ft
        Assert.Equal(32, Tank653.RadiusTolMm(250 * Ft));
    }

    /// <summary>TL-20: góc không đều → Si nội suy theo cung (góc) giữa hai điểm kề, không lấy trung bình cộng.
    /// cos2θ 30 mm (lún lệch ngoài mặt phẳng thuần), góc 0/20/40/90/140/180/230/300/330: Si(Q40) ≈ +2,71 mm (cách cũ −7,54 mm).</summary>
    [Fact]
    public void TL20_GocKhongDeu_SiNoiSuyTheoCung()
    {
        double[] ang = [0, 20, 40, 90, 140, 180, 230, 300, 330];
        var pts = ang.Select(a => new TkShellPoint("Q" + a, a, 100 - 0.03 * Math.Cos(2 * a * Math.PI / 180))).ToList();
        var r = Tank653.Evaluate(pts, new TkOptions(30, 12, RemoveWorst: false));
        var p = r.Points; var n = p.Count;
        for (var i = 0; i < n; i++)
        {
            int ip = (i - 1 + n) % n, inx = (i + 1) % n;
            double a1 = (p[i].AngleDeg - p[ip].AngleDeg + 360) % 360, a2 = (p[inx].AngleDeg - p[i].AngleDeg + 360) % 360;
            var expected = p[i].UiMm - (p[ip].UiMm * a2 + p[inx].UiMm * a1) / (a1 + a2);
            Assert.Equal(expected, p[i].SiMm, 9);
        }
        Assert.Equal(2.71, p.Single(x => x.Point == "Q40").SiMm, 2);
    }

    /// <summary>TL-20: bồn gần như không nghiêng, chỉ có nhiễu đo ±0,5 mm → R² thấp vô nghĩa: không bỏ điểm, không «cần xem xét» vì R².</summary>
    [Fact]
    public void TL20_KhongNghieng_ChiNhieu_KhongApDungR2()
    {
        var pts = Enumerable.Range(0, 12).Select(i => new TkShellPoint($"S{i + 1}", i * 30.0, 10.0 - 0.020 + 0.0005 * (Math.Sin(i * 12.9898 + 78.233) * 1.4 % 1))).ToList();
        var r = Tank653.Evaluate(pts, new TkOptions(30, 15));
        Assert.True(r.Cosine!.R2All < 0.9);                               // R² thấp vì chỉ có nhiễu
        Assert.Empty(r.Cosine.Removed);
        Assert.False(r.Cosine.TiltSignificant);
        Assert.True(r.Cosine.Valid);
        Assert.Equal("PASS", r.Verdict);
    }

    /// <summary>TL-20: không nghiêng nhưng lún lệch cos2θ 30 mm ≫ độ chính xác đo → vẫn áp R² (không mô tả được bằng nghiêng phẳng) → CẦN XEM XÉT.</summary>
    [Fact]
    public void TL20_KhongNghieng_LunLechLon_VanApDungR2()
    {
        var pts = Enumerable.Range(0, 12).Select(i => new TkShellPoint($"S{i + 1}", i * 30.0, 10.0 - 0.03 * Math.Cos(2 * i * 30.0 * Math.PI / 180))).ToList();
        var r = Tank653.Evaluate(pts, new TkOptions(30, 15, RemoveWorst: false));
        Assert.False(r.Cosine!.TiltSignificant);
        Assert.False(r.Cosine.Valid);
        Assert.Equal("REVIEW", r.Verdict);
    }
}
