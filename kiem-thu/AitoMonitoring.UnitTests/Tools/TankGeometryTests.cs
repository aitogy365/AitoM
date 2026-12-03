using AitoMonitoring.Domain.Tools;

namespace AitoMonitoring.UnitTests.Tools;

/// <summary>
/// API 653 – độ nghiêng trục thân bồn và độ méo (03/12/2026). Bồn giả định có đáp án: D = 40 m, H = 15 m, 16 trạm, 3 cao độ;
/// trục nghiêng 1/500 về hướng 60°, ô-van biên độ 10 mm (D_max − D_min = 40 mm) trục lớn ở 20°, một vết lõm 6 mm ở trạm 8 tầng trên.
/// </summary>
public sealed class TankGeometryTests
{
    private const double R = 20, Tilt = 1.0 / 500, TiltDir = 60, A2 = 0.010, OvalAxis = 20;
    private static double Rad(double d) => d * Math.PI / 180;
    private static double TrueR(double h, double th, bool dent) =>
        R + h * Tilt * Math.Cos(Rad(th - TiltDir)) + A2 * Math.Cos(2 * Rad(th - OvalAxis)) - (dent ? 0.006 : 0);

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
        // không có vết lõm: khôi phục đúng đáp án
        var clean = Tank653.Evaluate([], null, null, new TkOptions(40, 15), Readings(withDent: false)).Geometry!;
        Assert.Equal(Tilt, clean.Axis!.Ratio, 1e-9);
        Assert.Equal(TiltDir, clean.Axis.DirDeg, 6);
        Assert.All(clean.Rings, r => Assert.True(r.MaxLocalMm < 1e-6));
        // có vết lõm 6 mm ở vòng trên: tâm vòng đó lệch nhẹ (vết lõm cũng kéo khớp), nghiêng vẫn gần đúng
        var res = Tank653.Evaluate([], null, null, new TkOptions(40, 15), Readings());
        var g = res.Geometry!;
        Assert.Equal(3, g.Rings.Count);
        var ax = g.Axis!;
        Assert.Equal(Tilt, ax.Ratio, 2e-5);
        Assert.Equal(TiltDir, ax.DirDeg, 2.0);
        Assert.Equal(Tilt * 15 * 1000, ax.TopOffsetMm, 0);
        Assert.True(ax.Ok);                                           // 30 mm ≤ min(150, 127) mm
        foreach (var r in clean.Rings)
        {
            Assert.Equal(40, r.OvalMm!.Value, 0);
            Assert.Equal(OvalAxis, r.OvalAxisDeg!.Value, 0);
        }
        var top = g.Rings[^1];
        Assert.Equal(14.5 * Tilt * 1000, clean.Rings[^1].CenterMm, 6);          // bán kính tham chiếu là bán kính thật → tâm tuyệt đối
        var dentPt = top.Points.Single(p => p.Station == "T8");
        Assert.Equal(-6 * (1 - 5.0 / 16), dentPt.LocalMm!.Value, 6);          // khớp 5 tham số, 16 trạm: phần dư = lõm·(1 − 5/16)
        Assert.True(top.Points.Where(p => p.Station != "T8").All(p => Math.Abs(p.LocalMm!.Value) < 2.0));     // trạm kề nhận phần lan của vết lõm ≤ 6·0,27 mm
        Assert.Contains(res.Conclusions, c => c.Contains("Độ nghiêng thân bồn") || c.Contains("Shell tilt"));
    }

    [Fact]
    public void Tilt_over_limit_fails_and_agrees_with_settlement_plane()
    {
        // nghiêng 1/80 → đỉnh lệch 187,5 mm > 127 mm (API 653: H/100 ≤ 5 in)
        var rd = new List<TkShapeReading>();
        for (var i = 0; i < 12; i++)
        {
            var th = 30.0 * i;
            foreach (var h in new[] { 0.3, 14.5 }) rd.Add(new TkShapeReading($"T{i + 1}", th, h, 600 + (h - 0.3) / 80 * Math.Cos(Rad(th - 90)) * 1000, h == 0.3 ? R : null));
        }
        // lún thành nghiêng phẳng cùng hướng: điểm thấp ở 90°, biên độ A = D/2 · 1/80
        var shell = Enumerable.Range(0, 12).Select(i => new TkShellPoint($"S{i + 1}", 30.0 * i, 10 - 20.0 / 80 * Math.Cos(Rad(30.0 * i - 90)))).ToList();
        var res = Tank653.Evaluate(shell, null, null, new TkOptions(40, 15), rd);
        var ax = res.Geometry!.Axis!;
        Assert.False(ax.Ok);
        Assert.Equal(90, ax.DirDeg, 0);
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
