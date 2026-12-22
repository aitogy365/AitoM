using AitoGSM.Domain.DamSafe;

namespace AitoGSM.UnitTests.DamSafe;

/// <summary>
/// TL-04 (22/12/2026): dò bước nhảy phải tính tới dao động mùa + xu thế (hồi quy có biến giả bước nhảy), không chạy trên chuỗi thô –
/// chuỗi mùa thuần từng bị báo «bước nhảy» giả.
/// </summary>
public sealed class ChangePointSeasonalTests
{
    private static List<(double Years, double V)> Series(double step, int at, int seed)
    {
        var rnd = new Random(seed);
        return [.. Enumerable.Range(0, 240).Select(i =>
        {
            var y = 7.0 * i / 365.2425; // 7 ngày/lần ≈ 4,6 năm
            var noise = 0.2 * (rnd.NextDouble() - 0.5);
            return (y, 3 * Math.Sin(2 * Math.PI * y) + 0.1 * y + (i >= at ? step : 0) + noise);
        })];
    }

    [Fact]
    public void PureSeasonal_NoStep()
    {
        foreach (var seed in new[] { 1, 2, 3 })
        {
            var s = Series(0, 0, seed);
            Assert.NotNull(Anomaly.ChangePoint([.. s.Select(x => x.V)])); // chuỗi thô: báo nhầm (lý do của TL-04)
            Assert.Null(Anomaly.ChangePointSeasonal(s));
        }
    }

    [Fact]
    public void SeasonalPlusStep_FindsStep()
    {
        var cp = Anomaly.ChangePointSeasonal(Series(0.8, 150, 9));
        Assert.NotNull(cp);
        Assert.InRange(cp!.Value.Index, 148, 152);
        Assert.Equal(0.8, cp.Value.Shift, 1);
    }

    [Fact] // dưới 1 năm: chỉ trừ xu thế tuyến tính, vẫn tìm được bước nhảy rõ
    public void ShortSeries_LinearOnly()
    {
        var s = Enumerable.Range(0, 40).Select(i => (i / 365.2425 * 7, 0.01 * i + (i >= 25 ? 2.0 : 0) + 0.05 * Math.Sin(i * 1.7))).ToList();
        var cp = Anomaly.ChangePointSeasonal(s);
        Assert.NotNull(cp); Assert.Equal(25, cp!.Value.Index); Assert.Equal(2.0, cp.Value.Shift, 1);
    }
}
