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
/// TL-07: HyperFrom/HyperTo = đoạn thẳng t/ΔS – t chọn tay cho Hyperbol (trống = tự dò theo U 60–90 %).
/// </remarks>
public sealed record SettleOptions(DateOnly? Start = null, double? DrainageM = null, double AsaokaStepDays = 0, DateOnly? AsaokaFrom = null, bool AsaokaResample = false,
    DateOnly? HyperFrom = null, DateOnly? HyperTo = null);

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
    /// <summary>TL-07: đoạn thẳng đã dùng để khớp (ngày đầu/cuối, số điểm, tự dò hay chọn tay), hệ số hiệu chỉnh và 1/β chưa hiệu chỉnh.</summary>
    public DateOnly? HyperSegmentFrom { get; init; }
    public DateOnly? HyperSegmentTo { get; init; }
    public int HyperSegmentCount { get; init; }
    public bool HyperSegmentAuto { get; init; } = true;
    public double? HyperCorrection { get; init; }
    public double? HyperRawUltimate { get; init; }
    public IReadOnlyList<XY> HyperPoints { get; init; } = [];
    public double? AsaokaSInfSigma { get; init; }
    /// <summary>TL-06: khoảng tin cậy 95 % của S∞ (hợp lý hồ sơ của hàm mũ liên tục).</summary>
    public double? AsaokaSInfLo { get; init; }
    public double? AsaokaSInfHi { get; init; }
    /// <summary>TL-06: hàm mũ liên tục S(t) = S∞ − A·e^(−λ(t − t_a)): λ (1/ngày), A (mm), t_a = lần đo đầu cửa sổ; khoảng tin cậy 95 % của λ.</summary>
    public double? AsaokaLambda { get; init; }
    public double? AsaokaLambdaLo { get; init; }
    public double? AsaokaLambdaHi { get; init; }
    public double? AsaokaAmplitude { get; init; }
    public DateOnly? AsaokaOrigin { get; init; }
    public double? AsaokaExpSigma { get; init; }
    /// <summary>TL-06: S∞ của hồi quy cặp cổ điển β0/(1 − β1) – chỉ để đối chiếu với đồ thị Asaoka.</summary>
    public double? AsaokaClassicSInf { get; init; }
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
        AitoGSM.Domain.Forecast.HyperbolicSettlement.Result? hyp = null;
        AitoGSM.Domain.Forecast.AsaokaFit? asa = null; AitoGSM.Domain.Forecast.AsaokaExpFit? asaExp = null; double asaTn = 0, asaSn = 0;
        double? terzCv = null, terzAmp = null;
        List<SettlePoint> Curve(Func<double, double> f, double tEnd) =>
            Enumerable.Range(0, 121).Select(i => { var t = tEnd * i / 120; return new SettlePoint(DateOnly.FromDayNumber(start.DayNumber + (int)Math.Round(t)), f(t)); }).ToList();
        double Rmse(Func<double, double> f) => Math.Sqrt(used.Average(r => Math.Pow(f(Dt(r.Date)) - r.S, 2)));
        double R2(Func<double, double> f) => LinAlg.R2(used.Select(r => r.S).ToList(), used.Select(r => f(Dt(r.Date))).ToList());

        // 1. Hyperbol – TL-07 (rà soát 22/12/2026): Tan & Chew (1996) – chỉ khớp ĐOẠN THẲNG của t/ΔS – t (tự dò U ≈ 60–90 % hoặc chọn tay),
        //    ΔS∞ = 0,82/β (hệ số hiệu chỉnh), dự báo sau lần đo cuối theo tiệm cận đã hiệu chỉnh (Forecast/HyperbolicSettlement).
        try
        {
            (double, double)? manual = o.HyperFrom is not null || o.HyperTo is not null
                ? (o.HyperFrom is { } hf0 ? Dt(hf0) : 0, o.HyperTo is { } ht0 ? Dt(ht0) : double.MaxValue) : null;
            AitoGSM.Domain.Forecast.HyperbolicSettlement.Result hs;
            try { hs = AitoGSM.Domain.Forecast.HyperbolicSettlement.Solve([.. used.Select(r => (Dt(r.Date), r.S))], s0, Dt(last.Date), manual); }
            catch (AitoGSM.Domain.Forecast.ForecastException e) { throw new ToolException(e.Message.TrimEnd('.')); }
            hyp = hs;
            double al = hs.Raw.A, be = hs.Raw.B;
            var sult = hs.SInf;
            var seg = used.Where(r => Dt(r.Date) >= hs.SegFrom - 1e-9 && Dt(r.Date) <= hs.SegTo + 1e-9).ToList();
            double F(double t) => hs.At(t) ?? double.NaN;
            var segR2 = LinAlg.R2([.. seg.Select(r => r.S)], [.. seg.Select(r => F(Dt(r.Date)))]);
            var segRmse = Math.Sqrt(seg.Average(r => Math.Pow(F(Dt(r.Date)) - r.S, 2)));
            var t90 = hs.TimeTo(0.9);
            var tEnd = Math.Max(horizon, hs.SegFrom + 1);
            var curve = Enumerable.Range(0, 121).Select(i => { var t = hs.SegFrom + (tEnd - hs.SegFrom) * i / 120; return new SettlePoint(DateOnly.FromDayNumber(start.DayNumber + (int)Math.Round(t)), F(t)); })
                .Where(q => double.IsFinite(q.S)).ToList();
            var dFrom = DateOnly.FromDayNumber(start.DayNumber + (int)Math.Round(hs.SegFrom)); var dTo = DateOnly.FromDayNumber(start.DayNumber + (int)Math.Round(hs.SegTo));
            var kap = hs.Curvature is { } kv ? Lx.T($", độ cong κ = {kv:0.00}", $", curvature κ = {kv:0.00}") : "";
            methods.Add(new SettleMethod(HyperName, true, sult, (last.S - s0) / (sult - s0), null, t90 is { } x ? Day(start, x) : null, segR2, segRmse,
                Lx.T($"t/ΔS = {al:0.####} + {be:0.######}·t (t: ngày, ΔS: mm) khớp trên đoạn thẳng {dFrom:dd/MM/yyyy} → {dTo:dd/MM/yyyy} ({hs.N} lần đo, {(hs.Auto ? "tự dò theo U ≈ 60–90 %" : "chọn tay")}{kap}); "
                        + $"ΔS∞ = {AitoGSM.Domain.Forecast.HyperbolicSettlement.CorrectionFactor:0.00}/β = {hs.DsInf:0.#} mm (hệ số hiệu chỉnh Tan & Chew 1996 ≈ 0,82; chưa hiệu chỉnh 1/β = {1 / be:0.#} mm); R²/RMSE trên đoạn thẳng; "
                        + "độ cố kết U theo ΔS∞ đã hiệu chỉnh – chỉ là tỷ lệ theo mô hình",
                     $"t/ΔS = {al:0.####} + {be:0.######}·t (t: days, ΔS: mm) fitted on the straight segment {dFrom:yyyy-MM-dd} → {dTo:yyyy-MM-dd} ({hs.N} readings, {(hs.Auto ? "auto-detected at U ≈ 60–90 %" : "chosen manually")}{kap}); "
                        + $"ΔS∞ = {AitoGSM.Domain.Forecast.HyperbolicSettlement.CorrectionFactor:0.00}/β = {hs.DsInf:0.#} mm (Tan & Chew 1996 correction factor ≈ 0.82; uncorrected 1/β = {1 / be:0.#} mm); R²/RMSE on the straight segment; "
                        + "degree of consolidation U from the corrected ΔS∞ – a model ratio only"),
                curve) { Code = "HYPERBOLIC" });
        }
        catch (ToolException e) { methods.Add(new SettleMethod(HyperName, false, null, null, null, null, null, null, Lx.T($"Không áp dụng được: {e.Message}.", $"Not applicable: {e.Message}."), []) { Code = "HYPERBOLIC" }); }

        // 2. Asaoka – TL-06 (rà soát 22/12/2026): ước lượng CHÍNH = hàm mũ liên tục S(t) = S∞ − A·e^(−λt) khớp bình phương nhỏ nhất phi tuyến
        //    trên thời điểm đo THẬT của cửa sổ (Domain/Forecast/AsaokaExp – tương đương Asaoka bậc 1, không cần Δt đều, không chệch do sai số ở S(k−1)),
        //    khoảng tin cậy S∞ theo hợp lý hồ sơ. Hồi quy cặp cổ điển R02 (Domain/Forecast/Asaoka, cặp đo thật cách đều Δt, không nội suy âm thầm)
        //    giữ để vẽ đồ thị Asaoka và đối chiếu. Dự báo neo tại lần đo cuối; S_n/S∞ chỉ là "tỷ lệ theo mô hình".
        var span = Dt(last.Date);
        var asaFrom = o.AsaokaFrom ?? DateOnly.FromDayNumber(start.DayNumber + (int)Math.Round(span / 2.0));
        if (asaFrom < start || asaFrom >= last.Date) asaFrom = start;
        static DateTimeOffset Utc(DateOnly d) => new(d.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var obs = rows.Select(r => new AitoGSM.Domain.Forecast.ObsPoint(Utc(r.Date), r.S)).ToList();
        var win = rows.Where(r => r.Date >= asaFrom).ToList();
        AitoGSM.Domain.Forecast.AsaokaExpFit? exf = null; string? exErr = null;
        try { exf = AitoGSM.Domain.Forecast.AsaokaExp.Fit([.. win.Select(r => ((double)Dt(r.Date), r.S))]); }
        catch (AitoGSM.Domain.Forecast.ForecastException e) { exErr = e.Message.TrimEnd('.'); }
        var step = o.AsaokaStepDays;
        if (step <= 0)
        {
            // TL-06: Δt theo tín hiệu/nhiễu (σ = độ lệch chuẩn phần dư của đường mũ), không theo số cặp nhiều nhất
            var sug = AitoGSM.Domain.Forecast.Asaoka.SuggestSteps(obs, Utc(asaFrom), Utc(last.Date), noiseSigma: exf?.Sigma);
            step = sug.Count > 0 ? sug[0].StepDays : Math.Max(1, Math.Round((last.Date.DayNumber - asaFrom.DayNumber) / 15.0));
        }
        List<XY> pairs = [];
        double? b0 = null, b1 = null, b1lo = null, b1hi = null, clsSInf = null; var resampled = 0; List<string> codes = [];
        try
        {
            var fa = AitoGSM.Domain.Forecast.Asaoka.Fit(obs, Utc(asaFrom), Utc(last.Date), new AitoGSM.Domain.Forecast.AsaokaParams(step, Resample: o.AsaokaResample));
            pairs = [.. fa.Pairs.Select(q => new XY(q.SPrev, q.S))];
            b0 = fa.Beta0; b1 = fa.Beta1; b1lo = fa.Beta1Lo; b1hi = fa.Beta1Hi; resampled = fa.ResampledCount; clsSInf = fa.SInf;
            codes = [.. fa.Warnings.Select(w => w.Code).Distinct()];
            if (fa.Pairs.Count > 0) asa = fa;
            foreach (var w in fa.Warnings.Where(w => w.Code is not "INSUFFICIENT_PAIRS" and not "UNSTABLE_BETA" and not "RANK_DEFICIENT" and not "REMAINING_NEGATIVE")) notes.Add("Asaoka: " + w.Message);
            if (!fa.Identified)
                notes.Add(Lx.T("Asaoka – hồi quy cặp cổ điển (chỉ để vẽ đồ thị): ", "Asaoka – classic pair regression (plot only): ")
                    + string.Join(" ", fa.Warnings.Where(w => w.Code is "INSUFFICIENT_PAIRS" or "UNSTABLE_BETA" or "RANK_DEFICIENT").Select(w => w.Message)));
        }
        catch (AitoGSM.Domain.Forecast.ForecastException e)
        {
            codes = [e.Code];
            notes.Add(Lx.T("Asaoka – hồi quy cặp cổ điển (chỉ để vẽ đồ thị): ", "Asaoka – classic pair regression (plot only): ") + e.Message);
        }
        try
        {
            if (exf is null) throw new ToolException(exErr ?? "");
            if (!exf.Identified) throw new ToolException(exf.Reason ?? "");
            var sult = exf.SInf;
            // TL-05: S∞ không được nhỏ hơn độ lún ĐÃ ĐO. So với mức lún gần nhất (trung bình ≤ 3 lần đo cuối của cửa sổ – bớt nhiễu một lần đo),
            // dung sai 2σ/√k: lệch âm trong dung sai = đã gần hết cố kết (chấp nhận, có ghi chú); vượt dung sai = mô hình sai ⇒ không dùng.
            CheckNotBelowMeasured(win, sult, exf.Sigma, notes);
            // TL-06: khoảng tin cậy hồ sơ quá rộng ⇒ không công bố S∞
            CheckPrecision(sult - s0, exf.SInfLo!.Value, exf.SInfHi!.Value);
            var tn = win[^1].Date; var sn = win[^1].S;
            var tnD = Dt(tn); asaExp = exf; asaTn = tnD; asaSn = sn;
            // dự báo neo tại S_n: Ŝ(t) = S∞ + (S_n − S∞)·e^(−λ(t − t_n))
            double F(double t) => t <= tnD ? sn : AitoGSM.Domain.Forecast.AsaokaExp.Predict(exf, tnD, sn, t);
            var hEnd = Math.Max(horizon, tnD + 1);
            var curve = Enumerable.Range(0, 121).Select(i => { var t = tnD + (hEnd - tnD) * i / 120; return new SettlePoint(DateOnly.FromDayNumber(start.DayNumber + (int)Math.Round(t)), F(t)); }).ToList();
            // Cv = −4H²·ln β1/(π²Δt) = 4H²·λ/π² (β1 = e^(−λΔt))
            double? CvOf(double? lam) => o.DrainageM is { } h && lam is { } l ? 4 * h * h * l / (Math.PI * Math.PI) * 365.25 : null;
            var cv = CvOf(exf.Lambda);
            var cvRange = CvOf(exf.LambdaLo) is { } cl && CvOf(exf.LambdaHi) is { } ch ? $" [{cl:0.###}; {ch:0.###}]" : "";
            var t90 = AitoGSM.Domain.Forecast.AsaokaExp.TimeToRatio(exf, tnD, sn, 0.9);
            var eqB1 = exf.Beta1(step);
            var main = Lx.T($"S(t) = S∞ − A·e^(−λ(t − t_a)) khớp bình phương nhỏ nhất phi tuyến trên {exf.N} lần đo thật từ {asaFrom:dd/MM/yyyy} (tương đương Asaoka bậc 1, không cần Δt đều): "
                    + $"S∞ = {sult:0.#} mm, khoảng tin cậy 95 % [{exf.SInfLo:0.#}; {exf.SInfHi:0.#}] mm (hợp lý hồ sơ); A = {exf.A:0.##} mm; λ = {exf.Lambda:0.######}/ngày ⇔ β1 = e^(−λΔt) = {eqB1:0.#####} với Δt = {step:0.###} ngày; "
                    + $"R²/RMSE của đường mũ; dự báo neo tại lần đo {tn:dd/MM/yyyy}; cột \"cố kết\" = tỷ lệ S_n/S∞ theo mô hình",
                $"S(t) = S∞ − A·e^(−λ(t − t_a)) fitted by non-linear least squares on {exf.N} real readings from {asaFrom:yyyy-MM-dd} (equivalent to first-order Asaoka, no equal Δt needed): "
                    + $"S∞ = {sult:0.#} mm, 95 % confidence interval [{exf.SInfLo:0.#}; {exf.SInfHi:0.#}] mm (profile likelihood); A = {exf.A:0.##} mm; λ = {exf.Lambda:0.######}/day ⇔ β1 = e^(−λΔt) = {eqB1:0.#####} for Δt = {step:0.###} days; "
                    + $"R²/RMSE of the exponential; forecast anchored at the {tn:yyyy-MM-dd} reading; \"consolidation\" column = model ratio S_n/S∞");
            var classic = b0 is { } cb0 && b1 is { } cb1
                ? Lx.T($". Đồ thị Asaoka cổ điển (hồi quy cặp, Δt = {step:0.###} ngày, {pairs.Count} cặp" + (resampled > 0 ? $", {resampled} nút NỘI SUY" : " đo thật") + $"): S(k) = {cb0:0.###} + {cb1:0.#####}·S(k−1)"
                          + (clsSInf is { } cs ? $" → S∞ = {cs:0.#} mm" : "") + " – chỉ để đối chiếu (OLS cặp thiên thấp khi gia số mỗi bước ≈ nhiễu)",
                       $". Classic Asaoka plot (pair regression, Δt = {step:0.###} days, {pairs.Count} pairs" + (resampled > 0 ? $", {resampled} INTERPOLATED nodes" : " of real readings") + $"): S(k) = {cb0:0.###} + {cb1:0.#####}·S(k−1)"
                          + (clsSInf is { } cs2 ? $" → S∞ = {cs2:0.#} mm" : "") + " – for comparison only (pair OLS is biased low when the increment per step ≈ noise)")
                : "";
            var cvText = cv is { } c ? Lx.T($"; Cv = 4H²·λ/π² = {c:0.###} m²/năm{cvRange} (tham khảo – chưa đối chiếu bản gốc Asaoka 1978)", $"; Cv = 4H²·λ/π² = {c:0.###} m²/year{cvRange} (reference only – not yet checked against Asaoka 1978)")
                : Lx.T("; nhập chiều dài đường thấm để tính Cv (tham khảo)", "; enter the drainage path length to compute Cv (reference)");
            methods.Add(new SettleMethod("Asaoka", true, sult, sn / sult, cv, t90 is { } d9 ? Day(start, d9) : null, exf.R2, exf.Rmse, main + classic + cvText, curve) { Code = "ASAOKA" });
        }
        catch (ToolException e)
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
        var dmin = ok.Where(m => m.DegreeNow is not null && m.Code != "HYPERBOLIC").Select(m => m.DegreeNow!.Value).DefaultIfEmpty(1).Min();
        if (dmin < 0.6) notes.Add(Lx.T($"Tỷ lệ lún đã xảy ra (theo mô hình) chỉ khoảng {dmin * 100:0}% – dự báo độ lún cuối cùng còn kém tin cậy (thường cần U ≥ 60 %).", $"The settlement ratio reached (model) is only about {dmin * 100:0}% – the final settlement forecast is still unreliable (usually U ≥ 60 % is needed)."));
        // ---- hàm số từng phương pháp → bảng tính, mốc dự báo, thời điểm đạt U
        Func<double, double?>? fh = hyp is { } hh ? hh.At : null;
        var hdrv = o.DrainageM ?? 0;
        Func<double, double>? ft = terzCv is { } cvy && terzAmp is { } ta ? t => s0 + ta * U(cvy / 365.25 * Math.Max(0, t) / (hdrv * hdrv)) : null;
        double? Uh(double t) => hyp is { } h1 && h1.At(t) is { } v ? (v - s0) / h1.DsInf : null;
        double? Ut(double t) => ft is not null && terzAmp is { } a1 ? (ft(t) - s0) / a1 : null;
        double? Sa(double t) => asaExp is { } a2 && t >= asaTn ? AitoGSM.Domain.Forecast.AsaokaExp.Predict(a2, asaTn, asaSn, t) : null;
        double? Ra(double t) => asaExp is { } a3 && Sa(t) is { } v2 && a3.SInf != 0 ? v2 / a3.SInf : null;
        var table = rows.Select(r =>
        {
            var t = Dt(r.Date); var ds = r.S - s0;
            return new SettleCalcRow(r.Date, t, r.S, ds, t > 0 && ds > 1e-9 ? t / ds : null, t >= 0 ? fh?.Invoke(t) : null, t >= 0 ? Uh(t) : null,
                t >= 0 ? ft?.Invoke(t) : null, t >= 0 ? Ut(t) : null);
        }).ToList();
        var hpts = rows.Where(r => Dt(r.Date) > 0 && r.S - s0 > 1e-9).Select(r => new XY(Dt(r.Date), Dt(r.Date) / (r.S - s0))).ToList();
        var hseg = hyp is { } hz ? hpts.Where(q => q.X >= hz.SegFrom - 1e-9 && q.X <= hz.SegTo + 1e-9).ToList() : [];
        double? r2lin = hyp is { } h2 && hseg.Count >= 3 ? LinAlg.R2([.. hseg.Select(q => q.Y)], [.. hseg.Select(q => h2.Raw.A + h2.Raw.B * q.X)]) : null;
        var asaRows = asa is { } a4 ? a4.Pairs.Select(q => new AsaokaRow(q.K, DateOnly.FromDateTime(q.TPrev.UtcDateTime), DateOnly.FromDateTime(q.T.UtcDateTime), q.SPrev, q.S, q.Fit, q.Residual, q.Resampled)).ToList() : [];
        var tl = Dt(last.Date);
        var marks = new (string Vi, string En, double Add)[] { ("Lần đo cuối", "Last reading", 0), ("+1 tháng", "+1 month", 30), ("+3 tháng", "+3 months", 91), ("+6 tháng", "+6 months", 182),
            ("+1 năm", "+1 year", 365), ("+2 năm", "+2 years", 730), ("+5 năm", "+5 years", 1826) };
        var milestones = marks.Select(m =>
        {
            var t = tl + m.Add;
            return new SettleMilestone(Lx.T(m.Vi, m.En), DateOnly.FromDayNumber(start.DayNumber + (int)Math.Round(t)), t, fh?.Invoke(t), Uh(t),
                m.Add == 0 ? (asaExp is null ? null : asaSn) : Sa(t), m.Add == 0 ? (asaExp is { } ae ? asaSn / ae.SInf : null) : Ra(t), ft?.Invoke(t), Ut(t));
        }).ToList();
        var ttu = new[] { 0.5, 0.7, 0.8, 0.9, 0.95 }.Select(u =>
        {
            DateOnly? th = hyp is { } h3 && h3.TimeTo(u) is { } tu ? Day(start, tu) : null;
            DateOnly? tz = terzCv is { } cv3 && hdrv > 0 ? Day(start, TvOf(u) * hdrv * hdrv / (cv3 / 365.25)) : null;
            DateOnly? taa = asaExp is { } a5 && AitoGSM.Domain.Forecast.AsaokaExp.TimeToRatio(a5, asaTn, asaSn, u) is { } dd ? Day(start, dd) : null;
            return new SettleTimeToU(u, th, taa, tz);
        }).ToList();
        return new SettleResult(start, s0, last.Date, last.S, used.Count, methods, meanU, spread, pairs, b0, b1, step, notes)
        {
            AsaokaFrom = asaFrom, AsaokaResampled = resampled, AsaokaB1Lo = b1lo, AsaokaB1Hi = b1hi, AsaokaCodes = codes,
            HyperAlpha = hyp?.Raw.A, HyperBeta = hyp?.Raw.B, HyperR2Lin = r2lin, HyperPoints = hpts,
            HyperSegmentFrom = hyp is { } hq ? DateOnly.FromDayNumber(start.DayNumber + (int)Math.Round(hq.SegFrom)) : null,
            HyperSegmentTo = hyp is { } hr ? DateOnly.FromDayNumber(start.DayNumber + (int)Math.Round(hr.SegTo)) : null,
            HyperSegmentCount = hyp?.N ?? 0, HyperSegmentAuto = hyp?.Auto ?? true, HyperCorrection = hyp is null ? null : AitoGSM.Domain.Forecast.HyperbolicSettlement.CorrectionFactor,
            HyperRawUltimate = hyp?.RawSInf,
            AsaokaSInfSigma = asaExp is { SInfLo: { } sl, SInfHi: { } sh } ? (sh - sl) / 3.92 : null, AsaokaSInfLo = asaExp?.SInfLo, AsaokaSInfHi = asaExp?.SInfHi,
            AsaokaLambda = asaExp?.Lambda, AsaokaLambdaLo = asaExp?.LambdaLo, AsaokaLambdaHi = asaExp?.LambdaHi, AsaokaAmplitude = asaExp?.A,
            AsaokaOrigin = asaExp is null ? null : win[0].Date, AsaokaExpSigma = asaExp?.Sigma, AsaokaClassicSInf = clsSInf,
            AsaokaR2 = asa?.R2, AsaokaSigma = asa?.Sigma, AsaokaDurbinWatson = asa?.DurbinWatson, AsaokaRows = asaRows,
            TerzCv = terzCv, TerzAmplitude = terzAmp, DrainageM = o.DrainageM, Table = table, Milestones = milestones, TimeToU = ttu,
        };
    }

    /// <summary>
    /// Nửa độ rộng tối đa của khoảng tin cậy 95 % của S∞, tính theo phần lún cố kết ΔS∞ = S∞ − S₀ (TL-06/TL-08). Rộng hơn ⇒ số liệu chưa đủ
    /// xác định độ lún cuối cùng – phương pháp "không áp dụng" thay vì công bố một con số kém tin cậy. Tham số THỐNG KÊ, không phải ngưỡng an toàn.
    /// </summary>
    public const double MaxCiHalfWidthRatio = 0.25;

    /// <summary>Khoảng tin cậy [lo; hi] của S∞ quá rộng so với ΔS∞ ⇒ ToolException.</summary>
    internal static void CheckPrecision(double dsInf, double lo, double hi)
    {
        var rel = (hi - lo) / 2 / Math.Max(Math.Abs(dsInf), 1e-9);
        if (rel > MaxCiHalfWidthRatio)
            throw new ToolException(Lx.T($"Khoảng tin cậy 95 % của S∞ [{lo:0.#}; {hi:0.#}] mm rộng ±{rel * 100:0} % độ lún cố kết (> ±{MaxCiHalfWidthRatio * 100:0} %): số liệu chưa đủ để xác định độ lún cuối cùng – cần quan trắc thêm",
                $"The 95 % confidence interval of S∞ [{lo:0.#}; {hi:0.#}] mm is ±{rel * 100:0} % of the consolidation settlement (> ±{MaxCiHalfWidthRatio * 100:0} %): the data cannot yet determine the final settlement – keep monitoring"));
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
