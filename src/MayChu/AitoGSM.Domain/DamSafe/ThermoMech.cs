using AitoGSM.Domain.Tools;
namespace AitoGSM.Domain.DamSafe;

/// <summary>
/// NHIỆT – CƠ (R07.3 TC-01…TC-05) trên số đo. Tách: số đo · giá trị suy ra · mô hình. Biến dạng đo KHÔNG phải ứng suất (R08 P1-06):
/// ε_total = ε_e + ε_th + ε_creep + ε_shrink + ε_other; ứng suất chỉ tính từ phần cơ học khi có MÔ HÌNH VẬT LIỆU do kỹ sư duyệt (E, ν, α, từ biến).
/// Không dùng E·ε_total làm ứng suất mặc định (R07.3 TC-03). Cốt thép: không ngoại suy đàn hồi qua giới hạn chảy (TC-04, T09).
/// Tham chiếu: ACI 207.1R (Mass Concrete), ACI 209R (từ biến – co ngót, mô đun hữu hiệu E/(1 + φ)); USACE EM 1110-2-2201 (Arch Dam Design) – nhiệt.
/// </summary>
public static class ThermoMech
{
    /// <summary>Mô hình vật liệu do kỹ sư nhập theo từng vùng (Q9). Creep φ = hệ số từ biến (ε_creep = φ·ε_e); null = không xét.</summary>
    public sealed record Material(string Zone, double EGpa, double Poisson, double AlphaPerC, double? CreepCoefficient = null, double? YieldMpa = null, string? Source = null);

    public sealed record StrainSplit(double Total, double Thermal, double? NoStress, double Mechanical, double? Stress, string StressStatus, string? Note);

    /// <summary>
    /// TC-02/TC-03: tách biến dạng (µε). Có đầu đo không ứng suất (no-stress) cùng vị trí → ε_mech = ε_total − ε_nostress (đã gồm nhiệt, co ngót, tự sinh);
    /// không có → ε_mech = ε_total − α·ΔT (co ngót/từ biến chưa trừ → ứng suất chỉ PROVISIONAL). Ứng suất một trục σ = E_eff·ε_mech, E_eff = E/(1 + φ).
    /// </summary>
    public static StrainSplit Split(double totalMicro, double deltaT, double? noStressMicro, Material? m)
    {
        if (m is null)
            return new(totalMicro, double.NaN, noStressMicro, double.NaN, null, ResultStatus.InsufficientData, Lx.T("Chưa có mô hình vật liệu đã duyệt – chỉ hiển thị biến dạng đo, không suy ứng suất (R07.3 TC-03)", "No approved material model – measured strain only, no stress inferred (R07.3 TC-03)"));
        var th = m.AlphaPerC * 1e6 * deltaT;
        var mech = noStressMicro is { } ns ? totalMicro - ns : totalMicro - th;
        var eEff = m.EGpa * 1e3 / (1 + (m.CreepCoefficient ?? 0)); // MPa
        var sigma = eEff * mech * 1e-6;
        var status = noStressMicro is not null && m.CreepCoefficient is not null ? ResultStatus.Valid : ResultStatus.Provisional;
        var note = noStressMicro is null ? Lx.T("Chưa có đầu đo không ứng suất – co ngót/tự sinh chưa được trừ; ứng suất là tạm tính.", "No no-stress gauge – shrinkage/autogenous strain not removed; stress is provisional.") : m.CreepCoefficient is null ? Lx.T("Chưa khai báo hệ số từ biến – ứng suất đàn hồi tức thời, tạm tính.", "No creep coefficient – instantaneous elastic stress, provisional.") : null;
        return new(totalMicro, th, noStressMicro, mech, sigma, status, note);
    }

    public sealed record RebarStress(double? SigmaMpa, string Status, string? Reason);

    /// <summary>TC-04: σs = Es·ε_mech trong miền đàn hồi; |σs| ≥ fy (kỹ sư nhập) → OUT_OF_DOMAIN, không ngoại suy.</summary>
    public static RebarStress Rebar(double mechMicro, double esGpa, double? yieldMpa)
    {
        if (!(esGpa > 0)) return new(null, ResultStatus.InsufficientData, Lx.T("Chưa nhập mô đun đàn hồi thép Es", "Steel modulus Es not entered"));
        var s = esGpa * 1e3 * mechMicro * 1e-6;
        if (yieldMpa is not { } fy || !(fy > 0)) return new(s, ResultStatus.Provisional, Lx.T("Chưa nhập giới hạn chảy – không kiểm tra miền đàn hồi", "Yield strength not entered – elastic range not checked"));
        return Math.Abs(s) >= fy ? new(null, ResultStatus.OutOfDomain, Lx.T($"Biến dạng tương ứng ≥ giới hạn chảy {fy:0} MPa – không dùng công thức đàn hồi (R07.3 T09)", $"The strain corresponds to ≥ yield {fy:0} MPa – elastic formula not used (R07.3 T09)")) : new(s, ResultStatus.Valid, null);
    }

    public sealed record JointFit(double A, double BTemp, double CTimePerYear, double Sigma, double R2, double RecentRatePerYear, double ThermalAmplitude,
        string Classification, string Status, string? Reason, double[] Residual);

    /// <summary>
    /// TC-05 khe / vết nứt: w(t) = a + b·T(t) + c·τ (τ năm) – b phần nhiệt thuận nghịch, c xu thế không hồi phục. Phân loại:
    /// "mở dần" / "đóng dần" khi xu thế có ý nghĩa thống kê (|c| &gt; 2·SE(c)) VÀ độ mở tích lũy |c|·thời gian đo &gt; 2σ; ngược lại "khe nhiệt chu kỳ" khi
    /// biên độ nhiệt &gt; 2σ, còn lại "ổn định". Khe thi công không mặc nhiên là nứt kết cấu (R07.3 T10).
    /// </summary>
    public static JointFit Joint(IReadOnlyList<(DateTimeOffset T, double W, double Temp)> data, int minPoints = 20)
    {
        var p = data.Where(d => double.IsFinite(d.W) && double.IsFinite(d.Temp)).OrderBy(d => d.T).ToList();
        if (p.Count < minPoints) return new(double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, "", ResultStatus.InsufficientData, Lx.T($"Cần ≥ {minPoints} lần đo có nhiệt độ đồng thời", $"At least {minPoints} readings with simultaneous temperature are needed"), []);
        var span = (p[^1].T - p[0].T).TotalDays / 365.2425;
        var a = new double[p.Count, 3]; var l = new double[p.Count];
        for (var i = 0; i < p.Count; i++) { a[i, 0] = 1; a[i, 1] = p[i].Temp; a[i, 2] = (p[i].T - p[0].T).TotalDays / 365.2425; l[i] = p[i].W; }
        var ls = Tools.LinAlg.LeastSquares(a, l);
        var fit = Enumerable.Range(0, p.Count).Select(i => ls.X[0] + ls.X[1] * a[i, 1] + ls.X[2] * a[i, 2]).ToArray();
        var res = p.Select((d, i) => d.W - fit[i]).ToArray();
        var sigma = Math.Sqrt(res.Sum(r => r * r) / Math.Max(1, p.Count - 3));
        var my = l.Average(); var sst = l.Sum(v => (v - my) * (v - my));
        var r2 = sst > 0 ? 1 - res.Sum(r => r * r) / sst : double.NaN;
        var recent = p.Where(d => d.T >= p[^1].T.AddDays(-90)).ToList();
        var rate = recent.Count >= 5 ? Seepage.Slope(recent.Select(d => (d.T - recent[0].T).TotalDays / 365.2425).ToList(), recent.Select(d => d.W - ls.X[1] * d.Temp).ToList()) : double.NaN;
        var amp = Math.Abs(ls.X[1]) * (p.Max(d => d.Temp) - p.Min(d => d.Temp));
        // TL-03 (22/12/2026): xu thế c (mm/năm) có ý nghĩa khi (1) có ý nghĩa THỐNG KÊ |c|/SE(c) > 2 và (2) có ý nghĩa THỰC TẾ: độ mở tích lũy |c|·span > 2σ (mm).
        // Bản cũ so c (mm/năm) với 2σ (mm) – khác thứ nguyên: khe mở 0,1 mm/năm suốt 10 năm (≈ 7σ) vẫn bị xếp «khe nhiệt chu kỳ».
        var seC = sigma * Math.Sqrt(Math.Max(0, ls.Qxx[2, 2]));
        var trendSig = seC > 0 && Math.Abs(ls.X[2]) > 2 * seC && Math.Abs(ls.X[2]) * span > 2 * sigma;
        string cls;
        if (span < 1) cls = "CHUA_DU_CHU_KY";
        else if (trendSig && ls.X[2] > 0) cls = "MO_DAN";
        else if (trendSig) cls = "DONG_DAN";
        else cls = amp > 2 * sigma ? "KHE_NHIET_CHU_KY" : "ON_DINH";
        var status = span < 1 ? ResultStatus.Provisional : ResultStatus.Valid;
        return new(ls.X[0], ls.X[1], ls.X[2], sigma, r2, rate, amp, cls, status, span < 1 ? Lx.T("Số liệu chưa đủ một chu kỳ năm – chưa tách được nhiệt mùa", "Less than one year of data – the seasonal temperature effect cannot be separated yet") : null, res);
    }

    /// <summary>TC-01 (số đo): nội suy nhiệt độ theo khoảng cách nghịch đảo – kết quả có nhãn INTERPOLATED, không thay số đo (R07.3 TC-01 giới hạn).</summary>
    public static double? Idw(IReadOnlyList<(double X, double Y, double T)> sensors, double x, double y, double power = 2, double maxDistance = double.PositiveInfinity)
    {
        double sw = 0, st = 0;
        foreach (var s in sensors)
        {
            var d = Math.Sqrt((s.X - x) * (s.X - x) + (s.Y - y) * (s.Y - y));
            if (d < 1e-9) return s.T;
            if (d > maxDistance) continue;
            var w = 1 / Math.Pow(d, power); sw += w; st += w * s.T;
        }
        return sw > 0 ? st / sw : null;
    }
}
