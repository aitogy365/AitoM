using AitoMonitoring.Domain.Tools;

namespace AitoMonitoring.Domain.Forecast;

/// <summary>
/// Dữ liệu huấn luyện: chuỗi mục tiêu Y và các chuỗi điều khiển (mực nước H, nhiệt độ T, tải, nước ngầm…) theo tên.
/// Đồng bộ thời gian (ICD "quy tắc rõ"): giá trị điều khiển tại thời điểm của Y = lần đo điều khiển GẦN NHẤT trong ±ToleranceDays
/// (không nội suy); không có → mẫu Y đó bị bỏ và được đếm.
/// </summary>
public sealed record SeriesSet(IReadOnlyList<ObsPoint> Y, IReadOnlyDictionary<string, IReadOnlyList<ObsPoint>> Drivers, double ToleranceDays = 1);

/// <summary>Kịch bản tương lai: giá trị điều khiển tại thời điểm t (null = không có → lỗi MISSING_DRIVER).</summary>
public delegate double? Scenario(string driver, DateTimeOffset t);

/// <summary>Mô hình đã hiệu chỉnh: dự báo các thời điểm tương lai từ gốc (lần đo cuối dùng để hiệu chỉnh).</summary>
public interface IFittedModel
{
    string Code { get; }
    DateTimeOffset Origin { get; }
    double OriginValue { get; }
    IReadOnlyList<(string Name, double Value)> Coefficients { get; }
    double Sigma { get; }
    double? R2 { get; }
    int N { get; }
    IReadOnlyList<string> Notes { get; }
    IReadOnlyList<string> Drivers { get; }
    double[] Forecast(IReadOnlyList<DateTimeOffset> times, Scenario s);
}

public delegate IFittedModel ModelFitter(SeriesSet data, DateTimeOffset origin);

public static class Align
{
    public static double? Nearest(IReadOnlyList<ObsPoint> s, DateTimeOffset t, double tolDays)
    {
        // s đã sắp theo thời gian – tìm nhị phân
        int lo = 0, hi = s.Count - 1;
        if (hi < 0) return null;
        while (lo < hi) { var mid = (lo + hi) / 2; if (s[mid].T < t) lo = mid + 1; else hi = mid; }
        ObsPoint? best = null; var bd = double.MaxValue;
        foreach (var i in new[] { lo - 1, lo })
            if (i >= 0 && i < s.Count && s[i].V is not null) { var d = Math.Abs((s[i].T - t).TotalDays); if (d < bd) { bd = d; best = s[i]; } }
        return best is not null && bd <= tolDays + 1e-9 ? best.V : null;
    }

    public static List<ObsPoint> Clean(IEnumerable<ObsPoint> s) =>
        [.. s.Where(p => p.V is { } v && double.IsFinite(v)).GroupBy(p => p.T).Select(g => g.Last()).OrderBy(p => p.T)];

    /// <summary>Trung bình theo ngày (chuỗi dẫn xuất, không phải số đo gốc); ngày không có số đo → null (không điền).</summary>
    public static List<ObsPoint> Daily(IReadOnlyList<ObsPoint> s, DateTimeOffset from, DateTimeOffset to) => Grid(s, from, to, 1);

    /// <summary>Bước lưới = khoảng đo trung vị (ngày, làm tròn, ≥ 1) – cho mô hình tự hồi quy trên chuỗi đo thưa.</summary>
    public static int MedianStepDays(IReadOnlyList<ObsPoint> s)
    {
        var g = s.Zip(s.Skip(1)).Select(z => (z.Second.T - z.First.T).TotalDays).Where(d => d > 0).Order().ToList();
        return g.Count == 0 ? 1 : Math.Max(1, (int)Math.Round(g[g.Count / 2]));
    }

    /// <summary>Trung bình theo ô lưới step ngày (chuỗi dẫn xuất); ô không có số đo → null.</summary>
    public static List<ObsPoint> Grid(IReadOnlyList<ObsPoint> s, DateTimeOffset from, DateTimeOffset to, int step)
    {
        var d0 = new DateTimeOffset(from.UtcDateTime.Date, TimeSpan.Zero);
        var n = (int)Math.Floor((to - d0).TotalDays / step) + 1;
        var sum = new double[Math.Max(0, n)]; var cnt = new int[Math.Max(0, n)];
        foreach (var p in s)
        {
            if (p.V is not { } v) continue;
            var i = (int)Math.Floor((p.T - d0).TotalDays / step);
            if (i >= 0 && i < n) { sum[i] += v; cnt[i]++; }
        }
        return [.. Enumerable.Range(0, Math.Max(0, n)).Select(i => new ObsPoint(d0.AddDays(i * step + step / 2.0), cnt[i] > 0 ? sum[i] / cnt[i] : null))];
    }
}

// ============================================================ M01 – tiệm cận theo thời gian (ST M01, đất yếu)
/// <summary>
/// Hyperbol: y = y0 + t/(a + b·t); Mũ: y = A − B·e^(−t/τ); Gompertz: y = A·exp(−B·e^(−c·t)) (t ngày từ đầu cửa sổ).
/// "Không ép tiệm cận" (ST §5): tham số ra biên lưới / b ≤ 0 / A ≤ giá trị đo cuối → không phù hợp.
/// </summary>
public static class Asymptotic
{
    public const string Hyperbolic = "HYPERBOLIC", Exponential = "EXPONENTIAL", Gompertz = "GOMPERTZ";

    public static ModelFitter Fitter(string kind) => (data, origin) => Fit(kind, data, origin);

    public static IFittedModel Fit(string kind, SeriesSet data, DateTimeOffset origin)
    {
        var y = Align.Clean(data.Y.Where(p => p.T <= origin));
        if (y.Count < 5) throw new ForecastException("INSUFFICIENT_DATA", Lx.T("Cần ít nhất 5 lần đo.", "At least 5 readings are needed."));
        var t0 = y[0].T; double T(DateTimeOffset t) => (t - t0).TotalDays;
        var ts = y.Select(p => T(p.T)).ToArray(); var ys = y.Select(p => p.V!.Value).ToArray();
        Func<double, double> f; List<(string, double)> coef; var notes = new List<string>();
        switch (kind)
        {
            case Hyperbolic:
            {
                var y0 = ys[0];
                var idx = Enumerable.Range(1, ts.Length - 1).Where(i => ys[i] - y0 > 1e-9 && ts[i] > 0).ToList();
                if (idx.Count < 4) throw new ForecastException("MODEL_NOT_APPLICABLE", Lx.T("Chuỗi không tăng đủ để khớp hyperbol.", "The series does not increase enough for a hyperbolic fit."));
                var a = new double[idx.Count, 2]; var l = new double[idx.Count];
                for (var k = 0; k < idx.Count; k++) { a[k, 0] = 1; a[k, 1] = ts[idx[k]]; l[k] = ts[idx[k]] / (ys[idx[k]] - y0); }
                var ls = LinAlg.LeastSquares(a, l);
                double aa = ls.X[0], bb = ls.X[1];
                if (!(bb > 0)) throw new ForecastException("MODEL_NOT_APPLICABLE", Lx.T("Hệ số b ≤ 0 – chuỗi chưa có dạng tiệm cận (không ép tiệm cận).", "Coefficient b ≤ 0 – the series is not asymptotic (no forced asymptote)."));
                f = t => t <= 0 ? y0 : y0 + t / (aa + bb * t);
                coef = [("y0", y0), ("a", aa), ("b", bb), ("y∞", y0 + 1 / bb)];
                break;
            }
            case Exponential:
            {
                // dò τ theo thang log, A, B giải tuyến tính ở mỗi τ (variable projection)
                var span = Math.Max(1, ts[^1]);
                (double Sse, double A, double B) At(double tau)
                {
                    var a = new double[ts.Length, 2];
                    for (var i = 0; i < ts.Length; i++) { a[i, 0] = 1; a[i, 1] = -Math.Exp(-ts[i] / tau); }
                    var ls = LinAlg.LeastSquares(a, ys);
                    return (ls.Omega, ls.X[0], ls.X[1]);
                }
                var grid = Enumerable.Range(0, 121).Select(i => span * Math.Pow(10, -2 + 3.5 * i / 120.0)).ToList();
                var best = grid.Select((tau, i) => (tau, i, r: At(tau))).MinBy(z => z.r.Sse);
                if (best.i == 0 || best.i == grid.Count - 1) throw new ForecastException("MODEL_NOT_APPLICABLE", Lx.T("τ ra biên miền dò – chuỗi chưa có dạng tiệm cận mũ.", "τ hits the search boundary – the series is not exponential-asymptotic."));
                double lo = grid[best.i - 1], hi = grid[best.i + 1];
                for (var k = 0; k < 60; k++) { double m1 = lo + (hi - lo) * 0.382, m2 = lo + (hi - lo) * 0.618; if (At(m1).Sse < At(m2).Sse) hi = m2; else lo = m1; }
                var tauB = (lo + hi) / 2; var r = At(tauB);
                if (!(r.B > 0) || !(r.A > ys[^1] - 3 * Math.Sqrt(r.Sse / Math.Max(1, ts.Length - 3))))
                    throw new ForecastException("MODEL_NOT_APPLICABLE", Lx.T("Tiệm cận A không hợp lệ (≤ giá trị đo cuối hoặc B ≤ 0).", "The asymptote A is invalid (≤ last reading or B ≤ 0)."));
                f = t => r.A - r.B * Math.Exp(-t / tauB);
                coef = [("A (y∞)", r.A), ("B", r.B), ("τ (ngày)", tauB)];
                break;
            }
            case Gompertz:
            {
                if (ys.Any(v => !(v > 0))) throw new ForecastException("MODEL_NOT_APPLICABLE", Lx.T("Gompertz cần giá trị dương.", "Gompertz needs positive values."));
                var span = Math.Max(1, ts[^1]);
                (double Sse, double LnA, double B) At(double c)
                {
                    var a = new double[ts.Length, 2]; var l = ys.Select(v => Math.Log(v)).ToArray();
                    for (var i = 0; i < ts.Length; i++) { a[i, 0] = 1; a[i, 1] = -Math.Exp(-c * ts[i]); }
                    var ls = LinAlg.LeastSquares(a, l);
                    double lnA = ls.X[0], b = ls.X[1];
                    var sse = ts.Select((t, i) => Math.Pow(Math.Exp(lnA - b * Math.Exp(-c * t)) - ys[i], 2)).Sum();
                    return (sse, lnA, b);
                }
                var grid = Enumerable.Range(0, 121).Select(i => Math.Pow(10, -2 + 3.5 * i / 120.0) / span).ToList();
                var best = grid.Select((c, i) => (c, i, r: At(c))).MinBy(z => z.r.Sse);
                if (best.i == 0 || best.i == grid.Count - 1) throw new ForecastException("MODEL_NOT_APPLICABLE", Lx.T("c ra biên miền dò – chuỗi chưa có dạng Gompertz.", "c hits the search boundary – the series is not Gompertz-shaped."));
                double lo = grid[best.i - 1], hi = grid[best.i + 1];
                for (var k = 0; k < 60; k++) { double m1 = lo + (hi - lo) * 0.382, m2 = lo + (hi - lo) * 0.618; if (At(m1).Sse < At(m2).Sse) hi = m2; else lo = m1; }
                var cB = (lo + hi) / 2; var r = At(cB);
                if (!(r.B > 0)) throw new ForecastException("MODEL_NOT_APPLICABLE", Lx.T("B ≤ 0 – không phải đường tăng tiệm cận.", "B ≤ 0 – not an increasing asymptotic curve."));
                f = t => Math.Exp(r.LnA - r.B * Math.Exp(-cB * t));
                coef = [("A (y∞)", Math.Exp(r.LnA)), ("B", r.B), ("c (1/ngày)", cB)];
                break;
            }
            default: throw new ForecastException("NOT_SUPPORTED", kind);
        }
        var fit = ts.Select(f).ToArray();
        var sse2 = ys.Select((v, i) => (v - fit[i]) * (v - fit[i])).Sum();
        var sigma = Math.Sqrt(sse2 / Math.Max(1, ys.Length - coef.Count));
        return new Fitted(kind, y[^1].T, ys[^1], coef, sigma, LinAlg.R2(ys, fit), ys.Length, notes, [], (times, _) => [.. times.Select(t => f(T(t)))]);
    }
}

/// <summary>Kết quả hiệu chỉnh chung (bất biến) – dự báo bằng hàm đóng.</summary>
public sealed record Fitted(string Code, DateTimeOffset Origin, double OriginValue, IReadOnlyList<(string Name, double Value)> Coefficients, double Sigma, double? R2, int N,
    IReadOnlyList<string> Notes, IReadOnlyList<string> Drivers, Func<IReadOnlyList<DateTimeOffset>, Scenario, double[]> F) : IFittedModel
{
    public double[] Forecast(IReadOnlyList<DateTimeOffset> times, Scenario s) => F(times, s);
}

// ============================================================ A03–A05 – HST / HTT / HST động (đập)
/// <summary>
/// y = a0 + Σ aᵢ·zⁱ + [mùa: Σ bⱼ sin jS + cⱼ cos jS | HTT: d1·T] + c1·θ + c2·ln θ;
/// z = (Hmax − H)/(Hmax − Hmin) theo miền H của TẬP HUẤN LUYỆN (lưu lại để dự báo); HST động: H thay bằng H lọc mũ
/// Hf_k = e^(−Δt/τ)·Hf_(k−1) + (1 − e^(−Δt/τ))·H_k trên chuỗi mực nước (trạng thái khởi tạo = H đầu, bỏ 3τ khởi động); τ chọn theo AIC.
/// Ngoài miền H huấn luyện → dự báo gắn cờ ngoài miền (dịch vụ kiểm tra).
/// </summary>
public static class Hydrostatic
{
    public const string Hst = "HST", Htt = "HTT", HstDynamic = "HST_DYNAMIC";
    public const string H = "H", Temp = "T";
    public sealed record Options(int HDegree = 3, int Harmonics = 2, bool TimeLinear = true, bool TimeLog = true);

    public static ModelFitter Fitter(string kind, Options o) => (data, origin) => Fit(kind, data, origin, o);

    private static List<ObsPoint> Filtered(IReadOnlyList<ObsPoint> h, double tau)
    {
        var r = new List<ObsPoint>(h.Count); double? prev = null; DateTimeOffset pt = default;
        foreach (var p in h)
        {
            if (p.V is not { } v) continue;
            if (prev is null) prev = v; else { var a = Math.Exp(-(p.T - pt).TotalDays / tau); prev = a * prev + (1 - a) * v; }
            pt = p.T; r.Add(new ObsPoint(p.T, prev));
        }
        return r;
    }

    public static IFittedModel Fit(string kind, SeriesSet data, DateTimeOffset origin, Options o)
    {
        if (!data.Drivers.TryGetValue(H, out var hRaw)) throw new ForecastException("MISSING_DRIVER", Lx.T("Thiếu chuỗi mực nước thượng lưu (vai trò RESERVOIR_UP).", "Missing the upstream water level series (role RESERVOIR_UP)."));
        var hs = Align.Clean(hRaw);
        if (kind == Htt && !data.Drivers.ContainsKey(Temp)) throw new ForecastException("MISSING_DRIVER", Lx.T("HTT cần chuỗi nhiệt độ (AIR_TEMP/CONCRETE_TEMP) – không tự thay bằng 0.", "HTT needs a temperature series (AIR_TEMP/CONCRETE_TEMP) – never replaced by 0."));
        var taus = kind == HstDynamic ? new[] { 3.0, 7, 15, 30, 60, 90 } : [0.0];
        IFittedModel? best = null; double bestAic = double.MaxValue;
        foreach (var tau in taus)
        {
            var hUse = tau > 0 ? Filtered(hs, tau) : hs;
            var warm = tau > 0 && hs.Count > 0 ? hs[0].T.AddDays(3 * tau) : DateTimeOffset.MinValue;
            try
            {
                var m = FitOne(kind, data, origin, o, hUse, warm, tau, hs);
                var aic = m.N * Math.Log(Math.Max(1e-300, m.Sigma * m.Sigma)) + 2 * m.Coefficients.Count;
                if (aic < bestAic) { bestAic = aic; best = m; }
            }
            catch (ForecastException) when (taus.Length > 1) { }
        }
        return best ?? throw new ForecastException("INSUFFICIENT_DATA", Lx.T("Không đủ số liệu sau thời gian khởi động bộ lọc.", "Not enough data after the filter warm-up."));
    }

    private static IFittedModel FitOne(string kind, SeriesSet data, DateTimeOffset origin, Options o, List<ObsPoint> hUse, DateTimeOffset warm, double tau, List<ObsPoint> hRaw)
    {
        var tS = kind == Htt ? Align.Clean(data.Drivers[Temp]) : [];
        var rows = new List<(DateTimeOffset T, double Y, double H, double Tc)>(); var dropped = 0;
        foreach (var p in Align.Clean(data.Y.Where(x => x.T <= origin && x.T >= warm)))
        {
            var h = Align.Nearest(hUse, p.T, data.ToleranceDays); double? tc = kind == Htt ? Align.Nearest(tS, p.T, data.ToleranceDays) : 0;
            if (h is null || tc is null) { dropped++; continue; }
            rows.Add((p.T, p.V!.Value, h.Value, tc.Value));
        }
        var nTerms = 1 + o.HDegree + (kind == Htt ? 1 : 2 * o.Harmonics) + (o.TimeLinear ? 1 : 0) + (o.TimeLog ? 1 : 0);
        if (rows.Count < nTerms + 5) throw new ForecastException("INSUFFICIENT_DATA", Lx.T($"Cần ≥ {nTerms + 5} lần đo có mực nước đồng thời (±{data.ToleranceDays:0.#} ngày); có {rows.Count}.", $"≥ {nTerms + 5} readings with a simultaneous water level (±{data.ToleranceDays:0.#} d) are needed; got {rows.Count}."));
        double hmin = rows.Min(r => r.H), hmax = rows.Max(r => r.H);
        if (hmax - hmin < 1e-6) throw new ForecastException("MODEL_NOT_APPLICABLE", Lx.T("Mực nước không thay đổi – không tách được thành phần thủy tĩnh.", "The water level does not vary – the hydrostatic part cannot be separated."));
        var span = (rows[^1].T - rows[0].T).TotalDays / 365.25;
        if (kind != Htt && o.Harmonics > 0 && span < 1) throw new ForecastException("INSUFFICIENT_DATA", Lx.T($"Số liệu chỉ {span * 12:0.#} tháng – cần ≥ 1 năm để tách thành phần mùa.", $"Only {span * 12:0.#} months of data – ≥ 1 year is needed for the seasonal part."));
        var t0 = rows[0].T;
        var names = new List<string> { "a0" };
        for (var i = 1; i <= o.HDegree; i++) names.Add($"a{i}·z^{i}");
        if (kind == Htt) names.Add("d1·T"); else for (var j = 1; j <= o.Harmonics; j++) { names.Add($"b{j}·sin{j}S"); names.Add($"c{j}·cos{j}S"); }
        if (o.TimeLinear) names.Add("c1·θ"); if (o.TimeLog) names.Add("c2·lnθ");
        double[] X(DateTimeOffset t, double h, double tc)
        {
            var z = (hmax - h) / (hmax - hmin); var s = 2 * Math.PI * t.UtcDateTime.DayOfYear / 365.25; var th = Math.Max(0.01, ((t - t0).TotalDays + 1) / 100.0);
            var x = new List<double> { 1 };
            for (var i = 1; i <= o.HDegree; i++) x.Add(Math.Pow(z, i));
            if (kind == Htt) x.Add(tc); else for (var j = 1; j <= o.Harmonics; j++) { x.Add(Math.Sin(j * s)); x.Add(Math.Cos(j * s)); }
            if (o.TimeLinear) x.Add(th); if (o.TimeLog) x.Add(Math.Log(th));
            return [.. x];
        }
        var a = new double[rows.Count, names.Count]; var l = new double[rows.Count];
        for (var i = 0; i < rows.Count; i++) { var x = X(rows[i].T, rows[i].H, rows[i].Tc); for (var j = 0; j < names.Count; j++) a[i, j] = x[j]; l[i] = rows[i].Y; }
        var ls = LinAlg.LeastSquares(a, l);
        var fit = Enumerable.Range(0, rows.Count).Select(i => X(rows[i].T, rows[i].H, rows[i].Tc).Zip(ls.X).Sum(z => z.First * z.Second)).ToArray();
        var sigma = Math.Sqrt(ls.Omega / Math.Max(1, ls.Dof));
        var notes = new List<string> { Lx.T($"Miền mực nước huấn luyện: {hmin:0.00} – {hmax:0.00} m.", $"Training water level range: {hmin:0.00} – {hmax:0.00} m.") };
        if (dropped > 0) notes.Add(Lx.T($"{dropped} lần đo bị bỏ vì không có mực nước/nhiệt độ đồng thời.", $"{dropped} readings dropped for lack of a simultaneous level/temperature."));
        if (tau > 0) notes.Add(Lx.T($"HST động: τ = {tau:0} ngày (chọn theo AIC); bỏ 3τ đầu để khởi động bộ lọc.", $"Dynamic HST: τ = {tau:0} days (AIC); the first 3τ is skipped for filter warm-up."));
        if (ls.ConditionEstimate > 1e6) notes.Add(Lx.T("Biến giải thích gần cộng tuyến – nên giảm bậc mực nước.", "Explanatory variables are nearly collinear – reduce the level degree."));
        var coef = names.Select((n, j) => (n, ls.X[j])).ToList();
        coef.Add(("Hmin", hmin)); coef.Add(("Hmax", hmax)); if (tau > 0) coef.Add(("τ", tau));
        var lastH = hUse.LastOrDefault(p => p.T <= origin)?.V ?? hmin; var lastHT = hUse.LastOrDefault(p => p.T <= origin)?.T ?? origin;
        double[] F(IReadOnlyList<DateTimeOffset> times, Scenario sc)
        {
            var outp = new double[times.Count]; var hf = lastH; var ht = lastHT;
            for (var i = 0; i < times.Count; i++)
            {
                var hv = sc(H, times[i]) ?? throw new ForecastException("MISSING_DRIVER", Lx.T("Kịch bản thiếu mực nước tại thời điểm dự báo.", "The scenario lacks a water level at a forecast time."));
                if (tau > 0) { var al = Math.Exp(-Math.Max(0, (times[i] - ht).TotalDays) / tau); hf = al * hf + (1 - al) * hv; ht = times[i]; hv = hf; }
                double tc = 0;
                if (kind == Htt) tc = sc(Temp, times[i]) ?? throw new ForecastException("MISSING_DRIVER", Lx.T("Kịch bản thiếu nhiệt độ tại thời điểm dự báo.", "The scenario lacks a temperature at a forecast time."));
                outp[i] = X(times[i], hv, tc).Zip(ls.X).Sum(z => z.First * z.Second);
            }
            return outp;
        }
        return new Fitted(kind, rows[^1].T, rows[^1].Y, coef, sigma, LinAlg.R2(l, fit), rows.Count, notes, kind == Htt ? [H, Temp] : [H], F);
    }
}

// ============================================================ ARX (SP M01, ST M02, A05 dạng động)
/// <summary>
/// ARX trên lưới ngày (trung bình ngày – chuỗi dẫn xuất): y_t = c + Σ_{i=1..p} φᵢ·y_(t−i) + Σ_d Σ_{j=0..q} β_(d,j)·x_d,(t−j) + ε.
/// p ∈ {1, 2}, q ∈ {0, 1, 2, 3, 5, 7} chọn theo AIC trên tập huấn luyện (không nhìn dữ liệu tương lai). Kiểm tra ổn định (|nghiệm| &lt; 1).
/// Dự báo đệ quy: giá trị y quá khứ dùng số đo; tương lai dùng dự báo trước đó + điều khiển từ kịch bản.
/// </summary>
public static class Arx
{
    public const string Code = "ARX";

    public static ModelFitter Fitter(IReadOnlyList<string> drivers) => (data, origin) => Fit(data, origin, drivers);

    public static IFittedModel Fit(SeriesSet data, DateTimeOffset origin, IReadOnlyList<string> drivers)
    {
        var y0 = Align.Clean(data.Y.Where(p => p.T <= origin));
        if (y0.Count < 20) throw new ForecastException("INSUFFICIENT_DATA", Lx.T("ARX cần ≥ 20 lần đo.", "ARX needs ≥ 20 readings."));
        var from = y0[0].T; var to = y0[^1].T;
        var st = Align.MedianStepDays(y0);
        var yd = Align.Grid(y0, from, to, st);
        var xd = drivers.ToDictionary(d => d, d => Align.Grid(Align.Clean(data.Drivers.TryGetValue(d, out var s) ? s : throw new ForecastException("MISSING_DRIVER", Lx.T($"Thiếu chuỗi điều khiển {d}.", $"Missing driver series {d}."))), from.AddDays(-10 * st), to, st));
        IFittedModel? best = null; double bestAic = double.MaxValue;
        foreach (var p in new[] { 1, 2 })
            foreach (var q in drivers.Count == 0 ? [0] : new[] { 0, 1, 2, 3, 5, 7 })
            {
                var m = Try(yd, xd, drivers, p, q, from);
                if (m is null) continue;
                var aic = m.Value.N * Math.Log(Math.Max(1e-300, m.Value.S2)) + 2 * m.Value.Coef.Length;
                if (aic < bestAic) { bestAic = aic; best = Build(m.Value, yd, xd, drivers, p, q, from, y0, st); }
            }
        return best ?? throw new ForecastException("INSUFFICIENT_DATA", Lx.T("Không đủ ngày liên tục để hiệu chỉnh ARX.", "Not enough consecutive days to fit ARX."));
    }

    private static (double[] Coef, double S2, int N, double R2)? Try(List<ObsPoint> yd, Dictionary<string, List<ObsPoint>> xd, IReadOnlyList<string> drv, int p, int q, DateTimeOffset from)
    {
        var off = 10; // xd bắt đầu sớm hơn 10 ô lưới
        var rows = new List<double[]>(); var ys = new List<double>();
        for (var t = Math.Max(p, 0); t < yd.Count; t++)
        {
            if (yd[t].V is not { } yt) continue;
            var r = new List<double> { 1 }; var ok = true;
            for (var i = 1; i <= p && ok; i++) { if (yd[t - i].V is { } v) r.Add(v); else ok = false; }
            foreach (var d in drv)
                for (var j = 0; j <= q && ok; j++) { var k = t + off - j; if (k >= 0 && k < xd[d].Count && xd[d][k].V is { } v) r.Add(v); else ok = false; }
            if (!ok) continue;
            rows.Add([.. r]); ys.Add(yt);
        }
        var u = 1 + p + drv.Count * (q + 1);
        if (rows.Count < u + 10) return null;
        var a = new double[rows.Count, u]; for (var i = 0; i < rows.Count; i++) for (var j = 0; j < u; j++) a[i, j] = rows[i][j];
        try
        {
            var ls = LinAlg.LeastSquares(a, [.. ys]);
            var fit = rows.Select(r => r.Zip(ls.X).Sum(z => z.First * z.Second)).ToList();
            return (ls.X, ls.Omega / Math.Max(1, ls.Dof), rows.Count, LinAlg.R2(ys, fit));
        }
        catch (ToolException) { return null; }
    }

    private static IFittedModel Build((double[] Coef, double S2, int N, double R2) m, List<ObsPoint> yd, Dictionary<string, List<ObsPoint>> xd, IReadOnlyList<string> drv, int p, int q, DateTimeOffset from, List<ObsPoint> yRaw, int st)
    {
        var c = m.Coef;
        var notes = new List<string> { Lx.T($"ARX(p = {p}, q = {q}) trên trung bình mỗi {st} ngày (chuỗi dẫn xuất; bước = khoảng đo trung vị).", $"ARX(p = {p}, q = {q}) on {st}-day means (derived series; step = median sampling interval).") };
        var phiSum = c.Skip(1).Take(p).Sum(Math.Abs);
        bool stable = p == 1 ? Math.Abs(c[1]) < 1 : Math.Abs(c[2]) < 1 && c[1] + c[2] < 1 && c[2] - c[1] < 1;
        if (!stable) notes.Add(Lx.T("Phần tự hồi quy KHÔNG ổn định (nghiệm ngoài vòng tròn đơn vị) – dự báo dài hạn không tin cậy.", "The autoregressive part is NOT stable (roots outside the unit circle) – long-range forecasts are unreliable."));
        var names = new List<string> { "c" }; for (var i = 1; i <= p; i++) names.Add($"φ{i}"); foreach (var d in drv) for (var j = 0; j <= q; j++) names.Add($"β[{d},{j}]");
        var lastDay = yd.Count - 1; var day0 = new DateTimeOffset(from.UtcDateTime.Date, TimeSpan.Zero);
        double[] F(IReadOnlyList<DateTimeOffset> times, Scenario sc)
        {
            var maxT = times.Count == 0 ? lastDay : (int)Math.Floor((times.Max() - day0).TotalDays / st);
            var yy = new double?[Math.Max(maxT, lastDay) + 1];
            for (var i = 0; i < yd.Count; i++) yy[i] = yd[i].V;
            double X(string d, int day)
            {
                var k = day + 10;
                if (day <= lastDay && k >= 0 && k < xd[d].Count && xd[d][k].V is { } v) return v;
                return sc(d, day0.AddDays(day * st + st / 2.0)) ?? throw new ForecastException("MISSING_DRIVER", Lx.T($"Kịch bản thiếu {d}.", $"The scenario lacks {d}."));
            }
            for (var t = lastDay + 1; t < yy.Length; t++)
            {
                var v = c[0]; var idx = 1;
                for (var i = 1; i <= p; i++) v += c[idx++] * (yy[t - i] ?? yy[lastDay] ?? 0);
                foreach (var d in drv) for (var j = 0; j <= q; j++) v += c[idx++] * X(d, t - j);
                yy[t] = v;
            }
            return [.. times.Select(t => { var dd = (int)Math.Floor((t - day0).TotalDays / st); return dd <= lastDay ? yRaw[^1].V!.Value : yy[dd]!.Value; })];
        }
        return new Fitted(Code, yRaw[^1].T, yRaw[^1].V!.Value, [.. names.Select((n, i) => (n, c[i]))], Math.Sqrt(m.S2), m.R2, m.N, notes, drv, F);
    }
}

// ============================================================ Không gian trạng thái / Kalman (A06, EX03, SP M02, ST M03)
/// <summary>
/// Mô hình hồi quy động trên lưới ngày: y_t = μ_t + Σ β_d·x_d,t + v_t;  μ_(t+1) = μ_t + ν_t + w_t;  ν_(t+1) = ν_t (+ ω_t khi có xu thế).
/// β hằng (trạng thái không nhiễu). σv², σw², σω² ước lượng hợp lý cực đại theo lưới tỉ số nhiễu (q = σw²/σv²). Ngày thiếu: chỉ dự báo, không cập nhật.
/// Khả quan sát: cần biến điều khiển thay đổi trong tập huấn luyện (kiểm tra phương sai &gt; 0) – nếu không, bỏ β tương ứng và ghi chú.
/// </summary>
public static class Kalman
{
    public const string Code = "KALMAN";

    public static ModelFitter Fitter(IReadOnlyList<string> drivers, bool trend) => (data, origin) => Fit(data, origin, drivers, trend);

    public static IFittedModel Fit(SeriesSet data, DateTimeOffset origin, IReadOnlyList<string> drivers, bool trend)
    {
        var y0 = Align.Clean(data.Y.Where(p => p.T <= origin));
        if (y0.Count < 15) throw new ForecastException("INSUFFICIENT_DATA", Lx.T("Kalman cần ≥ 15 lần đo.", "Kalman needs ≥ 15 readings."));
        var from = y0[0].T; var to = y0[^1].T;
        var yd = Align.Daily(y0, from, to);
        var notes = new List<string> { Lx.T("Kalman hồi quy động trên trung bình ngày (chuỗi dẫn xuất).", "Dynamic-regression Kalman on daily means (derived series).") };
        var xd = new Dictionary<string, List<ObsPoint>>();
        foreach (var d in drivers)
        {
            var s = Align.Daily(Align.Clean(data.Drivers.TryGetValue(d, out var v) ? v : throw new ForecastException("MISSING_DRIVER", Lx.T($"Thiếu chuỗi {d}.", $"Missing series {d}."))), from, to);
            var vals = s.Where(p => p.V is not null).Select(p => p.V!.Value).ToList();
            if (vals.Count < 5 || vals.Max() - vals.Min() < 1e-9) { notes.Add(Lx.T($"Bỏ {d}: không thay đổi trong tập huấn luyện (không quan sát được).", $"{d} dropped: constant in training (unobservable).")); continue; }
            xd[d] = s;
        }
        var drv = xd.Keys.ToList();
        var nS = (trend ? 2 : 1) + drv.Count;
        (double LogL, double[] X, double[,] P, double S2) Run(double qw, double qn)
        {
            var x = new double[nS]; var P = new double[nS, nS];
            for (var i = 0; i < nS; i++) P[i, i] = 1e7; // khởi tạo khuếch tán
            x[0] = yd.First(p => p.V is not null).V!.Value;
            double ll = 0, sse = 0; int n = 0;
            for (var t = 0; t < yd.Count; t++)
            {
                // dự báo trạng thái
                if (t > 0)
                {
                    if (trend) { x[0] += x[1]; for (var j = 0; j < nS; j++) { P[0, j] += P[1, j]; } for (var i = 0; i < nS; i++) { P[i, 0] += P[i, 1]; } }
                    P[0, 0] += qw; if (trend) P[1, 1] += qn;
                }
                if (yd[t].V is not { } yt) continue;
                var h = new double[nS]; h[0] = 1; var ok = true;
                for (var k = 0; k < drv.Count; k++) { if (xd[drv[k]][t].V is { } xv) h[(trend ? 2 : 1) + k] = xv; else ok = false; }
                if (!ok) continue;
                double pred = 0; for (var i = 0; i < nS; i++) pred += h[i] * x[i];
                var ph = new double[nS]; for (var i = 0; i < nS; i++) for (var j = 0; j < nS; j++) ph[i] += P[i, j] * h[j];
                double f = 1; for (var i = 0; i < nS; i++) f += h[i] * ph[i]; // σv² = 1 (tỉ lệ), σ² ước lượng tập trung
                var e = yt - pred;
                if (t > nS + 2) { ll += Math.Log(f); sse += e * e / f; n++; }
                for (var i = 0; i < nS; i++) x[i] += ph[i] * e / f;
                for (var i = 0; i < nS; i++) for (var j = 0; j < nS; j++) P[i, j] -= ph[i] * ph[j] / f;
            }
            var s2 = n > 0 ? sse / n : 1;
            return (-0.5 * (n * Math.Log(Math.Max(1e-300, s2)) + ll), x, P, s2);
        }
        var grid = new[] { 1e-6, 1e-5, 1e-4, 1e-3, 1e-2, 0.03, 0.1, 0.3, 1, 3, 10 };
        var best = (from qw in grid from qn in trend ? grid.Where(g => g <= 0.1).ToArray() : [0.0] select (qw, qn, r: Run(qw, qn))).MaxBy(z => z.r.LogL);
        var sigma = Math.Sqrt(best.r.S2);
        notes.Add(Lx.T($"Tỉ số nhiễu q = σw²/σv² = {best.qw:G2}{(trend ? $", xu thế {best.qn:G2}" : "")} (hợp lý cực đại theo lưới).", $"Noise ratio q = σw²/σv² = {best.qw:G2}{(trend ? $", trend {best.qn:G2}" : "")} (grid maximum likelihood)."));
        var xs = best.r.X;
        var names = new List<string> { "μ (mức hiện tại)" }; if (trend) names.Add("ν (xu thế/ngày)"); names.AddRange(drv.Select(d => $"β[{d}]"));
        var lastDay = yd.Count - 1; var day0 = new DateTimeOffset(from.UtcDateTime.Date, TimeSpan.Zero);
        double[] F(IReadOnlyList<DateTimeOffset> times, Scenario sc) => [.. times.Select(t =>
        {
            var k = Math.Max(0, (t - day0).TotalDays - lastDay - 0.5);
            var v = xs[0] + (trend ? xs[1] * k : 0);
            for (var i = 0; i < drv.Count; i++) v += xs[(trend ? 2 : 1) + i] * (sc(drv[i], t) ?? throw new ForecastException("MISSING_DRIVER", Lx.T($"Kịch bản thiếu {drv[i]}.", $"The scenario lacks {drv[i]}.")));
            return v;
        })];
        return new Fitted(Code, y0[^1].T, y0[^1].V!.Value, [.. names.Select((n, i) => (n, xs[i]))], sigma, null, y0.Count, notes, drv, F);
    }
}
