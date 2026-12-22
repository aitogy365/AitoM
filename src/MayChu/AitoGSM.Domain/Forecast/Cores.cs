using AitoGSM.Domain.Tools;

namespace AitoGSM.Domain.Forecast;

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

/// <summary>
/// TL-07 (rà soát 22/12/2026): phương pháp Hyperbol cho LÚN CỐ KẾT theo Tan &amp; Chew (1996) / Sridharan &amp; cs. – khác đường cong hyperbol tổng quát
/// <see cref="HyperbolicCurve"/> (dùng cho mô hình dự báo HYPERBOLIC):
/// • chỉ khớp ĐOẠN THẲNG của đồ thị t/ΔS – t, ứng với U ≈ 60–90 % theo lời giải Terzaghi (tự dò lặp: ΔS∞ → chọn điểm có ΔS/ΔS∞ ∈ [0,6; 0,9] → khớp lại;
///   hoặc người dùng chọn tay); đoạn tự dò phải THẲNG thật: độ cong tương đối κ = 2c/(b + c) của t/ΔS = a + b·x + c·x² (x chuẩn hóa trên đoạn)
///   phải có bằng chứng: κ − 2σκ ∈ [−<see cref="MaxCurvature"/>; <see cref="MaxCurvature"/>] – giai đoạn đầu cố kết (U &lt; 60 %) lõm, κ ≈ −0,2…−0,7;
/// • độ dốc β của đoạn thẳng lớn hơn 1/ΔS∞ thật: ΔS∞ = R_f/β với R_f = <see cref="CorrectionFactor"/> (Tan &amp; Chew 1996: 0,818 cho cố kết một chiều;
///   khớp lại trên lời giải Terzaghi U 60–90 % được 0,821);
/// • đường dự báo: trong khoảng số liệu theo đường thẳng đã khớp; sau lần đo cuối theo hyperbol có tiệm cận ΔS∞ đã hiệu chỉnh, nối liên tục tại lần đo cuối.
/// </summary>
public static class HyperbolicSettlement
{
    /// <summary>Hệ số hiệu chỉnh độ dốc đoạn thẳng (Tan &amp; Chew 1996, ≈ 0,82): ΔS∞ = R_f/β.</summary>
    public const double CorrectionFactor = 0.82;
    /// <summary>Khoảng độ cố kết của đoạn thẳng (Tan &amp; Chew 1996).</summary>
    public const double ULo = 0.6, UHi = 0.9;
    public const int MinPoints = 4;
    /// <summary>Độ cong tương đối lớn nhất của một "đoạn thẳng" (lời giải Terzaghi U 60–90 %: |κ| ≈ 0,02; U 30–45 %: κ ≈ −0,39).</summary>
    public const double MaxCurvature = 0.15;

    /// <param name="Raw">Đường thẳng t/ΔS = α + β·t khớp trên đoạn (chưa hiệu chỉnh).</param>
    /// <param name="Curvature">κ của đoạn (null khi &lt; 5 điểm); CurvatureSigma = độ lệch chuẩn của κ.</param>
    public sealed record Result(HyperbolicCurve.Fit Raw, double SegFrom, double SegTo, int N, bool Auto, double TLast, double? Curvature, double? CurvatureSigma)
    {
        /// <summary>ΔS∞ đã hiệu chỉnh = R_f/β.</summary>
        public double DsInf => CorrectionFactor / Raw.B;
        public double SInf => Raw.Y0 + DsInf;
        /// <summary>Tiệm cận chưa hiệu chỉnh S₀ + 1/β (chỉ để đối chiếu).</summary>
        public double RawSInf => Raw.YInf;
        private double BetaF => Raw.B / CorrectionFactor;
        private double DsLast => TLast / (Raw.A + Raw.B * TLast);
        private double AlphaF => TLast / DsLast - BetaF * TLast;

        /// <summary>Độ lún theo mô hình tại t (ngày kể từ bắt đầu cố kết); null khi đường thẳng không xác định ở t (ngoài miền, mẫu số ≤ 0).</summary>
        public double? At(double t)
        {
            if (t <= 0) return Raw.Y0;
            if (t <= TLast) { var d = Raw.A + Raw.B * t; return d > 0 ? Raw.Y0 + t / d : null; }
            return Raw.Y0 + t / (AlphaF + BetaF * t);
        }

        /// <summary>Thời điểm (ngày) đạt độ cố kết u theo ΔS∞ đã hiệu chỉnh; 0 nếu đạt trước miền xác định; null nếu không đạt.</summary>
        public double? TimeTo(double u)
        {
            if (!(u > 0 && u < 1)) return null;
            var ds = u * DsInf;
            if (ds <= DsLast)
            {
                var den = 1 - Raw.B * ds;
                return den > 0 ? Math.Max(0, Raw.A * ds / den) : null;
            }
            var d2 = 1 - BetaF * ds;
            return d2 > 0 ? Math.Max(TLast, AlphaF * ds / d2) : null;
        }
    }

    /// <param name="points">(t, S) với t ngày kể từ bắt đầu cố kết.</param>
    /// <param name="manual">Đoạn chọn tay [từ; đến] (ngày) – null = tự dò.</param>
    public static Result Solve(IReadOnlyList<(double T, double Y)> points, double y0, double tLast, (double From, double To)? manual)
    {
        var p = points.Where(q => q.T > 0 && q.Y - y0 > 1e-9).OrderBy(q => q.T).ToList();
        if (manual is { } m)
        {
            var seg = p.Where(q => q.T >= m.From - 1e-9 && q.T <= m.To + 1e-9).ToList();
            if (seg.Count < MinPoints)
                throw new ForecastException("MODEL_NOT_APPLICABLE", Lx.T($"Đoạn thẳng chọn tay chỉ có {seg.Count} lần đo có độ lún tăng (cần ≥ {MinPoints}).", $"The manually chosen straight segment has only {seg.Count} readings with increasing settlement (≥ {MinPoints} needed)."));
            var (k1, kt1) = Curvature(seg, y0);
            return new Result(HyperbolicCurve.Solve(seg, y0), seg[0].T, seg[^1].T, seg.Count, false, tLast, k1, kt1);
        }
        var raw = HyperbolicCurve.Solve(p, y0);
        var cur = p;
        for (var it = 0; it < 30; it++)
        {
            var ds = CorrectionFactor / raw.B;
            var sel = p.Where(q => (q.Y - y0) / ds is >= ULo and <= UHi).ToList();
            if (sel.Count < MinPoints)
                throw new ForecastException("MODEL_NOT_APPLICABLE", Lx.T($"Chưa có đủ {MinPoints} lần đo trên đoạn thẳng của đồ thị t/ΔS – t (ứng với U ≈ 60–90 % theo Tan & Chew 1996) – số liệu có thể còn ở giai đoạn đầu cố kết; có thể chọn tay đoạn thẳng",
                    $"Fewer than {MinPoints} readings lie on the straight segment of the t/ΔS – t plot (U ≈ 60–90 % after Tan & Chew 1996) – the data may still be in the early consolidation stage; the straight segment can be chosen manually"));
            if (sel.Count == cur.Count && sel[0].T == cur[0].T && sel[^1].T == cur[^1].T) break;
            cur = sel; raw = HyperbolicCurve.Solve(cur, y0);
        }
        var (k, kt) = Curvature(cur, y0);
        // đoạn phải THẲNG có bằng chứng: cận dưới (κ − 2·σκ) không được cong lõm quá giới hạn (giai đoạn đầu cố kết lõm, κ < 0), và κ không cong lồi rõ rệt
        if (k is { } kv && kt is { } sk && (kv - 2 * sk < -MaxCurvature || kv - 2 * sk > MaxCurvature))
            throw new ForecastException("MODEL_NOT_APPLICABLE", Lx.T($"Đoạn tự dò trên đồ thị t/ΔS – t chưa chứng minh được là thẳng (độ cong tương đối κ = {kv:0.00} ± {2 * sk:0.00}, giới hạn ±{MaxCurvature:0.00}) – số liệu có thể còn ở giai đoạn đầu cố kết (U < 60 %); có thể chọn tay đoạn thẳng",
                $"The auto-detected segment of the t/ΔS – t plot is not proven straight (relative curvature κ = {kv:0.00} ± {2 * sk:0.00}, limit ±{MaxCurvature:0.00}) – the data may still be in the early consolidation stage (U < 60 %); the straight segment can be chosen manually"));
        return new Result(raw, cur[0].T, cur[^1].T, cur.Count, true, tLast, k, kt);
    }

    /// <summary>κ = 2c/(b + c) và độ lệch chuẩn của κ (≈ 2σc/|b + c|), từ t/ΔS = a + b·x + c·x², x = (t − t₁)/(t₂ − t₁); null khi &lt; 5 điểm.</summary>
    public static (double? Kappa, double? Sigma) Curvature(IReadOnlyList<(double T, double Y)> seg, double y0)
    {
        if (seg.Count < 5) return (null, null);
        double t1 = seg[0].T, t2 = seg[^1].T; if (!(t2 > t1)) return (null, null);
        var a = new double[seg.Count, 3]; var l = new double[seg.Count];
        for (var i = 0; i < seg.Count; i++) { var x = (seg[i].T - t1) / (t2 - t1); a[i, 0] = 1; a[i, 1] = x; a[i, 2] = x * x; l[i] = seg[i].T / (seg[i].Y - y0); }
        LsqResult ls;
        try { ls = LinAlg.LeastSquares(a, l); } catch (ToolException) { return (null, null); }
        double b = ls.X[1], c = ls.X[2];
        var s2 = ls.Omega / Math.Max(1, seg.Count - 3); var se = Math.Sqrt(Math.Max(0, s2 * ls.Qxx[2, 2]));
        var den = b + c;
        return Math.Abs(den) > 1e-300 ? (2 * c / den, 2 * se / Math.Abs(den)) : (null, null);
    }
}
