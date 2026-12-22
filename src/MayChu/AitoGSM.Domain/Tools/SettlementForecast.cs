namespace AitoGSM.Domain.Tools;

/// <summary>Một lần đo lún: ngày, độ lún S (mm, dương = lún xuống).</summary>
public sealed record SettleRow(DateOnly Date, double S);

/// <summary>
/// Start: ngày bắt đầu cố kết (kết thúc gia tải) – mặc định lần đo đầu. DrainageM: chiều dài đường thấm H_dr (m) – cần cho Cv và Terzaghi.
/// AsaokaStepDays: bước thời gian Δt của Asaoka, ngày, cho phép số thực (0 = tự chọn theo gợi ý, không làm tròn về số nguyên – QM-03).
/// </summary>
/// <remarks>
/// Asaoka R02 (QĐ Q-04, 28/11/2026 – dùng chung lõi <see cref="AitoGSM.Domain.Forecast.Asaoka"/>): AsaokaFrom = đầu cửa sổ Asaoka
/// (giai đoạn giữ tải; trống = giữa chuỗi số liệu – giai đoạn cuối cố kết); AsaokaResample = cho phép nội suy tại nút thiếu (có cờ).
/// </remarks>
public sealed record SettleOptions(DateOnly? Start = null, double? DrainageM = null, double AsaokaStepDays = 0, DateOnly? AsaokaFrom = null, bool AsaokaResample = false);

public sealed record SettlePoint(DateOnly Date, double S);
public sealed record XY(double X, double Y);
public sealed record SettleMethod(string Method, bool Ok, double? Ultimate, double? DegreeNow, double? CvM2PerYear, DateOnly? T90, double? R2, double? RmseMm,
    string Detail, IReadOnlyList<SettlePoint> Curve)
{
    /// <summary>HYPERBOLIC · ASAOKA · TERZAGHI – giao diện/kiểm thử dựa vào mã, Method chỉ để hiển thị theo ngôn ngữ.</summary>
    public string Code { get; init; } = "";
}
public sealed record SettleResult(DateOnly Start, double S0, DateOnly Last, double SLast, int Used, IReadOnlyList<SettleMethod> Methods,
    double? UltimateMean, double? SpreadPct, IReadOnlyList<XY> AsaokaPairs, double? AsaokaB0, double? AsaokaB1, double AsaokaStep, IReadOnlyList<string> Notes)
{
    /// <summary>Asaoka R02: đầu cửa sổ, số nút nội suy (0 = chỉ cặp đo thật), cận khoảng tin cậy 95 % của β1, mã cảnh báo.</summary>
    public DateOnly? AsaokaFrom { get; init; }
    public int AsaokaResampled { get; init; }
    public double? AsaokaB1Lo { get; init; }
    public double? AsaokaB1Hi { get; init; }
    public IReadOnlyList<string> AsaokaCodes { get; init; } = [];
    // ---- báo cáo khoa học (30/11/2026): hệ số, bảng tính, mốc dự báo, thời điểm đạt U
    /// <summary>Hyperbol t/ΔS = α + β·t: α (ngày/mm), β (1/mm), R² của đường thẳng hóa, điểm (t, t/ΔS).</summary>
    public double? HyperAlpha { get; init; }
    public double? HyperBeta { get; init; }
    public double? HyperR2Lin { get; init; }
    public IReadOnlyList<XY> HyperPoints { get; init; } = [];
    public double? AsaokaSInfSigma { get; init; }
    public double? AsaokaR2 { get; init; }
    public double? AsaokaSigma { get; init; }
    public double? AsaokaDurbinWatson { get; init; }
    public IReadOnlyList<AsaokaRow> AsaokaRows { get; init; } = [];
    public double? TerzCv { get; init; }
    public double? TerzAmplitude { get; init; }
    public double? DrainageM { get; init; }
    public IReadOnlyList<SettleCalcRow> Table { get; init; } = [];
    public IReadOnlyList<SettleMilestone> Milestones { get; init; } = [];
    public IReadOnlyList<SettleTimeToU> TimeToU { get; init; } = [];
}

/// <summary>Bảng tính theo từng lần đo: t kể từ bắt đầu cố kết, ΔS = S − S₀, t/ΔS, độ lún và độ cố kết theo Hyperbol / Terzaghi.</summary>
public sealed record SettleCalcRow(DateOnly Date, double T, double S, double DS, double? TOverDs, double? SHyp, double? UHyp, double? STerz, double? UTerz);
/// <summary>Cặp Asaoka: k, ngày S(k−1), ngày S(k), S(k−1), S(k), S(k) tính, phần dư, nút nội suy.</summary>
public sealed record AsaokaRow(int K, DateOnly DPrev, DateOnly D, double SPrev, double S, double Fit, double Residual, bool Resampled);
/// <summary>Dự báo tại mốc: độ lún và độ cố kết (Hyperbol, Terzaghi) / tỷ lệ S/S∞ (Asaoka).</summary>
public sealed record SettleMilestone(string Label, DateOnly Date, double T, double? SHyp, double? UHyp, double? SAsa, double? RAsa, double? STerz, double? UTerz);
/// <summary>Thời điểm đạt mức U (Hyperbol, Terzaghi) / tỷ lệ (Asaoka); null = không áp dụng / đã vượt / quá 100 năm.</summary>
public sealed record SettleTimeToU(double U, DateOnly? Hyp, DateOnly? Asa, DateOnly? Terz);

/// <summary>
/// Dự báo lún cố kết từ số liệu quan trắc: Hyperbol (Tan &amp; cs.), Asaoka (1978) và khớp lời giải cố kết một chiều Terzaghi
/// (2 tham số S_cuối, Cv – dò Cv theo thang log + chia vàng, S_cuối giải đúng ở mỗi bước). So sánh độ lún cuối cùng giữa các phương pháp,
/// độ cố kết hiện tại U = (S − S₀)/(S_cuối − S₀), thời điểm đạt U = 90 % (Tv = 0,848).
/// </summary>
public static class SettlementForecast
{
    public static SettleResult Forecast(IReadOnlyList<SettleRow> input, SettleOptions o)
    {
        var rows = input.Where(r => double.IsFinite(r.S)).OrderBy(r => r.Date).ToList();
        var dup = rows.GroupBy(r => r.Date).FirstOrDefault(g => g.Count() > 1);
        if (dup is not null) throw new ToolException(Lx.T($"Ngày {dup.Key:dd/MM/yyyy} có nhiều hơn một lần đo.", $"{dup.Key:yyyy-MM-dd} has more than one reading."));
        if (rows.Count < 6) throw new ToolException(Lx.T($"Cần ít nhất 6 lần đo lún; hiện có {rows.Count}.", $"At least 6 settlement readings are needed; got {rows.Count}."));
        var start = o.Start ?? rows[0].Date;
        if (start < rows[0].Date || start >= rows[^1].Date) throw new ToolException(Lx.T("Ngày bắt đầu cố kết phải nằm trong khoảng số liệu.", "The consolidation start date must lie within the data range."));
        if (o.DrainageM is { } hd && !(hd > 0)) throw new ToolException(Lx.T("Chiều dài đường thấm phải dương.", "The drainage path length must be positive."));
        var s0 = Interp(rows, start);
        var used = rows.Where(r => r.Date > start).ToList();
        if (used.Count < 5) throw new ToolException(Lx.T("Sau ngày bắt đầu cố kết cần ít nhất 5 lần đo.", "At least 5 readings are needed after the consolidation start date."));
        if (used[^1].S - s0 <= 0) throw new ToolException(Lx.T("Độ lún không tăng sau ngày bắt đầu cố kết – kiểm tra dấu (lún xuống là dương) và ngày bắt đầu.", "Settlement does not increase after the start date – check the sign (downward is positive) and the start date."));
        double Dt(DateOnly d) => d.DayNumber - start.DayNumber;
        var last = rows[^1];
        var horizon = Math.Max(Dt(last.Date) * 2.5, Dt(last.Date) + 365);
        var methods = new List<SettleMethod>();
        var notes = new List<string>();
        AitoGSM.Domain.Forecast.HyperbolicCurve.Fit? hyp = null;
        AitoGSM.Domain.Forecast.AsaokaFit? asa = null; double asaTn = 0;
        double? terzCv = null, terzAmp = null;
        List<SettlePoint> Curve(Func<double, double> f, double tEnd) =>
            Enumerable.Range(0, 121).Select(i => { var t = tEnd * i / 120; return new SettlePoint(DateOnly.FromDayNumber(start.DayNumber + (int)Math.Round(t)), f(t)); }).ToList();
        double Rmse(Func<double, double> f) => Math.Sqrt(used.Average(r => Math.Pow(f(Dt(r.Date)) - r.S, 2)));
        double R2(Func<double, double> f) => LinAlg.R2(used.Select(r => r.S).ToList(), used.Select(r => f(Dt(r.Date))).ToList());

        // 1. Hyperbol: t/ΔS = α + β·t
        try
        {
            // lõi dùng chung với mô hình dự báo HYPERBOLIC (Forecast/HyperbolicCurve – hợp nhất 28/11/2026)
            AitoGSM.Domain.Forecast.HyperbolicCurve.Fit hf;
            try { hf = AitoGSM.Domain.Forecast.HyperbolicCurve.Solve(used.Select(r => (Dt(r.Date), r.S)), s0); }
            catch (AitoGSM.Domain.Forecast.ForecastException e) { throw new ToolException(e.Message.TrimEnd('.')); }
            double al = hf.A, be = hf.B; hyp = hf;
            var sult = hf.YInf;
            double F(double t) => hf.At(t);
            var t90 = hf.T90;
            methods.Add(new SettleMethod(HyperName, true, sult, (last.S - s0) / (sult - s0), null, t90 is { } x ? Day(start, x) : null,
                R2(F), Rmse(F), Lx.T($"t/ΔS = {al:0.####} + {be:0.######}·t (t: ngày, ΔS: mm)", $"t/ΔS = {al:0.####} + {be:0.######}·t (t: days, ΔS: mm)"), Curve(F, horizon)) { Code = "HYPERBOLIC" });
        }
        catch (ToolException e) { methods.Add(new SettleMethod(HyperName, false, null, null, null, null, null, null, Lx.T($"Không áp dụng được: {e.Message}.", $"Not applicable: {e.Message}."), []) { Code = "HYPERBOLIC" }); }

        // 2. Asaoka R02 – lõi dùng chung (Domain/Forecast/Asaoka): cặp đo THẬT cách đều Δt, không nội suy âm thầm; dự báo neo tại lần đo cuối;
        //    S_n/S∞ chỉ là "tỷ lệ theo mô hình" (không gọi là độ cố kết khi chưa chứng minh cùng mốc tải).
        var span = Dt(last.Date);
        var asaFrom = o.AsaokaFrom ?? DateOnly.FromDayNumber(start.DayNumber + (int)Math.Round(span / 2.0));
        if (asaFrom < start || asaFrom >= last.Date) asaFrom = start;
        static DateTimeOffset Utc(DateOnly d) => new(d.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var obs = rows.Select(r => new AitoGSM.Domain.Forecast.ObsPoint(Utc(r.Date), r.S)).ToList();
        var step = o.AsaokaStepDays;
        if (step <= 0)
        {
            var sug = AitoGSM.Domain.Forecast.Asaoka.SuggestSteps(obs, Utc(asaFrom), Utc(last.Date));
            step = sug.Count > 0 ? sug[0].StepDays : Math.Max(1, Math.Round((last.Date.DayNumber - asaFrom.DayNumber) / 15.0));
        }
        List<XY> pairs = [];
        double? b0 = null, b1 = null, b1lo = null, b1hi = null; var resampled = 0; List<string> codes = [];
        try
        {
            var fa = AitoGSM.Domain.Forecast.Asaoka.Fit(obs, Utc(asaFrom), Utc(last.Date), new AitoGSM.Domain.Forecast.AsaokaParams(step, Resample: o.AsaokaResample));
            pairs = [.. fa.Pairs.Select(q => new XY(q.SPrev, q.S))];
            b0 = fa.Beta0; b1 = fa.Beta1; b1lo = fa.Beta1Lo; b1hi = fa.Beta1Hi; resampled = fa.ResampledCount;
            codes = [.. fa.Warnings.Select(w => w.Code).Distinct()];
            foreach (var w in fa.Warnings.Where(w => w.Code is not "INSUFFICIENT_PAIRS" and not "UNSTABLE_BETA" and not "RANK_DEFICIENT" and not "REMAINING_NEGATIVE")) notes.Add("Asaoka: " + w.Message);
            if (!fa.Identified)
                throw new ToolException(string.Join(" ", fa.Warnings.Where(w => w.Code is "INSUFFICIENT_PAIRS" or "UNSTABLE_BETA" or "RANK_DEFICIENT").Select(w => w.Message.TrimEnd('.'))));
            var sult = fa.SInf!.Value; var bb1 = fa.Beta1!.Value;
            // TL-05: S∞ không được nhỏ hơn độ lún ĐÃ ĐO. So với mức lún gần nhất (trung bình ≤ 3 lần đo cuối của cửa sổ – bớt nhiễu một lần đo),
            // dung sai 2σ/√k: lệch âm trong dung sai = đã gần hết cố kết (chấp nhận, có ghi chú); vượt dung sai = mô hình sai ⇒ không dùng.
            CheckNotBelowMeasured(rows.Where(r => r.Date >= asaFrom).ToList(), sult, fa.Sigma ?? 0, notes);
            var tn = DateOnly.FromDateTime(fa.Tn!.Value.UtcDateTime); var sn = fa.Sn!.Value;
            var tnD = Dt(tn); asa = fa; asaTn = tnD;
            // dự báo neo tại S_n: Ŝ(t) = S∞ + β1^((t − t_n)/Δt)·(S_n − S∞)
            double F(double t) => t <= tnD ? sn : sult + Math.Pow(bb1, (t - tnD) / step) * (sn - sult);
            var hEnd = Math.Max(horizon, tnD + 1);
            var curve = Enumerable.Range(0, 121).Select(i => { var t = tnD + (hEnd - tnD) * i / 120; return new SettlePoint(DateOnly.FromDayNumber(start.DayNumber + (int)Math.Round(t)), F(t)); }).ToList();
            double? cv = o.DrainageM is { } h ? -4 * h * h * Math.Log(bb1) / (Math.PI * Math.PI * step) * 365.25 : null;
            var t90 = AitoGSM.Domain.Forecast.Asaoka.TimeToRatio(fa, 0.9);
            var oneStepRmse = Math.Sqrt(fa.Pairs.Average(q => q.Residual * q.Residual));
            methods.Add(new SettleMethod("Asaoka", true, sult, fa.Ratio, cv, t90 is { } d9 ? DateOnly.FromDateTime(d9.UtcDateTime) : null, fa.R2, oneStepRmse,
                Lx.T($"S(k) = {b0:0.###} + {b1:0.#####}·S(k−1), Δt = {step:0.###} ngày, cửa sổ từ {asaFrom:dd/MM/yyyy}: {fa.Pairs.Count} cặp" + (resampled > 0 ? $" ({resampled} nút NỘI SUY)" : " đo thật")
                        + $"; β1 ∈ [{b1lo:0.####}; {b1hi:0.####}] (95 %); S∞ = {sult:0.#} ± {fa.SInfSigma:0.#} mm; R²/RMSE của hồi quy cặp; dự báo neo tại lần đo {tn:dd/MM/yyyy}; cột \"cố kết\" = tỷ lệ S_n/S∞ theo mô hình",
                     $"S(k) = {b0:0.###} + {b1:0.#####}·S(k−1), Δt = {step:0.###} days, window from {asaFrom:yyyy-MM-dd}: {fa.Pairs.Count} pairs" + (resampled > 0 ? $" ({resampled} INTERPOLATED nodes)" : " of real readings")
                        + $"; β1 ∈ [{b1lo:0.####}; {b1hi:0.####}] (95 %); S∞ = {sult:0.#} ± {fa.SInfSigma:0.#} mm; R²/RMSE of the pair regression; forecast anchored at the {tn:yyyy-MM-dd} reading; \"consolidation\" column = model ratio S_n/S∞")
                + (cv is { } c ? Lx.T($"; Cv = −4H²·ln β1/(π²Δt) = {c:0.###} m²/năm (tham khảo – chưa đối chiếu bản gốc Asaoka 1978)", $"; Cv = −4H²·ln β1/(π²Δt) = {c:0.###} m²/year (reference only – not yet checked against Asaoka 1978)")
                               : Lx.T("; nhập chiều dài đường thấm để tính Cv (tham khảo)", "; enter the drainage path length to compute Cv (reference)")),
                curve) { Code = "ASAOKA" });
        }
        catch (Exception e) when (e is ToolException or AitoGSM.Domain.Forecast.ForecastException)
        {
            methods.Add(new SettleMethod("Asaoka", false, null, null, null, null, null, null, Lx.T($"Không áp dụng được: {e.Message.TrimEnd('.')}.", $"Not applicable: {e.Message.TrimEnd('.')}."), []) { Code = "ASAOKA" });
        }

        // 3. Terzaghi: S(t) = S0 + A·U(Cv·t/H²)
        if (o.DrainageM is { } hdr)
        {
            double H2 = hdr * hdr;
            (double Sse, double A) FitA(double cvDay)
            {
                double su = 0, uu = 0;
                foreach (var r in used) { var u = U(cvDay * Dt(r.Date) / H2); su += u * (r.S - s0); uu += u * u; }
                var amp = uu > 0 ? su / uu : 0;
                double sse = 0;
                foreach (var r in used) { var e = s0 + amp * U(cvDay * Dt(r.Date) / H2) - r.S; sse += e * e; }
                return (sse, amp);
            }
            // dò log10(Cv m²/năm) ∈ [−4; 4]
            double best = 0, bestSse = double.MaxValue;
            for (var g = -4.0; g <= 4.0 + 1e-9; g += 0.05) { var (sse, _) = FitA(Math.Pow(10, g) / 365.25); if (sse < bestSse) { bestSse = sse; best = g; } }
            double lo = best - 0.05, hi = best + 0.05; const double gr = 0.6180339887498949;
            for (var i = 0; i < 60; i++)
            {
                double x1 = hi - gr * (hi - lo), x2 = lo + gr * (hi - lo);
                if (FitA(Math.Pow(10, x1) / 365.25).Sse < FitA(Math.Pow(10, x2) / 365.25).Sse) hi = x2; else lo = x1;
            }
            var cvYear = Math.Pow(10, (lo + hi) / 2); var cvDay2 = cvYear / 365.25;
            var amp = FitA(cvDay2).A;
            if (amp > 0 && (lo + hi) / 2 is > -3.95 and < 3.95)
            {
                var sult = s0 + amp;
                if (cvDay2 * span / H2 >= 0.2) { terzCv = cvYear; terzAmp = amp; }
                double F(double t) => s0 + amp * U(cvDay2 * Math.Max(0, t) / H2);
                var t90 = 0.848 * H2 / cvDay2;
                var tvEnd = cvDay2 * span / H2;
                // Tv &lt; 0,2: đường lún ≈ √t → chỉ xác định được S_cuối·√Cv, không tách riêng được (bài toán suy biến)
                var weak = tvEnd < 0.2;
                methods.Add(new SettleMethod(TerzName, !weak, weak ? null : sult, weak ? null : (last.S - s0) / amp, weak ? null : cvYear, weak ? null : Day(start, t90), R2(F), Rmse(F),
                    weak ? Lx.T($"Số liệu mới ở giai đoạn đầu cố kết (Tv cuối ≈ {tvEnd:0.00} < 0,2): lún tỉ lệ √t nên Cv và độ lún cuối không tách riêng được – cần quan trắc thêm.",
                                $"The data covers only the early consolidation stage (final Tv ≈ {tvEnd:0.00} < 0.2): settlement ∝ √t, so Cv and the final settlement cannot be separated – keep monitoring.")
                         : Lx.T($"S(t) = S₀ + {amp:0.##}·U(Tv), Tv = Cv·t/H², H = {hdr:0.###} m, Cv = {cvYear:0.###} m²/năm, Tv cuối = {tvEnd:0.00}",
                                $"S(t) = S₀ + {amp:0.##}·U(Tv), Tv = Cv·t/H², H = {hdr:0.###} m, Cv = {cvYear:0.###} m²/year, final Tv = {tvEnd:0.00}"),
                    weak ? [] : Curve(F, Math.Max(horizon, Math.Min(t90 * 1.2, span * 20)))) { Code = "TERZAGHI" });
            }
            else methods.Add(new SettleMethod(TerzName, false, null, null, null, null, null, null, Lx.T("Không khớp được (Cv ra ngoài khoảng hợp lý 10⁻⁴–10⁴ m²/năm) – số liệu không theo dạng cố kết một chiều.",
                "No fit (Cv outside the plausible range 10⁻⁴–10⁴ m²/year) – the data does not follow one-dimensional consolidation."), []) { Code = "TERZAGHI" });
        }
        else methods.Add(new SettleMethod(TerzName, false, null, null, null, null, null, null, Lx.T("Cần nhập chiều dài đường thấm H (m) để khớp lời giải Terzaghi và tính Cv.",
            "Enter the drainage path length H (m) to fit the Terzaghi solution and compute Cv."), []) { Code = "TERZAGHI" });

        var ok = methods.Where(m => m.Ok && m.Ultimate is not null).ToList();
        double? meanU = ok.Count > 0 ? ok.Average(m => m.Ultimate!.Value) : null;
        double? spread = ok.Count > 1 ? (ok.Max(m => m.Ultimate!.Value) - ok.Min(m => m.Ultimate!.Value)) / Math.Abs(meanU!.Value) * 100 : null;
        if (spread is > 15) notes.Add(Lx.T($"Độ lún cuối cùng giữa các phương pháp chênh {spread:0}% – số liệu có thể chưa đủ dài (độ cố kết còn thấp) hoặc có lún từ biến; nên tiếp tục quan trắc.",
            $"The final settlement differs by {spread:0}% between methods – the record may be too short (low consolidation) or include creep; keep monitoring."));
        var dmin = ok.Where(m => m.DegreeNow is not null).Select(m => m.DegreeNow!.Value).DefaultIfEmpty(1).Min();
        if (dmin < 0.6) notes.Add(Lx.T($"Tỷ lệ lún đã xảy ra (theo mô hình) chỉ khoảng {dmin * 100:0}% – dự báo độ lún cuối cùng còn kém tin cậy (thường cần U ≥ 60 %).", $"The settlement ratio reached (model) is only about {dmin * 100:0}% – the final settlement forecast is still unreliable (usually U ≥ 60 % is needed)."));
        // ---- hàm số từng phương pháp → bảng tính, mốc dự báo, thời điểm đạt U
        Func<double, double>? fh = hyp is { } hh ? hh.At : null;
        var hdrv = o.DrainageM ?? 0;
        Func<double, double>? ft = terzCv is { } cvy && terzAmp is { } ta ? t => s0 + ta * U(cvy / 365.25 * Math.Max(0, t) / (hdrv * hdrv)) : null;
        double? Uh(double t) => hyp is { } h1 && fh is not null ? (fh(t) - s0) / (h1.YInf - s0) : null;
        double? Ut(double t) => ft is not null && terzAmp is { } a1 ? (ft(t) - s0) / a1 : null;
        double? Sa(double t) => asa is { } a2 && t >= asaTn ? a2.SInf!.Value + Math.Pow(a2.Beta1!.Value, (t - asaTn) / step) * (a2.Sn!.Value - a2.SInf.Value) : null;
        double? Ra(double t) => asa is { } a3 && Sa(t) is { } v2 && a3.SInf is { } si && si != 0 ? v2 / si : null;
        var table = rows.Select(r =>
        {
            var t = Dt(r.Date); var ds = r.S - s0;
            return new SettleCalcRow(r.Date, t, r.S, ds, t > 0 && ds > 1e-9 ? t / ds : null, t >= 0 ? fh?.Invoke(t) : null, t >= 0 ? Uh(t) : null,
                t >= 0 ? ft?.Invoke(t) : null, t >= 0 ? Ut(t) : null);
        }).ToList();
        var hpts = rows.Where(r => Dt(r.Date) > 0 && r.S - s0 > 1e-9).Select(r => new XY(Dt(r.Date), Dt(r.Date) / (r.S - s0))).ToList();
        double? r2lin = hyp is { } h2 && hpts.Count >= 3 ? LinAlg.R2([.. hpts.Select(q => q.Y)], [.. hpts.Select(q => h2.A + h2.B * q.X)]) : null;
        var asaRows = asa is { } a4 ? a4.Pairs.Select(q => new AsaokaRow(q.K, DateOnly.FromDateTime(q.TPrev.UtcDateTime), DateOnly.FromDateTime(q.T.UtcDateTime), q.SPrev, q.S, q.Fit, q.Residual, q.Resampled)).ToList() : [];
        var tl = Dt(last.Date);
        var marks = new (string Vi, string En, double Add)[] { ("Lần đo cuối", "Last reading", 0), ("+1 tháng", "+1 month", 30), ("+3 tháng", "+3 months", 91), ("+6 tháng", "+6 months", 182),
            ("+1 năm", "+1 year", 365), ("+2 năm", "+2 years", 730), ("+5 năm", "+5 years", 1826) };
        var milestones = marks.Select(m =>
        {
            var t = tl + m.Add;
            return new SettleMilestone(Lx.T(m.Vi, m.En), DateOnly.FromDayNumber(start.DayNumber + (int)Math.Round(t)), t, fh?.Invoke(t), Uh(t),
                m.Add == 0 ? asa?.Sn : Sa(t), m.Add == 0 ? asa?.Ratio : Ra(t), ft?.Invoke(t), Ut(t));
        }).ToList();
        var ttu = new[] { 0.5, 0.7, 0.8, 0.9, 0.95 }.Select(u =>
        {
            DateOnly? th = hyp is { } h3 && h3.A > 0 && h3.B > 0 ? Day(start, h3.A * u / (h3.B * (1 - u))) : null;
            DateOnly? tz = terzCv is { } cv3 && hdrv > 0 ? Day(start, TvOf(u) * hdrv * hdrv / (cv3 / 365.25)) : null;
            DateOnly? taa = asa is { } a5 && AitoGSM.Domain.Forecast.Asaoka.TimeToRatio(a5, u) is { } dd ? DateOnly.FromDateTime(dd.UtcDateTime) : null;
            return new SettleTimeToU(u, th, taa, tz);
        }).ToList();
        return new SettleResult(start, s0, last.Date, last.S, used.Count, methods, meanU, spread, pairs, b0, b1, step, notes)
        {
            AsaokaFrom = asaFrom, AsaokaResampled = resampled, AsaokaB1Lo = b1lo, AsaokaB1Hi = b1hi, AsaokaCodes = codes,
            HyperAlpha = hyp?.A, HyperBeta = hyp?.B, HyperR2Lin = r2lin, HyperPoints = hpts,
            AsaokaSInfSigma = asa?.SInfSigma, AsaokaR2 = asa?.R2, AsaokaSigma = asa?.Sigma, AsaokaDurbinWatson = asa?.DurbinWatson, AsaokaRows = asaRows,
            TerzCv = terzCv, TerzAmplitude = terzAmp, DrainageM = o.DrainageM, Table = table, Milestones = milestones, TimeToU = ttu,
        };
    }

    /// <summary>
    /// TL-05: độ lún cuối cùng dự báo phải ≥ độ lún đã đo. Mức đo gần nhất = trung bình k ≤ 3 lần đo cuối; dung sai 2σ/√k (σ: độ lệch chuẩn
    /// nhiễu đo – sai số của chính mức đo). Không cộng sai số của S∞ vào dung sai: S∞ càng bất định thì càng không được "cứu" bằng dung sai rộng.
    /// Thấp hơn quá dung sai ⇒ ToolException (phương pháp không áp dụng, không vào giá trị tổng hợp); trong dung sai ⇒ ghi chú "đã gần hết cố kết".
    /// </summary>
    internal static void CheckNotBelowMeasured(IReadOnlyList<SettleRow> window, double sInf, double sigma, List<string> notes)
    {
        if (window.Count == 0) return;
        var k = Math.Min(3, window.Count);
        var level = window.TakeLast(k).Average(r => r.S);
        if (sInf >= level) return;
        var tol = 2 * sigma / Math.Sqrt(k);
        if (sInf < level - tol)
            throw new ToolException(Lx.T($"S∞ ước tính ({sInf:0.#} mm) nhỏ hơn độ lún đã đo ({level:0.#} mm – trung bình {k} lần đo cuối), vượt dung sai thống kê {tol:0.#} mm: mô hình không phù hợp với số liệu (thường do số liệu còn ở giai đoạn đầu cố kết hoặc nhiễu lớn) – không dùng kết quả này",
                $"The estimated S∞ ({sInf:0.#} mm) is below the measured settlement ({level:0.#} mm – mean of the last {k} readings) by more than the statistical tolerance {tol:0.#} mm: the model does not fit the data (usually early-stage data or large noise) – this result is not used"));
        notes.Add(Lx.T($"Asaoka: S∞ ({sInf:0.#} mm) xấp xỉ độ lún đã đo ({level:0.#} mm), chênh trong dung sai nhiễu {tol:0.#} mm – cố kết coi như đã gần hoàn tất.",
            $"Asaoka: S∞ ({sInf:0.#} mm) is close to the measured settlement ({level:0.#} mm), within the noise tolerance {tol:0.#} mm – consolidation is practically complete."));
    }

    private static string HyperName => Lx.T("Hyperbol", "Hyperbolic");
    private static string TerzName => Lx.T("Terzaghi (khớp Cv)", "Terzaghi (Cv fit)");

    /// <summary>Ngày sau mốc bắt đầu t ngày; xa hơn 100 năm → null (hiển thị "> 100 năm").</summary>
    private static DateOnly? Day(DateOnly start, double t) => double.IsFinite(t) && t >= 0 && t <= 36525 ? DateOnly.FromDayNumber(start.DayNumber + (int)Math.Round(t)) : null;

    /// <summary>Tv ứng với độ cố kết U (nghịch đảo U(Tv) – chia đôi trên [0; 10]).</summary>
    public static double TvOf(double u)
    {
        double lo = 0, hi = 10;
        for (var i = 0; i < 80; i++) { var m = (lo + hi) / 2; if (U(m) < u) lo = m; else hi = m; }
        return (lo + hi) / 2;
    }

    /// <summary>Độ cố kết trung bình U(Tv) – lời giải chuỗi Terzaghi; Tv nhỏ dùng U = √(4Tv/π).</summary>
    public static double U(double tv)
    {
        if (tv <= 0) return 0;
        if (tv < 0.05) return Math.Sqrt(4 * tv / Math.PI);
        double s = 0;
        for (var m = 0; m < 200; m++)
        {
            var mm = Math.PI * (2 * m + 1) / 2;
            var term = 2 / (mm * mm) * Math.Exp(-mm * mm * tv);
            s += term;
            if (term < 1e-14) break;
        }
        return 1 - s;
    }

    private static double Interp(List<SettleRow> rows, DateOnly d)
    {
        if (d <= rows[0].Date) return rows[0].S;
        if (d >= rows[^1].Date) return rows[^1].S;
        for (var i = 1; i < rows.Count; i++)
            if (rows[i].Date >= d)
            {
                var a = rows[i - 1]; var b = rows[i];
                var f = (double)(d.DayNumber - a.Date.DayNumber) / (b.Date.DayNumber - a.Date.DayNumber);
                return a.S + f * (b.S - a.S);
            }
        return rows[^1].S;
    }
}
