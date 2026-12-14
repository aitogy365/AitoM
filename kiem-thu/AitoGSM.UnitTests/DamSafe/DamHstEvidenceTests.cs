using AitoMonitoring.Domain.DamSafe;
using AitoMonitoring.Domain.Forecast;

namespace AitoMonitoring.UnitTests.DamSafe;

/// <summary>Bộ kiểm thử khoa học HST R07.1 (T01–T06, T10, T11, T15) và bằng chứng theo cơ chế R07.5 (TC-02, TC-15).</summary>
public sealed class DamHstEvidenceTests
{
    private static readonly DateTimeOffset T0 = new(2021, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Mực nước hồ dao động 280–300 m theo mùa + biến thiên ngắn; đo 2 ngày/lần trong 3 năm (qua năm nhuận 2024).</summary>
    private static (List<ObsPoint> Y, List<ObsPoint> H) Synthetic(Func<DateTimeOffset, double, double> u, int years = 3, double noise = 0, int seed = 1)
    {
        var rnd = new Random(seed); var y = new List<ObsPoint>(); var h = new List<ObsPoint>();
        for (var d = 0; d < years * 365; d += 2)
        {
            var t = T0.AddDays(d).AddHours(d % 5);
            var hv = 290 + 8 * Math.Sin(2 * Math.PI * d / 365.2425 + 0.7) + 2 * Math.Sin(d / 23.0);
            h.Add(new(t, hv)); y.Add(new(t, u(t, hv) + noise * (rnd.NextDouble() - 0.5)));
        }
        return (y, h);
    }

    private static double Truth(DateTimeOffset t, double h, double hmin, double hmax)
    {
        var z = (hmax - h) / (hmax - hmin); var s = HstCore.SeasonPhase(t); var th = (t - T0).TotalDays / HstCore.TauRef;
        return 3 + 6 * z + 1.5 * Math.Sin(s) - 0.8 * Math.Cos(s) + 0.4 * th;
    }

    [Fact] // T01 + T02: không nhiễu → khôi phục đúng hệ số (qua năm nhuận, lịch không đều)
    public void T01_T02_RecoverCoefficientsAcrossLeapYear()
    {
        var (y0, h) = Synthetic((_, _) => 0);
        double hmin = h.Min(p => p.V!.Value), hmax = h.Max(p => p.V!.Value);
        var y = h.Select(p => new ObsPoint(p.T, Truth(p.T, p.V!.Value, hmin, hmax))).ToList();
        var r = DamHst.Analyze(y, h, null);
        Assert.Equal(ResultStatus.Valid, r.Status);
        Assert.Equal(1, r.Selected!.HDegree); Assert.Equal(1, r.Selected.Harmonics); Assert.False(r.Selected.TimeLog); // đơn giản nhất đủ tốt
        double C(string name) => r.Coefficients.Single(c => c.Name.StartsWith(name, StringComparison.Ordinal)).Value;
        Assert.Equal(6, C("a1"), 6); Assert.Equal(1.5, C("b1"), 6); Assert.Equal(-0.8, C("c1 · cos"), 6); Assert.Equal(0.4, C("c1 · θ"), 6);
        Assert.All(r.Points, p => Assert.True(Math.Abs(p.Residual) < 1e-6));
    }

    [Fact] // hiệu năng: 13 tháng đo mỗi giờ (≈ 9 500 lần) – 18 ứng viên × kiểm định cuốn chiếu phải xong trong thời gian hợp lý (lỗi 30/11: làm sạch chuỗi mực nước lặp lại ở mỗi lần đo)
    public void HourlyThirteenMonths_FinishesQuickly()
    {
        var y = new List<ObsPoint>(); var h = new List<ObsPoint>();
        for (var i = 0; i < 395 * 24; i++)
        {
            var t = T0.AddHours(i); var d = i / 24.0;
            var hv = 290 + 8 * Math.Sin(2 * Math.PI * d / 365.2425 + 0.7) + 2 * Math.Sin(d / 23.0);
            h.Add(new(t, hv)); y.Add(new(t, Truth(t, hv, 280, 300) + 0.01 * Math.Sin(i * 0.7)));
        }
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var r = DamHst.Analyze(y, h, null);
        sw.Stop();
        Assert.NotEqual(ResultStatus.ModelInvalid, r.Status);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(60), $"HST mất {sw.Elapsed.TotalSeconds:0} s");
    }

    [Fact] // T03: mm và m → cùng kết quả sau quy đổi
    public void T03_UnitInvariance()
    {
        var (y, h) = Synthetic((t, hv) => 0.003 * (300 - hv) + 0.001 * Math.Sin(HstCore.SeasonPhase(t)), noise: 0.0002);
        var mm = DamHst.Analyze([.. y.Select(p => new ObsPoint(p.T, p.V * 1000))], h, null);
        var m = DamHst.Analyze(y, h, null);
        Assert.Equal(mm.Selected!.HDegree, m.Selected!.HDegree);
        for (var i = 0; i < m.Points.Count; i++) Assert.Equal(mm.Points[i].Predicted, m.Points[i].Predicted * 1000, 6);
    }

    [Fact] // T04: đảo dấu → mọi thành phần và phần dư đổi dấu
    public void T04_SignReversal()
    {
        var (y, h) = Synthetic((t, hv) => 2 * (300 - hv) + Math.Cos(HstCore.SeasonPhase(t)), noise: 0.1, seed: 5);
        var a = DamHst.Analyze(y, h, null); var b = DamHst.Analyze([.. y.Select(p => new ObsPoint(p.T, -p.V))], h, null);
        for (var i = 0; i < a.Points.Count; i++) { Assert.Equal(-a.Points[i].Hydro, b.Points[i].Hydro, 9); Assert.Equal(-a.Points[i].Residual, b.Points[i].Residual, 9); }
    }

    [Fact] // T05: đổi mốc giữa chuỗi → chỉ dùng đoạn sau; T06: thiếu mực nước → không kết luận
    public void T05_T06_BaselineChange_MissingLevel()
    {
        var (y, h) = Synthetic((t, hv) => 300 - hv + (t > T0.AddDays(400) ? 25 : 0), noise: 0.05);
        var r = DamHst.Analyze(y, h, T0.AddDays(400));
        Assert.True(r.From >= T0.AddDays(400)); Assert.Contains(r.Warnings, w => w.Contains("T05"));
        Assert.Equal(ResultStatus.InsufficientData, DamHst.Analyze(y, [], null).Status);
    }

    [Fact] // T10: mô hình phức tạp R² cao không được ưu tiên – chọn đơn giản nhất khi sai số ngoài mẫu tương đương
    public void T10_PrefersSimplerModel()
    {
        var (y, h) = Synthetic((t, hv) => 1.2 * (300 - hv) + 0.9 * Math.Sin(HstCore.SeasonPhase(t)), noise: 0.4, seed: 11);
        var r = DamHst.Analyze(y, h, null);
        Assert.Equal(1, r.Selected!.HDegree); Assert.Equal(1, r.Selected.Harmonics);
        Assert.True(r.Candidates.Count >= 12);
    }

    [Fact] // T11: mực nước kịch bản ngoài miền huấn luyện → OUT_OF_DOMAIN
    public void T11_ScenarioOutOfDomain()
    {
        var (y, h) = Synthetic((t, hv) => 300 - hv + Math.Sin(HstCore.SeasonPhase(t)), noise: 0.05);
        var r = DamHst.Analyze(y, h, null);
        var f = DamHst.Forecast(r, y, h, null, [(y[^1].T.AddDays(30), 291), (y[^1].T.AddDays(30), 320)]);
        Assert.Equal(ResultStatus.Valid, f[0].Status); Assert.Equal(ResultStatus.OutOfDomain, f[1].Status);
    }

    [Fact] // T15: một điểm phần dư lớn → gắn cờ CẦN XÁC MINH, kết quả vẫn VALID (không tự kết luận)
    public void T15_SingleLargeResidual_Flagged()
    {
        var (y, h) = Synthetic((t, hv) => 300 - hv + Math.Sin(HstCore.SeasonPhase(t)), noise: 0.05, seed: 2);
        var k = y.Count - 20; y[k] = y[k] with { V = y[k].V + 3 };
        var r = DamHst.Analyze(y, h, null);
        Assert.Contains(r.Points, p => p.T == y[k].T && p.Flag);
        Assert.Contains(r.Warnings, w => w.Contains("CẦN XÁC MINH"));
    }

    [Fact] // < 1 năm → mô hình tạm thời, không thành phần mùa
    public void ShortRecord_Provisional()
    {
        var (y, h) = Synthetic((t, hv) => 300 - hv, years: 1, noise: 0.05);
        var r = DamHst.Analyze(y.Take(120).ToList(), h, null);
        Assert.Equal(ResultStatus.Provisional, r.Status); Assert.Equal(0, r.Selected!.Harmonics);
    }

    private static Evidence.Finding F(string mech, string module, bool sup, string key, string q = "ACCEPTED") =>
        new(mech, module, "Khối 5", [key], sup, q, key, "", DateTimeOffset.UnixEpoch);

    [Fact] // TC-02: hai cảm biến cùng nguồn lỗi không là hai bằng chứng độc lập
    public void TC02_SameSourceNotIndependent()
    {
        var a = Evidence.Assess([F(Mechanisms.AbnormalSeepage, "PIEZO", true, "LOGGER-1"), F(Mechanisms.AbnormalSeepage, "FLOW", true, "LOGGER-1")]).Single();
        Assert.Equal(1, a.IndependentSupport); Assert.Equal(EvidenceStatus.Inconclusive, a.Status);
        var b = Evidence.Assess([F(Mechanisms.AbnormalSeepage, "PIEZO", true, "LOGGER-1"), F(Mechanisms.AbnormalSeepage, "FLOW", true, "LOGGER-2")]).Single();
        Assert.Equal(EvidenceStatus.Supported, b.Status); Assert.True(b.Interpretations.Count >= 2);
    }

    [Fact] // TC-15: bằng chứng mâu thuẫn được nêu rõ; dữ liệu kém chất lượng không được tính
    public void TC15_ConflictAndQuality()
    {
        var a = Evidence.Assess([F(Mechanisms.AbnormalDisplacement, "HST", true, "P1"), F(Mechanisms.AbnormalDisplacement, "HST", false, "P2"),
            F(Mechanisms.AbnormalDisplacement, "HST", true, "P3", "REJECTED")]).Single();
        Assert.True(a.Conflict); Assert.Equal(1, a.IndependentSupport); Assert.Contains(a.Gaps, g => g.Contains("chất lượng"));
    }
}
