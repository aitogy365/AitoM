using AitoMonitoring.Domain.Tools;

namespace AitoMonitoring.UnitTests.Tools;

/// <summary>
/// API 653 – độ nghiêng trục thân bồn và độ méo, bình phương nhỏ nhất chặt chẽ (03/12/2026). Bồn giả định có đáp án theo mô hình vòng tròn CHÍNH XÁC:
/// bán kính đo từ tâm tham chiếu theo hướng θ tới vòng tâm (cₓ, c_y) bán kính R: r = cₓcosθ + c_y sinθ + √(R² − (cₓsinθ − c_y cosθ)²), cộng ô-van A·cos2(θ − trục).
/// </summary>
public sealed class TankGeometryTests
{
    private const double R = 20, Tilt = 1.0 / 500, TiltDir = 60, A2 = 0.010, OvalAxis = 20;
    private static double Rad(double d) => d * Math.PI / 180;
    private static double Exact(double rr, double cx, double cy, double th)
    { double c = Math.Cos(Rad(th)), s = Math.Sin(Rad(th)), u = cx * s - cy * c; return cx * c + cy * s + Math.Sqrt(rr * rr - u * u); }
    private static double TrueR(double h, double th, bool dent)
    {
        double e = h * Tilt, cx = e * Math.Cos(Rad(TiltDir)), cy = e * Math.Sin(Rad(TiltDir));
        return Exact(R, cx, cy, th) + A2 * Math.Cos(2 * Rad(th - OvalAxis)) - (dent ? 0.006 : 0);
    }

    private static List<TkShapeReading> Readings(bool withDent = true)
    {
        var o = new List<TkShapeReading>();
        double[] levels = [0.3, 7.5, 14.5];
        for (var i = 0; i < 16; i++)
        {
            var th = 22.5 * i; var st = $"T{i + 1}";
            var rBase = TrueR(levels[0], th, false);
            foreach (var h in levels)
            {
                var dent = withDent && i == 7 && h > 10;
                o.Add(new TkShapeReading(st, th, h, 600 + (TrueR(h, th, dent) - rBase) * 1000, h == levels[0] ? rBase : null));
            }
        }
        return o;
    }

    [Fact]
    public void Tilt_and_ovality_are_recovered()
    {
        // không có vết lõm: khôi phục đúng đáp án, μ ≈ 0
        var clean = Tank653.Evaluate([], null, null, new TkOptions(40, 15), Readings(withDent: false)).Geometry!;
        Assert.Equal(Tilt, clean.Axis!.Ratio, 1e-9);
        Assert.Equal(TiltDir, clean.Axis.DirDeg, 6);
        Assert.All(clean.Rings, r => { Assert.Equal(40, r.OvalMm!.Value, 6); Assert.Equal(OvalAxis, r.OvalAxisDeg!.Value, 4); Assert.True(r.MuMm < 1e-6); Assert.Equal(R, r.RFitM, 9); });
        Assert.Equal(14.5 * Tilt * 1000, clean.Rings[^1].CenterMm, 6);          // bán kính tham chiếu là bán kính thật → tâm tuyệt đối
        // có vết lõm 6 mm ở vòng trên
        var res = Tank653.Evaluate([], null, null, new TkOptions(40, 15), Readings());
        var g = res.Geometry!;
        Assert.Equal(3, g.Rings.Count);
        Assert.Equal(Tilt, g.Axis!.Ratio, 2e-5);
        Assert.Equal(TiltDir, g.Axis.DirDeg, 2.0);
        Assert.Equal(Tilt * 15 * 1000, g.Axis.TopOffsetMm, 0);
        Assert.True(g.Axis.Ok);                                                  // 30 mm ≤ min(150, 127) mm
        var top = g.Rings[^1];
        Assert.Equal(-6 * (1 - 5.0 / 16), top.Points.Single(p => p.Station == "T8").LocalMm!.Value, 1e-6);   // khớp 5 tham số, 16 trạm
        Assert.True(top.Points.Where(p => p.Station != "T8").All(p => Math.Abs(p.LocalMm!.Value) < 2.0));
        Assert.Contains(res.Conclusions, c => c.Contains("Độ nghiêng thân bồn") || c.Contains("Shell tilt"));
    }

    [Fact] // tâm lệch 300 mm trên bồn R = 5 m: tuyến tính hóa sai e²/(2R) = 9 mm, Gauss–Newton khôi phục đúng
    public void Gauss_newton_is_exact_for_large_offset()
    {
        var rd = new List<TkShapeReading>();
        for (var i = 0; i < 12; i++)
        {
            var th = 30.0 * i;
            var r0 = Exact(5, 0, 0, th); var r1 = Exact(5, 0.3 * Math.Cos(Rad(45)), 0.3 * Math.Sin(Rad(45)), th);
            rd.Add(new TkShapeReading($"T{i + 1}", th, 0.3, 600, r0));
            rd.Add(new TkShapeReading($"T{i + 1}", th, 10.3, 600 + (r1 - r0) * 1000));
        }
        var g = Tank653.Evaluate([], null, null, new TkOptions(10, 12), rd).Geometry!;
        var top = g.Rings[^1];
        Assert.Equal(300, top.CenterMm, 6);
        Assert.Equal(45, top.CenterDirDeg, 6);
        Assert.Equal(5, top.RFitM, 9);
        Assert.True(top.MaxDevMm < 1e-6, $"méo giả {top.MaxDevMm}");
        Assert.True(top.Iterations >= 2);
    }

    [Fact] // nhiễu đo σ = 1 mm, 36 trạm, bồn tròn: μ ≈ 1 mm, ô-van không có ý nghĩa; số đọc thô 25 mm bị cảnh báo
    public void Precision_significance_and_flags()
    {
        var rnd = new Random(7);
        double N() { double u1 = 1 - rnd.NextDouble(), u2 = rnd.NextDouble(); return Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2); }
        var rd = new List<TkShapeReading>();
        for (var i = 0; i < 36; i++)
        {
            var th = 10.0 * i;
            var blunder = i == 20 ? 25.0 : 0;
            rd.Add(new TkShapeReading($"T{i + 1}", th, 0.3, 600, 30));      // vòng tham chiếu
            rd.Add(new TkShapeReading($"T{i + 1}", th, 8.0, 600 + N()));
            rd.Add(new TkShapeReading($"T{i + 1}", th, 15.0, 600 + N() + blunder));
        }
        var res = Tank653.Evaluate([], null, null, new TkOptions(60, 16), rd);
        var g = res.Geometry!;
        var bottom = g.Rings[1];
        Assert.InRange(bottom.MuMm!.Value, 0.6, 1.6);
        Assert.False(bottom.OvalSignificant);
        Assert.NotNull(bottom.SigmaOvalMm); Assert.NotNull(bottom.SigmaCenterMm); Assert.NotNull(bottom.SigmaRMm);
        var top = g.Rings[2];
        Assert.True(top.Points.Single(p => p.Station == "T21").Flag);
        Assert.Equal(1, top.Flagged);
        Assert.NotNull(g.Axis!.SigmaRatio);
        Assert.True(g.Axis.Weighted);
        Assert.Contains(res.Warnings, w => w.Contains("T21"));
    }

    [Fact]
    public void Tilt_over_limit_fails_and_agrees_with_settlement_plane()
    {
        // nghiêng 1/80 → đỉnh lệch 187,5 mm > 127 mm (API 653: H/100 ≤ 5 in)
        var rd = new List<TkShapeReading>();
        for (var i = 0; i < 12; i++)
        {
            var th = 30.0 * i;
            var r0 = Exact(R, 0, 0, th);
            var e = (14.5 - 0.3) / 80;
            var r1 = Exact(R, e * Math.Cos(Rad(90)), e * Math.Sin(Rad(90)), th);
            rd.Add(new TkShapeReading($"T{i + 1}", th, 0.3, 600, r0));
            rd.Add(new TkShapeReading($"T{i + 1}", th, 14.5, 600 + (r1 - r0) * 1000));
        }
        var shell = Enumerable.Range(0, 12).Select(i => new TkShellPoint($"S{i + 1}", 30.0 * i, 10 - 20.0 / 80 * Math.Cos(Rad(30.0 * i - 90)))).ToList();
        var res = Tank653.Evaluate(shell, null, null, new TkOptions(40, 15), rd);
        var ax = res.Geometry!.Axis!;
        Assert.False(ax.Ok);
        Assert.Equal(90, ax.DirDeg, 3);
        Assert.Equal("FAIL", res.Verdict);
        Assert.Contains("phù hợp", ax.Agreement);
    }

    [Fact]
    public void Too_few_stations_give_warning_not_crash()
    {
        var rd = new List<TkShapeReading> { new("T1", 0, 0.3, 600, 20), new("T1", 0, 10, 601), new("T2", 90, 0.3, 600, 20), new("T2", 90, 10, 600) };
        var res = Tank653.Evaluate([], null, null, new TkOptions(40, 15), rd);
        Assert.Empty(res.Geometry!.Rings);
        Assert.Null(res.Geometry.Axis);
        Assert.Contains(res.Warnings, w => w.Contains("độ méo") || w.Contains("Distortion"));
    }
}
