namespace AitoGSM.Domain.DamSafe;

/// <summary>
/// Phát hiện dị thường trên PHẦN DƯ đã chuẩn hóa (R07.2 SP-07, R07.5 AC-02): EWMA, CUSUM hai phía, điểm thay đổi trung bình (một điểm, kiểm định
/// tỉ số khả năng gần đúng), thống kê vững (median/MAD). Chỉ gắn cờ – không xóa, không sửa số liệu gốc.
/// Tham chiếu: Montgomery, Introduction to Statistical Quality Control (EWMA λ, L; CUSUM k, h theo đơn vị σ).
/// </summary>
public static class Anomaly
{
    public sealed record Robust(double Median, double Mad, double Sigma);

    public static Robust RobustScale(IReadOnlyList<double> x)
    {
        if (x.Count == 0) return new(double.NaN, double.NaN, double.NaN);
        var s = x.OrderBy(v => v).ToArray();
        double Med(double[] a) => a.Length % 2 == 1 ? a[a.Length / 2] : (a[a.Length / 2 - 1] + a[a.Length / 2]) / 2;
        var med = Med(s);
        var mad = Med([.. s.Select(v => Math.Abs(v - med)).OrderBy(v => v)]);
        return new(med, mad, 1.4826 * mad);
    }

    /// <summary>Phần dư chuẩn hóa vững z = (r − median)/(1,4826·MAD); MAD = 0 → dùng độ lệch chuẩn; vẫn 0 → null.</summary>
    public static double?[] Standardize(IReadOnlyList<double> r)
    {
        var rs = RobustScale(r);
        var sd = rs.Sigma;
        if (!(sd > 0))
        {
            var m = r.Average(); sd = Math.Sqrt(r.Sum(v => (v - m) * (v - m)) / Math.Max(1, r.Count - 1));
        }
        return [.. r.Select(v => sd > 0 ? (v - rs.Median) / sd : (double?)null)];
    }

    /// <summary>EWMA trên z (σ = 1): báo khi |E_t| &gt; L·√(λ/(2−λ)·(1−(1−λ)^(2t))).</summary>
    public static bool[] Ewma(IReadOnlyList<double> z, double lambda = 0.2, double l = 3.0)
    {
        var flags = new bool[z.Count]; double e = 0;
        for (var t = 0; t < z.Count; t++)
        {
            e = lambda * z[t] + (1 - lambda) * e;
            var lim = l * Math.Sqrt(lambda / (2 - lambda) * (1 - Math.Pow(1 - lambda, 2 * (t + 1))));
            flags[t] = Math.Abs(e) > lim;
        }
        return flags;
    }

    /// <summary>CUSUM hai phía trên z: S⁺ = max(0, S⁺ + z − k), S⁻ = max(0, S⁻ − z − k); báo khi &gt; h. Trả chỉ số báo đầu tiên (hoặc −1) và hướng.</summary>
    public static (int Index, int Direction, double[] Up, double[] Down) Cusum(IReadOnlyList<double> z, double k = 0.5, double h = 5.0)
    {
        double sp = 0, sm = 0; var up = new double[z.Count]; var dn = new double[z.Count]; var first = -1; var dir = 0;
        for (var t = 0; t < z.Count; t++)
        {
            sp = Math.Max(0, sp + z[t] - k); sm = Math.Max(0, sm - z[t] - k); up[t] = sp; dn[t] = sm;
            if (first < 0 && sp > h) { first = t; dir = 1; }
            if (first < 0 && sm > h) { first = t; dir = -1; }
        }
        return (first, dir, up, dn);
    }

    /// <summary>
    /// Một điểm thay đổi trung bình tối ưu (bình phương nhỏ nhất hai đoạn), kèm thống kê t của chênh lệch. Cần ≥ minSeg điểm mỗi đoạn.
    /// Trả null khi không đủ dữ liệu hoặc |t| &lt; tCrit.
    /// </summary>
    public static (int Index, double Shift, double T)? ChangePoint(IReadOnlyList<double> y, int minSeg = 8, double tCrit = 4.0)
    {
        var n = y.Count; if (n < 2 * minSeg) return null;
        var pre = new double[n + 1]; var pre2 = new double[n + 1];
        for (var i = 0; i < n; i++) { pre[i + 1] = pre[i] + y[i]; pre2[i + 1] = pre2[i] + y[i] * y[i]; }
        double Sse(int a, int b) { var m = b - a; var s = pre[b] - pre[a]; return pre2[b] - pre2[a] - s * s / m; }
        var best = -1; var bestSse = double.MaxValue;
        for (var k = minSeg; k <= n - minSeg; k++) { var s = Sse(0, k) + Sse(k, n); if (s < bestSse) { bestSse = s; best = k; } }
        if (best < 0) return null;
        double m1 = (pre[best]) / best, m2 = (pre[n] - pre[best]) / (n - best);
        var sd = Math.Sqrt(bestSse / Math.Max(1, n - 2));
        if (!(sd > 0)) return Math.Abs(m2 - m1) > 0 ? (best, m2 - m1, double.PositiveInfinity) : null;
        var t = (m2 - m1) / (sd * Math.Sqrt(1.0 / best + 1.0 / (n - best)));
        return Math.Abs(t) >= tCrit ? (best, m2 - m1, t) : null;
    }

    /// <summary>
    /// TL-04 (22/12/2026): điểm thay đổi (bước nhảy) có tính tới nền mùa + xu thế: y = a + b·t + c·sin 2πt + d·cos 2πt + δ·[i ≥ k] (t năm; chuỗi &lt; 1 năm chỉ
    /// a + b·t). Với mỗi k, δ và thống kê t của δ tính chính xác theo Frisch–Waugh từ phần dư mô hình nền (O(n·p²)); chọn k có t lớn nhất, báo khi |t| ≥ tCrit.
    /// Chạy <see cref="ChangePoint"/> trên chuỗi thô thì dao động mùa thuần bị báo là bước nhảy.
    /// </summary>
    public static (int Index, double Shift, double T)? ChangePointSeasonal(IReadOnlyList<(double Years, double V)> y, int minSeg = 8, double tCrit = 4.0)
    {
        var n = y.Count; if (n < 2 * minSeg) return null;
        if (y.Any(v => !double.IsFinite(v.V) || !double.IsFinite(v.Years))) throw new ArgumentException("Chuỗi có giá trị không hữu hạn.", nameof(y));
        var span = y[^1].Years - y[0].Years; var q = span >= 1 ? 4 : 2;
        if (n < q + 2 + 2 * minSeg - 2) return null;
        var mt = y.Average(v => v.Years);
        var a = new double[n, q]; var l = new double[n];
        for (var i = 0; i < n; i++)
        {
            var t = y[i].Years; a[i, 0] = 1; a[i, 1] = t - mt;
            if (q == 4) { a[i, 2] = Math.Sin(2 * Math.PI * t); a[i, 3] = Math.Cos(2 * Math.PI * t); }
            l[i] = y[i].V;
        }
        Tools.LsqResult fit;
        try { fit = Tools.LinAlg.LeastSquares(a, l); } catch (Tools.ToolException) { return null; }
        var e = fit.V.Select(v => -v).ToArray(); // V = A·x − l
        var sse0 = e.Sum(v => v * v);
        // tổng hậu tố của phần dư và của từng cột thiết kế
        var sE = new double[n + 1]; var sX = new double[n + 1, q];
        for (var i = n - 1; i >= 0; i--) { sE[i] = sE[i + 1] + e[i]; for (var j = 0; j < q; j++) sX[i, j] = sX[i + 1, j] + a[i, j]; }
        int best = -1; double bestGain = -1, bestDmd = 0;
        var g = new double[q];
        for (var k = minSeg; k <= n - minSeg; k++)
        {
            for (var j = 0; j < q; j++) g[j] = sX[k, j];
            var dmd = (n - k) - Tools.LinAlg.Quad(g, fit.Qxx); // dᵀ·M·d, M = I − X(XᵀX)⁻¹Xᵀ
            if (!(dmd > 1e-9)) continue;
            var gain = sE[k] * sE[k] / dmd;
            if (gain > bestGain) { bestGain = gain; best = k; bestDmd = dmd; }
        }
        if (best < 0) return null;
        var shift = sE[best] / bestDmd;
        var dof = n - q - 1; var sse = Math.Max(0, sse0 - bestGain);
        var sd = Math.Sqrt(sse / Math.Max(1, dof));
        if (!(sd > 0)) return Math.Abs(shift) > 0 ? (best, shift, double.PositiveInfinity) : null;
        var tStat = shift / (sd / Math.Sqrt(bestDmd));
        return Math.Abs(tStat) >= tCrit ? (best, shift, tStat) : null;
    }

    /// <summary>Thiết bị "kẹt số": ≥ minRun giá trị liên tiếp giống hệt (trong dung sai) – lỗi thiết bị, không phải ứng xử công trình (R07.5 TC-08).</summary>
    public static bool Stuck(IReadOnlyList<double> y, int minRun = 12, double tol = 0)
    {
        var run = 1;
        for (var i = 1; i < y.Count; i++) { run = Math.Abs(y[i] - y[i - 1]) <= tol ? run + 1 : 1; if (run >= minRun) return true; }
        return false;
    }

    /// <summary>Phân loại tín hiệu (R07.1 §6): lỗi thiết bị → dao động bình thường → ứng xử giải thích được (mô hình giải thích, phần dư nhỏ) → chưa giải thích được.</summary>
    public static string Classify(bool instrumentFault, bool residualFlag, bool explainedByModel) =>
        instrumentFault ? AnomalyClass.InstrumentFault : !residualFlag ? (explainedByModel ? AnomalyClass.ExplainedBehaviour : AnomalyClass.NormalVariation) : AnomalyClass.UnexplainedBehaviour;
}
