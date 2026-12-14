namespace AitoMonitoring.Domain.Forecast;

public sealed record LagPoint(int LagDays, double? R, int N);

/// <summary>
/// Tương quan có độ trễ (A02, SP02, ST05): trên trung bình ngày, lấy SAI PHÂN bậc một của cả hai chuỗi (khử xu thế) rồi tính hệ số tương quan
/// Pearson giữa Δy(t) và Δx(t − k), k = 0..K. Chỉ là chỉ dấu thống kê – KHÔNG suy diễn nhân quả, tuyến thấm hay liên thông.
/// </summary>
public static class LagCorrelation
{
    public static IReadOnlyList<LagPoint> Compute(IReadOnlyList<ObsPoint> y, IReadOnlyList<ObsPoint> x, int maxLagDays)
    {
        var yc = Align.Clean(y); var xc = Align.Clean(x);
        if (yc.Count < 3 || xc.Count < 3) return [];
        var from = yc[0].T < xc[0].T ? yc[0].T : xc[0].T; var to = yc[^1].T > xc[^1].T ? yc[^1].T : xc[^1].T;
        var yd = Align.Daily(yc, from, to); var xd = Align.Daily(xc, from, to);
        double?[] D(List<ObsPoint> s) => [.. s.Select((p, i) => i > 0 && p.V is { } a && s[i - 1].V is { } b ? a - b : (double?)null)];
        var dy = D(yd); var dx = D(xd);
        var r = new List<LagPoint>();
        for (var k = 0; k <= maxLagDays; k++)
        {
            var pairs = new List<(double A, double B)>();
            for (var t = k; t < dy.Length; t++) if (dy[t] is { } a && dx[t - k] is { } b) pairs.Add((a, b));
            if (pairs.Count < 10) { r.Add(new LagPoint(k, null, pairs.Count)); continue; }
            double ma = pairs.Average(p => p.A), mb = pairs.Average(p => p.B);
            double sab = pairs.Sum(p => (p.A - ma) * (p.B - mb)), saa = pairs.Sum(p => (p.A - ma) * (p.A - ma)), sbb = pairs.Sum(p => (p.B - mb) * (p.B - mb));
            r.Add(new LagPoint(k, saa > 0 && sbb > 0 ? sab / Math.Sqrt(saa * sbb) : null, pairs.Count));
        }
        return r;
    }
}
