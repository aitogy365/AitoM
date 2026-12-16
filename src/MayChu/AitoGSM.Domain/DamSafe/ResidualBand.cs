namespace AitoGSM.Domain.DamSafe;

/// <summary>
/// TT3 (R04, 16/12/2026): khoảng dự báo 90 % từ phần dư khi KHÔNG có hiệu chỉnh ngoài mẫu, có tính tự tương quan bậc 1 (AR(1)).
/// - ρ = hệ số tự tương quan trễ 1 của phần dư (cắt về [0; 0,99] – tự tương quan âm không làm hẹp khoảng);
/// - số mẫu hiệu dụng n_eff = n·(1 − ρ)/(1 + ρ);
/// - Q = t(0,95; n_eff − p)·σ·√(1 + p/n_eff) – Student-t với bậc tự do hiệu dụng + bất định tham số.
/// Không có tự tương quan (ρ ≈ 0, n lớn) thì Q ≈ 1,645·σ như trước.
/// </summary>
public static class ResidualBand
{
    public sealed record Band(double Q, double Sigma, double Rho, double EffectiveN, double? DurbinWatson);

    /// <summary>Durbin–Watson &lt; 1,0: phần dư tự tương quan mạnh – mô hình thiếu thành phần, không phê duyệt tự động (cần kỹ sư xem xét).</summary>
    public const double DwRejectBelow = 1.0;

    public static bool RejectsAutomaticApproval(double? dw) => dw is { } d && d < DwRejectBelow;

    public static Band Of(IReadOnlyList<double> residuals, int parameters)
    {
        var n = residuals.Count;
        if (n < 3) throw new ArgumentException("Cần ≥ 3 phần dư");
        var p = Math.Max(0, parameters);
        var mean = residuals.Average();
        double ss = 0, lag = 0, dwN = 0;
        for (var i = 0; i < n; i++)
        {
            var d = residuals[i] - mean; ss += d * d;
            if (i > 0) { lag += d * (residuals[i - 1] - mean); dwN += (residuals[i] - residuals[i - 1]) * (residuals[i] - residuals[i - 1]); }
        }
        var sumSq = residuals.Sum(r => r * r);
        var sigma = Math.Sqrt(sumSq / Math.Max(1, n - p));
        var rho = ss > 0 ? Math.Clamp(lag / ss, 0, 0.99) : 0;
        var nEff = Math.Max(2, n * (1 - rho) / (1 + rho));
        var dof = Math.Max(1, nEff - p);
        var q = TQuantile95(dof) * sigma * Math.Sqrt(1 + p / nEff);
        return new Band(q, sigma, rho, nEff, sumSq > 0 ? dwN / sumSq : null);
    }

    /// <summary>Phân vị 0,95 của Student-t (khai triển Cornish–Fisher theo 1/ν; sai số &lt; 0,5 % với ν ≥ 3, chính xác hơn khi ν lớn).</summary>
    public static double TQuantile95(double nu)
    {
        const double z = 1.6448536269514722;
        if (nu < 1) nu = 1;
        if (nu < 3) return nu < 2 ? 6.3138 : 2.9200 + (nu - 2) * (2.3534 - 2.9200); // ν = 1, 2 (bảng), nội suy tới 3
        double z3 = z * z * z, z5 = z3 * z * z, z7 = z5 * z * z;
        return z + (z3 + z) / (4 * nu) + (5 * z5 + 16 * z3 + 3 * z) / (96 * nu * nu) + (3 * z7 + 19 * z5 + 17 * z3 - 15 * z) / (384 * nu * nu * nu);
    }
}
