using AitoGSM.Domain.DamSafe;

namespace AitoGSM.UnitTests.DamSafe;

/// <summary>
/// TL-03 (22/12/2026): phân loại khe / vết nứt theo xu thế c (mm/năm) phải dùng kiểm định thống kê + độ mở tích lũy, không so c với 2σ (mm) – khác thứ nguyên.
/// </summary>
public sealed class JointTrendTests
{
    private static readonly DateTimeOffset T0 = new(2015, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static List<(DateTimeOffset T, double W, double Temp)> Series(double ratePerYear, int seed)
    {
        var rnd = new Random(seed);
        return [.. Enumerable.Range(0, 366).Select(i =>
        {
            var y = 10.0 * i / 365.2425; // 10 ngày/lần, 10 năm
            var temp = 15 + 10 * Math.Sin(2 * Math.PI * y);
            var noise = 0.15 * Math.Sqrt(-2 * Math.Log(1 - rnd.NextDouble())) * Math.Cos(2 * Math.PI * rnd.NextDouble());
            return (T0.AddDays(10 * i), 2 + 0.05 * temp + ratePerYear * y + noise, temp);
        })];
    }

    [Fact] // khe mở 0,103 mm/năm × 10 năm = 1,03 mm ≈ 7σ – bản cũ so 0,103 với 2σ = 0,3 → «khe nhiệt chu kỳ – bình thường»
    public void SlowSignificantOpening_IsClassifiedOpening()
    {
        var r = ThermoMech.Joint(Series(0.103, 7));
        Assert.Equal(0.103, r.CTimePerYear, 2);
        Assert.Equal("MO_DAN", r.Classification);
    }

    [Fact] // không có xu thế → không báo mở / đóng dần
    public void NoTrend_IsThermalCycle()
    {
        foreach (var seed in new[] { 1, 2, 3, 4, 5 })
            Assert.Equal("KHE_NHIET_CHU_KY", ThermoMech.Joint(Series(0, seed)).Classification);
    }

    [Fact] // đóng dần cũng nhận ra
    public void SlowSignificantClosing_IsClassifiedClosing()
        => Assert.Equal("DONG_DAN", ThermoMech.Joint(Series(-0.103, 11)).Classification);
}
