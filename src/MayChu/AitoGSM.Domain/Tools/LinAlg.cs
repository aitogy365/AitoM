namespace AitoGSM.Domain.Tools;

/// <summary>Lỗi đầu vào / bài toán không giải được – thông điệp theo ngôn ngữ người dùng (Lx), hiển thị thẳng cho người dùng Tools.</summary>
public sealed class ToolException(string message) : Exception(message);

/// <summary>
/// Ngôn ngữ thông điệp Tools (chủ dự án 28/11/2026: thông báo lỗi và nhận xét theo VI/EN). API đặt Lx.En ĐẦU MỖI yêu cầu
/// (AsyncLocal – không lẫn giữa các yêu cầu); mỗi chuỗi viết song ngữ tại chỗ: Lx.T("tiếng Việt", "English").
/// </summary>
public static class Lx
{
    private static readonly AsyncLocal<bool> Current = new();
    public static bool En { get => Current.Value; set => Current.Value = value; }
    public static string T(string vi, string en) => Current.Value ? en : vi;
}

/// <summary>Kết quả bình phương tối thiểu có trọng số: x, Qxx = (AᵀPA)⁻¹, phần dư v = A·x − l, Ω = vᵀPv, bậc tự do.</summary>
public sealed record LsqResult(double[] X, double[,] Qxx, double[] V, double Omega, int Dof, double ConditionEstimate);

/// <summary>
/// Đại số tuyến tính tối thiểu cho Tools (không phụ thuộc thư viện ngoài): bình phương tối thiểu bằng phân rã QR Householder
/// trên √P·A (ổn định số hơn phương trình chuẩn – cần cho đa thức bậc cao của mô hình HST), nghịch đảo đối xứng bằng Cholesky.
/// </summary>
public static class LinAlg
{
    /// <summary>Giải hệ 3×3 bằng khử Gauss–Jordan chọn trụ; trả null khi trụ nhỏ hơn <paramref name="tiny"/> (suy biến).
    /// Dùng chung cho khớp cosin (Tank653, ngưỡng 1e-12) và Levenberg–Marquardt vòng tròn (TankTilt, ngưỡng 1e-300) – 04/12/2026 gộp bản lặp.</summary>
    public static double[]? Solve3(double[,] a, double[] b, double tiny = 1e-12)
    {
        var m = new double[3, 4];
        for (var i = 0; i < 3; i++) { for (var j = 0; j < 3; j++) m[i, j] = a[i, j]; m[i, 3] = b[i]; }
        for (var c = 0; c < 3; c++)
        {
            var p = c; for (var r = c + 1; r < 3; r++) if (Math.Abs(m[r, c]) > Math.Abs(m[p, c])) p = r;
            if (Math.Abs(m[p, c]) < tiny) return null;
            for (var j = 0; j < 4; j++) (m[c, j], m[p, j]) = (m[p, j], m[c, j]);
            for (var r = 0; r < 3; r++) if (r != c) { var f = m[r, c] / m[c, c]; for (var j = 0; j < 4; j++) m[r, j] -= f * m[c, j]; }
        }
        return [m[0, 3] / m[0, 0], m[1, 3] / m[1, 1], m[2, 3] / m[2, 2]];
    }
    /// <summary>Nghịch đảo ma trận 3×3 qua <see cref="Solve3"/> từng cột đơn vị; null khi suy biến.</summary>
    public static double[,]? Inv3(double[,] a, double tiny = 1e-12)
    {
        var o = new double[3, 3];
        for (var c = 0; c < 3; c++)
        {
            var e = new double[3]; e[c] = 1;
            var x = Solve3(a, e, tiny);
            if (x is null) return null;
            for (var r = 0; r < 3; r++) o[r, c] = x[r];
        }
        return o;
    }

    public static LsqResult LeastSquares(double[,] a, double[] l, double[]? p = null)
    {
        int n = a.GetLength(0), u = a.GetLength(1);
        if (l.Length != n) throw new ArgumentException(Lx.T("Số dòng A và l khác nhau.", "A and l have different row counts."));
        if (n < u) throw new ToolException(Lx.T($"Thiếu số liệu: cần ít nhất {u} quan sát cho {u} ẩn, mới có {n}.", $"Not enough data: at least {u} observations are needed for {u} unknowns, got {n}."));
        var w = p ?? Enumerable.Repeat(1.0, n).ToArray();
        if (w.Any(x => !(x > 0) || !double.IsFinite(x))) throw new ToolException(Lx.T("Trọng số phải dương.", "Weights must be positive."));
        // √P·A, √P·l
        var m = new double[n, u]; var b = new double[n];
        for (var i = 0; i < n; i++)
        {
            var s = Math.Sqrt(w[i]);
            for (var j = 0; j < u; j++) m[i, j] = a[i, j] * s;
            b[i] = l[i] * s;
        }
        // chuẩn cột của √P·A – để ước lượng số điều kiện trên ma trận đã chuẩn hóa cột (bất biến theo đơn vị từng ẩn – TL-11)
        var colNorm = new double[u];
        for (var j = 0; j < u; j++) { double s2 = 0; for (var i = 0; i < n; i++) s2 += m[i, j] * m[i, j]; colNorm[j] = s2 > 0 ? Math.Sqrt(s2) : 1; }
        // Householder QR tại chỗ: R ở tam giác trên của m, Qᵀb ở b
        for (var k = 0; k < u; k++)
        {
            ToolBudget.Check(); // TR-07
            double norm = 0;
            for (var i = k; i < n; i++) norm += m[i, k] * m[i, k];
            norm = Math.Sqrt(norm);
            if (norm == 0) continue;
            var alpha = m[k, k] > 0 ? -norm : norm;
            var v = new double[n];
            v[k] = m[k, k] - alpha;
            for (var i = k + 1; i < n; i++) v[i] = m[i, k];
            double vv = 0;
            for (var i = k; i < n; i++) vv += v[i] * v[i];
            if (vv == 0) continue;
            for (var j = k; j < u; j++)
            {
                double s = 0;
                for (var i = k; i < n; i++) s += v[i] * m[i, j];
                s = 2 * s / vv;
                for (var i = k; i < n; i++) m[i, j] -= s * v[i];
            }
            double sb = 0;
            for (var i = k; i < n; i++) sb += v[i] * b[i];
            sb = 2 * sb / vv;
            for (var i = k; i < n; i++) b[i] -= sb * v[i];
        }
        double maxR = 0, minR = double.MaxValue;
        for (var k = 0; k < u; k++) { var r = Math.Abs(m[k, k]); maxR = Math.Max(maxR, r); minR = Math.Min(minR, r); }
        if (minR <= maxR * 1e-11) throw new ToolException(Lx.T("Hệ phương trình suy biến (thiếu số liệu hoặc ẩn không xác định được) – kiểm tra số liệu / điểm gốc.", "The equation system is singular (missing data or undetermined unknowns) – check the data / fixed points."));
        // giải R·x = Qᵀb
        var x = new double[u];
        for (var i = u - 1; i >= 0; i--)
        {
            var s = b[i];
            for (var j = i + 1; j < u; j++) s -= m[i, j] * x[j];
            x[i] = s / m[i, i];
        }
        // Qxx = R⁻¹ R⁻ᵀ
        var rinv = new double[u, u];
        for (var j = 0; j < u; j++)
        {
            rinv[j, j] = 1 / m[j, j];
            for (var i = j - 1; i >= 0; i--)
            {
                double s = 0;
                for (var k = i + 1; k <= j; k++) s += m[i, k] * rinv[k, j];
                rinv[i, j] = -s / m[i, i];
            }
        }
        var q = new double[u, u];
        for (var i = 0; i < u; i++)
            for (var j = i; j < u; j++)
            {
                double s = 0;
                for (var k = Math.Max(i, j); k < u; k++) s += rinv[i, k] * rinv[j, k];
                q[i, j] = q[j, i] = s;
            }
        var vres = new double[n]; double omega = 0;
        for (var i = 0; i < n; i++)
        {
            double s = 0;
            for (var j = 0; j < u; j++) s += a[i, j] * x[j];
            vres[i] = s - l[i];
            omega += w[i] * vres[i] * vres[i];
        }
        // số điều kiện chuẩn 1 của R·D⁻¹ (D = chuẩn cột): κ₁ = ‖R·D⁻¹‖₁·‖D·R⁻¹‖₁ – cùng κ với √P·A·D⁻¹ (sai khác κ₂ không quá hệ số u);
        // thay cho maxR/minR của R chưa chuẩn hóa (phụ thuộc đơn vị cột, không phải số điều kiện thật)
        double nR = 0, nRi = 0;
        for (var j = 0; j < u; j++)
        {
            double cr = 0, ci = 0;
            for (var i = 0; i <= j; i++) { cr += Math.Abs(m[i, j]) / colNorm[j]; ci += Math.Abs(rinv[i, j]) * colNorm[i]; }
            nR = Math.Max(nR, cr); nRi = Math.Max(nRi, ci);
        }
        return new LsqResult(x, q, vres, omega, n - u, nR * nRi);
    }

    /// <summary>Nghịch đảo ma trận đối xứng xác định dương (Cholesky).</summary>
    public static double[,] InverseSpd(double[,] s)
    {
        var n = s.GetLength(0);
        var l = new double[n, n];
        for (var i = 0; i < n; i++)
        {
            ToolBudget.Check(); // TR-07
            for (var j = 0; j <= i; j++)
            {
                var sum = s[i, j];
                for (var k = 0; k < j; k++) sum -= l[i, k] * l[j, k];
                if (i == j)
                {
                    if (sum <= 1e-300) throw new ToolException(Lx.T("Ma trận hiệp phương sai suy biến.", "The covariance matrix is singular."));
                    l[i, i] = Math.Sqrt(sum);
                }
                else l[i, j] = sum / l[j, j];
            }
        }
        var inv = new double[n, n];
        for (var c = 0; c < n; c++)
        {
            ToolBudget.Check(); // TR-07
            var y = new double[n];
            for (var i = 0; i < n; i++)
            {
                var sum = i == c ? 1.0 : 0.0;
                for (var k = 0; k < i; k++) sum -= l[i, k] * y[k];
                y[i] = sum / l[i, i];
            }
            for (var i = n - 1; i >= 0; i--)
            {
                var sum = y[i];
                for (var k = i + 1; k < n; k++) sum -= l[k, i] * inv[k, c];
                inv[i, c] = sum / l[i, i];
            }
        }
        return inv;
    }

    /// <summary>Dạng toàn phương xᵀ·M·x.</summary>
    public static double Quad(double[] x, double[,] m)
    {
        double s = 0;
        for (var i = 0; i < x.Length; i++)
            for (var j = 0; j < x.Length; j++) s += x[i] * m[i, j] * x[j];
        return s;
    }

    /// <summary>Hệ số xác định R² (không trọng số) của y với giá trị khớp.</summary>
    public static double R2(IReadOnlyList<double> y, IReadOnlyList<double> fit)
    {
        var mean = y.Average();
        double ssr = 0, sst = 0;
        for (var i = 0; i < y.Count; i++) { ssr += (y[i] - fit[i]) * (y[i] - fit[i]); sst += (y[i] - mean) * (y[i] - mean); }
        return sst == 0 ? 1 : 1 - ssr / sst;
    }
}

/// <summary>Phân phối chuẩn, Student t, χ², F – hàm phân phối và phân vị (Gamma/Beta chưa đầy đủ theo Numerical Recipes, phân vị bằng chia đôi).</summary>
public static class Dist
{
    private static double LogGamma(double x)
    {
        double[] c = [76.18009172947146, -86.50532032941677, 24.01409824083091, -1.231739572450155, 0.1208650973866179e-2, -0.5395239384953e-5];
        double y = x, tmp = x + 5.5;
        tmp -= (x + 0.5) * Math.Log(tmp);
        var ser = 1.000000000190015;
        foreach (var ci in c) ser += ci / ++y;
        return -tmp + Math.Log(2.5066282746310005 * ser / x);
    }

    /// <summary>P(a, x) – Gamma chưa đầy đủ chuẩn hóa (dưới).</summary>
    public static double GammaP(double a, double x)
    {
        if (x <= 0) return 0;
        var gln = LogGamma(a);
        if (x < a + 1)
        {
            double ap = a, sum = 1 / a, del = sum;
            for (var n = 0; n < 500; n++) { ap++; del *= x / ap; sum += del; if (Math.Abs(del) < Math.Abs(sum) * 1e-15) break; }
            return sum * Math.Exp(-x + a * Math.Log(x) - gln);
        }
        double b = x + 1 - a, c = 1 / 1e-300, d = 1 / b, h = d;
        for (var i = 1; i < 500; i++)
        {
            var an = -i * (i - a); b += 2;
            d = an * d + b; if (Math.Abs(d) < 1e-300) d = 1e-300;
            c = b + an / c; if (Math.Abs(c) < 1e-300) c = 1e-300;
            d = 1 / d; var del = d * c; h *= del;
            if (Math.Abs(del - 1) < 1e-15) break;
        }
        return 1 - Math.Exp(-x + a * Math.Log(x) - gln) * h;
    }

    private static double BetaCf(double a, double b, double x)
    {
        double qab = a + b, qap = a + 1, qam = a - 1, c = 1, d = 1 - qab * x / qap;
        if (Math.Abs(d) < 1e-300) d = 1e-300;
        d = 1 / d; var h = d;
        for (var m = 1; m <= 500; m++)
        {
            var m2 = 2 * m;
            var aa = m * (b - m) * x / ((qam + m2) * (a + m2));
            d = 1 + aa * d; if (Math.Abs(d) < 1e-300) d = 1e-300;
            c = 1 + aa / c; if (Math.Abs(c) < 1e-300) c = 1e-300;
            d = 1 / d; h *= d * c;
            aa = -(a + m) * (qab + m) * x / ((a + m2) * (qap + m2));
            d = 1 + aa * d; if (Math.Abs(d) < 1e-300) d = 1e-300;
            c = 1 + aa / c; if (Math.Abs(c) < 1e-300) c = 1e-300;
            d = 1 / d; var del = d * c; h *= del;
            if (Math.Abs(del - 1) < 1e-15) break;
        }
        return h;
    }

    /// <summary>I_x(a, b) – Beta chưa đầy đủ chuẩn hóa.</summary>
    public static double BetaI(double a, double b, double x)
    {
        if (x <= 0) return 0;
        if (x >= 1) return 1;
        var bt = Math.Exp(LogGamma(a + b) - LogGamma(a) - LogGamma(b) + a * Math.Log(x) + b * Math.Log(1 - x));
        return x < (a + 1) / (a + b + 2) ? bt * BetaCf(a, b, x) / a : 1 - bt * BetaCf(b, a, 1 - x) / b;
    }

    public static double NormalCdf(double z) => z < 0 ? 0.5 * (1 - GammaP(0.5, z * z / 2)) : 0.5 * (1 + GammaP(0.5, z * z / 2));
    public static double ChiSquareCdf(double x, double k) => GammaP(k / 2, x / 2);
    public static double FCdf(double x, double d1, double d2) => x <= 0 ? 0 : BetaI(d1 / 2, d2 / 2, d1 * x / (d1 * x + d2));
    public static double StudentTCdf(double t, double v)
    {
        var tail = 0.5 * BetaI(v / 2, 0.5, v / (v + t * t));
        return t >= 0 ? 1 - tail : tail;
    }

    private static double Invert(Func<double, double> cdf, double p, double lo, double hi)
    {
        if (p is <= 0 or >= 1) throw new ArgumentOutOfRangeException(nameof(p));
        while (cdf(hi) < p) { lo = hi; hi *= 2; if (hi > 1e12) break; }
        while (cdf(lo) > p) { hi = lo; lo = lo < 0 ? lo * 2 : lo / 2 - 1; }
        for (var i = 0; i < 200; i++)
        {
            var mid = (lo + hi) / 2;
            if (cdf(mid) < p) lo = mid; else hi = mid;
            if (hi - lo < 1e-12 * Math.Max(1, Math.Abs(mid))) break;
        }
        return (lo + hi) / 2;
    }

    public static double NormalQuantile(double p) => Invert(NormalCdf, p, -10, 10);
    public static double StudentTQuantile(double p, double v) => Invert(t => StudentTCdf(t, v), p, -10, 10);
    public static double ChiSquareQuantile(double p, double k) => Invert(x => ChiSquareCdf(x, k), p, 0, Math.Max(10, 3 * k));
    public static double FQuantile(double p, double d1, double d2) => Invert(x => FCdf(x, d1, d2), p, 0, 10);
    /// <summary>Phân vị trên F(α; d1, d2) – chia đôi trên hàm phân phối, khoảng tìm tự nới rộng (đủ cho bậc tự do nhỏ, khác FQuantile chặn ở 10).</summary>
    public static double FUpper(double alpha, double d1, double d2)
    {
        if (d1 <= 0 || d2 <= 0) return double.NaN;
        double lo = 0, hi = 1;
        while (FCdf(hi, d1, d2) < 1 - alpha && hi < 1e7) hi *= 2;
        for (var i = 0; i < 200; i++) { var m = 0.5 * (lo + hi); if (FCdf(m, d1, d2) < 1 - alpha) lo = m; else hi = m; }
        return 0.5 * (lo + hi);
    }
}
