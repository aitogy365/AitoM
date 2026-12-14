using AitoMonitoring.Domain.Tools;
using Xunit.Abstractions;

namespace AitoMonitoring.UnitTests.Tools;

/// <summary>
/// Bình sai lưới mặt bằng kiểu HHMaps (chủ dự án 28/11/2026): đối chiếu với hai báo cáo HHMaps 2019 của lưới "THUY DIEN SONG HINH"
/// (Desktop\LUOI MAT BANG) – 8 điểm, 25 góc, 12 cạnh. Phụ thuộc: gốc TC1 + phương vị TC1→TC3 (σ 0,1″), không cải chính cạnh.
/// Tự do: 4 điểm gần đúng TC1, TC3, TC5, TC7, cạnh cải chính VN-2000 UTM múi 3° (k0 = 0,9999), tiêu chuẩn ổn định 5 mm.
/// Báo cáo in tọa độ tới mm, góc tới 0,01″ nên so trong phạm vi làm tròn.
/// </summary>
public sealed class PlanNetHhmapsTests(ITestOutputHelper log)
{
    private static double Dms(double d, double m, double s) => d + m / 60 + s / 3600;
    /// <summary>Góc kiểu HHMaps "đpg" viết liền: 515207.17 = 51°52′07,17″.</summary>
    private static double Pk(double v) { var d = Math.Floor(v / 10000); var r = v - d * 10000; var m = Math.Floor(r / 100); return Dms(d, m, r - m * 100); }

    private static readonly PnAngle[] Angles = [.. new (string, string, string, double)[] {
        ("TC2","TC1","TC3",515207.17),("TC3","TC1","TC4",784041.46),("TC4","TC1","TC5",751833.47),("TC5","TC1","TC6",584720.38),
        ("TC6","TC1","TC7",560419.10),("TC7","TC1","TC2",391658.42),("TC3","TC2","TC1",561817.73),("TC1","TC2","TC6",401900.10),
        ("TC6","TC2","TC7",760359.47),("TC4","TC3","TC5",413641.72),("TC5","TC3","TC1",145541.61),("TC1","TC3","TC2",714935.75),
        ("TC8","TC4","TC5",484630.22),("TC5","TC4","TC1",565456.40),("TC1","TC4","TC3",444655.00),("TC6","TC5","TC1",484656.00),
        ("TC1","TC5","TC3",110501.33),("TC3","TC5","TC4",364127.02),("TC4","TC5","TC8",291509.10),("TC7","TC6","TC2",544345.32),
        ("TC2","TC6","TC1",441941.30),("TC1","TC6","TC5",722544.11),("TC2","TC7","TC1",242000.85),("TC1","TC7","TC6",245215.38),
        ("TC5","TC8","TC4",1015820.19) }.Select(a => new PnAngle(a.Item1, a.Item2, a.Item3, Pk(a.Item4)))];
    private static readonly PnDist[] Dists = [new("TC1","TC2",630.578), new("TC1","TC3",552.205), new("TC1","TC4",654.026), new("TC1","TC5",739.995),
        new("TC1","TC6",583.878), new("TC1","TC7",1370.978), new("TC2","TC3",522.061), new("TC2","TC7",968.958), new("TC5","TC4",854.338),
        new("TC5","TC6",663.873), new("TC8","TC4",426.762), new("TC8","TC5",656.858)];

    // (điểm, X, Y, Mx, My, Mp)
    private static readonly (string P, double X, double Y, double Mx, double My, double Mp)[] DepCoord = [
        ("TC2",1430267.793,277344.173,0.003,0.003,0.005), ("TC3",1430047.635,277817.543,0.002,0.002,0.003), ("TC4",1429299.963,277996.000,0.004,0.004,0.005),
        ("TC5",1428937.270,277222.481,0.003,0.004,0.005), ("TC6",1429502.235,276873.850,0.004,0.003,0.005), ("TC7",1430561.282,276420.726,0.007,0.006,0.010),
        ("TC8",1428889.949,277877.628,0.005,0.005,0.007)];
    private static readonly double[] DepAngV = [-0.78,-0.74,1.69,-0.31,-0.76,0.89,1.65,-0.13,0.33,1.38,2.10,-1.52,0.36,-0.08,-2.53,-0.16,-0.92,1.09,0.21,-1.76,1.07,-0.02,0.06,0.34,-0.09];
    private static readonly double[] DepDistV = [0.012,-0.004,-0.011,0.010,0.003,-0.002,0.001,0.005,-0.009,0.001,-0.002,-0.004];
    // tương hỗ: (đầu, cuối, S, ms, 1/T, phương vị đpg, mα)
    private static readonly (string A, string B, double S, double Ms, double T, double Az, double Ma)[] DepRel = [
        ("TC2","TC1",630.590,0.003,195300,1711452.61,1.03), ("TC2","TC7",968.963,0.005,201200,2873752.38,1.50), ("TC3","TC1",552.201,0.003,175800,2230659.00,0.10),
        ("TC3","TC5",1259.765,0.005,266900,2081115.29,0.74), ("TC4","TC8",426.760,0.004,113500,1960612.82,1.64), ("TC5","TC6",663.874,0.004,184600,3281919.04,1.43),
        ("TC6","TC7",1151.912,0.005,210400,3365009.02,1.35), ("TC7","TC1",1370.976,0.005,262000,1315753.29,1.20), ("TC1","TC4",654.015,0.004,176400,1214739.72,1.11)];

    private static PnOptions DepOpt => new(Free: false, SigmaAngleSec: 1.5, DistAMm: 5, DistBPpm: 2, SigmaAzSec: 0.1);
    // Legacy (11/12/2026): HHMaps tính cải chính UTM gần đúng k0·(1 + ym²/2R²), R = 6 371 km, không cải chính hướng – để so khớp số HHMaps dùng cách cũ.
    // Chế độ chuẩn (mặc định, mô hình chính xác trên ellipsoid) kiểm ở PlanNetChuanTests (lưới mô phỏng sinh từ PROJ); lưới này cách KTT ≈ 222 km nên Mo khác HHMaps.
    private static PnOptions FreeOpt => new(Free: true, SigmaAngleSec: 1.5, DistAMm: 5, DistBPpm: 2, SigmaAzSec: 0.1, Projection: "utm3", StabilityMm: 5, Legacy: true);
    private static readonly PnPoint[] FreePts = [new("TC1",1429644.546,277440.123), new("TC3",1430047.671,277817.577), new("TC5",1428937.206,277222.414), new("TC7",1430561.250,276420.727)];

    [Fact]
    public void Phu_thuoc_khop_HHMaps()
    {
        var r = PlanNet.Adjust([new("TC1",1429644.546,277440.123)], Angles, Dists, [new("TC1","TC3",Dms(43,6,59.00))], DepOpt);
        log.WriteLine($"Mo = {r.Mo:0.0000}, dof = {r.Dof}, lặp {r.Iterations}");
        Assert.Equal(1.5499, r.Mo, 3);
        Assert.Equal(24, r.Dof);
        var pts = r.Points.ToDictionary(p => p.Point);
        Assert.Equal(7, pts.Count);
        foreach (var e in DepCoord)
        {
            var p = pts[e.P];
            Assert.True(Math.Abs(p.X - e.X) <= 0.0006 && Math.Abs(p.Y - e.Y) <= 0.0006, $"{e.P}: {p.X:0.0000} {p.Y:0.0000}");
            Assert.True(Math.Abs(p.Mx - e.Mx) <= 0.0005 && Math.Abs(p.My - e.My) <= 0.0005 && Math.Abs(p.Mp - e.Mp) <= 0.0005, $"{e.P}: Mx {p.Mx:0.0000} My {p.My:0.0000} Mp {p.Mp:0.0000}");
        }
        for (var i = 0; i < DepAngV.Length; i++) Assert.True(Math.Abs(r.AngleRes[i].VSec - DepAngV[i]) <= 0.02, $"góc {i + 1}: {r.AngleRes[i].VSec:0.00}");
        for (var i = 0; i < DepDistV.Length; i++) Assert.True(Math.Abs(r.DistRes[i].VM - DepDistV[i]) <= 0.0006, $"cạnh {i + 1}: {r.DistRes[i].VM:0.0000}");
        Assert.All(r.DistRes, d => { Assert.Null(d.CorrEll); Assert.Null(d.CorrProj); });
        CheckRel(r, DepRel);
        Assert.Equal(32, r.Relative.Count);
        Assert.Equal(("TC7", "TC3"), (r.WeakPoint!.Point, r.BestPoint!.Point));
        Assert.Equal(("TC4", "TC8"), (r.WeakSide!.From, r.WeakSide.To));
        Assert.Equal(("TC3", "TC5"), (r.BestSide!.From, r.BestSide.To));
        Assert.Equal(("TC4", "TC8"), (r.WeakAz!.From, r.WeakAz.To));
        Assert.Equal(("TC3", "TC1"), (r.BestAz!.From, r.BestAz.To));
        CheckTriangles(r);
        var st = Assert.Single(r.Closures, c => c.Kind == "STATION");
        Assert.Equal("TC1", st.Points[0]); Assert.True(Math.Abs(st.WSec) <= 0.005);
        Assert.DoesNotContain(r.Closures, c => c.Kind == "FIXED");
    }

    [Fact]
    public void Tu_do_va_kiem_dinh_moc_khop_HHMaps()
    {
        var r = PlanNet.Adjust(FreePts, Angles, Dists, [], FreeOpt);
        foreach (var s in r.Steps) log.WriteLine(s);
        log.WriteLine($"Mo = {r.Mo:0.0000}, dof = {r.Dof}");
        Assert.Equal(1.4944, r.Mo, 3);
        Assert.Equal(24, r.Dof);
        // cải chính UTM (m) như báo cáo
        double[] utm = [0.322, 0.281, 0.333, 0.378, 0.299, 0.703, 0.266, 0.497, 0.435, 0.340, 0.217, 0.335];
        double[] adj = [630.912, 552.483, 654.349, 740.383, 584.180, 1371.678, 522.328, 969.460, 854.765, 664.213, 426.977, 657.189];
        for (var i = 0; i < 12; i++)
        {
            Assert.True(Math.Abs(r.DistRes[i].CorrProj!.Value - utm[i]) <= 0.0006, $"UTM {i + 1}: {r.DistRes[i].CorrProj:0.0000}");
            Assert.True(Math.Abs(r.DistRes[i].AdjM - adj[i]) <= 0.0008, $"cạnh BS {i + 1}: {r.DistRes[i].AdjM:0.0000}");
        }
        // Mx, My khớp tới mm; Mp của HHMaps ở TC3, TC7 (mốc định vị) lớn hơn √(Mx² + My²) chưa tới 1 mm – so Mp trong 1 mm
        (string P, double X, double Y, double Mx, double My, double Mp)[] exp = [("TC2",1430268.017,277344.230,0.003,0.002,0.004), ("TC4",1429299.688,277996.381,0.004,0.003,0.005),
            ("TC6",1429502.072,276873.661,0.003,0.003,0.004), ("TC8",1428889.466,277877.946,0.005,0.004,0.006), ("TC1",1429644.451,277440.224,0.002,0.002,0.002),
            ("TC3",1430047.742,277817.840,0.002,0.003,0.004), ("TC5",1428936.816,277222.465,0.003,0.002,0.004), ("TC7",1430561.664,276420.312,0.003,0.003,0.005)];
        Assert.Equal(exp.Select(e => e.P), r.Points.Select(p => p.Point));
        foreach (var (e, p) in exp.Zip(r.Points))
        {
            Assert.True(Math.Abs(p.X - e.X) <= 0.0006 && Math.Abs(p.Y - e.Y) <= 0.0006, $"{e.P}: {p.X:0.0000} {p.Y:0.0000}");
            Assert.True(Math.Abs(p.Mx - e.Mx) <= 0.0006 && Math.Abs(p.My - e.My) <= 0.0006, $"{e.P}: Mx {p.Mx:0.0000} My {p.My:0.0000}");
            Assert.True(Math.Abs(p.Mp - e.Mp) <= 0.001, $"{e.P}: Mp {p.Mp:0.0000}");
        }
        (string P, double Dx, double Dy, double Ds)[] st = [("TC1",-0.095,0.101,0.139), ("TC3",0.071,0.263,0.272), ("TC5",-0.390,0.051,0.394), ("TC7",0.414,-0.415,0.586)];
        Assert.Equal(4, r.Stability.Count);
        foreach (var (e, s) in st.Zip(r.Stability))
        {
            Assert.Equal(e.P, s.Point);
            Assert.True(Math.Abs(s.Dx - e.Dx) <= 0.0006 && Math.Abs(s.Dy - e.Dy) <= 0.0006 && Math.Abs(s.Ds - e.Ds) <= 0.0006, $"{e.P}: {s.Dx:0.0000} {s.Dy:0.0000}");
            Assert.False(s.Stable);
            Assert.True(s.InDatum);  // không tìm được nhóm ổn định → định vị lại theo toàn bộ mốc như HHMaps
        }
        Assert.Contains(r.Steps, s => s.Contains("TC7"));
        Assert.Equal(("TC8", "TC1"), (r.WeakPoint!.Point, r.BestPoint!.Point));
        Assert.Equal(("TC4", "TC8"), (r.WeakSide!.From, r.WeakSide.To));
        Assert.Equal(("TC1", "TC7"), (r.BestAz!.From, r.BestAz.To));
        CheckRel(r, [("TC2","TC1",630.912,0.003,202600,1711454.28,0.80), ("TC4","TC8",426.977,0.004,117700,1960614.29,1.55), ("TC1","TC7",1371.678,0.005,271800,3115754.92,0.45),
            ("TC3","TC5",1260.408,0.005,276900,2081116.88,0.68)], maTol: 0.05);  // HHMaps cộng thêm ≈ (0,2″)² sai số xoay gốc định vị vào mα của lưới tự do
        CheckTriangles(r);
        var fx = r.Closures.Where(c => c.Kind == "FIXED").ToDictionary(c => string.Join("_", c.Points), c => c.WSec);
        Assert.Equal(5, fx.Count);
        foreach (var (k, w) in new[] { ("TC5_TC3_TC1", 4.66), ("TC1_TC5_TC3", 6.68), ("TC7_TC1_TC5", -17.04), ("TC3_TC1_TC7", 3.57), ("TC5_TC1_TC3", 13.47) })
            Assert.True(Math.Abs(fx[k] - w) <= 0.01, $"{k}: {fx[k]:0.00}");
    }

    [Fact]
    public void Tu_do_loai_dan_moc_dich_chuyen()
    {
        // tọa độ chu kỳ trước khớp lưới (từ kết quả tự do) rồi dời TC7 20 mm → TC7 bị loại, 3 mốc còn lại ổn định
        var r0 = PlanNet.Adjust(FreePts, Angles, Dists, [], FreeOpt);
        var prev = r0.Points.Where(p => p.Known).Select(p => new PnPoint(p.Point, p.X + (p.Point == "TC7" ? 0.020 : 0), p.Y)).ToList();
        var r = PlanNet.Adjust(prev, Angles, Dists, [], FreeOpt);
        foreach (var s in r.Steps) log.WriteLine(s);
        var st = r.Stability.ToDictionary(s => s.Point);
        Assert.False(st["TC7"].Stable); Assert.False(st["TC7"].InDatum);
        Assert.True(Math.Abs(st["TC7"].Dx + 0.020) < 0.001);
        foreach (var p in new[] { "TC1", "TC3", "TC5" }) { Assert.True(st[p].Stable); Assert.True(st[p].InDatum); Assert.True(st[p].Ds < 0.001); }
        Assert.Equal((3, 1), (r.Stable, r.Unstable));
    }

    [Fact]
    public void Hai_diem_goc_khong_can_phuong_vi_va_bao_loi_ro()
    {
        var dep = PlanNet.Adjust([new("TC1",1429644.546,277440.123)], Angles, Dists, [new("TC1","TC3",Dms(43,6,59.00))], DepOpt);
        PnPoint Of(string n) { var q = dep.Points.Single(p => p.Point == n); return new(n, q.X, q.Y); }
        var r2 = PlanNet.Adjust([new("TC1",1429644.546,277440.123), Of("TC3")], Angles, Dists, [], DepOpt);
        Assert.Equal(6, r2.NewPoints);
        Assert.Equal(25, r2.Dof); Assert.True(Math.Abs(r2.Mo - dep.Mo) < 0.2, $"Mo {r2.Mo}");
        // 3 điểm gốc: đỉnh TC1, TC3, TC5 thấy ≥ 2 điểm gốc → có khép góc cố định, gần 0 vì tọa độ gốc lấy từ chính lưới
        var r3 = PlanNet.Adjust([new("TC1",1429644.546,277440.123), Of("TC3"), Of("TC5")], Angles, Dists, [], DepOpt);
        Assert.Contains(r3.Closures, c => c.Kind == "FIXED");
        // 2 điểm gốc KHÔNG ngắm thấy nhau (TC3, TC6): tọa độ gần đúng TC1 giao hội cạnh, chọn nghiệm theo góc ghép tại TC1 → tính tiếp được cả lưới
        var r4 = PlanNet.Adjust([Of("TC3"), Of("TC6")], Angles, Dists, [], DepOpt);
        Assert.Equal(6, r4.NewPoints);
        var t1 = r4.Points.Single(p => p.Point == "TC1");
        Assert.True(Math.Abs(t1.X - 1429644.546) < 0.01 && Math.Abs(t1.Y - 277440.123) < 0.01, $"TC1 {t1.X:0.000} {t1.Y:0.000}");
        Assert.All(r3.Closures.Where(c => c.Kind == "FIXED"), c => Assert.True(Math.Abs(c.WSec) < 5));
        var ex = Assert.Throws<ToolException>(() => PlanNet.Adjust([new("TC1",1429644.546,277440.123)], Angles, Dists, [], DepOpt));
        Assert.Contains("phương vị", ex.Message);
        Assert.Throws<ToolException>(() => PlanNet.Adjust([new("TC1", 0, 0)], [new("A","TC1","B",400)], [], [], DepOpt));
    }

    private static void CheckRel(PnResult r, (string A, string B, double S, double Ms, double T, double Az, double Ma)[] exp, double maTol = 0.02)
    {
        foreach (var e in exp)
        {
            var x = r.Relative.Single(z => z.From == e.A && z.To == e.B);
            Assert.True(Math.Abs(x.S - e.S) <= 0.0008, $"{e.A}-{e.B}: S {x.S:0.0000}");
            Assert.True(Math.Abs(x.Ms - e.Ms) <= 0.0005, $"{e.A}-{e.B}: ms {x.Ms:0.0000}");
            Assert.True(Math.Abs(x.RelInv - e.T) / e.T <= 0.01, $"{e.A}-{e.B}: 1/{x.RelInv}");
            Assert.True(Math.Abs((x.AzDeg - Pk(e.Az)) * 3600) <= 0.03, $"{e.A}-{e.B}: α lệch {(x.AzDeg - Pk(e.Az)) * 3600:0.000}″");
            Assert.True(Math.Abs(x.MaSec - e.Ma) <= maTol, $"{e.A}-{e.B}: mα {x.MaSec:0.000}");
        }
    }

    private static void CheckTriangles(PnResult r)
    {
        var tri = r.Closures.Where(c => c.Kind == "TRIANGLE").ToDictionary(c => string.Join("", c.Points.Order()), c => c.WSec);
        Assert.Equal(11, tri.Count);
        foreach (var (k, w) in new[] { ("TC1TC2TC3", 0.65), ("TC1TC2TC6", -1.08), ("TC1TC2TC7", -1.16), ("TC1TC3TC4", -0.21), ("TC1TC3TC5", -2.13), ("TC1TC4TC5", -1.78),
                     ("TC1TC5TC6", 0.49), ("TC1TC6TC7", 1.10), ("TC2TC6TC7", 1.02), ("TC3TC4TC5", 0.14), ("TC4TC5TC8", -0.49) })
            Assert.True(Math.Abs(tri[k] - w) <= 0.006, $"{k}: {tri[k]:0.000}");
    }

    /// <summary>Lưới lưới ô vuông n×n (cạnh ~300 m): góc tại mọi điểm giữa các hướng lân cận, cạnh tới điểm lân cận; trị đo không sai số.</summary>
    private static (Dictionary<string, (double X, double Y)> P, List<PnAngle> A, List<PnDist> D) Grid(int n)
    {
        var rnd = new Random(7);
        var p = new Dictionary<string, (double X, double Y)>();
        for (var i = 0; i < n; i++) for (var j = 0; j < n; j++) p[$"P{i}_{j}"] = (1_500_000 + i * 300 + rnd.NextDouble() * 50, 500_000 + j * 300 + rnd.NextDouble() * 50);
        var a = new List<PnAngle>(); var d = new List<PnDist>();
        for (var i = 0; i < n; i++) for (var j = 0; j < n; j++)
        {
            var m = $"P{i}_{j}"; var nb = new List<string>();
            if (i + 1 < n) nb.Add($"P{i + 1}_{j}"); if (j + 1 < n) nb.Add($"P{i}_{j + 1}"); if (i > 0) nb.Add($"P{i - 1}_{j}"); if (j > 0) nb.Add($"P{i}_{j - 1}");
            for (var k = 0; k + 1 < nb.Count; k++)
            {
                var v = PlanNet.Az(p[m], p[nb[k + 1]]) - PlanNet.Az(p[m], p[nb[k]]); if (v < 0) v += 360;
                a.Add(new PnAngle(nb[k], m, nb[k + 1], v));
            }
            if (i + 1 < n) d.Add(new PnDist(m, $"P{i + 1}_{j}", Len(p[m], p[$"P{i + 1}_{j}"])));
            if (j + 1 < n) d.Add(new PnDist(m, $"P{i}_{j + 1}", Len(p[m], p[$"P{i}_{j + 1}"])));
        }
        return (p, a, d);
    }
    private static double Len((double X, double Y) a, (double X, double Y) b) => Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));

    /// <summary>
    /// Lưới lớn (chủ dự án 28/11/2026: "tại sao lại giới hạn 1500"): 900 điểm, 4 380 trị đo, điểm gốc chỉ ở 4 góc lưới không ngắm thấy nhau –
    /// tọa độ gần đúng phải tự tính được (hệ cục bộ + Helmert), giải hệ thưa nhanh và đúng; tự do cũng vậy.
    /// </summary>
    [Fact]
    public void LuoiLon_900Diem_GocChiO4Goc_GiaiNhanhVaDung()
    {
        const int n = 30;
        var (p, a, d) = Grid(n);
        var known = new[] { "P0_0", $"P0_{n - 1}", $"P{n - 1}_0", $"P{n - 1}_{n - 1}" }.Select(k => new PnPoint(k, p[k].X, p[k].Y)).ToList();
        foreach (var free in new[] { false, true })
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var r = PlanNet.Adjust(known, a, d, [], new PnOptions(free, 2, 2, 2));
            log.WriteLine($"{(free ? "tự do" : "phụ thuộc")}: {a.Count + d.Count} trị đo, {sw.Elapsed.TotalSeconds:0.00} s, Mo = {r.Mo:0.000}, {r.Relative.Count} cặp tương hỗ");
            Assert.True(sw.Elapsed.TotalSeconds < 20, $"quá chậm: {sw.Elapsed.TotalSeconds:0.0} s");
            Assert.Equal(n * n - (free ? 0 : 4), r.Points.Count);
            Assert.All(r.Points, x => Assert.True(Len((x.X, x.Y), p[x.Point]) < 1e-4, $"{x.Point} lệch {Len((x.X, x.Y), p[x.Point]) * 1000:0.000} mm"));
            Assert.True(r.Mo < 1e-3);
            Assert.All(r.Points, x => Assert.True(double.IsFinite(x.Mp)));
        }
    }

    /// <summary>Cạnh nghiêng (chủ dự án 28/11/2026): quy về cạnh ngang theo góc thiên đỉnh hoặc chênh cao – kết quả phải trùng bình sai cạnh ngang.</summary>
    [Fact]
    public void CanhNghieng_QuyVeCanhNgang_TheoZHoacDh()
    {
        const int n = 6;
        var (p, a, d) = Grid(n);
        var known = new[] { "P0_0", "P1_0", $"P{n - 1}_{n - 1}" }.Select(k => new PnPoint(k, p[k].X, p[k].Y)).ToList();
        var opt = new PnOptions(false, 2, 2, 2);
        var h = PlanNet.Adjust(known, a, d, [], opt);
        // 11/12/2026: chế độ chuẩn quy cạnh nghiêng về cạnh ngang ở độ cao TRUNG BÌNH CẠNH: A = (1 − k)/2R (cũ: (1 − k/2)/R – độ cao trạm máy)
        const double k = 0.13, A = (1 - k) / 2 / PlanNet.EarthR;
        // tạo cạnh nghiêng từ cạnh ngang: Δh xen kẽ, Z tương ứng; S giải ngược công thức D = S·sinZ − A·S²·sinZ·cosZ
        var rnd = new Random(3);
        var slope = d.Select((x, i) =>
        {
            var dh = (rnd.NextDouble() - 0.5) * 60;
            if (i % 2 == 0) return x with { ValueM = Math.Sqrt(x.ValueM * x.ValueM + dh * dh), DhM = dh };
            var z = Math.PI / 2 - Math.Atan2(dh, x.ValueM);
            var s = x.ValueM / Math.Sin(z);
            for (var it = 0; it < 20; it++) s = (x.ValueM + A * s * s * Math.Sin(z) * Math.Cos(z)) / Math.Sin(z);
            return x with { ValueM = s, ZenithDeg = z * 180 / Math.PI };
        }).ToList();
        var r = PlanNet.Adjust(known, a, slope, [], opt with { Slope = true, RefractionK = k });
        Assert.True(r.Slope);
        foreach (var x in r.Points)
        {
            var y = h.Points.Single(q => q.Point == x.Point);
            Assert.True(Math.Abs(x.X - y.X) < 1e-6 && Math.Abs(x.Y - y.Y) < 1e-6, $"{x.Point}");
        }
        Assert.All(r.DistRes, x => Assert.True(x.CorrSlope < 0 && Math.Abs(x.ObsM + x.CorrSlope!.Value - d[x.Index - 1].ValueM) < 1e-6));
        // thiếu cả Z lẫn Δh → báo lỗi rõ ràng
        var ex = Assert.Throws<ToolException>(() => PlanNet.Adjust(known, a, d, [], opt with { Slope = true }));
        Assert.Contains("thiên đỉnh", ex.Message);
    }

    [Fact] // 03/12/2026 (chủ dự án): lưới hở / thừa điểm gốc vẫn bình sai bình thường – kết quả phần chính không đổi, trị đo liên quan bị loại và ghi rõ
    public void LuoiHo_ThuaDiemGoc_KetQuaPhanChinhKhongDoi()
    {
        var r0 = PlanNet.Adjust([new("TC1", 1429644.546, 277440.123)], Angles, Dists, [new("TC1", "TC3", Dms(43, 6, 59.00))], DepOpt);
        // cụm hở DH-1, DH-2, DH-3 (không nối lưới chính, không có gốc) + điểm gốc thừa GPS70441 không có trị đo
        List<PnAngle> ang = [.. Angles, new("DH-1", "DH-2", "DH-3", 90)];
        List<PnDist> dis = [.. Dists, new("DH-1", "DH-2", 100), new("DH-2", "DH-3", 120)];
        var r = PlanNet.Adjust([new("TC1", 1429644.546, 277440.123), new("GPS70441", 1430000, 278000)], ang, dis, [new("TC1", "TC3", Dms(43, 6, 59.00))], DepOpt);
        Assert.Equal(r0.Mo, r.Mo, 9);
        Assert.Equal(r0.Dof, r.Dof);
        var a = r0.Points.ToDictionary(p => p.Point); var b = r.Points.ToDictionary(p => p.Point);
        Assert.Equal(a.Keys.OrderBy(x => x), b.Keys.OrderBy(x => x));
        foreach (var k in a.Keys) { Assert.Equal(a[k].X, b[k].X, 6); Assert.Equal(a[k].Y, b[k].Y, 6); }
        Assert.Contains(r.Warnings, w => w.Contains("Phần lưới 3 điểm") && w.Contains("DH-1") && w.Contains("loại 3 trị đo"));
        Assert.Contains(r.Warnings, w => w.Contains("GPS70441") && w.Contains("không có trong trị đo"));
    }

    [Fact] // điểm chỉ có một hướng ngắm (không tính được tọa độ gần đúng) → loại góc liên quan, phần còn lại vẫn bình sai
    public void DiemThieuTriDo_LoaiGocLienQuan_VanBinhSai()
    {
        var r0 = PlanNet.Adjust([new("TC1", 1429644.546, 277440.123)], Angles, Dists, [new("TC1", "TC3", Dms(43, 6, 59.00))], DepOpt);
        var a0 = Angles[0];
        List<PnAngle> ang = [.. Angles, new(a0.Left, a0.Mid, "XA", 12.5)];
        var r = PlanNet.Adjust([new("TC1", 1429644.546, 277440.123)], ang, Dists, [new("TC1", "TC3", Dms(43, 6, 59.00))], DepOpt);
        Assert.Equal(r0.Mo, r.Mo, 9);
        Assert.DoesNotContain(r.Points, p => p.Point == "XA");
        Assert.Contains(r.Warnings, w => w.Contains("XA") && w.Contains("loại 1 trị đo"));
    }

    [Fact] // 03/12/2026: chưa xác nhận → dừng, trả phần đạt/không đạt + đúng dòng cần sửa + gợi ý tên gõ khác
    public void ChuaXacNhan_TraViTriCanSua_VaGoiYTenGoKhac()
    {
        List<PnAngle> ang = [.. Angles, new("DH-1", "DH-2", "DH-3", 90)];
        List<PnDist> dis = [.. Dists, new("DH-1", "DH-2", 100), new("DH-2", "DH-3", 120)];
        var opt = DepOpt with { AcceptPartial = false };
        var ex = Assert.Throws<NetNeedsConfirmException>(() => PlanNet.Adjust([new("TC1", 1429644.546, 277440.123), new("TC-5", 1430000, 278000)], ang, dis, [new("TC1", "TC3", Dms(43, 6, 59.00))], opt));
        var sc = ex.Screen;
        Assert.Equal(Angles.Length + Dists.Length + 1 + 3, sc.ObsTotal);
        Assert.Equal(Angles.Length + Dists.Length + 1, sc.ObsKept);
        var extra = Assert.Single(sc.Issues, x => x.Kind == "extra-fixed");
        Assert.Equal([new NetRef("coord", 1)], extra.Refs);
        Assert.Contains("TC5", extra.Hint);                            // TC-5 ↔ TC5 – gõ khác
        var open = Assert.Single(sc.Issues, x => x.Kind == "open-part");
        Assert.Equal([new NetRef("angle", Angles.Length), new NetRef("dist", Dists.Length), new NetRef("dist", Dists.Length + 1)], open.Refs);
        // không trị đo nào của lưới chính bị đánh dấu
        Assert.DoesNotContain(sc.Issues.SelectMany(x => x.Refs), r => r.Table == "angle" && r.Row < Angles.Length);
    }

    [Fact] // 03/12/2026 (tệp "Tu do.mb" của chủ dự án): cùng số liệu – không cải chính cạnh lệch HHMaps ≈ 0,59 m và có cảnh báo; UTM 3° khớp HHMaps; chạy lặp cho cùng kết quả
    public void TuDo_KhongCaiChinhCanh_CanhBao_Utm3KhopHHMaps_TatDinh()
    {
        var none = PlanNet.Adjust(FreePts, Angles, Dists, [], FreeOpt with { Projection = "none" });
        Assert.Contains(none.Warnings, w => w.Contains("VN-2000") && w.Contains("UTM – 3°"));
        var a = PlanNet.Adjust(FreePts, Angles, Dists, [], FreeOpt);
        var b = PlanNet.Adjust(FreePts, Angles, Dists, [], FreeOpt);
        Assert.DoesNotContain(a.Warnings, w => w.Contains("Chưa cải chính cạnh"));
        Assert.Equal(a.Points.Select(p => (p.Point, p.X, p.Y)), b.Points.Select(p => (p.Point, p.X, p.Y)));
        var tc7n = none.Points.Single(p => p.Point == "TC7"); var tc7 = a.Points.Single(p => p.Point == "TC7");
        Assert.True(Math.Sqrt(Math.Pow(tc7n.X - tc7.X, 2) + Math.Pow(tc7n.Y - tc7.Y, 2)) > 0.3);
    }
}
