namespace AitoGSM.Domain.Tools;

/// <summary>
/// TL-16 (22/12/2026) – kiểm định ổn định mốc lưới mặt bằng tự do trên không gian con các mốc (ma trận đặc 2k × 2k, k = số mốc – nhỏ):
/// <list type="bullet">
/// <item>phép biến đổi S sang nhóm định vị G: S = I − Gk·(B_Gᵀ·Gk)⁻¹·B_Gᵀ, Gk – cơ sở hạch (tịnh tiến X, Y; xoay nếu không có phương vị đo), B_G = Gk chỉ giữ hàng thuộc G;</item>
/// <item>kiểm định tương thích toàn cục (Pelzer): Ω = d_Gᵀ·(Q_GG)⁺·d_G, h = hạng = 2|G| − khuyết hạng, T = Ω / (h·s0²) ~ F(h, f);
/// không đạt → loại mốc j làm Ω của nhóm còn lại nhỏ nhất (đóng góp lớn nhất), lặp tới khi đạt hoặc còn 2 mốc;</item>
/// <item>từng mốc: T_i = d_iᵀ·Q_ii⁺·d_i / (h_i·s0²) ~ F(h_i, f), σ_Ds = s0·√(uᵀQ_ii·u), u – phương dịch chuyển.</item>
/// </list>
/// d (mm), Q – ma trận hiệp trọng số (mm²/″², hiệp phương sai = s0²·Q), s0² = Mo² (″²) hậu nghiệm, f – bậc tự do. Q đã gồm phần sai số tọa độ chu kỳ trước.
/// </summary>
public static class NetCongruence
{
    public const double Alpha = 0.05;

    /// <summary>Trị riêng / véc-tơ riêng ma trận đối xứng (Jacobi vòng); cột j của V ứng với w[j].</summary>
    public static (double[] W, double[,] V) EigSym(double[,] a0)
    {
        var n = a0.GetLength(0);
        var a = (double[,])a0.Clone();
        var v = new double[n, n];
        for (var i = 0; i < n; i++) v[i, i] = 1;
        for (var sweep = 0; sweep < 100; sweep++)
        {
            double off = 0, tot = 0;
            for (var i = 0; i < n; i++) for (var j = 0; j < n; j++) { tot += a[i, j] * a[i, j]; if (i != j) off += a[i, j] * a[i, j]; }
            if (off <= 1e-30 * Math.Max(tot, 1e-300)) break;
            for (var p = 0; p < n - 1; p++)
                for (var q = p + 1; q < n; q++)
                {
                    if (Math.Abs(a[p, q]) < 1e-300) continue;
                    var th = (a[q, q] - a[p, p]) / (2 * a[p, q]);
                    var t = Math.Sign(th == 0 ? 1 : th) / (Math.Abs(th) + Math.Sqrt(th * th + 1));
                    double c = 1 / Math.Sqrt(t * t + 1), s = t * c;
                    for (var k = 0; k < n; k++)
                    {
                        double akp = a[k, p], akq = a[k, q];
                        a[k, p] = c * akp - s * akq; a[k, q] = s * akp + c * akq;
                    }
                    for (var k = 0; k < n; k++)
                    {
                        double apk = a[p, k], aqk = a[q, k];
                        a[p, k] = c * apk - s * aqk; a[q, k] = s * apk + c * aqk;
                    }
                    for (var k = 0; k < n; k++)
                    {
                        double vkp = v[k, p], vkq = v[k, q];
                        v[k, p] = c * vkp - s * vkq; v[k, q] = s * vkp + c * vkq;
                    }
                }
        }
        var w = new double[n];
        for (var i = 0; i < n; i++) w[i] = a[i, i];
        return (w, v);
    }

    /// <summary>dᵀ·Q⁺·d theo trị riêng: giữ tối đa <paramref name="maxRank"/> trị riêng lớn nhất và chỉ những trị &gt; relTol·max. Trả về (Ω, hạng).</summary>
    public static (double Omega, int Rank) QuadPinv(double[,] q, double[] d, int maxRank = int.MaxValue, double relTol = 1e-9)
    {
        var n = d.Length;
        if (n == 0) return (0, 0);
        var (w, v) = EigSym(q);
        var order = Enumerable.Range(0, n).OrderByDescending(i => w[i]).ToArray();
        var wmax = w[order[0]];
        if (!(wmax > 0)) return (0, 0);
        double om = 0; var rank = 0;
        foreach (var j in order)
        {
            if (rank >= maxRank || !(w[j] > relTol * wmax)) break;
            double proj = 0;
            for (var i = 0; i < n; i++) proj += v[i, j] * d[i];
            om += proj * proj / w[j]; rank++;
        }
        return (om, rank);
    }

    /// <summary>Ma trận biến đổi S (2k × 2k) sang nhóm định vị inGroup (theo mốc).</summary>
    public static double[,] SMatrix(double[,] g, bool[] inGroup)
    {
        int m = g.GetLength(0), kd = g.GetLength(1);
        var btg = new double[kd, kd];
        for (var i = 0; i < m; i++)
        {
            if (!inGroup[i / 2]) continue;
            for (var a = 0; a < kd; a++) for (var b = 0; b < kd; b++) btg[a, b] += g[i, a] * g[i, b];
        }
        var inv = LinAlg.InverseSpd(btg);
        var s = new double[m, m];
        for (var i = 0; i < m; i++)
            for (var j = 0; j < m; j++)
            {
                double acc = 0;
                if (inGroup[j / 2])
                    for (var a = 0; a < kd; a++) for (var b = 0; b < kd; b++) acc += g[i, a] * inv[a, b] * g[j, b];
                s[i, j] = (i == j ? 1 : 0) - acc;
            }
        return s;
    }

    public static double[] Mul(double[,] s, double[] d)
    {
        var m = d.Length; var r = new double[m];
        for (var i = 0; i < m; i++) { double acc = 0; for (var j = 0; j < m; j++) acc += s[i, j] * d[j]; r[i] = acc; }
        return r;
    }

    /// <summary>S·Q·Sᵀ.</summary>
    public static double[,] Sandwich(double[,] s, double[,] q)
    {
        var m = q.GetLength(0);
        var t = new double[m, m];
        for (var i = 0; i < m; i++) for (var j = 0; j < m; j++) { double acc = 0; for (var k = 0; k < m; k++) acc += s[i, k] * q[k, j]; t[i, j] = acc; }
        var r = new double[m, m];
        for (var i = 0; i < m; i++) for (var j = 0; j < m; j++) { double acc = 0; for (var k = 0; k < m; k++) acc += t[i, k] * s[j, k]; r[i, j] = acc; }
        return r;
    }

    /// <summary>Ω của nhóm (sau biến đổi S sang chính nhóm đó) và hạng h = 2|G| − kd.</summary>
    public static (double Omega, int H) GroupOmega(double[] d, double[,] q, double[,] g, bool[] inGroup)
    {
        var s = SMatrix(g, inGroup);
        var dg = Mul(s, d); var qg = Sandwich(s, q);
        var idx = Enumerable.Range(0, d.Length).Where(i => inGroup[i / 2]).ToArray();
        var sub = new double[idx.Length, idx.Length]; var ds = new double[idx.Length];
        for (var a = 0; a < idx.Length; a++) { ds[a] = dg[idx[a]]; for (var b = 0; b < idx.Length; b++) sub[a, b] = qg[idx[a], idx[b]]; }
        var h = Math.Max(0, idx.Length - g.GetLength(1));
        var (om, rank) = QuadPinv(sub, ds, h);
        return (om, rank);
    }

    /// <summary>
    /// Kiểm định tương thích toàn cục, loại dần (eliminate = true) mốc đóng góp lớn nhất. Trả về nhóm cuối (chỉ số mốc), các bước,
    /// và Found = bước cuối đạt.
    /// </summary>
    public static (List<int> Group, List<PnCongruenceStep> Steps, bool Found) Find(IReadOnlyList<string> names, double[] d, double[,] q, double[,] g,
        double s0Sq, int dof, bool eliminate)
    {
        var k = names.Count;
        var group = Enumerable.Range(0, k).ToList();
        var steps = new List<PnCongruenceStep>();
        while (true)
        {
            var mask = new bool[k]; foreach (var i in group) mask[i] = true;
            var (om, h) = GroupOmega(d, q, g, mask);
            var t = h > 0 && s0Sq > 0 ? om / (h * s0Sq) : 0;
            var fc = h > 0 ? Dist.FUpper(Alpha, h, dof) : double.NaN;
            var pass = h == 0 || t <= fc;
            if (pass || !eliminate || group.Count <= 2)
            {
                steps.Add(new PnCongruenceStep([.. group.Select(i => names[i])], om, h, t, fc, pass, null));
                return (group, steps, pass);
            }
            // mốc j mà khi bỏ ra Ω của nhóm còn lại nhỏ nhất
            int best = -1; var bestOm = double.PositiveInfinity;
            foreach (var j in group)
            {
                var m2 = (bool[])mask.Clone(); m2[j] = false;
                var (o2, _) = GroupOmega(d, q, g, m2);
                if (o2 < bestOm - 1e-12) { bestOm = o2; best = j; }
            }
            steps.Add(new PnCongruenceStep([.. group.Select(i => names[i])], om, h, t, fc, false, names[best]));
            group.Remove(best);
        }
    }
}
