using AitoMonitoring.Domain.Tools;

namespace AitoMonitoring.Domain.Forecast;

public sealed record BucketMetric(double HorizonDays, int N, double Mae, double Rmse, double Bias, double BaselineRmse, double? Q90, double? Coverage90);

public sealed record ValidationReport(int Origins, int Failed, int Samples, double? Mae, double? Rmse, double? Bias, double? BaselineRmse,
    IReadOnlyList<BucketMetric> Buckets, double MaxValidatedDays, double? Coverage90, int CoverageSamples, string Note);

/// <summary>
/// Kiểm định cuốn chiếu chung (A08, SP §10, ST §9, EX §8): các gốc dự báo cách đều trong 40 % cuối chuỗi; ở mỗi gốc hiệu chỉnh CHỈ trên dữ liệu ≤ gốc,
/// dự báo các lần đo thật trong ≤ MaxHorizonDays, so với mô hình đối chứng "giữ giá trị gần nhất".
/// Điều khiển tương lai (mực nước, tải…) lấy theo SỐ ĐO THẬT tại thời điểm đích = kiểm định "theo kịch bản đúng" (ghi rõ).
/// Khoảng dự báo kiểu conformal: q90 của |sai số| theo từng khoảng thời hạn lấy từ 60 % gốc đầu; ĐỘ PHỦ đo trên 40 % gốc sau (không dùng lại).
/// </summary>
public static class ModelValidation
{
    public static ValidationReport Rolling(ModelFitter fit, SeriesSet data, double maxHorizonDays, int maxOrigins = 30, double minTrainFraction = 0.6)
    {
        var y = Align.Clean(data.Y);
        if (y.Count < 10) return new(0, 0, 0, null, null, null, null, [], 0, null, 0, Lx.T("Chưa đủ số liệu để kiểm định.", "Not enough data for validation."));
        var start = y[(int)(y.Count * minTrainFraction)].T; var end = y[^1].T.AddDays(-Math.Min(maxHorizonDays, (y[^1].T - start).TotalDays / 2));
        var origins = y.Where(p => p.T >= start && p.T <= end).Select(p => p.T).ToList();
        if (origins.Count > maxOrigins) origins = [.. Enumerable.Range(0, maxOrigins).Select(i => origins[(int)Math.Round(i * (origins.Count - 1) / (double)(maxOrigins - 1))]).Distinct()];
        // chuỗi điều khiển làm sạch MỘT lần (trước đây làm sạch lại ở mỗi lần đo tương lai – chuỗi giờ dài 1 năm mất hàng chục phút)
        var drivers = data.Drivers.ToDictionary(kv => kv.Key, kv => Align.Clean(kv.Value));
        var nb = 5; var bw = maxHorizonDays / nb;
        var errs = new List<(int Origin, int B, double E, double Eb)>(); var failed = 0;
        for (var oi = 0; oi < origins.Count; oi++)
        {
            var o = origins[oi];
            IFittedModel m;
            try { m = fit(data, o); } catch (ForecastException) { failed++; continue; } catch (ToolException) { failed++; continue; }
            var fut = y.Where(p => p.T > o && (p.T - o).TotalDays <= maxHorizonDays).ToList();
            if (fut.Count == 0) continue;
            double[] pr;
            try { pr = m.Forecast([.. fut.Select(p => p.T)], (d, t) => drivers.TryGetValue(d, out var s) ? Align.Nearest(s, t, data.ToleranceDays) : null); }
            catch (ForecastException) { failed++; continue; }
            for (var i = 0; i < fut.Count; i++)
            {
                var b = Math.Min(nb - 1, (int)Math.Floor((fut[i].T - o).TotalDays / bw));
                errs.Add((oi, b, pr[i] - fut[i].V!.Value, m.OriginValue - fut[i].V!.Value));
            }
        }
        if (errs.Count == 0) return new(origins.Count, failed, 0, null, null, null, null, [], 0, null, 0, Lx.T("Không gốc nào hiệu chỉnh được.", "No origin could be fitted."));
        var cal = (int)Math.Ceiling(origins.Count * 0.6);
        var buckets = new List<BucketMetric>(); int covIn = 0, covN = 0;
        for (var b = 0; b < nb; b++)
        {
            var l = errs.Where(e => e.B == b).ToList();
            if (l.Count == 0) continue;
            var calAbs = l.Where(e => e.Origin < cal).Select(e => Math.Abs(e.E)).Order().ToList();
            double? q90 = calAbs.Count >= 5 ? calAbs[(int)Math.Min(calAbs.Count - 1, Math.Ceiling(0.9 * (calAbs.Count + 1)) - 1)] : null;
            double? cov = null;
            if (q90 is { } q) { var test = l.Where(e => e.Origin >= cal).ToList(); if (test.Count > 0) { var inn = test.Count(e => Math.Abs(e.E) <= q); cov = inn / (double)test.Count; covIn += inn; covN += test.Count; } }
            buckets.Add(new BucketMetric((b + 1) * bw, l.Count, l.Average(e => Math.Abs(e.E)), Math.Sqrt(l.Average(e => e.E * e.E)), l.Average(e => e.E), Math.Sqrt(l.Average(e => e.Eb * e.Eb)), q90, cov));
        }
        return new(origins.Count, failed, errs.Count, errs.Average(e => Math.Abs(e.E)), Math.Sqrt(errs.Average(e => e.E * e.E)), errs.Average(e => e.E),
            Math.Sqrt(errs.Average(e => e.Eb * e.Eb)), buckets, buckets.Count > 0 ? buckets.Max(b => b.HorizonDays) : 0,
            covN > 0 ? covIn / (double)covN : null, covN,
            Lx.T("Điều khiển tương lai lấy theo số đo thật (kiểm định theo kịch bản đúng); khoảng 90 % hiệu chỉnh trên 60 % gốc đầu, độ phủ đo trên 40 % gốc sau.",
                "Future drivers taken from actual readings (validation under the correct scenario); the 90 % interval is calibrated on the first 60 % of origins, coverage measured on the last 40 %."));
    }

    /// <summary>Tiêu chí kỹ sư (QĐ-G1-06) cho mọi mô hình – không có tiêu chí → MODEL_UNVALIDATED.</summary>
    public static (string Status, IReadOnlyList<string> Reasons) Accept(ValidationReport v, AcceptanceCriteria? c)
    {
        if (c is null) return (ForecastStatus.ModelUnvalidated, [Lx.T("Chưa có tiêu chí chấp nhận do kỹ sư nhập.", "No engineer acceptance criteria have been entered.")]);
        var r = new List<string>();
        if (v.Samples < Math.Max(1, c.MinSamples)) r.Add(Lx.T($"Số mẫu ngoài mẫu {v.Samples} < {Math.Max(1, c.MinSamples)}.", $"Out-of-sample count {v.Samples} < {Math.Max(1, c.MinSamples)}."));
        if (c.MaxMaeMm is { } mae && !(v.Mae <= mae)) r.Add(Lx.T($"MAE {v.Mae:0.###} > {mae:0.###}.", $"MAE {v.Mae:0.###} > {mae:0.###}."));
        if (c.MaxRmseMm is { } rm && !(v.Rmse <= rm)) r.Add(Lx.T($"RMSE {v.Rmse:0.###} > {rm:0.###}.", $"RMSE {v.Rmse:0.###} > {rm:0.###}."));
        if (c.MinCoverage90 is { } c9 && !(v.Coverage90 >= c9)) r.Add(Lx.T($"Độ phủ 90 % = {v.Coverage90:P0} < {c9:P0}.", $"90 % coverage = {v.Coverage90:P0} < {c9:P0}."));
        if (c.MustBeatBaseline && !(v.Rmse < v.BaselineRmse)) r.Add(Lx.T("Không tốt hơn mô hình đối chứng \"giữ giá trị gần nhất\".", "Not better than the \"last value\" baseline."));
        return (r.Count == 0 ? ForecastStatus.ModelValid : ForecastStatus.ModelUnvalidated, r);
    }
}
