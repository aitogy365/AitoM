using AitoGSM.Domain.Tools;

namespace AitoGSM.UnitTests.Tools;

/// <summary>
/// Bộ số liệu kiểm thử tổng hợp cho "Dự báo lún cố kết" (rà soát TL, 22/12/2026): lời giải Terzaghi S(t) = S∞·U(Cv·t/H²) + nhiễu Gauss
/// với hạt giống cố định (tái lập), mặc định S∞ = 500 mm, H = 5 m, đo 7 ngày/lần trong 2 năm (730 ngày).
/// </summary>
internal static class SettleSynth
{
    public static readonly DateOnly D0 = new(2025, 1, 1);

    public static List<SettleRow> Terzaghi(int seed, double cvM2PerYear, double noiseMm, double h = 5, double sInf = 500, int days = 730, Func<Random, int>? gap = null)
    {
        var rnd = new Random(seed);
        double G() => Math.Sqrt(-2 * Math.Log(1 - rnd.NextDouble())) * Math.Cos(2 * Math.PI * rnd.NextDouble());
        var rows = new List<SettleRow>();
        for (var d = 0; d <= days; d += gap?.Invoke(rnd) ?? 7)
            rows.Add(new SettleRow(D0.AddDays(d), sInf * SettlementForecast.U(cvM2PerYear / 365.25 * d / (h * h)) + (d == 0 ? 0 : noiseMm * G())));
        return rows;
    }

    public static double Median(IEnumerable<double> v) { var o = v.OrderBy(x => x).ToList(); return o.Count == 0 ? double.NaN : o.Count % 2 == 1 ? o[o.Count / 2] : (o[o.Count / 2 - 1] + o[o.Count / 2]) / 2; }
}
