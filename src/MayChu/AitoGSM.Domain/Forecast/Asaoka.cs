using AitoGSM.Domain.Tools;

namespace AitoGSM.Domain.Forecast;

/// <summary>
/// Tham số Asaoka (QĐ-G1-01): Δt (ngày); τ dung sai ghép lần đo vào nút lưới (ngày, &lt; Δt/2); số cặp tối thiểu; Resample = cho phép nội suy
/// tại nút thiếu (phải bật rõ, có cờ); α cho khoảng tin cậy β1 (QĐ-G1-02). Đây là tham số THỐNG KÊ, không phải ngưỡng an toàn.
/// ToleranceDays = null (người dùng không đặt) → τ tự co theo bước: τ = min(0,5; 0,45·Δt) (QM-03: số liệu đo hằng ngày Δt = 1 ngày chạy được);
/// người dùng tự đặt τ thì giữ nguyên giá trị và vẫn phải τ &lt; Δt/2.
/// </summary>
public sealed record AsaokaParams(double StepDays, double? ToleranceDays = null, int MinPairs = 5, bool Resample = false, double Alpha = 0.05)
{
    /// <summary>τ mặc định khi người dùng không đặt: min(0,5; 0,45·Δt) ngày – luôn &lt; Δt/2.</summary>
    public static double AutoTolerance(double stepDays) => Math.Min(0.5, 0.45 * stepDays);

    /// <summary>τ dùng thực tế (ngày): giá trị người dùng đặt, hoặc τ tự co theo Δt.</summary>
    public double Tau => ToleranceDays ?? AutoTolerance(StepDays);
}

/// <summary>Nút lưới t_k = t_a + kΔt. S = null: không có lần đo thật trong ±τ (và không tái lấy mẫu).</summary>
public sealed record AsaokaNode(int K, DateTimeOffset T, double? S, DateTimeOffset? MeasuredAt, bool Resampled);

/// <summary>Một cặp (S_(k−1), S_k) – bảng kiểm toán (R02 §7).</summary>
public sealed record AsaokaPair(int K, DateTimeOffset TPrev, DateTimeOffset T, double SPrev, double S, bool Resampled, double Fit, double Residual, double StdResidual);

public sealed record AsaokaFit(
    string Status, IReadOnlyList<ForecastWarning> Warnings, AsaokaParams Params, DateTimeOffset WindowStart, DateTimeOffset WindowEnd,
    IReadOnlyList<AsaokaNode> Nodes, IReadOnlyList<AsaokaPair> Pairs, int ResampledCount,
    double? Beta0, double? Beta1, double? Cov00, double? Cov01, double? Cov11, double? Sigma, double? R2, double? DurbinWatson, double? Lag1,
    double? Beta1Lo, double? Beta1Hi, double? SInf, double? SInfSigma,
    int? AnchorK, DateTimeOffset? Tn, double? Sn, double? Remaining, double? Ratio)
{
    /// <summary>Có hệ số dùng được để dự báo (0 &lt; β1 &lt; 1 và khoảng tin cậy β1 không chứa 1).</summary>
    public bool Identified => SInf is not null;
}

/// <summary>S∞ ước tính tại một gốc kiểm định (độ ổn định S∞ qua các cửa sổ – R02 §6).</summary>
public sealed record SInfAt(DateTimeOffset Origin, double SInf);

/// <summary>Khoảng dự báo tại bước k: 90 % [Q05; Q95], 95 % [Q025; Q975].</summary>
public sealed record IntervalStep(int K, double Q05, double Q95, double Q025, double Q975);

/// <summary>Phương án Δt: số cặp đo thật, số nút; Snr = trung vị gia số lún mỗi bước / độ lệch chuẩn nhiễu (null = không ước lượng được nhiễu).</summary>
public sealed record AsaokaStepOption(double StepDays, int RealPairs, int Nodes, double? Snr = null);

/// <summary>Dự báo tại một thời điểm: giá trị neo tại S_n; khoảng (nếu có) và cờ.</summary>
public sealed record ForecastPoint(DateTimeOffset T, double Value, double? Lower, double? Upper, double StepsAhead, bool OutOfScope);

/// <summary>Chỉ tiêu kiểm định theo số bước h (mm). Baseline = mô hình đối chứng "giữ giá trị gần nhất".</summary>
public sealed record HorizonMetric(int H, int N, double Mae, double Rmse, double Bias, double BaselineMae, double BaselineRmse, int? Covered90, int? Covered95);

public sealed record AsaokaValidation(int Origins, int SkippedOrigins, IReadOnlyList<HorizonMetric> ByHorizon, double? Mae, double? Rmse, double? Bias,
    double? BaselineRmse, int Samples, double? Coverage90, double? Coverage95, IReadOnlyList<SInfAt> SInfPath,
    double? SInfMin, double? SInfMax, double? SInfStd, int MaxValidatedH);

/// <summary>Tiêu chí chấp nhận do KỸ SƯ nhập cho từng mô hình (QĐ-G1-06) – hệ thống không có giá trị mặc định.</summary>
public sealed record AcceptanceCriteria(double? MaxMaeMm = null, double? MaxRmseMm = null, double? MinCoverage90 = null, double? MinCoverage95 = null,
    int MinSamples = 0, bool MustBeatBaseline = true);

/// <summary>
/// Asaoka (1978) theo SRS/ICD ASAOKA R02 và G1-DOT1/01 §3:
/// cặp đo THẬT cách đều Δt (không nội suy âm thầm); S_k = β0 + β1·S_(k−1) bằng OLS (QR); từ chối khi β1 ∉ (0;1) hoặc khoảng tin cậy (1−α) của β1 chứa 1;
/// S∞ = β0/(1−β1) với σ theo phương pháp delta (có hiệp phương sai β0–β1); dự báo NEO tại lần đo thật cuối: Ŝ_(n+k) = S∞ + β1^k (S_n − S∞);
/// S_n/S∞ chỉ là "tỷ lệ theo mô hình". Kiểm định cuốn chiếu + mô hình đối chứng; khoảng dự báo Monte Carlo (tham số + bootstrap khối phần dư).
/// </summary>
public static class Asaoka
{
    public const string AlgorithmVersion = "ASAOKA-R02-1.0.0";

    /// <summary>
    /// Dựng lưới nút trong cửa sổ [ta, tb]: gốc lưới t_0 = LẦN ĐO THẬT ĐẦU TIÊN trong cửa sổ (không phải ngày ta tùy ý – tránh lưới lệch pha
    /// với lịch đo làm mất mọi cặp); t_k = t_0 + kΔt. Mỗi lần đo chỉ gán cho tối đa một nút (τ &lt; Δt/2).
    /// </summary>
    public static (List<AsaokaNode> Nodes, List<ForecastWarning> Warnings) Grid(IReadOnlyList<ObsPoint> series, DateTimeOffset ta, DateTimeOffset tb, AsaokaParams p)
    {
        Check(p);
        if (tb <= ta) throw new ForecastException(ForecastCodes.StepInvalid, Lx.T("Cửa sổ phân tích phải có ngày kết thúc sau ngày bắt đầu.", "The analysis window must end after it starts."));
        var warn = new List<ForecastWarning>();
        var all = series.Where(o => o.V is { } v && double.IsFinite(v)).ToList();
        if (all.Count < series.Count(o => o.V is not null)) warn.Add(new(ForecastCodes.NonFinite, Lx.T("Có giá trị không hữu hạn – đã bỏ qua (không thay bằng 0).", "Non-finite values were ignored (not replaced by 0).")));
        // trùng thời điểm: giữ bản xuất hiện sau cùng (dịch vụ đã sắp bản mới nhất sau cùng), gắn cờ
        var dups = all.GroupBy(o => o.T).Where(g => g.Count() > 1).ToList();
        if (dups.Count > 0) warn.Add(new(ForecastCodes.DuplicateTime, Lx.T($"{dups.Count} thời điểm có nhiều hơn một giá trị – dùng giá trị mới nhất.", $"{dups.Count} timestamps have more than one value – the latest is used.")));
        var obs = all.GroupBy(o => o.T).Select(g => g.Last()).Where(o => o.T >= ta.AddDays(-p.Tau) && o.T <= tb.AddDays(p.Tau)).OrderBy(o => o.T).ToList();
        var nodes = new List<AsaokaNode>();
        if (obs.Count == 0) return (nodes, warn);
        var t0 = obs[0].T;
        var n = (int)Math.Floor((tb - t0).TotalDays / p.StepDays + p.Tau / p.StepDays + 1e-9);
        for (var k = 0; k <= n; k++)
        {
            var tk = t0.AddDays(k * p.StepDays);
            ObsPoint? best = null; var bestD = double.MaxValue;
            foreach (var o in obs)
            {
                var d = Math.Abs((o.T - tk).TotalDays);
                if (d <= p.Tau + 1e-9 && d < bestD) { best = o; bestD = d; }
            }
            if (best is not null) { nodes.Add(new AsaokaNode(k, tk, best.V, best.T, false)); continue; }
            if (p.Resample)
            {
                var before = obs.LastOrDefault(o => o.T <= tk); var after = obs.FirstOrDefault(o => o.T >= tk);
                if (before is not null && after is not null && after.T > before.T)
                {
                    var f = (tk - before.T).TotalDays / (after.T - before.T).TotalDays;
                    nodes.Add(new AsaokaNode(k, tk, before.V!.Value + f * (after.V!.Value - before.V.Value), null, true));
                    continue;
                }
            }
            nodes.Add(new AsaokaNode(k, tk, null, null, false));
        }
        var rs = nodes.Count(x => x.Resampled);
        if (rs > 0) warn.Add(new(ForecastCodes.IrregularInterval, Lx.T($"{rs} nút lưới không có lần đo thật trong ±{p.Tau:0.##} ngày – đã NỘI SUY tuyến tính (chế độ tái lấy mẫu). Giá trị nội suy không phải số đo gốc.",
            $"{rs} grid nodes had no real reading within ±{p.Tau:0.##} days – linearly INTERPOLATED (resampling mode). Interpolated values are not original readings.")));
        else if (nodes.Any(x => x.S is null))
            warn.Add(new(ForecastCodes.IrregularInterval, Lx.T($"{nodes.Count(x => x.S is null)} nút lưới không có lần đo thật – chuỗi cặp bị cắt tại đó (không nội suy).",
                $"{nodes.Count(x => x.S is null)} grid nodes have no real reading – the pair chain is broken there (no interpolation).")));
        return (nodes, warn);
    }

    /// <summary>Gia số lún mỗi bước phải lớn hơn nhiễu ít nhất ngần này lần (TL-06) – dưới mức này sai số ở biến S(k−1) kéo β1 về 0 rõ rệt.</summary>
    public const double MinStepSnr = 5;

    /// <summary>
    /// Gợi ý Δt: bội của khoảng đo trung vị. TL-06 (rà soát 22/12/2026): sắp theo TỶ SỐ TÍN HIỆU/NHIỄU chứ không theo số cặp – bước nhỏ nhất có nhiều cặp nhất
    /// nhưng gia số mỗi bước ≈ nhiễu thì OLS (biến độc lập có sai số) làm β1 nhỏ đi và S∞ thấp. Thứ tự: các bước có Snr ≥ <see cref="MinStepSnr"/>
    /// (nhiều cặp trước), rồi các bước còn lại theo Snr giảm dần. noiseSigma = độ lệch chuẩn nhiễu (mm); null = ước lượng từ sai phân bậc hai
    /// của chuỗi (MAD/0,6745/√6). Chỉ là gợi ý – người dùng chọn.
    /// </summary>
    public static IReadOnlyList<AsaokaStepOption> SuggestSteps(IReadOnlyList<ObsPoint> series, DateTimeOffset ta, DateTimeOffset tb, double? toleranceDays = null, int minPairs = 5,
        double? noiseSigma = null)
    {
        var win = series.Where(o => o.V is { } v && double.IsFinite(v) && o.T >= ta && o.T <= tb).GroupBy(o => o.T).Select(g => g.Last()).OrderBy(o => o.T).ToList();
        var t = win.Select(o => o.T).ToList();
        if (t.Count < 3) return [];
        var gaps = t.Zip(t.Skip(1)).Select(z => (z.Second - z.First).TotalDays).Order().ToList();
        var med = gaps[gaps.Count / 2];
        // bước gốc = trung vị khoảng đo: ≥ 1 ngày làm tròn ngày; dưới 1 ngày giữ bước thực (lõi hỗ trợ Δt không nguyên)
        var baseStep = med >= 1 ? Math.Round(med) : Math.Round(med, 6);
        // τ do người dùng đặt: bước phải > 2τ (như cũ); τ tự co (null) luôn < Δt/2 nên không đẩy bước lên
        if (toleranceDays is { } tau) baseStep = Math.Max(baseStep, 2 * tau + 0.01);
        if (!(baseStep > 0)) return [];
        var sig = noiseSigma ?? NoiseFromSecondDifferences([.. win.Select(o => o.V!.Value)]);
        var res = new List<AsaokaStepOption>();
        foreach (var m in new[] { 1, 2, 3, 4, 5, 6, 8, 10, 12 })
        {
            var step = Math.Round(baseStep * m, 6);
            if (step <= 2 * (toleranceDays ?? AsaokaParams.AutoTolerance(step))) continue;
            var (nodes, _) = Grid(series, ta, tb, new AsaokaParams(step, toleranceDays, minPairs));
            var inc = nodes.Zip(nodes.Skip(1)).Where(z => z.First.S is not null && z.Second.S is not null).Select(z => z.Second.S!.Value - z.First.S!.Value).Order().ToList();
            if (inc.Count < minPairs) continue;
            double? snr = sig > 0 ? inc[inc.Count / 2] / sig : null;
            res.Add(new AsaokaStepOption(step, inc.Count, nodes.Count, snr));
        }
        bool Good(AsaokaStepOption o) => o.Snr is null || o.Snr >= MinStepSnr;
        return [.. res.Where(Good).OrderByDescending(r => r.RealPairs).ThenBy(r => r.StepDays),
                .. res.Where(o => !Good(o)).OrderByDescending(r => r.Snr).ThenBy(r => r.StepDays)];
    }

    /// <summary>Ước lượng bền độ lệch chuẩn nhiễu từ sai phân bậc hai: σ ≈ trung vị|Δ²S|/0,6745/√6 (0 nếu &lt; 3 giá trị).</summary>
    public static double NoiseFromSecondDifferences(IReadOnlyList<double> v)
    {
        if (v.Count < 3) return 0;
        var d2 = Enumerable.Range(1, v.Count - 2).Select(i => Math.Abs(v[i + 1] - 2 * v[i] + v[i - 1])).Order().ToList();
        return d2[d2.Count / 2] / 0.6745 / Math.Sqrt(6);
    }

    public static AsaokaFit Fit(IReadOnlyList<ObsPoint> series, DateTimeOffset ta, DateTimeOffset tb, AsaokaParams p)
    {
        var (nodes, warn) = Grid(series, ta, tb, p);
        return FitNodes(nodes, warn, ta, tb, p);
    }

    internal static AsaokaFit FitNodes(List<AsaokaNode> nodes, List<ForecastWarning> warn, DateTimeOffset ta, DateTimeOffset tb, AsaokaParams p, int? uptoK = null)
    {
        var use = uptoK is { } u ? nodes.Where(x => x.K <= u).ToList() : nodes;
        var raw = use.Zip(use.Skip(1)).Where(z => z.First.S is not null && z.Second.S is not null && z.Second.K == z.First.K + 1).ToList();
        // neo: nút có số đo THẬT cuối cùng (ưu tiên); chế độ tái lấy mẫu mà nút cuối là nội suy → vẫn dùng nút thật cuối
        var anchor = use.LastOrDefault(x => x.S is not null && !x.Resampled) ?? use.LastOrDefault(x => x.S is not null);
        AsaokaFit Fail(string status, string code, string msg) =>
            new(status, [.. warn, new ForecastWarning(code, msg)], p, ta, tb, nodes, [], nodes.Count(x => x.Resampled),
                null, null, null, null, null, null, null, null, null, null, null, null, null, anchor?.K, anchor?.T, anchor?.S, null, null);
        if (raw.Count < p.MinPairs)
            return Fail(ForecastStatus.InsufficientData, ForecastCodes.InsufficientPairs,
                Lx.T($"Chỉ có {raw.Count} cặp (S(k−1), S(k)) cách đều Δt = {p.StepDays:0.##} ngày; cần ít nhất {p.MinPairs}. Chọn Δt khác, mở rộng cửa sổ hoặc bật tái lấy mẫu (có cờ).",
                     $"Only {raw.Count} pairs (S(k−1), S(k)) spaced Δt = {p.StepDays:0.##} days; at least {p.MinPairs} are needed. Choose another Δt, widen the window or enable resampling (flagged)."));
        var xs = raw.Select(z => z.First.S!.Value).ToArray(); var ys = raw.Select(z => z.Second.S!.Value).ToArray();
        var xm = xs.Average(); var sxx = xs.Sum(x => (x - xm) * (x - xm));
        if (!(sxx > 1e-18 * Math.Max(1, xs.Max(Math.Abs))))
            return Fail(ForecastStatus.ModelNotApplicable, ForecastCodes.RankDeficient, Lx.T("Các giá trị S(k−1) không đổi – không hồi quy được (ma trận suy biến).", "S(k−1) does not vary – the regression is singular."));
        var a = new double[raw.Count, 2];
        for (var i = 0; i < raw.Count; i++) { a[i, 0] = 1; a[i, 1] = xs[i]; }
        LsqResult ls;
        try { ls = LinAlg.LeastSquares(a, ys); }
        catch (ToolException) { return Fail(ForecastStatus.ModelNotApplicable, ForecastCodes.RankDeficient, Lx.T("Hệ hồi quy suy biến.", "The regression system is singular.")); }
        double b0 = ls.X[0], b1 = ls.X[1];
        var dof = raw.Count - 2;
        var s2 = dof > 0 ? ls.Omega / dof : 0; var sigma = Math.Sqrt(s2);
        double c00 = s2 * ls.Qxx[0, 0], c01 = s2 * ls.Qxx[0, 1], c11 = s2 * ls.Qxx[1, 1];
        var tq = dof > 0 ? Dist.StudentTQuantile(1 - p.Alpha / 2, dof) : double.PositiveInfinity;
        double lo = b1 - tq * Math.Sqrt(c11), hi = b1 + tq * Math.Sqrt(c11);
        var fit = xs.Select(x => b0 + b1 * x).ToArray();
        var r2 = LinAlg.R2(ys, fit);
        var res = ys.Select((y, i) => y - fit[i]).ToArray();
        double dwN = 0, dwD = res.Sum(e => e * e);
        for (var i = 1; i < res.Length; i++) dwN += Math.Pow(res[i] - res[i - 1], 2);
        double? dw = dwD > 0 ? dwN / dwD : null;
        double? lag1 = res.Length > 2 && dwD > 0 ? res.Zip(res.Skip(1)).Sum(z => z.First * z.Second) / dwD : null;
        var pairs = new List<AsaokaPair>();
        for (var i = 0; i < raw.Count; i++)
        {
            var lev = 1.0 / raw.Count + (xs[i] - xm) * (xs[i] - xm) / sxx;
            var sr = sigma > 0 ? res[i] / (sigma * Math.Sqrt(Math.Max(1e-12, 1 - lev))) : 0;
            pairs.Add(new AsaokaPair(raw[i].Second.K, raw[i].First.T, raw[i].Second.T, xs[i], ys[i], raw[i].First.Resampled || raw[i].Second.Resampled, fit[i], res[i], sr));
        }
        var w = new List<ForecastWarning>(warn);
        var outl = pairs.Count(q => Math.Abs(q.StdResidual) > 3);
        if (outl > 0) w.Add(new(ForecastCodes.ResidualOutlier, Lx.T($"{outl} cặp có phần dư chuẩn hóa > 3 – kiểm tra số đo / sự kiện (không tự loại bỏ).", $"{outl} pairs have a standardized residual > 3 – check the readings / events (not removed automatically).")));
        if (lag1 is { } r1 && Math.Abs(r1) > 2 / Math.Sqrt(res.Length))
            w.Add(new(ForecastCodes.ResidualAutocorrelation, Lx.T($"Phần dư tự tương quan (r1 = {r1:0.00}) – sai số chuẩn của hệ số có thể bị đánh giá thấp.", $"Residuals are autocorrelated (r1 = {r1:0.00}) – coefficient standard errors may be underestimated.")));
        double? sinf = null, sinfSig = null, remaining = null, ratio = null;
        string status;
        if (!(b1 > 0 && b1 < 1))
        {
            status = ForecastStatus.ModelNotApplicable;
            w.Add(new(ForecastCodes.UnstableBeta, Lx.T($"β1 = {b1:0.0000} ngoài (0; 1) – chuỗi không hội tụ về độ lún cuối cùng trong cửa sổ này; không công bố S∞.",
                $"β1 = {b1:0.0000} is outside (0; 1) – the series does not converge to a final settlement in this window; S∞ is not reported.")));
        }
        else if (hi >= 1)
        {
            status = ForecastStatus.ModelNotApplicable;
            w.Add(new(ForecastCodes.UnstableBeta, Lx.T($"Khoảng tin cậy {(1 - p.Alpha) * 100:0}% của β1 là [{lo:0.0000}; {hi:0.0000}] chứa 1 – số liệu chưa phân biệt được với lún không tắt dần; S∞ không nhận dạng được.",
                $"The {(1 - p.Alpha) * 100:0}% confidence interval of β1 is [{lo:0.0000}; {hi:0.0000}] and contains 1 – the data cannot be distinguished from non-decaying settlement; S∞ is not identifiable.")));
        }
        else
        {
            status = ForecastStatus.ModelUnvalidated;
            sinf = b0 / (1 - b1);
            double g0 = 1 / (1 - b1), g1 = b0 / ((1 - b1) * (1 - b1));
            sinfSig = Math.Sqrt(Math.Max(0, g0 * g0 * c00 + 2 * g0 * g1 * c01 + g1 * g1 * c11));
            if (anchor?.S is { } sn)
            {
                remaining = sinf - sn;
                ratio = Math.Abs(sinf.Value) > 1e-12 ? sn / sinf : null;
                if (remaining < 0) w.Add(new(ForecastCodes.RemainingNegative, Lx.T($"Lún đo được ({sn:0.##} mm) đã vượt S∞ ước tính ({sinf:0.##} mm): mô hình không phù hợp với số liệu gần nhất – không tự sửa về 0.",
                    $"The measured settlement ({sn:0.##} mm) exceeds the estimated S∞ ({sinf:0.##} mm): the model does not fit the latest data – not clamped to 0.")));
            }
        }
        return new AsaokaFit(status, w, p, ta, tb, nodes, pairs, nodes.Count(x => x.Resampled), b0, b1, c00, c01, c11, sigma, r2, dw, lag1, lo, hi, sinf, sinfSig,
            anchor?.K, anchor?.T, anchor?.S, remaining, ratio);
    }

    /// <summary>Ŝ(t) = S∞ + β1^k·(S_n − S∞), k = (t − t_n)/Δt ≥ 0 (G1-DOT1/01 §3.5).</summary>
    public static double Predict(AsaokaFit f, DateTimeOffset t)
    {
        if (!f.Identified || f.Tn is null || f.Sn is null) throw new ForecastException(ForecastCodes.UnstableBeta, Lx.T("Mô hình chưa nhận dạng được – không dự báo.", "The model is not identified – no forecast."));
        var k = Math.Max(0, (t - f.Tn.Value).TotalDays / f.Params.StepDays);
        return f.SInf!.Value + Math.Pow(f.Beta1!.Value, k) * (f.Sn.Value - f.SInf.Value);
    }

    /// <summary>Thời điểm mô hình đạt tỷ lệ p·S∞ (chỉ khi S_n &lt; p·S∞); null nếu không áp dụng. Nhãn: "theo mô hình".</summary>
    public static DateTimeOffset? TimeToRatio(AsaokaFit f, double p)
    {
        if (!f.Identified || f.Sn is not { } sn || f.Tn is not { } tn || !(p > 0 && p < 1)) return null;
        var sinf = f.SInf!.Value;
        if (!(sinf > 0) || sn >= p * sinf || sinf - sn <= 0) return null;
        var k = Math.Log((1 - p) * sinf / (sinf - sn)) / Math.Log(f.Beta1!.Value);
        return k is >= 0 and < 1e6 ? tn.AddDays(k * f.Params.StepDays) : null;
    }

    /// <summary>
    /// Khoảng dự báo Monte Carlo cho các bước k = 1..H: (β0, β1) ~ N(β̂, C) và phần dư lấy mẫu lại theo khối độ dài ⌈n^(1/3)⌉,
    /// truy hồi từ S_n. Hạt giống cố định → tái lập. Trả null nếu mô hình chưa nhận dạng.
    /// </summary>
    public static IReadOnlyList<IntervalStep>? Intervals(AsaokaFit f, int horizonSteps, int seed, int draws = 2000)
    {
        if (!f.Identified || f.Sn is not { } sn || f.Pairs.Count < 3 || horizonSteps < 1) return null;
        var res = f.Pairs.Select(q => q.Residual).ToArray();
        var n = res.Length; var blk = Math.Max(1, (int)Math.Ceiling(Math.Cbrt(n)));
        // Cholesky 2×2 của C
        var l00 = Math.Sqrt(Math.Max(0, f.Cov00!.Value)); var l10 = l00 > 0 ? f.Cov01!.Value / l00 : 0; var l11 = Math.Sqrt(Math.Max(0, f.Cov11!.Value - l10 * l10));
        var rnd = new Random(seed);
        var sims = new double[horizonSteps][];
        for (var k = 0; k < horizonSteps; k++) sims[k] = new double[draws];
        var e = new double[horizonSteps];
        for (var d = 0; d < draws; d++)
        {
            double z0 = Gauss(rnd), z1 = Gauss(rnd);
            double b0 = f.Beta0!.Value + l00 * z0, b1 = f.Beta1!.Value + l10 * z0 + l11 * z1;
            for (var k = 0; k < horizonSteps;)
            {
                var st = rnd.Next(n);
                for (var j = 0; j < blk && k < horizonSteps; j++, k++) e[k] = res[(st + j) % n];
            }
            var s = sn;
            for (var k = 0; k < horizonSteps; k++) { s = b0 + b1 * s + e[k]; sims[k][d] = s; }
        }
        var outp = new List<IntervalStep>();
        for (var k = 0; k < horizonSteps; k++)
        {
            var v = sims[k]; Array.Sort(v);
            outp.Add(new IntervalStep(k + 1, Q(v, 0.05), Q(v, 0.95), Q(v, 0.025), Q(v, 0.975)));
        }
        return outp;
    }

    /// <summary>
    /// Kiểm định cuốn chiếu theo thời gian (G1-DOT1/01 §3.8): ở mỗi gốc m (nút thật), hiệu chỉnh trên các cặp ≤ m, dự báo h = 1..H nút sau
    /// và so với số đo THẬT chưa dùng; so với mô hình "giữ giá trị gần nhất"; đếm độ phủ khoảng 90/95 %. Không rò rỉ dữ liệu tương lai.
    /// </summary>
    public static AsaokaValidation Validate(IReadOnlyList<ObsPoint> series, DateTimeOffset ta, DateTimeOffset tb, AsaokaParams p, int maxH, int seed, int drawsPerOrigin = 400)
    {
        var (nodes, warn) = Grid(series, ta, tb, p);
        var errs = new Dictionary<int, List<(double E, double Eb, bool? In90, bool? In95)>>();
        var path = new List<SInfAt>();
        int origins = 0, skipped = 0;
        foreach (var o in nodes.Where(x => x.S is not null && !x.Resampled))
        {
            var future = nodes.Where(x => x.K > o.K && x.K <= o.K + maxH && x.S is not null && !x.Resampled).ToList();
            if (future.Count == 0) continue;
            var f = FitNodes(nodes, [.. warn], ta, tb, p, o.K);
            if (f.Pairs.Count < p.MinPairs) continue; // chưa đủ cặp tại gốc này – không phải gốc kiểm định
            origins++;
            if (!f.Identified) { skipped++; continue; }
            path.Add(new SInfAt(o.T, f.SInf!.Value));
            var iv = Intervals(f, maxH, unchecked(seed * 31 + o.K), drawsPerOrigin);
            foreach (var x in future)
            {
                var h = x.K - o.K;
                var pred = f.SInf!.Value + Math.Pow(f.Beta1!.Value, h) * (o.S!.Value - f.SInf.Value);
                bool? in90 = null, in95 = null;
                if (iv is not null) { var q = iv[h - 1]; in90 = x.S >= q.Q05 && x.S <= q.Q95; in95 = x.S >= q.Q025 && x.S <= q.Q975; }
                if (!errs.TryGetValue(h, out var l)) errs[h] = l = [];
                l.Add((pred - x.S!.Value, o.S.Value - x.S.Value, in90, in95));
            }
        }
        var byH = errs.OrderBy(k => k.Key).Select(k =>
        {
            var l = k.Value;
            return new HorizonMetric(k.Key, l.Count, l.Average(z => Math.Abs(z.E)), Math.Sqrt(l.Average(z => z.E * z.E)), l.Average(z => z.E),
                l.Average(z => Math.Abs(z.Eb)), Math.Sqrt(l.Average(z => z.Eb * z.Eb)),
                l.All(z => z.In90 is not null) ? l.Count(z => z.In90 == true) : null, l.All(z => z.In95 is not null) ? l.Count(z => z.In95 == true) : null);
        }).ToList();
        var all = errs.Values.SelectMany(v => v).ToList();
        double? cov90 = all.Count > 0 && all.All(z => z.In90 is not null) ? all.Count(z => z.In90 == true) / (double)all.Count : null;
        double? cov95 = all.Count > 0 && all.All(z => z.In95 is not null) ? all.Count(z => z.In95 == true) / (double)all.Count : null;
        var sp = path.Select(z => z.SInf).ToList();
        double? sstd = sp.Count > 1 ? Math.Sqrt(sp.Sum(v => (v - sp.Average()) * (v - sp.Average())) / (sp.Count - 1)) : null;
        return new AsaokaValidation(origins, skipped, byH,
            all.Count > 0 ? all.Average(z => Math.Abs(z.E)) : null, all.Count > 0 ? Math.Sqrt(all.Average(z => z.E * z.E)) : null, all.Count > 0 ? all.Average(z => z.E) : null,
            all.Count > 0 ? Math.Sqrt(all.Average(z => z.Eb * z.Eb)) : null, all.Count, cov90, cov95, path,
            sp.Count > 0 ? sp.Min() : null, sp.Count > 0 ? sp.Max() : null, sstd, byH.Count > 0 ? byH.Max(h => h.H) : 0);
    }

    /// <summary>
    /// Đánh giá theo tiêu chí kỹ sư (QĐ-G1-06). Không có tiêu chí → luôn MODEL_UNVALIDATED (không tự đặt ngưỡng).
    /// Trả trạng thái và lý do không đạt.
    /// </summary>
    public static (string Status, IReadOnlyList<string> Reasons) Accept(AsaokaFit fit, AsaokaValidation v, AcceptanceCriteria? c)
    {
        if (!fit.Identified) return (fit.Status, [Lx.T("Mô hình chưa nhận dạng được.", "The model is not identified.")]);
        if (c is null) return (ForecastStatus.ModelUnvalidated, [Lx.T("Chưa có tiêu chí chấp nhận do kỹ sư nhập.", "No engineer acceptance criteria have been entered.")]);
        var r = new List<string>();
        if (v.Samples < Math.Max(1, c.MinSamples)) r.Add(Lx.T($"Số mẫu ngoài mẫu {v.Samples} < {Math.Max(1, c.MinSamples)}.", $"Out-of-sample count {v.Samples} < {Math.Max(1, c.MinSamples)}."));
        if (c.MaxMaeMm is { } mae && !(v.Mae <= mae)) r.Add(Lx.T($"MAE {v.Mae:0.##} mm > {mae:0.##} mm.", $"MAE {v.Mae:0.##} mm > {mae:0.##} mm."));
        if (c.MaxRmseMm is { } rm && !(v.Rmse <= rm)) r.Add(Lx.T($"RMSE {v.Rmse:0.##} mm > {rm:0.##} mm.", $"RMSE {v.Rmse:0.##} mm > {rm:0.##} mm."));
        if (c.MinCoverage90 is { } c9 && !(v.Coverage90 >= c9)) r.Add(Lx.T($"Độ phủ 90 % = {v.Coverage90:P0} < {c9:P0}.", $"90 % coverage = {v.Coverage90:P0} < {c9:P0}."));
        if (c.MinCoverage95 is { } c95 && !(v.Coverage95 >= c95)) r.Add(Lx.T($"Độ phủ 95 % = {v.Coverage95:P0} < {c95:P0}.", $"95 % coverage = {v.Coverage95:P0} < {c95:P0}."));
        if (c.MustBeatBaseline && !(v.Rmse < v.BaselineRmse)) r.Add(Lx.T("Không tốt hơn mô hình đối chứng \"giữ giá trị gần nhất\".", "Not better than the \"last value\" baseline."));
        return (r.Count == 0 ? ForecastStatus.ModelValid : ForecastStatus.ModelUnvalidated, r);
    }

    private static void Check(AsaokaParams p)
    {
        if (!(p.StepDays > 0) || !double.IsFinite(p.StepDays)) throw new ForecastException(ForecastCodes.StepInvalid, Lx.T("Bước thời gian Δt phải dương.", "The time step Δt must be positive."));
        if (!(p.Tau >= 0) || p.Tau >= p.StepDays / 2) throw new ForecastException(ForecastCodes.StepInvalid, Lx.T("Dung sai ghép τ phải nhỏ hơn Δt/2.", "The matching tolerance τ must be less than Δt/2."));
        if (p.MinPairs < 3) throw new ForecastException(ForecastCodes.StepInvalid, Lx.T("Số cặp tối thiểu phải ≥ 3.", "The minimum number of pairs must be ≥ 3."));
        if (!(p.Alpha > 0 && p.Alpha < 0.5)) throw new ForecastException(ForecastCodes.StepInvalid, Lx.T("α phải trong (0; 0,5).", "α must be in (0; 0.5)."));
    }

    private static double Gauss(Random r)
    {
        var u1 = 1.0 - r.NextDouble(); var u2 = r.NextDouble();
        return Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
    }

    private static double Q(double[] sorted, double p)
    {
        var h = (sorted.Length - 1) * p; var lo = (int)Math.Floor(h); var hi = Math.Min(sorted.Length - 1, lo + 1);
        return sorted[lo] + (h - lo) * (sorted[hi] - sorted[lo]);
    }
}
