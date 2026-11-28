using AitoMonitoring.Domain.Tools;

namespace AitoMonitoring.UnitTests.Tools;

/// <summary>Lưới mặt bằng 2D (chủ dự án 28/11/2026): số liệu tổng hợp từ tọa độ đúng biết trước + nhiễu tất định.</summary>
public sealed class HorizontalNetworkTests
{
    private sealed class Noise(uint seed)
    {
        private uint _s = seed;
        private double Uni() { _s = 1664525 * _s + 1013904223; return (_s + 0.5) / 4294967296.0; }
        public double Gauss(double sd) => sd * Math.Sqrt(-2 * Math.Log(Uni())) * Math.Cos(2 * Math.PI * Uni());
    }

    private static readonly Dictionary<string, (double E, double N)> Truth = new()
    {
        ["A"] = (1000, 1000), ["B"] = (1600, 1050), ["C"] = (1580, 1560), ["D"] = (1040, 1610), ["E"] = (1310, 1290), ["F"] = (1850, 1330),
    };

    private static double Az((double E, double N) a, (double E, double N) b)
    {
        var x = Math.Atan2(b.E - a.E, b.N - a.N) * 180 / Math.PI;
        return x < 0 ? x + 360 : x;
    }

    /// <summary>Mỗi trạm đo hướng tới mọi điểm khác (định hướng tùy ý của bàn độ) + cạnh giữa mọi cặp.</summary>
    private static List<HzObs> Directions(Dictionary<string, (double E, double N)> t, uint seed, double sdSec = 1.5, double sdMm = 1.5)
    {
        var nz = new Noise(seed);
        var names = t.Keys.ToList();
        var obs = new List<HzObs>();
        for (var i = 0; i < names.Count; i++)
        {
            var ori = 37.123 * (i + 1);
            foreach (var to in names.Where(x => x != names[i]))
            {
                var r = Az(t[names[i]], t[to]) - ori + nz.Gauss(sdSec) / 3600;
                obs.Add(new HzObs("DIR", names[i], to, ((r % 360) + 360) % 360));
            }
        }
        for (var i = 0; i < names.Count; i++)
            for (var j = i + 1; j < names.Count; j++)
            {
                var (a, b) = (t[names[i]], t[names[j]]);
                obs.Add(new HzObs("DIST", names[i], names[j], Math.Sqrt(Math.Pow(b.E - a.E, 2) + Math.Pow(b.N - a.N, 2)) + nz.Gauss(sdMm) / 1000));
            }
        return obs;
    }

    private static List<HzPointIn> Points(bool withApprox, bool fixedAb = true) =>
        [.. Truth.Select(kv => kv.Key is "A" or "B" && fixedAb ? new HzPointIn(kv.Key, kv.Value.E, kv.Value.N, true)
            : withApprox ? new HzPointIn(kv.Key, kv.Value.E + 0.4, kv.Value.N - 0.3) : new HzPointIn(kv.Key, null, null))];

    [Fact]
    public void LuoiCoGoc_TimLaiToaDo_HoiTu_KiemDinhDat()
    {
        var r = HorizontalNetwork.Adjust(Points(true), Directions(Truth, 7), new HzOptions(1.5, 1.5, 0));
        Assert.False(r.FreeNetwork);
        Assert.Equal(0, r.Defect);
        Assert.Equal(r.N - r.Unknowns, r.Dof);
        foreach (var p in r.Points.Where(p => !p.Fixed))
        {
            Assert.InRange((p.E - Truth[p.Point].E) * 1000, -4, 4);
            Assert.InRange((p.N - Truth[p.Point].N) * 1000, -4, 4);
            Assert.True(p.EllAMm >= p.EllBMm && p.EllBMm > 0);
            Assert.InRange(p.EllAzDeg, 0, 180);
        }
        Assert.True(r.GlobalTestPassed, $"χ² = {r.Chi2} ∉ [{r.Chi2Lo}; {r.Chi2Hi}]");
        Assert.DoesNotContain(r.Residuals, x => x.Suspect);
        Assert.InRange(r.Iterations, 2, 10);
    }

    [Fact]
    public void ToaDoGanDung_TuTinhTuTriDo()
    {
        var r = HorizontalNetwork.Adjust(Points(false), Directions(Truth, 11), new HzOptions(1.5, 1.5, 0));
        foreach (var p in r.Points.Where(p => !p.Fixed))
        {
            Assert.True(p.Provisional);
            Assert.InRange((p.E - Truth[p.Point].E) * 1000, -4, 4);
            Assert.InRange((p.N - Truth[p.Point].N) * 1000, -4, 4);
        }
    }

    [Fact]
    public void SaiSoTho_PhepThuW_ChiDungHuongBiSai()
    {
        var obs = Directions(Truth, 13);
        var bad = obs.FindIndex(o => o.Kind == "DIR" && o.At == "C" && o.To == "E");
        obs[bad] = obs[bad] with { Value = obs[bad].Value + 25.0 / 3600 };
        var r = HorizontalNetwork.Adjust(Points(true), obs, new HzOptions(1.5, 1.5, 0));
        Assert.False(r.GlobalTestPassed);
        var s = Assert.Single(r.Residuals, x => x.Suspect);
        Assert.Equal(bad + 1, s.Index);
    }

    [Fact]
    public void LuoiTuDo_ThieuHang3_TrongTamKhongDoi()
    {
        var pts = Points(true, fixedAb: false);
        var r = HorizontalNetwork.Adjust(pts, Directions(Truth, 17), new HzOptions(1.5, 1.5, 0));
        Assert.True(r.FreeNetwork);
        Assert.Equal(3, r.Defect);
        Assert.Equal(r.N - r.Unknowns + 3, r.Dof);
        Assert.InRange(r.Points.Average(p => p.E) - pts.Average(p => p.E!.Value), -0.001, 0.001);
        Assert.InRange(r.Points.Average(p => p.N) - pts.Average(p => p.N!.Value), -0.001, 0.001);
        // hình dạng đúng: cạnh A–C bình sai khớp cạnh thật
        var a = r.Points.Single(p => p.Point == "A"); var c = r.Points.Single(p => p.Point == "C");
        var dTrue = Math.Sqrt(Math.Pow(Truth["C"].E - Truth["A"].E, 2) + Math.Pow(Truth["C"].N - Truth["A"].N, 2));
        Assert.InRange((Math.Sqrt(Math.Pow(c.E - a.E, 2) + Math.Pow(c.N - a.N, 2)) - dTrue) * 1000, -4, 4);
        Assert.True(r.GlobalTestPassed);
    }

    [Fact]
    public void GocBang_VaCanh_TimLaiToaDo()
    {
        var nz = new Noise(23);
        var obs = new List<HzObs>();
        string[] ring = ["A", "E", "B", "F", "C", "D"];
        for (var i = 0; i < ring.Length; i++)
        {
            string back = ring[(i + ring.Length - 1) % ring.Length], at = ring[i], fore = ring[(i + 1) % ring.Length];
            var ang = Az(Truth[at], Truth[fore]) - Az(Truth[at], Truth[back]) + nz.Gauss(2.0) / 3600;
            obs.Add(new HzObs("ANGLE", at, fore, ((ang % 360) + 360) % 360, back));
            var (p, q) = (Truth[at], Truth[fore]);
            obs.Add(new HzObs("DIST", at, fore, Math.Sqrt(Math.Pow(q.E - p.E, 2) + Math.Pow(q.N - p.N, 2)) + nz.Gauss(1.5) / 1000));
        }
        var r = HorizontalNetwork.Adjust(Points(false), obs, new HzOptions(1.5, 1.5, 0));
        Assert.Empty(r.Stations);
        foreach (var p in r.Points.Where(p => !p.Fixed))
        {
            Assert.InRange((p.E - Truth[p.Point].E) * 1000, -10, 10);
            Assert.InRange((p.N - Truth[p.Point].N) * 1000, -10, 10);
        }
    }

    [Fact]
    public void OnDinhMoc2D_TimDungDiemDichChuyen_TiengAnh()
    {
        var moved = new Dictionary<string, (double E, double N)>(Truth) { ["D"] = (Truth["D"].E + 0.012, Truth["D"].N - 0.010) };
        var pts = Points(true, fixedAb: false);
        Lx.En = true;
        try
        {
            var r = HorizontalNetwork.Stability(pts, Directions(Truth, 31, 1.0, 1.0), Directions(moved, 37, 1.0, 1.0), null, new HzOptions(1.0, 1.0, 0));
            Assert.Contains("D", r.Unstable);
            var d = r.Points.Single(p => p.Point == "D");
            Assert.Equal("REF_MOVED", d.Code);
            Assert.StartsWith("Reference NOT stable", d.Status);
            Assert.InRange(d.DisplacementMm, 11, 20);
            Assert.All(r.Points.Where(p => p.Point != "D"), p => Assert.Equal("STABLE", p.Code));
            Assert.True(r.CongruentAfter);
            Assert.StartsWith("Congruence test", r.Steps[0]);
        }
        finally { Lx.En = false; }
    }

    [Fact]
    public void ThongBaoLoi_TheoNgonNgu()
    {
        var obs = new List<HzObs> { new("DIR", "A", "B", 10) };
        var vi = Assert.Throws<ToolException>(() => HorizontalNetwork.Adjust([new("A", 0, 0, true)], obs, new HzOptions()));
        Assert.Contains("ít nhất 2 điểm gốc", vi.Message);
        Lx.En = true;
        try
        {
            var en = Assert.Throws<ToolException>(() => HorizontalNetwork.Adjust([new("A", 0, 0, true)], obs, new HzOptions()));
            Assert.Contains("at least 2 fixed points", en.Message);
        }
        finally { Lx.En = false; }
    }
}
