namespace AitoGSM.Domain.Tools;

/// <summary>Điểm đo lún thành bồn (chân thành – hình chiếu các điểm trên tấm đáy nhô ra, Hình B.1). AngleDeg trống = chia đều theo thứ tự.
/// ElevM: cao độ đo (m); InitialM: cao độ lần đo đầu/ban đầu (m) – có đủ cho mọi điểm thì đánh giá theo độ lún (Elev − Initial).</summary>
public sealed record TkShellPoint(string Point, double? AngleDeg, double ElevM, double? InitialM = null);
/// <summary>
/// Bồn chứa: DiameterM, HeightM (chiều cao thành). YieldMPa: giới hạn chảy thép thành (không rõ vật liệu: 30 000 psi = 206,8 MPa – API 653 4.3.3);
/// EMPa: mô-đun đàn hồi (29·10⁶ psi = 199 948 MPa). RemoveWorst: cho phép bỏ tối đa 2 điểm xấu nhất khỏi khớp cosin khi R² &lt; R2Min (như Leica Cyclone 3DR).
/// StartAngleDeg / Clockwise: chia đều góc khi không nhập góc.
/// SigmaMm: độ chính xác đo cao độ một điểm (mm, tiên nghiệm) – dùng kiểm định nghiêng có ý nghĩa trước khi áp ngưỡng R² (TL-20).
/// </summary>
public sealed record TkOptions(double DiameterM, double HeightM, double YieldMPa = 206.8, double EMPa = 199_948, bool RemoveWorst = true, double R2Min = 0.9,
    double StartAngleDeg = 0, bool Clockwise = true, double SigmaMm = 2.0);

/// <summary>Số điểm đo tối thiểu: thành N ≥ max(8, D/10 ft), khoảng cách ≤ 32 ft (12.5.2, Hình B.1); đáy: ≥ 4 đường kính (8 bán kính),
/// khoảng cách theo chu vi ≤ 32 ft, dọc bán kính ≤ 10 ft (Hình B.2).</summary>
public sealed record TkPlan(int ShellMin, double ShellSpacingM, double MaxSpacingM, int Radii, int PointsPerRadius, double RadialSpacingM, int BottomPoints);
/// <summary>Điểm: ValueM – giá trị đưa vào khớp (cao độ hoặc độ lún); TiltM – giá trị trên đường cosin (mặt nghiêng); Ui = Value − Tilt;
/// Si = Ui − [Ui−1·(θi+1 − θi) + Ui+1·(θi − θi−1)]/(θi+1 − θi−1) – nội suy theo cung giữa hai điểm kề (chia đều: Ui − ½(Ui−1 + Ui+1)); SmaxMm = L²·Y·11/(2·E·H) với L = cung ngắn hơn trong hai cung kề (an toàn).</summary>
public sealed record TkPointRes(int Index, string Point, double AngleDeg, double ElevM, double? SettleMm, double ValueM, double TiltM, double UiMm, double SiMm,
    double ArcM, double SmaxMm, bool Removed, bool Ok);
/// <summary>Đường cosin tối ưu U(θ) = A0 + B·cosθ + C·sinθ: A0 – lún đều (m), biên độ nghiêng Amp (m), hướng điểm thấp nhất LowDirDeg, độ nghiêng 2·Amp/D.
/// TiltSignificant – biên độ nghiêng khác 0 có ý nghĩa so với độ chính xác đo (χ², 95 %); SigmaAmpM – σ biên độ (tiên nghiệm); RmsM – sai số trung phương phần dư (n − 3 bậc tự do).
/// R² chỉ được dùng làm ngưỡng khi nghiêng có ý nghĩa hoặc phần dư vượt độ chính xác đo (TL-20).</summary>
public sealed record TkCosine(double A0M, double BM, double CM, double AmpM, double LowDirDeg, double Tilt, double R2, double R2All, int Used,
    IReadOnlyList<string> Removed, bool Valid, bool TiltSignificant = true, double? SigmaAmpM = null, double? RmsM = null);
public sealed record TkResult(double DiameterM, double HeightM, double YieldMPa, double EMPa, bool BySettlement, TkPlan Plan, TkCosine Cosine,
    IReadOnlyList<TkPointRes> Points, double MaxAbsSiMm, int ShellOver, string Verdict, IReadOnlyList<string> Conclusions, IReadOnlyList<string> Warnings);

/// <summary>
/// Thẻ 1 – dự đoán lún đáy bồn bằng đường cosin tối ưu từ số liệu đo lún quanh chân thành (API 653 Phụ lục B; chủ dự án 28/11/2026, rút gọn 04/12/2026):
/// tách lún đều + nghiêng phẳng bằng đường cosin tối ưu (bình phương nhỏ nhất, hợp lệ khi R² ≥ 0,9; được bỏ 2 điểm xấu nhất như Leica Cyclone 3DR),
/// lún lệch ngoài mặt phẳng Si so với Smax = L²·Y·11/(2·E·H) (B.3.2); số điểm đo tối thiểu (12.5.2).
/// Thẻ 2 (độ nghiêng, lồi lõm thân bồn từ tọa độ các vòng) ở <see cref="TankTilt"/>.
/// </summary>
public static class Tank653
{
    public const double Ft = 0.3048, In = 0.0254;

    public static TkPlan Plan(double d)
    {
        if (!(d > 0)) throw new ToolException(Lx.T("Đường kính bồn phải dương.", "The tank diameter must be positive."));
        var maxSp = 32 * Ft;
        var n = Math.Max(8, Math.Max((int)Math.Ceiling(d / Ft / 10 - 1e-9), (int)Math.Ceiling(Math.PI * d / maxSp - 1e-9)));
        var radii = Math.Max(8, (int)Math.Ceiling(Math.PI * d / maxSp - 1e-9));
        if (radii % 2 == 1) radii++;                                   // đường đo đi qua tâm (đường kính) → số bán kính chẵn
        var per = Math.Max(1, (int)Math.Ceiling(d / 2 / (10 * Ft) - 1e-9));
        return new TkPlan(n, Math.PI * d / n, maxSp, radii, per, d / 2 / per, radii * per + 1);
    }

    /// <summary>Số trạm đo ngang tối thiểu (ISO 7507-2 Bảng 1) – không ít hơn số trạm để khoảng cách theo chu vi ≤ 32 ft.</summary>
    public static int MinStations(double d)
    {
        (double D, int N)[] t = [(15, 8), (30, 12), (50, 16), (70, 20), (85, 24), (100, 30), (120, 36)];
        var n = t.FirstOrDefault(x => d <= x.D + 1e-9).N;
        if (n == 0) n = 36;
        return Math.Max(n, (int)Math.Ceiling(Math.PI * d / (32 * Ft) - 1e-9));
    }

    /// <summary>Dung sai bán kính đo ở 1 ft trên mối hàn chân thành (API 650 7.5.3 / API 653 10.5.3).</summary>
    /// Mốc theo foot: &lt; 40 ft ±½ in (13 mm), 40–&lt;150 ft ±¾ in (19 mm), 150–&lt;250 ft ±1 in (25 mm), ≥ 250 ft ±1¼ in (32 mm) – TL-20.
    public static double RadiusTolMm(double d) => d < 40 * Ft ? 13 : d < 150 * Ft ? 19 : d < 250 * Ft ? 25 : 32;
    public static TkResult Evaluate(IReadOnlyList<TkShellPoint> shellIn, TkOptions o)
    {
        if (!(o.DiameterM > 0)) throw new ToolException(Lx.T("Đường kính bồn phải dương.", "The tank diameter must be positive."));
        if (!(o.HeightM > 0)) throw new ToolException(Lx.T("Chiều cao thành bồn phải dương.", "The shell height must be positive."));
        if (!(o.YieldMPa > 0) || !(o.EMPa > 0)) throw new ToolException(Lx.T("Giới hạn chảy Y và mô-đun E phải dương.", "Yield strength Y and modulus E must be positive."));
        if (shellIn.Count == 0) throw new ToolException(Lx.T("Chưa có số liệu đo lún quanh bồn.", "No settlement data around the tank."));
        var plan = Plan(o.DiameterM);
        var warn = new List<string>(); var concl = new List<string>();
        var r = o.DiameterM / 2;

        // ---------------- lún thành
        var pts = new List<(string P, double A, double E, double? I)>();
        var angled = shellIn.Count(x => x.AngleDeg is not null);
        if (angled > 0 && angled < shellIn.Count) throw new ToolException(Lx.T("Góc vị trí điểm: nhập cho tất cả các điểm hoặc để trống tất cả (chia đều).", "Point angles: enter them for all points or leave all empty (equal spacing)."));
        for (var i = 0; i < shellIn.Count; i++)
        {
            var s = shellIn[i];
            var name = string.IsNullOrWhiteSpace(s.Point) ? (i + 1).ToString() : s.Point.Trim();
            if (!double.IsFinite(s.ElevM)) throw new ToolException(Lx.T($"Điểm {name}: cao độ không hợp lệ.", $"Point {name}: invalid elevation."));
            var a = s.AngleDeg ?? o.StartAngleDeg + (o.Clockwise ? 1 : -1) * 360.0 * i / shellIn.Count;
            a = ((a % 360) + 360) % 360;
            pts.Add((name, a, s.ElevM, s.InitialM));
        }
        if (pts.Select(p => p.P).Distinct().Count() != pts.Count) throw new ToolException(Lx.T("Tên điểm thành bồn bị trùng.", "Duplicate shell point names."));
        TkCosine? cos = null; var res = new List<TkPointRes>(); double maxSi = 0; var over = 0;
        var bySettle = pts.Count > 0 && pts.All(p => p.I is not null);
        if (pts.Count > 0)
        {
            if (pts.Count < 4) throw new ToolException(Lx.T("Cần ít nhất 4 điểm thành bồn để khớp đường cosin (API 653 yêu cầu tối thiểu 8).", "At least 4 shell points are needed for the cosine fit (API 653 requires at least 8)."));
            pts = [.. pts.OrderBy(p => p.A)];
            for (var i = 1; i < pts.Count; i++)
                if (pts[i].A - pts[i - 1].A < 1e-6) throw new ToolException(Lx.T($"Hai điểm {pts[i - 1].P} và {pts[i].P} trùng góc.", $"Points {pts[i - 1].P} and {pts[i].P} have the same angle."));
            if (pts.Count < plan.ShellMin)
                warn.Add(Lx.T($"Số điểm đo thành {pts.Count} < tối thiểu {plan.ShellMin} theo API 653 mục 12.5.2 (N ≥ D/10 ft, ≥ 8, khoảng cách ≤ 32 ft = 9,75 m).",
                    $"{pts.Count} shell points < the minimum {plan.ShellMin} of API 653 §12.5.2 (N ≥ D/10 ft, ≥ 8, spacing ≤ 32 ft = 9.75 m)."));
            var v = pts.Select(p => bySettle ? p.E - p.I!.Value : p.E).ToArray();
            var th = pts.Select(p => p.A * Math.PI / 180).ToArray();
            var used = Enumerable.Range(0, pts.Count).ToList();
            var (a0, b, c) = Fit(th, v, used);
            var r2All = R2(th, v, used, a0, b, c);
            var r2 = r2All;
            var removed = new List<int>();
            // TL-20: R² vô nghĩa khi bồn gần như không nghiêng (tổng bình phương chỉ còn nhiễu đo). Áp ngưỡng R² khi biên độ nghiêng có ý nghĩa
            // so với σ đo (χ² 2 bậc tự do, 95 %) HOẶC phần dư vượt σ đo (kiểm định toàn cục χ² n − 3 bậc tự do) – lún lệch lớn vẫn bị bắt.
            var sig = Math.Max(1e-6, o.SigmaMm / 1000);
            var (tiltSig, sAmp, rms, planar) = Significance(th, v, used, a0, b, c, sig);
            var gate = tiltSig || !planar;
            while (gate && o.RemoveWorst && r2 < o.R2Min && removed.Count < 2 && used.Count - 1 >= 8)
            {
                var worst = used.OrderByDescending(i => Math.Abs(v[i] - (a0 + b * Math.Cos(th[i]) + c * Math.Sin(th[i])))).First();
                used.Remove(worst); removed.Add(worst);
                (a0, b, c) = Fit(th, v, used);
                r2 = R2(th, v, used, a0, b, c);
            }
            var amp = Math.Sqrt(b * b + c * c);
            var low = ((Math.Atan2(c, b) * 180 / Math.PI + 180) % 360 + 360) % 360;
            var valid = !gate || r2 >= o.R2Min;
            if (removed.Count > 0) (tiltSig, sAmp, rms, _) = Significance(th, v, used, a0, b, c, sig);
            cos = new TkCosine(a0, b, c, amp, low, 2 * amp / o.DiameterM, r2, r2All, used.Count, [.. removed.Select(i => pts[i].P)], valid, tiltSig, sAmp, rms);
            if (!gate)
                concl.Add(Lx.T($"Biên độ nghiêng {amp * 1000:0.0} mm không có ý nghĩa so với độ chính xác đo σ = {o.SigmaMm:0.0#} mm (σ biên độ {sAmp * 1000:0.0} mm) và phần dư nằm trong sai số đo (trung phương {rms * 1000:0.0} mm): bồn coi như không nghiêng – R² = {r2All:0.000} không có ý nghĩa nên không dùng làm ngưỡng, không bỏ điểm; đánh giá theo Si/Smax.",
                    $"The tilt amplitude {amp * 1000:0.0} mm is not significant against the survey precision σ = {o.SigmaMm:0.0#} mm (amplitude σ {sAmp * 1000:0.0} mm) and the residuals are within measurement error (RMS {rms * 1000:0.0} mm): the tank is practically untilted – R² = {r2All:0.000} is meaningless, so it is not used as a gate and no point is removed; evaluation by Si/Smax."));
            if (removed.Count > 0)
                concl.Add(Lx.T($"R² ban đầu {r2All:0.000} < {o.R2Min:0.0#}: bỏ {removed.Count} điểm xấu nhất ({string.Join(", ", removed.Select(i => pts[i].P))}) khỏi khớp đường cosin → R² = {r2:0.000}.",
                    $"Initial R² {r2All:0.000} < {o.R2Min:0.0#}: {removed.Count} worst point(s) ({string.Join(", ", removed.Select(i => pts[i].P))}) removed from the cosine fit → R² = {r2:0.000}."));
            if (!valid)
                warn.Add(Lx.T($"Đường cosin tối ưu không đạt R² ≥ {o.R2Min:0.0#} (R² = {r2:0.000}): lún không mô tả được bằng lún đều + nghiêng phẳng – Si chỉ để tham khảo, cần đánh giá chặt chẽ hơn theo API 653 B.3.2 (phân tích ứng suất / phương pháp khác).",
                    $"The optimum cosine curve does not reach R² ≥ {o.R2Min:0.0#} (R² = {r2:0.000}): settlement is not uniform + planar tilt – Si is indicative only; a more rigorous evaluation per API 653 B.3.2 is needed."));
            var n = pts.Count;
            var ui = Enumerable.Range(0, n).Select(i => v[i] - (a0 + b * Math.Cos(th[i]) + c * Math.Sin(th[i]))).ToArray();
            double Arc(int i, int j) { var d = (pts[j].A - pts[i].A + 360) % 360; return r * d * Math.PI / 180; }
            for (var i = 0; i < n; i++)
            {
                int ip = (i - 1 + n) % n, inx = (i + 1) % n;
                // TL-20: nội suy tuyến tính theo cung (góc) giữa hai điểm kề – góc không đều không còn lệch Si; chia đều trùng ½(Ui−1 + Ui+1)
                double a1 = Arc(ip, i), a2 = Arc(i, inx);
                var si = ui[i] - (ui[ip] * a2 + ui[inx] * a1) / (a1 + a2);
                var l = Math.Min(a1, a2);
                var smax = l * l * o.YieldMPa * 11 / (2 * o.EMPa * o.HeightM);
                var ok = Math.Abs(si) <= smax + 1e-12;
                if (!ok) over++;
                var tilt = a0 + b * Math.Cos(th[i]) + c * Math.Sin(th[i]);
                res.Add(new TkPointRes(i + 1, pts[i].P, pts[i].A, pts[i].E, bySettle ? (pts[i].E - pts[i].I!.Value) * 1000 : null, v[i],
                    tilt, ui[i] * 1000, si * 1000, l, smax * 1000, removed.Contains(i), ok));
            }
            maxSi = res.Max(x => Math.Abs(x.SiMm));
            var maxSp = Enumerable.Range(0, n).Max(i => Arc(i, (i + 1) % n));
            if (maxSp > plan.MaxSpacingM + 1e-6)
                warn.Add(Lx.T($"Khoảng cách lớn nhất giữa hai điểm thành {maxSp:0.00} m > 32 ft (9,75 m) – API 653 Hình B.1.", $"Largest spacing between shell points {maxSp:0.00} m > 32 ft (9.75 m) – API 653 Figure B.1."));
            concl.Add(over == 0
                ? Lx.T($"Lún lệch ngoài mặt phẳng: mọi điểm |Si| ≤ Smax (lớn nhất |Si| = {maxSi:0.0} mm).", $"Out-of-plane settlement: every point |Si| ≤ Smax (largest |Si| = {maxSi:0.0} mm).")
                : Lx.T($"Lún lệch ngoài mặt phẳng: {over} điểm vượt Smax – cần đánh giá/sửa chữa (API 653 B.3.2, B.4).", $"Out-of-plane settlement: {over} point(s) exceed Smax – evaluation/repair needed (API 653 B.3.2, B.4)."));
        }

        var verdict = over > 0 ? "FAIL" : cos is { Valid: false } ? "REVIEW" : "PASS";
        return new TkResult(o.DiameterM, o.HeightM, o.YieldMPa, o.EMPa, bySettle, plan, cos!, res, maxSi, over, verdict, concl, warn);
    }

    internal static double Norm(double deg) => ((deg % 360) + 360) % 360;

    public static string VerdictText(string v) => v switch
    {
        "PASS" => Lx.T("ĐẠT – các hạng mục đánh giá trong giới hạn API 653", "ACCEPTABLE – all evaluated items within API 653 limits"),
        "FAIL" => Lx.T("KHÔNG ĐẠT – có hạng mục vượt giới hạn API 653", "NOT ACCEPTABLE – items exceed API 653 limits"),
        _ => Lx.T("CẦN XEM XÉT THÊM – chưa đủ điều kiện kết luận", "FURTHER REVIEW NEEDED – conclusion not yet possible"),
    };

    /// <summary>Bình phương nhỏ nhất U = a + b·cosθ + c·sinθ trên các điểm dùng.</summary>
    private static (double A, double B, double C) Fit(double[] th, double[] v, List<int> used)
    {
        var n = new double[3, 3]; var y = new double[3];
        foreach (var i in used)
        {
            double[] f = [1, Math.Cos(th[i]), Math.Sin(th[i])];
            for (var p = 0; p < 3; p++) { y[p] += f[p] * v[i]; for (var q = 0; q < 3; q++) n[p, q] += f[p] * f[q]; }
        }
        var x = LinAlg.Solve3(n, y) ?? throw new ToolException(Lx.T("Các điểm thành bồn phân bố không đủ quanh chu vi để khớp đường cosin.", "The shell points are not spread enough around the circumference for the cosine fit."));
        return (x[0], x[1], x[2]);
    }

    /// <summary>Kiểm định nghiêng: Σ(B, C) = σ²·Q (Q – nghịch đảo ma trận chuẩn); χ² = [B C]·Σ⁻¹·[B C]ᵀ &gt; χ²₀.₉₅(2) → có ý nghĩa.
    /// Phần dư: Σv²/σ² ≤ χ²₀.₉₅(n − 3) → mặt nghiêng phẳng giải thích hết trong sai số đo.</summary>
    private static (bool TiltSig, double SigmaAmp, double Rms, bool Planar) Significance(double[] th, double[] v, List<int> used, double a, double b, double c, double sigma)
    {
        var nm = new double[3, 3]; double ss = 0;
        foreach (var i in used)
        {
            double[] f = [1, Math.Cos(th[i]), Math.Sin(th[i])];
            for (var p = 0; p < 3; p++) for (var q = 0; q < 3; q++) nm[p, q] += f[p] * f[q];
            var e = v[i] - (a + b * f[1] + c * f[2]); ss += e * e;
        }
        var dof = used.Count - 3;
        var rms = dof > 0 ? Math.Sqrt(ss / dof) : 0;
        var planar = dof <= 0 || ss / (sigma * sigma) <= Dist.ChiSquareQuantile(0.95, dof);
        var q3 = LinAlg.Inv3(nm, 1e-300);
        if (q3 is null) return (true, double.NaN, rms, planar);
        double qbb = q3[1, 1], qbc = q3[1, 2], qcc = q3[2, 2], det = qbb * qcc - qbc * qbc;
        if (!(det > 0)) return (true, double.NaN, rms, planar);
        var chi = (b * b * qcc - 2 * b * c * qbc + c * c * qbb) / det / (sigma * sigma);
        var amp = Math.Sqrt(b * b + c * c);
        var sAmp = amp > 1e-15 ? sigma * Math.Sqrt((b * b * qbb + 2 * b * c * qbc + c * c * qcc) / (amp * amp)) : sigma * Math.Sqrt((qbb + qcc) / 2);
        return (chi > Dist.ChiSquareQuantile(0.95, 2), sAmp, rms, planar);
    }

    private static double R2(double[] th, double[] v, List<int> used, double a, double b, double c)
    {
        var mean = used.Average(i => v[i]);
        double ss = 0, st = 0;
        foreach (var i in used) { var e = v[i] - (a + b * Math.Cos(th[i]) + c * Math.Sin(th[i])); ss += e * e; st += (v[i] - mean) * (v[i] - mean); }
        return st < 1e-18 ? 1 : 1 - ss / st;
    }
}
