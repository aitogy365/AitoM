using AitoMonitoring.Domain.Tools;

namespace AitoMonitoring.Domain.Forecast;

/// <summary>
/// LÕI DÙNG CHUNG HST (chủ dự án 28/11/2026: "hợp nhất mã trùng HST cũ với HST mới") – một nơi duy nhất định nghĩa mô hình
/// y = a0 + Σ aᵢ·zⁱ + [Σ (bⱼ·sin jS + cⱼ·cos jS) | d1·T] + c1·θ + c2·ln(1 + θ),
/// z = (Hmax − H)/(Hmax − Hmin) (Hmin, Hmax CHỈ từ tập huấn luyện; tương đương h/h_ref của R07.1 sau một phép biến đổi tuyến tính),
/// S = 2π·t/P theo THỜI GIAN LỊCH LIÊN TỤC (t = ngày kể từ 01/01/2000 00:00 UTC, P = 365,2425 ngày – đúng pha qua năm nhuận, không nhảy tại 31/12),
/// θ = τ/τ_ref, τ = ngày kể từ lần đo đầu (≥ 0), τ_ref = 100 ngày (R07.1 §2: d1·τ + d2·log(1 + τ/τ_ref)).
/// Phiên bản thuật toán <see cref="Version"/> (HST-2, 30/11/2026 – chủ dự án Q5 "sửa lõi"; HST-1 dùng ngày-trong-năm/365,25 và ln θ).
/// Dùng bởi: Tools "Phân tích HST" (HstModel – thêm kiểm định t, F, Durbin–Watson, đòn bẩy) và mô hình dự báo HST/HTT/HST động (Hydrostatic).
/// </summary>
public static class HstCore
{
    public const string Version = "HST-2";
    /// <summary>Chu kỳ năm (ngày) – năm Gregory trung bình.</summary>
    public const double Year = 365.2425;
    /// <summary>τ_ref (ngày) của thành phần thời gian.</summary>
    public const double TauRef = 100.0;
    private static readonly DateTimeOffset Epoch = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
    /// <summary>Pha mùa S (rad) theo thời gian lịch liên tục.</summary>
    public static double SeasonPhase(DateTimeOffset t) => 2 * Math.PI * ((t - Epoch).TotalDays / Year);

    /// <param name="Temperature">true = HTT: thay thành phần mùa bằng nhiệt độ d1·T.</param>
    public sealed record Spec(int HDegree, int Harmonics, bool TimeLinear, bool TimeLog, bool Temperature = false);
    public sealed record Obs(DateTimeOffset T, double H, double Y, double Tc = 0);
    /// <summary>GroupCode: C hằng số · H thủy tĩnh · S mùa · R nhiệt độ · T thời gian.</summary>
    public sealed record Term(string Name, string GroupCode);

    public sealed record Fit(Spec S, double HMin, double HMax, DateTimeOffset T0, IReadOnlyList<Term> Terms, LsqResult Ls, IReadOnlyList<Obs> Rows, double[] Fitted)
    {
        public double[] Row(DateTimeOffset t, double h, double tc = 0) => HstCore.Row(S, HMin, HMax, T0, t, h, tc);
        public double Predict(DateTimeOffset t, double h, double tc = 0) { var x = Row(t, h, tc); double s = 0; for (var j = 0; j < x.Length; j++) s += x[j] * Ls.X[j]; return s; }
        public double Sigma => Math.Sqrt(Ls.Omega / Math.Max(1, Ls.Dof));
        public double R2 => LinAlg.R2(Rows.Select(r => r.Y).ToList(), Fitted);
    }

    public static string GroupName(string code) => code switch
    {
        "H" => Lx.T("Thủy tĩnh", "Hydrostatic"), "S" => Lx.T("Mùa", "Seasonal"), "R" => Lx.T("Nhiệt độ", "Temperature"), "T" => Lx.T("Thời gian", "Time"), _ => Lx.T("Hằng số", "Constant"),
    };

    public static List<Term> Terms(Spec s)
    {
        var t = new List<Term> { new(Lx.T("a0 (hằng số)", "a0 (constant)"), "C") };
        for (var i = 1; i <= s.HDegree; i++) t.Add(new($"a{i} · z^{i}", "H"));
        if (s.Temperature) t.Add(new("d1 · T", "R"));
        else for (var j = 1; j <= s.Harmonics; j++) { t.Add(new($"b{j} · sin({j}S)", "S")); t.Add(new($"c{j} · cos({j}S)", "S")); }
        if (s.TimeLinear) t.Add(new("c1 · θ", "T"));
        if (s.TimeLog) t.Add(new("c2 · ln(1 + θ)", "T"));
        return t;
    }

    public static double[] Row(Spec s, double hmin, double hmax, DateTimeOffset t0, DateTimeOffset t, double h, double tc)
    {
        var z = (hmax - h) / (hmax - hmin);
        var sa = SeasonPhase(t);
        var th = Math.Max(0, (t - t0).TotalDays) / TauRef;
        var x = new List<double>(12) { 1 };
        for (var i = 1; i <= s.HDegree; i++) x.Add(Math.Pow(z, i));
        if (s.Temperature) x.Add(tc);
        else for (var j = 1; j <= s.Harmonics; j++) { x.Add(Math.Sin(j * sa)); x.Add(Math.Cos(j * sa)); }
        if (s.TimeLinear) x.Add(th);
        if (s.TimeLog) x.Add(Math.Log(1 + th));
        return [.. x];
    }

    /// <summary>Kiểm tra + giải bình phương nhỏ nhất. Lỗi: ForecastException (INVALID_OPTION, MODEL_NOT_APPLICABLE, INSUFFICIENT_DATA).</summary>
    public static Fit Solve(Spec s, IReadOnlyList<Obs> input)
    {
        if (s.HDegree is < 1 or > 4) throw new ForecastException("INVALID_OPTION", Lx.T("Bậc đa thức mực nước phải từ 1 đến 4.", "The water level polynomial degree must be 1 to 4."));
        if (s.Harmonics is < 0 or > 2) throw new ForecastException("INVALID_OPTION", Lx.T("Số cặp điều hòa mùa phải từ 0 đến 2.", "Seasonal harmonic pairs must be 0 to 2."));
        var rows = input.Where(r => double.IsFinite(r.H) && double.IsFinite(r.Y) && double.IsFinite(r.Tc)).OrderBy(r => r.T).ToList();
        var terms = Terms(s); var p = terms.Count;
        if (rows.Count > 0)
        {
            double lo = rows.Min(r => r.H), hi = rows.Max(r => r.H);
            if (hi - lo < 1e-6) throw new ForecastException("MODEL_NOT_APPLICABLE", Lx.T("Mực nước không thay đổi – không tách được thành phần thủy tĩnh.", "The water level does not vary – the hydrostatic component cannot be separated."));
            var span = (rows[^1].T - rows[0].T).TotalDays / 365.25;
            if (!s.Temperature && s.Harmonics > 0 && span < 1)
                throw new ForecastException("INSUFFICIENT_DATA", Lx.T($"Số liệu chỉ dài {span * 12:0.#} tháng – cần ít nhất 1 năm để tách thành phần mùa (hoặc đặt số cặp điều hòa = 0).",
                    $"The data covers only {span * 12:0.#} months – at least 1 year is needed to separate the seasonal component (or set harmonic pairs = 0)."));
        }
        if (rows.Count < p + 5) throw new ForecastException("INSUFFICIENT_DATA", Lx.T($"Cần ít nhất {p + 5} lần đo cho {p} hệ số; hiện có {rows.Count}.", $"At least {p + 5} readings are needed for {p} coefficients; got {rows.Count}."));
        double hmin = rows.Min(r => r.H), hmax = rows.Max(r => r.H); var t0 = rows[0].T;
        var a = new double[rows.Count, p]; var l = new double[rows.Count];
        for (var i = 0; i < rows.Count; i++) { var x = Row(s, hmin, hmax, t0, rows[i].T, rows[i].H, rows[i].Tc); for (var j = 0; j < p; j++) a[i, j] = x[j]; l[i] = rows[i].Y; }
        var ls = LinAlg.LeastSquares(a, l);
        var fitted = new double[rows.Count];
        for (var i = 0; i < rows.Count; i++) { double v = 0; for (var j = 0; j < p; j++) v += a[i, j] * ls.X[j]; fitted[i] = v; }
        return new Fit(s, hmin, hmax, t0, terms, ls, rows, fitted);
    }
}

/// <summary>
/// LÕI DÙNG CHUNG HYPERBOL (chủ dự án 28/11/2026: "hợp nhất Hyperbol cũ với Hyperbol mới"): (t − t₀)/(y − y₀) = a + b·(t − t₀),
/// y(t) = y₀ + t/(a + b·t), y∞ = y₀ + 1/b; 90 % của (y∞ − y₀) tại t = 9a/b. Chỉ dùng điểm t &gt; 0 và y − y₀ &gt; 0; ≥ 4 điểm; b &gt; 0 (không ép tiệm cận).
/// Dùng bởi: Tools "Asaoka · Hyperbol · Terzaghi" (SettlementForecast) và mô hình dự báo HYPERBOLIC (Asymptotic).
/// </summary>
public static class HyperbolicCurve
{
    public sealed record Fit(double Y0, double A, double B, int N)
    {
        public double YInf => Y0 + 1 / B;
        public double At(double t) => t <= 0 ? Y0 : Y0 + t / (A + B * t);
        /// <summary>Thời điểm (kể từ t₀) đạt 90 % độ tăng cuối theo mô hình; null khi a ≤ 0.</summary>
        public double? T90 => A > 0 ? 9 * A / B : null;
    }

    public static Fit Solve(IEnumerable<(double T, double Y)> points, double y0)
    {
        var pts = points.Where(p => p.T > 0 && p.Y - y0 > 1e-9).ToList();
        if (pts.Count < 4) throw new ForecastException("MODEL_NOT_APPLICABLE", Lx.T("Không đủ điểm có giá trị tăng (cần ≥ 4) để khớp hyperbol.", "Not enough increasing points (≥ 4 needed) for a hyperbolic fit."));
        var a = new double[pts.Count, 2]; var l = new double[pts.Count];
        for (var i = 0; i < pts.Count; i++) { a[i, 0] = 1; a[i, 1] = pts[i].T; l[i] = pts[i].T / (pts[i].Y - y0); }
        var ls = LinAlg.LeastSquares(a, l);
        if (!(ls.X[1] > 0)) throw new ForecastException("MODEL_NOT_APPLICABLE", Lx.T("Độ dốc b ≤ 0 – chuỗi chưa có dấu hiệu tắt dần (không ép tiệm cận).", "Slope b ≤ 0 – the series shows no sign of levelling off (no forced asymptote)."));
        return new Fit(y0, ls.X[0], ls.X[1], pts.Count);
    }
}
