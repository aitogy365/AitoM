using System.Diagnostics;
using AitoMonitoring.Domain.Tools;
using Xunit.Abstractions;

namespace AitoMonitoring.UnitTests.Tools;

/// <summary>
/// Lưới độ cao lớn (chủ dự án 03/12/2026: 8 mốc gốc GPS1–GPS8, 2 439 điểm, 2 438 chênh cao, 7 trị đo thừa → HTTP 504 vì nghiệm đặc O(u³) quá 60 s).
/// Đường chuyền dài nối 8 mốc: phải bình sai trong vài giây và cho đúng nghiệm đã biết.
/// </summary>
public sealed class LevelNetLargeTests(ITestOutputHelper log)
{
    private static (List<LnObs> Obs, List<LnBenchmark> Bench, Dictionary<string, double> Truth) Chain(int perLeg = 347)
    {
        var rnd = new Random(7);
        var bench = new List<LnBenchmark>(); var obs = new List<LnObs>(); var truth = new Dictionary<string, double>();
        double h = 500; string prev = "GPS1"; truth[prev] = h; bench.Add(new("GPS1", h));
        var k = 0;
        for (var leg = 2; leg <= 8; leg++)
        {
            for (var i = 0; i < perLeg + (leg <= 3 ? 1 : 0); i++)
            {
                var p = $"P{++k}"; var dh = rnd.NextDouble() * 2 - 1; h += dh; truth[p] = h;
                obs.Add(new(prev, p, dh + (rnd.NextDouble() - 0.5) * 0.0004, 0.05 + rnd.NextDouble() * 0.1)); prev = p;
            }
            var g = $"GPS{leg}"; var d2 = rnd.NextDouble() * 2 - 1; h += d2; truth[g] = h; bench.Add(new(g, h));
            obs.Add(new(prev, g, d2 + (rnd.NextDouble() - 0.5) * 0.0004, 0.1)); prev = g;
        }
        return (obs, bench, truth);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LuoiLon_2439Diem_BinhSaiNhanh_DungNghiem(bool free)
    {
        var (obs, bench, truth) = Chain();
        Assert.Equal(2438, obs.Count);
        // lưới tự do: mốc chuẩn không cố định → thêm 7 chênh cao đo nối các mốc liên tiếp để có trị đo thừa (khép vòng)
        if (free) for (var i = 1; i < 8; i++) obs.Add(new($"GPS{i}", $"GPS{i + 1}", truth[$"GPS{i + 1}"] - truth[$"GPS{i}"], 5));
        var sw = Stopwatch.StartNew();
        var r = LevelNet.Adjust(obs, bench, null, new LnOptions(free, false, 20, 1000, AutoDatum: false));
        sw.Stop();
        log.WriteLine($"{(free ? "tự do" : "phụ thuộc")}: {sw.ElapsedMilliseconds} ms, dof {r.Dof}, mo {r.Mo:0.000}, tuyến {r.Routes.Count}");
        Assert.Equal(7, r.Dof);
        if (free) Assert.All(r.Stability, x => Assert.Equal("STABLE", x.Code));
        Assert.True(sw.Elapsed.TotalSeconds < 10, $"quá chậm: {sw.Elapsed.TotalSeconds:0.0} s");
        foreach (var p in r.Points.Where(p => !p.Benchmark)) Assert.InRange(p.HM - truth[p.Point], -0.01, 0.01);
        Assert.All(r.Points.Where(p => !p.Benchmark), p => Assert.True(p.SigmaMm > 0 && double.IsFinite(p.SigmaMm)));
        Assert.All(r.Residuals, x => Assert.True(double.IsFinite(x.SigmaMm)));
    }

    [Fact] // 03/12/2026 (chủ dự án): lưới hở / thừa điểm gốc vẫn bình sai – chỉ loại chênh cao liên quan, ghi rõ
    public void LuoiHo_ThuaDiemGoc_VanBinhSai_LoaiChenhCaoLienQuan()
    {
        var main = new List<LnObs> { new("GPS1", "A", 1, 1), new("A", "B", 1, 1), new("B", "GPS1", -2.001, 1) };
        var r0 = LevelNet.Adjust(main, [new("GPS1", 10)], null, new LnOptions(false, true, 2, AutoRoutes: false));
        var r = LevelNet.Adjust([.. main, new("DH-1", "DH-2", 1, 1), new("DH-2", "DH-3", 1, 1)], [new("GPS1", 10), new("GPS9", 20)], null, new LnOptions(false, true, 2, AutoRoutes: false));
        Assert.Equal(r0.Points.Select(p => (p.Point, p.HM, p.SigmaMm)), r.Points.Select(p => (p.Point, p.HM, p.SigmaMm)));
        Assert.Equal(r0.Mo, r.Mo, 12);
        Assert.Contains(r.Warnings, w => w.Contains("Phần lưới 3 điểm") && w.Contains("DH-1") && w.Contains("loại 2 chênh cao"));
        Assert.Contains(r.Warnings, w => w.Contains("GPS9"));
        Assert.DoesNotContain(r.Points, p => p.Point.StartsWith("DH"));
    }


    [Fact] // 03/12/2026: chưa xác nhận → dừng, trả dòng chênh cao + dòng điểm gốc cần sửa
    public void ChuaXacNhan_TraDongCanSua()
    {
        var ex = Assert.Throws<NetNeedsConfirmException>(() => LevelNet.Adjust(
            [new("GPS1", "A", 1, 1), new("A", "B", 1, 1), new("B", "GPS1", -2.001, 1), new("DH-1", "DH-2", 1, 1)],
            [new("GPS1", 10), new("GPS 9", 20)], null, new LnOptions(false, true, 2, AutoRoutes: false, AcceptPartial: false)));
        Assert.Equal((4, 3), (ex.Screen.ObsTotal, ex.Screen.ObsKept));
        Assert.Equal([new NetRef("obs", 3)], Assert.Single(ex.Screen.Issues, x => x.Kind == "open-part").Refs);
        Assert.Equal([new NetRef("bench", 1)], Assert.Single(ex.Screen.Issues, x => x.Kind == "extra-fixed").Refs);
    }
}
