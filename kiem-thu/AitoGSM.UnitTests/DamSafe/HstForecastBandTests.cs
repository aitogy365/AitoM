using AitoGSM.Domain.DamSafe;
using AitoGSM.Domain.Forecast;
using AitoGSM.Domain.Tools;

namespace AitoGSM.UnitTests.DamSafe;

/// <summary>
/// TL-11: khoảng dự báo HST phải RỘNG DẦN theo thời hạn (bất định tham số xᵀQxx·x có hiệu chỉnh tự tương quan AR(1)),
/// không dùng nguyên q90 hiệu chỉnh ở thời hạn ≤ 60 ngày cho dự báo 1 năm. Kèm: số điều kiện của bình phương tối thiểu
/// tính trên ma trận đã chuẩn hóa cột (bất biến theo đơn vị cột).
/// </summary>
public sealed class HstForecastBandTests
{
    private static readonly DateTimeOffset T0 = new(2021, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Đo 2 ngày/lần: thủy tĩnh + mùa + xu thế thời gian + nhiễu AR(1) (ρ mỗi bước, độ lệch nhiễu dừng sd).</summary>
    private static (List<ObsPoint> Y, List<ObsPoint> H) Series(int days, double rho, double sd, int seed)
    {
        var rnd = new Random(seed); var y = new List<ObsPoint>(); var h = new List<ObsPoint>(); double e = 0;
        var innov = sd * Math.Sqrt(1 - rho * rho);
        for (var d = 0; d < days; d += 2)
        {
            var t = T0.AddDays(d);
            var hv = 290 + 8 * Math.Sin(2 * Math.PI * d / 365.2425 + 0.7) + 2 * Math.Sin(d / 23.0);
            // Box–Muller
            var g = Math.Sqrt(-2 * Math.Log(1 - rnd.NextDouble())) * Math.Cos(2 * Math.PI * rnd.NextDouble());
            e = rho * e + innov * g;
            h.Add(new(t, hv)); y.Add(new(t, 0.5 * (300 - hv) + 0.8 * Math.Sin(HstCore.SeasonPhase(t)) + 0.3 * d / 100.0 + e));
        }
        return (y, h);
    }

    private static readonly int[] Horizons = [30, 90, 180, 270, 360];

    [Fact] // khoảng dự báo không thu hẹp theo thời hạn và rộng hơn rõ rệt ở 1 năm so với 1 tháng
    public void TL11_ForecastBand_WidensWithHorizon()
    {
        var (y, h) = Series(3 * 365, 0.9, 0.15, 3);
        var r = DamHst.Analyze(y, h, null);
        Assert.NotNull(r.Selected);
        var lastH = h[^1].V!.Value;
        var f = DamHst.Forecast(r, y, h, null, [.. Horizons.Select(d => (y[^1].T.AddDays(d), lastH))]);
        var w = f.Select(p => p.Upper - p.Lower).ToList();
        for (var i = 1; i < w.Count; i++) Assert.True(w[i] >= w[i - 1] - 1e-12, $"khoảng thu hẹp: {w[i - 1]} → {w[i]}");
        Assert.True(w[^1] > 1.05 * w[0], $"1 năm {w[^1]:0.0000} không rộng hơn 1 tháng {w[0]:0.0000}");
        // không hẹp hơn khoảng đã hiệu chỉnh ngoài mẫu
        var q = r.Selected!.Q90 ?? 0;
        Assert.All(f, p => Assert.True(p.Upper - p.Value >= q - 1e-12));
    }

    [Fact] // độ phủ thực ở thời hạn 270–360 ngày (Monte Carlo 30 chuỗi, nhiễu AR(1) ρ = 0,99/bước) ≥ 80 %; bản cũ (q90 ≤ 60 ngày dùng nguyên) ≈ 72 %
    public void TL11_ForecastBand_LongHorizonCoverage()
    {
        int inside = 0, total = 0;
        for (var seed = 1; seed <= 30; seed++)
        {
            var (yAll, hAll) = Series(4 * 365, 0.99, 0.15, 100 + seed);
            var cut = T0.AddDays(3 * 365);
            var y = yAll.Where(p => p.T < cut).ToList(); var h = hAll.Where(p => p.T < cut).ToList();
            var r = DamHst.Analyze(y, h, null);
            if (r.Selected is null) continue;
            var fut = yAll.Where(p => p.T > y[^1].T.AddDays(270) && p.T <= y[^1].T.AddDays(360)).Where((_, i) => i % 5 == 0).ToList();
            var f = DamHst.Forecast(r, y, h, null, [.. fut.Select(p => (p.T, hAll.First(x => x.T == p.T).V!.Value))]);
            for (var i = 0; i < f.Count; i++) { total++; if (fut[i].V >= f[i].Lower && fut[i].V <= f[i].Upper) inside++; }
        }
        Assert.True(total > 0);
        Assert.True(inside >= 0.8 * total, $"độ phủ dài hạn {inside}/{total}");
    }

    [Fact] // LOW: số điều kiện ước lượng bất biến khi đổi đơn vị một cột (chuẩn hóa cột trước khi ước lượng)
    public void TL11_ConditionEstimate_IsColumnScaleInvariant()
    {
        var rnd = new Random(7); const int n = 50;
        var a = new double[n, 3]; var b = new double[n, 3]; var l = new double[n];
        for (var i = 0; i < n; i++)
        {
            var x = rnd.NextDouble(); a[i, 0] = 1; a[i, 1] = x; a[i, 2] = x + 0.01 * rnd.NextDouble();
            b[i, 0] = 1; b[i, 1] = x * 1e6; b[i, 2] = a[i, 2]; l[i] = rnd.NextDouble();
        }
        var ca = LinAlg.LeastSquares(a, l).ConditionEstimate; var cb = LinAlg.LeastSquares(b, l).ConditionEstimate;
        Assert.InRange(cb / ca, 0.999, 1.001);
        Assert.True(ca > 100); // cột 2, 3 gần cộng tuyến → số điều kiện lớn
        // các cột trực giao, khác thang đo rất xa → số điều kiện ≈ 1 (bản cũ maxR/minR ≈ 1e6)
        var o = new double[4, 2] { { 1, 0 }, { 0, 1e6 }, { 1, 0 }, { 0, -1e6 } };
        Assert.InRange(LinAlg.LeastSquares(o, [1, 2, 3, 4]).ConditionEstimate, 1, 1.5);
    }
}
