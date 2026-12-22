using AitoGSM.Domain.Tools;

namespace AitoGSM.Domain.Forecast;

/// <summary>
/// Kết quả khớp hàm mũ liên tục S(t) = S∞ − A·e^(−λ(t − t₀)) (t: ngày; t₀ = lần đo đầu của cửa sổ).
/// Tương đương Asaoka bậc 1 với mọi Δt: β1 = e^(−λΔt), β0 = S∞·(1 − β1). Khoảng tin cậy (1 − α) của S∞ và λ theo HỢP LÝ HỒ SƠ (profile likelihood):
/// {θ : SSE_p(θ) ≤ SSE_min·[1 + F(1; n − 3; 1 − α)/(n − 3)]}. Cận = null: khoảng không đóng trong miền dò (không nhận dạng được).
/// </summary>
public sealed record AsaokaExpFit(bool Identified, string? Reason, int N, double TOrigin, double SInf, double A, double Lambda, double Sigma, double Sse,
    double R2, double Rmse, double? SInfLo, double? SInfHi, double? LambdaLo, double? LambdaHi, bool FastDecay)
{
    /// <summary>Giá trị mô hình tại t (ngày, cùng gốc với số liệu đầu vào).</summary>
    public double At(double t) => SInf - A * Math.Exp(-Lambda * (t - TOrigin));
    /// <summary>β1 tương đương của Asaoka với bước Δt (ngày).</summary>
    public double Beta1(double stepDays) => Math.Exp(-Lambda * stepDays);
}

/// <summary>
/// TL-06 (rà soát 22/12/2026): lõi Asaoka CHÍNH – bình phương nhỏ nhất phi tuyến của hàm mũ liên tục trên THỜI ĐIỂM ĐO THẬT.
/// Hồi quy cặp S(k) = β0 + β1·S(k−1) bằng OLS có biến độc lập chứa sai số (errors-in-variables) nên β1 bị kéo về 0 (S∞ thấp), cần Δt bằng nhau
/// (số liệu ngày lệch 5–10 ngày → 0 cặp). Hàm mũ liên tục là cùng mô hình bậc 1 (S(k) = β0 + β1·S(k−1) ⇔ S(t) = S∞ − A·e^(−λt)) nhưng chỉ có sai số ở S,
/// không cần lưới đều. Giải: chiếu biến (S∞, A tuyến tính ở mỗi λ) – dò log λ + chia vàng + Gauss–Newton; khoảng tin cậy S∞, λ bằng hợp lý hồ sơ
/// (thay phương pháp delta – không đối xứng, đúng hơn khi β1 gần 1).
/// </summary>
public static class AsaokaExp
{
    private const int Grid = 240;

    public static AsaokaExpFit Fit(IReadOnlyList<(double T, double S)> input, double alpha = 0.05)
    {
        var pts = input.Where(p => double.IsFinite(p.T) && double.IsFinite(p.S)).OrderBy(p => p.T).ToList();
        if (pts.Count < 5) throw new ForecastException(ForecastCodes.InsufficientPairs, Lx.T($"Cần ít nhất 5 lần đo trong cửa sổ Asaoka; hiện có {pts.Count}.", $"At least 5 readings are needed in the Asaoka window; got {pts.Count}."));
        var t0 = pts[0].T;
        var t = pts.Select(p => p.T - t0).ToArray(); var y = pts.Select(p => p.S).ToArray(); var n = t.Length;
        var span = t[^1];
        var gaps = t.Zip(t.Skip(1)).Select(z => z.Second - z.First).Where(g => g > 0).ToList();
        if (!(span > 0) || gaps.Count == 0) throw new ForecastException(ForecastCodes.RankDeficient, Lx.T("Các lần đo trong cửa sổ trùng thời điểm.", "The readings in the window share one time."));
        // miền dò λ (1/ngày): λ·span = 10⁻³ (gần tuyến tính – không tắt dần) … λ·Δt_min = 30 (tắt hết trước lần đo thứ hai)
        double lnLo = Math.Log(1e-3 / span), lnHi = Math.Log(30 / gaps.Min());
        var ybar = y.Average(); var sst = y.Sum(v => (v - ybar) * (v - ybar));

        (double Sse, double S, double A) Vp(double lnL)
        {
            var l = Math.Exp(lnL);
            double se = 0, see = 0, sy = 0, sey = 0;
            for (var i = 0; i < n; i++) { var e = Math.Exp(-l * t[i]); se += e; see += e * e; sy += y[i]; sey += e * y[i]; }
            var det = n * see - se * se;
            if (!(det > 1e-14 * n * see)) return (sst, ybar, 0);
            var s = (sy * see - se * sey) / det; var a = (se * sy - n * sey) / det;
            double sse = 0;
            for (var i = 0; i < n; i++) { var r = y[i] - s + a * Math.Exp(-l * t[i]); sse += r * r; }
            return (sse, s, a);
        }
        // SSE hồ sơ với S∞ = s cố định: tối ưu A (tuyến tính) và λ (dò)
        double SseFixedS(double s, double lnL)
        {
            var l = Math.Exp(lnL); double sz = 0, sze = 0, see = 0;
            for (var i = 0; i < n; i++) { var z = s - y[i]; var e = Math.Exp(-l * t[i]); sz += z * z; sze += z * e; see += e * e; }
            return see > 0 ? sz - sze * sze / see : sz;
        }
        double ProfileS(double s) => MinOverLn(lnL => SseFixedS(s, lnL), lnLo, lnHi, 120).Min;

        var (lnBest, _, iBest) = MinOverLnIdx(lnL => Vp(lnL).Sse, lnLo, lnHi, Grid);
        var best = Vp(lnBest);
        double sInf = best.S, amp = best.A, lam = Math.Exp(lnBest), sse = best.Sse;
        // Gauss–Newton đánh bóng (S∞, A, λ) – số liệu chính xác đạt sai số máy
        for (var it = 0; it < 20 && iBest > 0 && iBest < Grid - 1; it++)
        {
            var j = new double[n, 3]; var r = new double[n];
            for (var i = 0; i < n; i++) { var e = Math.Exp(-lam * t[i]); j[i, 0] = 1; j[i, 1] = -e; j[i, 2] = amp * t[i] * e; r[i] = y[i] - (sInf - amp * e); }
            double[] d;
            try { d = LinAlg.LeastSquares(j, r).X; } catch (ToolException) { break; }
            double s2 = sInf + d[0], a2 = amp + d[1], l2 = lam + d[2];
            if (!(l2 > 0)) break;
            double sse2 = 0;
            for (var i = 0; i < n; i++) { var q = y[i] - s2 + a2 * Math.Exp(-l2 * t[i]); sse2 += q * q; }
            if (!(sse2 <= sse)) break;
            var conv = Math.Abs(sse - sse2) <= 1e-15 * Math.Max(1, sst);
            sInf = s2; amp = a2; lam = l2; sse = sse2;
            if (conv) break;
        }
        var dof = n - 3;
        var sigma = Math.Sqrt(sse / Math.Max(1, dof));
        var rmse = Math.Sqrt(sse / n);
        var r2 = sst > 0 ? 1 - sse / sst : 1;
        var fast = iBest >= Grid - 2;
        AsaokaExpFit Out(bool ok, string? why, double? slo = null, double? shi = null, double? llo = null, double? lhi = null) =>
            new(ok, why, n, t0, sInf, amp, lam, sigma, sse, r2, rmse, slo, shi, llo, lhi, fast);
        if (iBest <= 1)
            return Out(false, Lx.T("Chuỗi lún trong cửa sổ chưa tắt dần (hàm mũ suy biến thành đường thẳng, tương đương β1 → 1) – S∞ không nhận dạng được",
                "The settlement in the window is not yet decaying (the exponential degenerates to a straight line, i.e. β1 → 1) – S∞ is not identifiable"));
        if (!(amp > 0))
            return Out(false, Lx.T("Chuỗi lún trong cửa sổ không tăng dần tới tiệm cận (A ≤ 0)", "The settlement in the window does not rise towards an asymptote (A ≤ 0)"));
        if (dof < 2)
            return Out(false, Lx.T("Quá ít lần đo để ước lượng khoảng tin cậy (cần ≥ 5)", "Too few readings to estimate a confidence interval (≥ 5 needed)"));
        // ngưỡng hợp lý hồ sơ: F(1; ν) = t²(ν)
        var tq = Dist.StudentTQuantile(1 - alpha / 2, dof);
        var cut = sse * (1 + tq * tq / dof) + 1e-12 * Math.Max(1, sst);
        var range = y.Max() - y.Min() + sigma + 1e-9;
        var shi = Bound(ProfileS, sInf, +1, cut, Math.Max(sigma, 1e-6 * range), 50 * range);
        var slo = Bound(ProfileS, sInf, -1, cut, Math.Max(sigma, 1e-6 * range), 50 * range);
        // khoảng của λ trên đường SSE chiếu biến
        double? lhi = fast ? null : BoundLn(lnL => Vp(lnL).Sse, Math.Log(lam), cut, lnHi);
        double? llo = BoundLn(lnL => Vp(lnL).Sse, Math.Log(lam), cut, lnLo);
        if (shi is null || slo is null)
            return Out(false, Lx.T($"Khoảng tin cậy {(1 - alpha) * 100:0} % của S∞ không đóng (số liệu tương thích với lún chưa tắt dần) – S∞ không nhận dạng được",
                $"The {(1 - alpha) * 100:0} % confidence interval of S∞ is open (the data are compatible with non-decaying settlement) – S∞ is not identifiable"), slo, shi, llo, lhi);
        return Out(true, null, slo, shi, llo, lhi);
    }

    /// <summary>Thời điểm (ngày, cùng gốc) mô hình neo tại (tn, sn) đạt p·S∞; null nếu không áp dụng.</summary>
    public static double? TimeToRatio(AsaokaExpFit f, double tn, double sn, double p)
    {
        if (!f.Identified || !(p > 0 && p < 1) || !(f.SInf > 0) || sn >= p * f.SInf || f.SInf - sn <= 0) return null;
        var dt = -Math.Log((1 - p) * f.SInf / (f.SInf - sn)) / f.Lambda;
        return dt is >= 0 and < 1e7 ? tn + dt : null;
    }

    /// <summary>Dự báo neo tại lần đo thật cuối (tn, sn): Ŝ(t) = S∞ + (S_n − S∞)·e^(−λ(t − t_n)), t ≥ t_n.</summary>
    public static double Predict(AsaokaExpFit f, double tn, double sn, double t) => f.SInf + (sn - f.SInf) * Math.Exp(-f.Lambda * Math.Max(0, t - tn));

    private static (double Arg, double Min) MinOverLn(Func<double, double> f, double lo, double hi, int grid)
    {
        var (a, m, _) = MinOverLnIdx(f, lo, hi, grid);
        return (a, m);
    }

    private static (double Arg, double Min, int Idx) MinOverLnIdx(Func<double, double> f, double lo, double hi, int grid)
    {
        int bi = 0; var bv = double.MaxValue;
        for (var i = 0; i < grid; i++) { var v = f(lo + (hi - lo) * i / (grid - 1)); if (v < bv) { bv = v; bi = i; } }
        double a = lo + (hi - lo) * Math.Max(0, bi - 1) / (grid - 1), b = lo + (hi - lo) * Math.Min(grid - 1, bi + 1) / (grid - 1);
        const double g = 0.6180339887498949;
        double x1 = b - g * (b - a), x2 = a + g * (b - a), f1 = f(x1), f2 = f(x2);
        for (var k = 0; k < 80 && b - a > 1e-13; k++)
        {
            if (f1 < f2) { b = x2; x2 = x1; f2 = f1; x1 = b - g * (b - a); f1 = f(x1); }
            else { a = x1; x1 = x2; f1 = f2; x2 = a + g * (b - a); f2 = f(x2); }
        }
        var arg = f1 < f2 ? x1 : x2; var mv = Math.Min(f1, f2);
        return mv <= bv ? (arg, mv, bi) : (lo + (hi - lo) * bi / (grid - 1), bv, bi);
    }

    /// <summary>Cận khoảng hồ sơ theo hướng dir từ x0: bước nhân đôi tới khi f &gt; cut (quá maxDist → null), rồi chia đôi.</summary>
    private static double? Bound(Func<double, double> f, double x0, int dir, double cut, double step0, double maxDist)
    {
        double inside = x0, d = step0;
        while (true)
        {
            var x = x0 + dir * d;
            if (f(x) > cut) { var outside = x; for (var k = 0; k < 60; k++) { var m = (inside + outside) / 2; if (f(m) > cut) outside = m; else inside = m; } return (inside + outside) / 2; }
            inside = x;
            if (d > maxDist) return null;
            d *= 2;
        }
    }

    /// <summary>Cận khoảng của λ trên thang log; chạm biên miền dò → null.</summary>
    private static double? BoundLn(Func<double, double> f, double ln0, double cut, double lnEdge)
    {
        const int steps = 400; var h = (lnEdge - ln0) / steps; double inside = ln0;
        if (Math.Abs(h) < 1e-15) return null;
        for (var i = 1; i <= steps; i++)
        {
            var x = ln0 + h * i;
            if (f(x) > cut) { var outside = x; for (var k = 0; k < 60; k++) { var m = (inside + outside) / 2; if (f(m) > cut) outside = m; else inside = m; } return Math.Exp((inside + outside) / 2); }
            inside = x;
        }
        return null;
    }
}
