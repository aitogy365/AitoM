using AitoMonitoring.Domain.Forecast;

namespace AitoMonitoring.UnitTests.Forecast;

/// <summary>Học máy (GPR, Gradient Boosting, LSTM, GRU, Transformer), vật lý (thấm erfc, cố kết Terzaghi, công-xôn), lai, đường lún hố đào.</summary>
public sealed class AdvancedModelsTests
{
    private static readonly DateTimeOffset T0 = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static double H(int d) => 100 + 6 * Math.Sin(d / 20.0) + 3 * Math.Sin(d / 7.0);
    private static IReadOnlyList<ObsPoint> Hs(int n) => [.. Enumerable.Range(0, n).Select(d => new ObsPoint(T0.AddDays(d + 0.5), H(d)))];

    [Fact]
    public void Erfc_ChinhXac() { Assert.Equal(1, Physics.Erfc(0), 6); Assert.Equal(0.157299, Physics.Erfc(1), 6); Assert.Equal(1.842701, Physics.Erfc(-1), 6); }

    [Fact]
    public void ThamKhuechTan_KhoiPhucTau()
    {
        // tạo đáp ứng đúng bằng chính công thức với τ = 20 ngày
        var hs = Hs(400);
        var gen = Physics.FitDiffusion(Physics.Seepage, new SeriesSet([.. Enumerable.Range(0, 400).Select(d => new ObsPoint(T0.AddDays(d + 0.5), 1.0))], new Dictionary<string, IReadOnlyList<ObsPoint>> { ["H"] = hs }), T0.AddYears(5), "H", null);
        _ = gen; // chỉ để chắc chắn chạy được trên dữ liệu hằng
        double R(int day) { double r = H(0), prev = H(0); for (var i = 1; i <= day; i++) { var dx = H(i) - prev; prev = H(i); r += dx * Physics.Erfc(Math.Sqrt(20.0 / (day - i + 1e-9))); } return r; }
        var y = Enumerable.Range(5, 380).Where(d => d % 2 == 0).Select(d => new ObsPoint(T0.AddDays(d), 3 + 0.8 * R(d))).ToList();
        var m = Physics.FitDiffusion(Physics.Seepage, new SeriesSet(y, new Dictionary<string, IReadOnlyList<ObsPoint>> { ["H"] = hs }), T0.AddYears(5), "H", 10);
        Assert.InRange(m.Coefficients.Single(c => c.Name.StartsWith("τ")).Value, 18, 22);
        Assert.InRange(m.Coefficients.Single(c => c.Name.StartsWith("b")).Value, 0.75, 0.85);
        Assert.True(m.R2 > 0.99);
    }

    [Fact]
    public void CoKet_ChongTai_KhoiPhucT()
    {
        // tải bậc thang: 0 → 50 kPa (ngày 10) → 80 kPa (ngày 60); T = 150 ngày, m = 0,6 mm/kPa
        double P(int d) => d < 10 ? 0 : d < 60 ? 50 : 80;
        var load = Enumerable.Range(0, 500).Select(d => new ObsPoint(T0.AddDays(d + 0.5), P(d))).ToList();
        double S(int d) => 0.6 * ((d > 10 ? 50 * AitoMonitoring.Domain.Tools.SettlementForecast.U((d - 10) / 150.0) : 0) + (d > 60 ? 30 * AitoMonitoring.Domain.Tools.SettlementForecast.U((d - 60) / 150.0) : 0));
        var y = Enumerable.Range(1, 160).Select(i => new ObsPoint(T0.AddDays(3 * i), S(3 * i))).ToList();
        var m = Physics.FitDiffusion(Physics.Consolidation, new SeriesSet(y, new Dictionary<string, IReadOnlyList<ObsPoint>> { ["LOAD"] = load }), T0.AddYears(5), "LOAD", 5);
        Assert.InRange(m.Coefficients.Single(c => c.Name.StartsWith("T")).Value, 140, 160);
        Assert.InRange(m.Coefficients.Single(c => c.Name.StartsWith("m")).Value, 0.58, 0.62);
    }

    [Fact]
    public void CongXon_HinhDang_VaKhoiPhucHeSo()
    {
        Assert.Equal(0, Physics.CantileverShape(0, 50, 60), 9);
        Assert.True(Physics.CantileverShape(40, 50, 60) > Physics.CantileverShape(30, 50, 60));
        // độ võng đỉnh công-xôn chịu tải tam giác đầy: h⁵/30 (EI = 1)
        Assert.Equal(Math.Pow(60, 5) / 30, Physics.CantileverShape(60, 60, 60), 0);
        var hs = Enumerable.Range(0, 800).Select(d => new ObsPoint(T0.AddDays(d), 150 + 20 * Math.Sin(d / 60.0))).ToList();
        var y = Enumerable.Range(0, 260).Select(i => { var d = 3 * i; return new ObsPoint(T0.AddDays(d), 1 + 2e-7 * Physics.CantileverShape(150 + 20 * Math.Sin(d / 60.0) - 100, 50, 60)); }).ToList();
        var m = Physics.FitCantilever(new SeriesSet(y, new Dictionary<string, IReadOnlyList<ObsPoint>> { ["H"] = hs }), T0.AddYears(5), 60, 100, 50);
        Assert.Equal(2e-7, m.Coefficients.Single(c => c.Name.StartsWith("c =")).Value, 10);
    }

    private static SeriesSet Ar(int n = 260)
    {
        var y = new double[n]; y[0] = 50;
        for (var d = 1; d < n; d++) y[d] = 10 + 0.7 * y[d - 1] + 0.2 * H(d);
        return new SeriesSet([.. Enumerable.Range(0, n).Select(d => new ObsPoint(T0.AddDays(d + 0.5), y[d]))], new Dictionary<string, IReadOnlyList<ObsPoint>> { ["H"] = Hs(n + 60) });
    }

    [Theory]
    [InlineData("GPR")]
    [InlineData("XGBOOST")]
    [InlineData("GRU")]
    [InlineData("LSTM")]
    [InlineData("TRANSFORMER")]
    public void HocMay_HocDuocChuoiTuHoiQuy(string kind)
    {
        var data = Ar();
        LagModel m = kind switch { "GPR" => new Gpr(), "XGBOOST" => new Gbt(), _ => new SeqNet(kind) };
        var f = m.Fit(data, T0.AddYears(5), ["H"]);
        var ys = data.Y.Select(p => p.V!.Value).ToList(); var sd = Math.Sqrt(ys.Sum(v => (v - ys.Average()) * (v - ys.Average())) / ys.Count);
        Assert.True(f.Sigma < 0.35 * sd, $"{kind}: σ {f.Sigma} vs sd {sd}");
        var fc = f.Forecast([T0.AddDays(265.5)], (_, t) => H((int)Math.Floor((t - T0).TotalDays)));
        Assert.True(double.IsFinite(fc[0]));
        // tái lập
        Assert.Equal(fc[0], m.Fit(data, T0.AddYears(5), ["H"]).Forecast([T0.AddDays(265.5)], (_, t) => H((int)Math.Floor((t - T0).TotalDays)))[0], 9);
    }

    [Fact]
    public void Lai_VatLy_Cong_GPR()
    {
        var hs = Hs(400);
        double R(int day) { double r = H(0), prev = H(0); for (var i = 1; i <= day; i++) { var dx = H(i) - prev; prev = H(i); r += dx * Physics.Erfc(Math.Sqrt(15.0 / (day - i + 1e-9))); } return r; }
        var y = Enumerable.Range(10, 380).Select(d => new ObsPoint(T0.AddDays(d + 0.5), 2 + 0.5 * R(d) + 0.3 * Math.Sin(d / 3.0))).ToList();
        var data = new SeriesSet(y, new Dictionary<string, IReadOnlyList<ObsPoint>> { ["H"] = hs });
        var ph = Physics.FitDiffusion(Physics.Seepage, data, T0.AddYears(5), "H", null);
        var hy = Physics.HybridFitter(Physics.Fitter(Physics.Seepage, "H"), ["H"])(data, T0.AddYears(5));
        Assert.Equal(Physics.Hybrid, hy.Code);
        Assert.True(hy.Sigma < ph.Sigma, $"lai {hy.Sigma} vs vật lý {ph.Sigma}");
    }

    [Fact]
    public void DuongLunHoDao_HinhDang_KhopDeltaVm()
    {
        Assert.Equal(0.8, ExcavationProfiles.Ratio("CLOUGH_SOFT_CLAY", 1.0), 12);
        Assert.Equal(1.0, ExcavationProfiles.Ratio("HSIEH_OU_CONCAVE", 0.5), 12);
        Assert.Equal(0.1, ExcavationProfiles.Ratio("HSIEH_OU_CONCAVE", 2), 12);
        Assert.Equal(1.0, ExcavationProfiles.Ratio("HSIEH_OU_SPANDREL", 0), 3);
        // số đo theo đúng dạng lõm Hsieh & Ou với δvm = 40 mm, He = 15 m → phương pháp tốt nhất là CONCAVE, δvm ≈ 40
        var pts = new[] { 0.0, 4, 7.5, 12, 20, 30, 45 }.Select(d => (d, 40 * ExcavationProfiles.Ratio("HSIEH_OU_CONCAVE", d / 15))).ToList();
        var f = ExcavationProfiles.Fit(pts, 15);
        Assert.Equal("HSIEH_OU_CONCAVE", f[0].Method);
        Assert.Equal(40, f[0].DeltaVm, 9);
        Assert.Equal(15 * 1000 * 0.01, f.Single(x => x.Method == "PECK_I").EnvelopeMm!.Value, 9);
    }
}
