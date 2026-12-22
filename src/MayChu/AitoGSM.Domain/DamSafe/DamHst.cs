using AitoGSM.Domain.Forecast;
using AitoGSM.Domain.Tools;

namespace AitoGSM.Domain.DamSafe;

/// <summary>
/// M01 – CHUYỂN VỊ ĐẬP HST chính thức (R07.1). Lõi HstCore HST-2 (dùng chung, QĐ Q5). Quy trình:
/// 1) dữ liệu: chỉ đoạn SAU lần đổi mốc / thay cảm biến gần nhất (không nối xuyên điểm gãy – T05); thiếu mực nước đồng bộ → không kết luận thủy tĩnh (T06);
/// 2) ứng viên tối thiểu R07.1 §3: p ∈ {1, 2, 3} × m ∈ {0, 1, 2} × thời gian {tuyến tính, tuyến tính + log}; chưa đủ 1 năm → chỉ m = 0 (mô hình TẠM THỜI);
///    đoạn khớp đầu tiên của kiểm định cuốn chiếu ≥ 1 năm khi số liệu cho phép (mùa cần một chu kỳ);
/// 3) mỗi ứng viên: kiểm định cuốn chiếu (ModelValidation.Rolling) – CHỌN theo RMSE ngoài mẫu, ưu tiên mô hình ĐƠN GIẢN hơn khi kém không quá 5 %;
///    phải tốt hơn đối chứng "giữ giá trị gần nhất"; không chọn theo R² (T10); kiểm tra hạng, số điều kiện, VIF (T08);
/// 4) tách H/S/T, phần dư, khoảng dự báo theo q90 ngoài mẫu; phần dư ngoài khoảng → CẦN XÁC MINH (T15), không tự sinh cấp cảnh báo;
/// 5) dự báo CÓ ĐIỀU KIỆN theo kịch bản mực nước khai báo; mực nước ngoài miền huấn luyện → OUT_OF_DOMAIN (T11).
/// </summary>
public static class DamHst
{
    public sealed record Candidate(int HDegree, int Harmonics, bool TimeLog, double? Rmse, double? Mae, double? BaselineRmse, double? Coverage90, double? Q90,
        double Condition, double MaxVif, int Params, string? Rejected);

    public sealed record Point(DateTimeOffset T, double Observed, double Predicted, double Hydro, double Season, double Time, double Residual, double Lower, double Upper, bool Flag);

    public sealed record Result(
        string Status, string? Reason, string AlgorithmVersion,
        Candidate? Selected, IReadOnlyList<Candidate> Candidates, IReadOnlyList<(string Name, double Value)> Coefficients,
        double HMin, double HMax, DateTimeOffset? From, DateTimeOffset? To, int N,
        IReadOnlyList<Point> Points, double Sigma, double? DurbinWatson, double? TrendPerYear,
        IReadOnlyList<string> Warnings)
    {
        /// <summary>Thời hạn (ngày) mà q90 của <see cref="Candidate.Q90"/> đã được hiệu chỉnh ngoài mẫu – dự báo xa hơn phải nới khoảng (TL-11).</summary>
        public double ValidationHorizonDays { get; init; } = 60;
    }

    public sealed record ForecastPoint(DateTimeOffset T, double H, double Value, double Lower, double Upper, string Status);

    /// <param name="segmentStart">Thời điểm đổi mốc / thay cảm biến gần nhất (null = không có): chỉ dùng số liệu từ thời điểm này.</param>
    public static Result Analyze(IReadOnlyList<ObsPoint> displacement, IReadOnlyList<ObsPoint> level, DateTimeOffset? segmentStart, double toleranceDays = 1,
        double validationHorizonDays = 60)
    {
        var warn = new List<string>();
        var y = Align.Clean(displacement.Where(p => segmentStart is null || p.T >= segmentStart));
        if (segmentStart is not null && displacement.Any(p => p.T < segmentStart))
            warn.Add(Lx.T($"Đã bỏ số liệu trước {segmentStart:dd/MM/yyyy} (đổi mốc / thay cảm biến) – không nối chuỗi xuyên điểm gián đoạn (R07.1 T05).", $"Data before {segmentStart:yyyy-MM-dd} dropped (re-zeroing / sensor replacement) – series not joined across the break (R07.1 T05)."));
        var h = Align.Clean(level);
        if (h.Count == 0) return Fail(ResultStatus.InsufficientData, Lx.T("Thiếu chuỗi mực nước hồ đồng bộ – không tách thành phần thủy tĩnh (R07.1 T06).", "No synchronous reservoir level series – the hydrostatic component cannot be separated (R07.1 T06)."), warn);
        var rows = new List<HstCore.Obs>(); var dropped = 0;
        foreach (var p in y) { var hv = Align.Nearest(h, p.T, toleranceDays); if (hv is null) { dropped++; continue; } rows.Add(new(p.T, hv.Value, p.V!.Value)); }
        if (dropped > 0) warn.Add(Lx.T($"{dropped} lần đo không có mực nước đồng thời (± {toleranceDays} ngày) – không dùng.", $"{dropped} readings have no simultaneous level (± {toleranceDays} days) – not used."));
        if (rows.Count < 20) return Fail(ResultStatus.InsufficientData, Lx.T($"Cần ≥ 20 lần đo có mực nước đồng thời; có {rows.Count}.", $"At least 20 readings with a simultaneous level are needed; got {rows.Count}."), warn);
        var span = (rows[^1].T - rows[0].T).TotalDays / 365.2425;
        var provisional = span < 1;
        if (provisional) warn.Add(Lx.T($"Số liệu dài {span * 12:0.#} tháng < 1 năm: chỉ mô hình TẠM THỜI không có thành phần mùa (R07.1 §4).", $"Record of {span * 12:0.#} months < 1 year: PROVISIONAL model only, without seasonal terms (R07.1 §4)."));
        var data = new SeriesSet([.. rows.Select(r => new ObsPoint(r.T, r.Y))], new Dictionary<string, IReadOnlyList<ObsPoint>> { [Hydrostatic.H] = h }, toleranceDays);
        var cands = new List<(Candidate C, HstCore.Spec S)>();
        foreach (var p in new[] { 1, 2, 3 })
            foreach (var m in provisional ? new[] { 0 } : [0, 1, 2]) // m = 0 luôn có làm phương án dự phòng
                foreach (var lg in new[] { false, true })
                {
                    var spec = new HstCore.Spec(p, m, true, lg);
                    HstCore.Fit fit;
                    try { fit = HstCore.Solve(spec, rows); }
                    catch (Exception ex) when (ex is ForecastException or ToolException) { cands.Add((new(p, m, lg, null, null, null, null, null, double.NaN, double.NaN, 0, ex.Message), spec)); continue; }
                    var vif = MaxVif(fit);
                    var cond = fit.Ls.ConditionEstimate;
                    string? rej = cond > 1e8 ? Lx.T("Ma trận gần suy biến (số điều kiện > 1e8)", "Near-singular matrix (condition number > 1e8)") : vif > 1000 ? Lx.T($"Đa cộng tuyến nặng (VIF max {vif:0})", $"Severe multicollinearity (max VIF {vif:0})") : null;
                    // đoạn khớp đầu tiên ≥ 1 năm khi có thể (thành phần mùa cần đủ một chu kỳ) – chuỗi ngắn thì gốc kiểm định dồn về cuối
                    var frac = Math.Clamp(366.0 / Math.Max(1, (rows[^1].T - rows[0].T).TotalDays), 0.6, 0.95);
                    var v = ModelValidation.Rolling(Hydrostatic.Fitter(Hydrostatic.Hst, new Hydrostatic.Options(p, m, true, lg)), data, validationHorizonDays, minTrainFraction: frac);
                    var q90 = v.Buckets.Where(b => b.Q90 is not null).Select(b => b.Q90!.Value).DefaultIfEmpty(double.NaN).Max();
                    if (rej is null && v.Rmse is null) rej = Lx.T("Không kiểm định được ngoài mẫu", "Out-of-sample validation not possible");
                    cands.Add((new(p, m, lg, v.Rmse, v.Mae, v.BaselineRmse, v.Coverage90, double.IsFinite(q90) ? q90 : null, cond, vif, fit.Terms.Count, rej), spec));
                }
        var ok = cands.Where(c => c.C.Rejected is null && c.C.Rmse is not null).ToList();
        if (ok.Count == 0) return Fail(ResultStatus.ModelInvalid, Lx.T("Không ứng viên HST nào đạt điều kiện hạng / kiểm định – không phê duyệt tự động (R07.1 T08).", "No HST candidate passes the rank / validation checks – no automatic approval (R07.1 T08)."), warn, [.. cands.Select(c => c.C)]);
        var best = ok.Min(c => c.C.Rmse!.Value);
        // đơn giản nhất trong phạm vi 5 % RMSE tốt nhất (R07.1 §3)
        var chosen = ok.Where(c => c.C.Rmse <= best * 1.05).OrderBy(c => c.C.Params).ThenBy(c => c.C.Rmse).First();
        var beatsBaseline = chosen.C.Rmse < chosen.C.BaselineRmse;
        if (!beatsBaseline) warn.Add(Lx.T("Mô hình được chọn KHÔNG tốt hơn đối chứng \"giữ giá trị gần nhất\" – chỉ dùng tham khảo (REVIEW_REQUIRED).", "The selected model is NOT better than the \"keep the last value\" baseline – reference only (REVIEW_REQUIRED)."));
        var core = HstCore.Solve(chosen.S, rows);
        var sigma = core.Sigma;
        // TT3 (R04): khoảng dự phòng tính tự tương quan AR(1) của phần dư (n hiệu dụng + Student-t), không còn ±1,645σ giả định độc lập
        var band = ResidualBand.Of([.. rows.Select((r, i) => r.Y - core.Fitted[i])], core.Terms.Count);
        var q = chosen.C.Q90 ?? band.Q;
        if (chosen.C.Q90 is null) warn.Add(Lx.T($"Khoảng dự báo chưa hiệu chỉnh ngoài mẫu – dùng phần dư có hiệu chỉnh tự tương quan (ρ = {band.Rho:0.00}, n hiệu dụng {band.EffectiveN:0}) – T12.",
            $"Band not calibrated out of sample – using residuals corrected for autocorrelation (ρ = {band.Rho:0.00}, effective n {band.EffectiveN:0}) – T12."));
        var pts = new List<Point>(); double dwN = 0, dwD = 0; double? prev = null;
        for (var i = 0; i < rows.Count; i++)
        {
            var x = core.Row(rows[i].T, rows[i].H);
            double hy = 0, se = 0, ti = 0, c0 = 0;
            for (var j = 0; j < x.Length; j++)
            {
                var v = x[j] * core.Ls.X[j];
                switch (core.Terms[j].GroupCode) { case "H": hy += v; break; case "S": se += v; break; case "T": ti += v; break; default: c0 += v; break; }
            }
            var pred = core.Fitted[i]; var r = rows[i].Y - pred;
            pts.Add(new(rows[i].T, rows[i].Y, pred, hy, se, ti, r, pred - q, pred + q, Math.Abs(r) > q));
            dwD += r * r; if (prev is { } pr) dwN += (r - pr) * (r - pr); prev = r;
        }
        var dw = dwD > 0 ? dwN / dwD : (double?)null;
        if (dw < 1.2) warn.Add(Lx.T($"Durbin–Watson = {dw:0.00}: phần dư tự tương quan – sai số chuẩn có thể bị đánh giá thấp.", $"Durbin–Watson = {dw:0.00}: autocorrelated residuals – standard errors may be underestimated."));
        // xu thế thời gian hiện tại (đơn vị/năm)
        var tEnd = (rows[^1].T - rows[0].T).TotalDays / HstCore.TauRef; double trend = 0; var idx = core.Terms.Count;
        if (chosen.S.TimeLog) { idx--; trend += core.Ls.X[idx] / (1 + tEnd); }
        if (chosen.S.TimeLinear) { idx--; trend += core.Ls.X[idx]; }
        trend *= HstCore.Year / HstCore.TauRef;
        var flagged = pts.Count(p => p.Flag);
        if (flagged > 0) warn.Add(Lx.T($"{flagged} lần đo nằm ngoài khoảng dự kiến – CẦN XÁC MINH (thiết bị / sự kiện vận hành / điểm lân cận), không tự kết luận mất an toàn (R07.1 T15).", $"{flagged} readings fall outside the expected band – VERIFY (instrument / operating event / nearby points); no automatic unsafe conclusion (R07.1 T15)."));
        var coef = core.Terms.Select((t, j) => (t.Name, core.Ls.X[j])).ToList();
        // TT3 (R04): DW < 1,0 – phần dư tự tương quan mạnh → không phê duyệt tự động
        // (phần dư chỉ là sai số làm tròn – khớp hoàn hảo – thì DW vô nghĩa, không xét)
        var scale = Math.Max(1, rows.Max(r => Math.Abs(r.Y)));
        var dwReject = sigma > 1e-9 * scale && ResidualBand.RejectsAutomaticApproval(dw);
        if (dwReject) warn.Add(Lx.T($"Durbin–Watson = {dw:0.00} < {ResidualBand.DwRejectBelow:0.0}: mô hình thiếu thành phần – KHÔNG phê duyệt tự động, cần kỹ sư xem xét.",
            $"Durbin–Watson = {dw:0.00} < {ResidualBand.DwRejectBelow:0.0}: model is missing components – NO automatic approval, engineer review required."));
        var status = dwReject ? ResultStatus.ReviewRequired : provisional ? ResultStatus.Provisional : beatsBaseline ? ResultStatus.Valid : ResultStatus.ReviewRequired;
        return new(status, null, HstCore.Version, chosen.C, [.. cands.Select(c => c.C)], coef, core.HMin, core.HMax, rows[0].T, rows[^1].T, rows.Count, pts, sigma, dw, trend, warn)
            { ValidationHorizonDays = validationHorizonDays };
    }

    /// <summary>
    /// Dự báo có điều kiện theo kịch bản mực nước (nguồn do người dùng khai báo). H ngoài [Hmin, Hmax] huấn luyện → OUT_OF_DOMAIN (T11).
    /// TL-11 – khoảng dự báo RỘNG DẦN theo thời hạn: q = q_cal · √max(1, G(d)·max(1, V(t, H)/V(t, H_cuối))), G(d) = bao trên của V(τ, H_cuối)/V_cal với τ ≤ d, trong đó
    /// V(x) = 1 + c·xᵀQxx·x (đơn vị σ²: phương sai phần dư dừng + bất định tham số của trung bình dự báo),
    /// c = (1 + ρ)/(1 − ρ) – hệ số phóng đại phương sai tham số khi phần dư tự tương quan AR(1) (cùng ρ với n hiệu dụng của TT3);
    /// q_cal = q90 hiệu chỉnh ngoài mẫu ở thời hạn ≤ <see cref="Result.ValidationHorizonDays"/> (không có → khoảng phần dư AR(1) của TT3),
    /// V_cal = V tại (lần đo cuối + thời hạn hiệu chỉnh, mực nước cuối). Dự báo không cộng thêm phần dư cuối (ρᵏ·e_n) nên phương sai
    /// phần dư AR(1) đã ở mức dừng σ²; phần tăng theo thời hạn đến từ ngoại suy xu thế / mực nước (xᵀQxx·x).
    /// Khoảng không bao giờ hẹp hơn q_cal.
    /// </summary>
    public static IReadOnlyList<ForecastPoint> Forecast(Result r, IReadOnlyList<ObsPoint> displacement, IReadOnlyList<ObsPoint> level, DateTimeOffset? segmentStart,
        IReadOnlyList<(DateTimeOffset T, double H)> scenario)
    {
        if (r.Selected is null || r.From is null) return [];
        var y = Align.Clean(displacement.Where(p => segmentStart is null || p.T >= segmentStart)); var h = Align.Clean(level);
        var rows = y.Select(p => (p, Align.Nearest(h, p.T, 1))).Where(x => x.Item2 is not null).Select(x => new HstCore.Obs(x.p.T, x.Item2!.Value, x.p.V!.Value)).ToList();
        var core = HstCore.Solve(new HstCore.Spec(r.Selected.HDegree, r.Selected.Harmonics, true, r.Selected.TimeLog), rows);
        var band = ResidualBand.Of([.. rows.Select((o, i) => o.Y - core.Fitted[i])], core.Terms.Count);
        var q = r.Selected.Q90 ?? band.Q;
        var c = (1 + band.Rho) / (1 - band.Rho);
        double V(double[] x) => 1 + c * Quad(core.Ls.Qxx, x);
        var last = core.Rows[^1];
        var vCal = V(core.Row(last.T.AddDays(r.ValidationHorizonDays), last.H));
        // G(d) = max_{h_cal ≤ τ ≤ d} V(τ, H_cuối)/V_cal theo lưới ngày: đòn bẩy dao động theo pha mùa, lấy bao trên để khoảng không hẹp lại khi thời hạn tăng
        var maxDays = scenario.Count == 0 ? 0 : (int)Math.Ceiling(Math.Max(0, scenario.Max(s => (s.T - last.T).TotalDays)));
        var g = new double[maxDays + 1]; var run = 1.0;
        for (var d = 0; d <= maxDays; d++)
        {
            if (d >= r.ValidationHorizonDays) run = Math.Max(run, V(core.Row(last.T.AddDays(d), last.H)) / vCal);
            g[d] = run;
        }
        return [.. scenario.Select(s =>
        {
            var x = core.Row(s.T, s.H); double v = 0; for (var j = 0; j < x.Length; j++) v += x[j] * core.Ls.X[j];
            var d = Math.Clamp((int)Math.Ceiling((s.T - last.T).TotalDays), 0, maxDays);
            // ngoại suy mực nước khác H cuối: thêm tỉ số đòn bẩy (≥ 1) tại cùng thời điểm
            var hRatio = Math.Max(1, V(x) / V(core.Row(s.T, last.H)));
            var qq = q * Math.Sqrt(Math.Max(1, g[d] * hRatio));
            var st = s.H < core.HMin - 1e-9 || s.H > core.HMax + 1e-9 ? ResultStatus.OutOfDomain : r.Status == ResultStatus.Valid ? ResultStatus.Valid : ResultStatus.Provisional;
            return new ForecastPoint(s.T, s.H, v, v - qq, v + qq, st);
        })];
    }

    private static double Quad(double[,] q, double[] x)
    {
        double s = 0;
        for (var i = 0; i < x.Length; i++) for (var j = 0; j < x.Length; j++) s += x[i] * q[i, j] * x[j];
        return Math.Max(0, s);
    }

    private static double MaxVif(HstCore.Fit fit)
    {
        var rows = fit.Rows; var p = fit.Terms.Count; if (p <= 2) return 1;
        var x = rows.Select(r => fit.Row(r.T, r.H, r.Tc)).ToList();
        var worst = 1.0;
        for (var j = 1; j < p; j++)
        {
            var a = new double[x.Count, p - 1]; var l = new double[x.Count];
            for (var i = 0; i < x.Count; i++) { var c = 0; for (var k = 0; k < p; k++) { if (k == j) continue; a[i, c++] = x[i][k]; } l[i] = x[i][j]; }
            try
            {
                var ls = LinAlg.LeastSquares(a, l);
                double mean = l.Average(), sst = l.Sum(v => (v - mean) * (v - mean)), sse = 0;
                for (var i = 0; i < x.Count; i++) { double f = 0; for (var k = 0; k < p - 1; k++) f += a[i, k] * ls.X[k]; sse += (l[i] - f) * (l[i] - f); }
                var r2 = sst > 0 ? 1 - sse / sst : 1;
                worst = Math.Max(worst, r2 >= 1 - 1e-12 ? 1e12 : 1 / (1 - r2));
            }
            catch (Exception) { worst = 1e12; }
        }
        return worst;
    }

    private static Result Fail(string status, string reason, List<string> warn, IReadOnlyList<Candidate>? c = null) =>
        new(status, reason, HstCore.Version, null, c ?? [], [], double.NaN, double.NaN, null, null, 0, [], double.NaN, null, null, warn);
}
