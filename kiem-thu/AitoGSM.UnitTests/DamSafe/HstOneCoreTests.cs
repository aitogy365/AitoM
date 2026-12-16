using AitoGSM.Domain.DamSafe;
using AitoGSM.Domain.Forecast;
using AitoGSM.Domain.Tools;

namespace AitoGSM.UnitTests.DamSafe;

/// <summary>
/// AR4 (R04, 16/12/2026): một lõi HST duy nhất (HstCore). Test đối chiếu: cùng bộ số liệu, cùng cấu trúc mô hình →
/// Tools (HstModel) và Dam Safe (DamHst) cho CÙNG hệ số.
/// </summary>
public sealed class HstOneCoreTests
{
    [Fact]
    public void Tools_Va_DamSafe_CungDuLieu_CungHeSo()
    {
        var t0 = new DateTimeOffset(2021, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var rnd = new Random(3);
        var y = new List<ObsPoint>(); var h = new List<ObsPoint>(); var rows = new List<HstRow>();
        for (var d = 0; d < 3 * 365; d += 2)
        {
            var t = t0.AddDays(d);
            var hv = 290 + 8 * Math.Sin(2 * Math.PI * d / 365.2425 + 0.7) + 2 * Math.Sin(d / 23.0);
            var yv = 3 + 0.6 * (300 - hv) + 1.5 * Math.Sin(2 * Math.PI * d / 365.2425) + 0.002 * d + 0.3 * (rnd.NextDouble() - 0.5);
            y.Add(new(t, yv)); h.Add(new(t, hv)); rows.Add(new HstRow(DateOnly.FromDateTime(t.UtcDateTime), hv, yv));
        }
        var ds = DamHst.Analyze(y, h, null);
        Assert.NotNull(ds.Selected);
        var tools = HstModel.Fit(rows, new HstOptions(ds.Selected!.HDegree, ds.Selected.Harmonics, TimeLinear: true, TimeLog: ds.Selected.TimeLog));
        Assert.Equal(ds.Coefficients.Count, tools.Terms.Count);
        for (var i = 0; i < tools.Terms.Count; i++)
            Assert.Equal(ds.Coefficients[i].Value, tools.Terms[i].Value, 9);
    }
}
