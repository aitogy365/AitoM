namespace AitoMonitoring.Domain.Tools;

/// <summary>Một lần đo lún: ngày, độ lún S (mm, dương = lún xuống).</summary>
public sealed record SettleRow(DateOnly Date, double S);

/// <summary>
/// Start: ngày bắt đầu cố kết (kết thúc gia tải) – mặc định lần đo đầu. DrainageM: chiều dài đường thấm H_dr (m) – cần cho Cv và Terzaghi.
/// AsaokaStepDays: bước thời gian Δt của Asaoka (0 = tự chọn).
/// </summary>
public sealed record SettleOptions(DateOnly? Start = null, double? DrainageM = null, int AsaokaStepDays = 0);

public sealed record SettlePoint(DateOnly Date, double S);
public sealed record XY(double X, double Y);
public sealed record SettleMethod(string Method, bool Ok, double? Ultimate, double? DegreeNow, double? CvM2PerYear, DateOnly? T90, double? R2, double? RmseMm,
    string Detail, IReadOnlyList<SettlePoint> Curve)
{
    /// <summary>HYPERBOLIC · ASAOKA · TERZAGHI – giao diện/kiểm thử dựa vào mã, Method chỉ để hiển thị theo ngôn ngữ.</summary>
    public string Code { get; init; } = "";
}
public sealed record SettleResult(DateOnly Start, double S0, DateOnly Last, double SLast, int Used, IReadOnlyList<SettleMethod> Methods,
    double? UltimateMean, double? SpreadPct, IReadOnlyList<XY> AsaokaPairs, double? AsaokaB0, double? AsaokaB1, int AsaokaStep, IReadOnlyList<string> Notes);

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
        List<SettlePoint> Curve(Func<double, double> f, double tEnd) =>
            Enumerable.Range(0, 121).Select(i => { var t = tEnd * i / 120; return new SettlePoint(DateOnly.FromDayNumber(start.DayNumber + (int)Math.Round(t)), f(t)); }).ToList();
        double Rmse(Func<double, double> f) => Math.Sqrt(used.Average(r => Math.Pow(f(Dt(r.Date)) - r.S, 2)));
        double R2(Func<double, double> f) => LinAlg.R2(used.Select(r => r.S).ToList(), used.Select(r => f(Dt(r.Date))).ToList());

        // 1. Hyperbol: t/ΔS = α + β·t
        try
        {
            var pts = used.Where(r => r.S - s0 > 1e-9).Select(r => (t: Dt(r.Date), y: Dt(r.Date) / (r.S - s0))).ToList();
            if (pts.Count < 4) throw new ToolException(Lx.T("không đủ điểm có độ lún tăng", "not enough points with increasing settlement"));
            var a = new double[pts.Count, 2]; var l = new double[pts.Count];
            for (var i = 0; i < pts.Count; i++) { a[i, 0] = 1; a[i, 1] = pts[i].t; l[i] = pts[i].y; }
            var ls = LinAlg.LeastSquares(a, l);
            double al = ls.X[0], be = ls.X[1];
            if (!(be > 0)) throw new ToolException(Lx.T("độ dốc β ≤ 0 – lún chưa có dấu hiệu tắt dần", "slope β ≤ 0 – settlement shows no sign of levelling off"));
            var sult = s0 + 1 / be;
            double F(double t) => t <= 0 ? s0 : s0 + t / (al + be * t);
            // U = 90 %: t/(α+βt) = 0,9/β → t = 0,9·α/(0,1·β)
            var t90 = al > 0 ? 9 * al / be : (double?)null;
            methods.Add(new SettleMethod(HyperName, true, sult, (last.S - s0) / (sult - s0), null, t90 is { } x ? Day(start, x) : null,
                R2(F), Rmse(F), Lx.T($"t/ΔS = {al:0.####} + {be:0.######}·t (t: ngày, ΔS: mm)", $"t/ΔS = {al:0.####} + {be:0.######}·t (t: days, ΔS: mm)"), Curve(F, horizon)) { Code = "HYPERBOLIC" });
        }
        catch (ToolException e) { methods.Add(new SettleMethod(HyperName, false, null, null, null, null, null, null, Lx.T($"Không áp dụng được: {e.Message}.", $"Not applicable: {e.Message}."), []) { Code = "HYPERBOLIC" }); }

        // 2. Asaoka: S_i = β0 + β1·S_{i−1} trên lưới thời gian đều Δt
        var span = Dt(last.Date);
        var step = o.AsaokaStepDays > 0 ? o.AsaokaStepDays : Math.Max(1, (int)Math.Round(span / 15.0));
        List<XY> pairs = [];
        double? b0 = null, b1 = null;
        try
        {
            var grid = new List<double>();
            for (var t = 0.0; t <= span + 1e-9; t += step) grid.Add(Interp(rows, DateOnly.FromDayNumber(start.DayNumber + (int)Math.Round(t))));
            if (grid.Count < 6) throw new ToolException(Lx.T($"bước Δt = {step} ngày quá lớn – chỉ có {grid.Count} mốc", $"step Δt = {step} days is too large – only {grid.Count} points"));
            pairs = grid.Skip(1).Select((s, i) => new XY(grid[i], s)).ToList();
            // Asaoka chỉ đúng ở giai đoạn cuối cố kết (số hạng mũ đầu tiên chi phối, đồ thị Sᵢ–Sᵢ₋₁ thẳng): hồi quy nửa sau của chuỗi, tối thiểu 5 cặp
            var fitPairs = pairs.Skip(Math.Max(0, Math.Min(pairs.Count / 2, pairs.Count - 5))).ToList();
            var a = new double[fitPairs.Count, 2]; var l = new double[fitPairs.Count];
            for (var i = 0; i < fitPairs.Count; i++) { a[i, 0] = 1; a[i, 1] = fitPairs[i].X; l[i] = fitPairs[i].Y; }
            var ls = LinAlg.LeastSquares(a, l);
            b0 = ls.X[0]; b1 = ls.X[1];
            if (!(b1 > 0 && b1 < 1)) throw new ToolException(Lx.T($"β1 = {b1:0.0000} ngoài (0; 1) – chuỗi chưa hội tụ về độ lún cuối", $"β1 = {b1:0.0000} outside (0; 1) – the series is not converging to a final settlement"));
            var sult = b0.Value / (1 - b1.Value);
            var bb1 = b1.Value;
            double F(double t) => sult - (sult - s0) * Math.Pow(bb1, t / step);
            double? cv = o.DrainageM is { } h ? -4 * h * h * Math.Log(bb1) / (Math.PI * Math.PI * step) * 365.25 : null;
            // U = 90 % theo đường mũ của Asaoka: β1^(t/Δt) = 0,1
            var t90 = step * Math.Log(0.1) / Math.Log(bb1);
            methods.Add(new SettleMethod("Asaoka", true, sult, (last.S - s0) / (sult - s0), cv, Day(start, t90), R2(F), Rmse(F),
                Lx.T($"S(i) = {b0:0.###} + {b1:0.#####}·S(i−1), Δt = {step} ngày, hồi quy {fitPairs.Count}/{pairs.Count} cặp cuối (giai đoạn cuối cố kết; R²/RMSE tính trên toàn chuỗi nên thấp hơn ở giai đoạn đầu)",
                     $"S(i) = {b0:0.###} + {b1:0.#####}·S(i−1), Δt = {step} days, regression on the last {fitPairs.Count}/{pairs.Count} pairs (late consolidation stage; R²/RMSE are computed on the whole series, hence lower in the early stage)")
                + (cv is { } c ? Lx.T($"; Cv = −4H²·ln β1/(π²Δt) = {c:0.###} m²/năm", $"; Cv = −4H²·ln β1/(π²Δt) = {c:0.###} m²/year") : Lx.T("; nhập chiều dài đường thấm để tính Cv", "; enter the drainage path length to compute Cv")), Curve(F, horizon)) { Code = "ASAOKA" });
        }
        catch (ToolException e) { methods.Add(new SettleMethod("Asaoka", false, null, null, null, null, null, null, Lx.T($"Không áp dụng được: {e.Message}.", $"Not applicable: {e.Message}."), []) { Code = "ASAOKA" }); }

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
        if (dmin < 0.6) notes.Add(Lx.T($"Độ cố kết hiện tại chỉ khoảng {dmin * 100:0}% – dự báo độ lún cuối cùng còn kém tin cậy (thường cần U ≥ 60 %).", $"The current degree of consolidation is only about {dmin * 100:0}% – the final settlement forecast is still unreliable (usually U ≥ 60 % is needed)."));
        var gaps = rows.Zip(rows.Skip(1)).Select(z => z.Second.Date.DayNumber - z.First.Date.DayNumber).ToList();
        if (gaps.Count > 0 && gaps.Max() > 5 * Math.Max(1, gaps.OrderBy(x => x).ElementAt(gaps.Count / 2))) notes.Add(Lx.T("Có khoảng trống lớn giữa các lần đo – Asaoka dùng nội suy tuyến tính trong khoảng trống.", "There are large gaps between readings – Asaoka interpolates linearly across them."));
        return new SettleResult(start, s0, last.Date, last.S, used.Count, methods, meanU, spread, pairs, b0, b1, step, notes);
    }

    private static string HyperName => Lx.T("Hyperbol", "Hyperbolic");
    private static string TerzName => Lx.T("Terzaghi (khớp Cv)", "Terzaghi (Cv fit)");

    /// <summary>Ngày sau mốc bắt đầu t ngày; xa hơn 100 năm → null (hiển thị "> 100 năm").</summary>
    private static DateOnly? Day(DateOnly start, double t) => double.IsFinite(t) && t >= 0 && t <= 36525 ? DateOnly.FromDayNumber(start.DayNumber + (int)Math.Round(t)) : null;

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
