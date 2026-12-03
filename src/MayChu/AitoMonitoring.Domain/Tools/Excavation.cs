namespace AitoMonitoring.Domain.Tools;

// =====================================================================================
// Nhóm Tools "Hố đào – tầng hầm" (chủ dự án 03/12/2026: đối chiếu tài liệu "tl1" – luận án TS Trần Ngọc Đông, ĐH Mỏ – Địa chất 2014,
// "Quan trắc, phân tích biến dạng nền móng và tầng hầm nhà cao tầng trong giai đoạn thi công"). Mỗi lớp dưới đây là MỘT bài toán của tài liệu,
// ghi rõ số công thức gốc. Lõi thuần (không I/O), đơn vị nêu ở từng hàm; lỗi đầu vào ném ToolException (thông điệp song ngữ Lx).
// =====================================================================================

/// <summary>Kết quả bình phương tối thiểu không trọng số: hệ số, phần dư v = A·x − l, sai số mô hình m_MH = √([v²]/(n − k)), Qxx = (AᵀA)⁻¹.</summary>
public sealed record ExFit(double[] Coef, double[] V, double MMh, int N, int K, double[,] Qxx)
{
    /// <summary>Giá trị mô hình tại hàng thiết kế f và sai số trung phương của nó m = m_MH·√(fᵀQf).</summary>
    public (double Value, double Sigma) At(double[] f)
    {
        double v = 0; for (var i = 0; i < K; i++) v += f[i] * Coef[i];
        return (v, double.IsFinite(MMh) ? MMh * Math.Sqrt(Math.Max(0, LinAlg.Quad(f, Qxx))) : double.NaN);
    }
}

/// <summary>Kiểm định Fisher của luận án (4.28)–(4.30), (4.39)–(4.40): F = m_MH² / m₀², bậc tự do (n − k, n); F ≤ F_gh ⇒ chấp nhận.</summary>
public sealed record ExFTest(double M0, double F, double FCrit, int Df1, int Df2, bool Pass);

public static class ExStat
{
    /// <summary>Bình phương tối thiểu không trọng số (luận án dùng nguyên lý [v²] = min, không trọng số).</summary>
    public static ExFit Fit(IReadOnlyList<double[]> rows, IReadOnlyList<double> y)
    {
        var n = rows.Count; if (n == 0) throw new ToolException(Lx.T("Chưa có số liệu.", "No data."));
        var k = rows[0].Length;
        var a = new double[n, k];
        for (var i = 0; i < n; i++) for (var j = 0; j < k; j++) a[i, j] = rows[i][j];
        var r = LinAlg.LeastSquares(a, [.. y]);
        var vv = r.V.Sum(v => v * v);
        return new ExFit(r.X, r.V, n > k ? Math.Sqrt(vv / (n - k)) : double.NaN, n, k, r.Qxx);
    }

    /// <summary>Phân vị trên F(α; d1, d2) – chia đôi trên hàm phân phối (khoảng rộng hơn Dist.FQuantile để đủ cho bậc tự do nhỏ).</summary>
    public static double FCrit(double alpha, double d1, double d2)
    {
        if (d1 <= 0 || d2 <= 0) return double.NaN;
        double lo = 0, hi = 1;
        while (Dist.FCdf(hi, d1, d2) < 1 - alpha && hi < 1e7) hi *= 2;
        for (var i = 0; i < 200; i++) { var m = 0.5 * (lo + hi); if (Dist.FCdf(m, d1, d2) < 1 - alpha) lo = m; else hi = m; }
        return 0.5 * (lo + hi);
    }

    /// <summary>m₀ = √(Σm_i²/n) (4.28)/(4.39) và tỉ số F; null khi thiếu sai số đo hoặc không có độ dư.</summary>
    public static ExFTest? FTest(double mMh, int dfModel, IReadOnlyList<double> sigmas, double alpha = 0.05)
    {
        if (!double.IsFinite(mMh) || dfModel <= 0 || sigmas.Count == 0 || sigmas.Any(s => !(s > 0))) return null;
        var m0 = Math.Sqrt(sigmas.Sum(s => s * s) / sigmas.Count);
        var f = mMh * mMh / (m0 * m0); var fc = FCrit(alpha, dfModel, sigmas.Count);
        return new ExFTest(m0, f, fc, dfModel, sigmas.Count, f <= fc);
    }

    public static double Deg(double rad) => rad * 180 / Math.PI;
    public static double Rad(double deg) => deg * Math.PI / 180;
    /// <summary>Phương vị kiểu trắc địa (từ trục X theo chiều kim đồng hồ, 0–360°) của véc-tơ (dx, dy).</summary>
    public static double Azimuth(double dx, double dy) { var a = Deg(Math.Atan2(dy, dx)); return a < 0 ? a + 360 : a; }
    public static string Dms(double deg)
    {
        var sg = deg < 0 ? "−" : ""; var x = Math.Abs(deg); var d = Math.Floor(x); var mf = (x - d) * 60; var m = Math.Floor(mf); var s = (mf - m) * 60;
        if (s >= 59.995) { s = 0; m += 1; } if (m >= 60) { m = 0; d += 1; }
        return $"{sg}{d:0}°{m:00}′{s:00.0}″";
    }
}

// ================================================================ 1. Thiết kế quan trắc hố đào (luận án §2.1.3–2.1.4, §2.2.2.2, §3.1.4, Bảng 4.2)
public sealed record ExZone(double Bo, double? Sw2, double? Vo, double? Smax, double Di, double? Imax, double TanFactor);
public sealed record ExNetAccuracy(double MTotal, double MBase, double MObs);
public sealed record ExControl(string Item, double MonitorCm, double DesignCm, double? MeasuredCm, string Level);

public static class ExDesign
{
    /// <summary>
    /// Vùng ảnh hưởng quanh hố đào (2.1)–(2.5): B₀ = H·tg(45° − φ/2); S_w2 = B_j·(0,5h₀ + 0,4h₀²)/300; V₀ = S_w1 + S_w2;
    /// S_max = V₀·tg(45° − φ/2)/h₀; D_i = h₀ / (√(2π)·tg(45° − φ/2)); I_max = 1,53·V₀·tg²(45° − φ/2)/h₀. Đơn vị m, m³/m.
    /// </summary>
    public static ExZone Zone(double wallDepthH, double phiDeg, double excavationDepth, double? width, double? sw1, double? sw2Given)
    {
        if (!(wallDepthH > 0) || !(excavationDepth > 0)) throw new ToolException(Lx.T("Độ sâu tường chắn H và độ sâu hố đào h₀ phải dương.", "Wall depth H and excavation depth h₀ must be positive."));
        if (!(phiDeg > 0 && phiDeg < 90)) throw new ToolException(Lx.T("Góc ma sát trong φ phải trong khoảng (0°, 90°).", "Friction angle φ must be within (0°, 90°)."));
        var t = Math.Tan(ExStat.Rad(45 - phiDeg / 2));
        var sw2 = sw2Given ?? (width is > 0 ? width.Value * (0.5 * excavationDepth + 0.4 * excavationDepth * excavationDepth) / 300 : null);
        double? vo = sw1 is { } s1 && sw2 is { } s2 ? s1 + s2 : null;
        return new ExZone(wallDepthH * t, sw2, vo, vo / excavationDepth * t, excavationDepth / (Math.Sqrt(2 * Math.PI) * t), vo is { } v ? 1.53 * v * t * t / excavationDepth : null, t);
    }

    /// <summary>Yêu cầu độ chính xác theo giá trị dự báo giữa hai chu kỳ (2.6)/(3.1): m ≤ |S| / (2ε) (ε = 3 ⇒ m ≤ 0,17·|S|).</summary>
    public static double RequiredAccuracy(double predicted, double eps = 3) => Math.Abs(predicted) / (2 * eps);

    /// <summary>Lưới độ cao (2.8)–(2.10): m_H0 = m_S/√2; m_kc = m_S/√(2(1+k²)); m_qt = k·m_S/√(2(1+k²)).</summary>
    public static ExNetAccuracy Leveling(double mS, double k)
    { var m0 = mS / Math.Sqrt(2); var kc = m0 / Math.Sqrt(1 + k * k); return new ExNetAccuracy(m0, kc, k * kc); }

    /// <summary>Lưới mặt bằng (3.3)–(3.4): m_qCS = m_q/√(1+k²); m_qQT = k·m_q/√(1+k²).</summary>
    public static ExNetAccuracy Horizontal(double mq, double k)
    { var cs = mq / Math.Sqrt(1 + k * k); return new ExNetAccuracy(mq, cs, k * cs); }

    /// <summary>Cấp đo lún TCVN 9360 (cấp I ±1, II ±2, III ±5 mm): cấp thấp nhất vẫn đạt độ chính xác yêu cầu.</summary>
    public static string LevelingGrade(double mS) => mS >= 5 ? "III" : mS >= 2 ? "II" : mS >= 1 ? "I" : Lx.T("cao hơn cấp I", "above grade I");
    /// <summary>Cấp đo chuyển dịch ngang (Bảng 3.1): cấp 1: 1–5 mm, cấp 2: 5–10 mm, cấp 3: 10–15 mm.</summary>
    public static string HorizontalGrade(double mq) => mq >= 10 ? "3" : mq >= 5 ? "2" : mq >= 1 ? "1" : Lx.T("cao hơn cấp 1", "above grade 1");

    /// <summary>Bảng 4.2 – trị giám sát khống chế / trị thiết kế (cm) theo cấp công trình hố đào (1 hoặc 2).</summary>
    public static IReadOnlyList<(string Key, double Monitor, double Design)> ControlValues(int grade) => grade == 2
        ? [("TOP", 6, 10), ("BODY", 8, 12), ("GROUND", 6, 10)]
        : [("TOP", 3, 5), ("BODY", 5, 8), ("GROUND", 3, 5)];

    /// <summary>So số đo với Bảng 4.2: dưới trị giám sát = NORMAL; đạt trị giám sát = WARN (tăng gấp đôi tần suất quan trắc); đạt trị thiết kế = STOP.</summary>
    public static string ControlLevel(double measuredCm, double monitorCm, double designCm) =>
        Math.Abs(measuredCm) >= designCm ? "STOP" : Math.Abs(measuredCm) >= monitorCm ? "WARN" : "NORMAL";
}

// ================================================================ 2. Lún theo lớp – đĩa từ kết hợp thủy chuẩn đỉnh ống (§2.3–2.4, (2.16)–(2.24))
public sealed record ExMagRead(DateTimeOffset T, string Point, double DistFromTop);
public sealed record ExMagRow(string Point, DateTimeOffset T, double Dist, double Height, double SRaw, double? Correction, double S);
public sealed record ExMagResult(string Mode, IReadOnlyList<ExMagRow> Rows, IReadOnlyList<(DateTimeOffset T, double? TopByMagnet, double? TopByLevel, double? Closure)> Top, IReadOnlyList<string> Notes);

public static class ExMagnet
{
    /// <summary>
    /// STABLE – đáy ống neo vào lớp ổn định, mốc chuẩn đáy (điểm "REF", độ cao H₀): H_P = H₀ + (L₀ − L_P) (2.16); nếu có thủy chuẩn đỉnh ống:
    /// Δ = S_ĐT(đỉnh) − S_TĐ(đỉnh) (2.19), S_P = S_ĐT(P) − Δ·L_OP/L_OA (2.20).
    /// UNSTABLE – đáy không ổn định: lấy đỉnh ống (thủy chuẩn mỗi kỳ) làm chuẩn: H_P(i) = H_A(i) − L_P(i) (2.22)–(2.23), S = H_P(i) − H_P(1) (2.24).
    /// Khoảng cách m, độ cao m, độ lún mm (âm = lún).
    /// </summary>
    public static ExMagResult Compute(IReadOnlyList<ExMagRead> reads, IReadOnlyDictionary<DateTimeOffset, double> topLevel, string mode, double h0, string refCode = "REF")
    {
        var stable = mode != "UNSTABLE";
        var dates = reads.Select(r => r.T).Distinct().OrderBy(t => t).ToList();
        if (dates.Count < 2) throw new ToolException(Lx.T("Cần ít nhất 2 kỳ đo (ngày khác nhau).", "At least 2 epochs (different dates) are needed."));
        var by = reads.GroupBy(r => r.T).ToDictionary(g => g.Key, g => g.GroupBy(r => r.Point.Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(x => x.Key, x => x.Last().DistFromTop, StringComparer.OrdinalIgnoreCase));
        var points = reads.Select(r => r.Point.Trim()).Where(p => !p.Equals(refCode, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (points.Count == 0) throw new ToolException(Lx.T("Chưa có bàn đo lún (nam châm) nào ngoài mốc chuẩn.", "No settlement plate (magnet) other than the reference."));
        var notes = new List<string>(); var rows = new List<ExMagRow>(); var top = new List<(DateTimeOffset, double?, double?, double?)>();
        var t1 = dates[0];
        if (stable)
        {
            foreach (var d in dates) if (!by[d].ContainsKey(refCode)) throw new ToolException(Lx.T($"Kỳ {d:dd/MM/yyyy} thiếu số đọc mốc chuẩn đáy \"{refCode}\" (khoảng cách đỉnh ống → mốc chuẩn).", $"Epoch {d:yyyy-MM-dd} lacks the bottom reference \"{refCode}\" reading (top → reference distance)."));
            double L0(DateTimeOffset d) => by[d][refCode];
            var hasLev1 = topLevel.TryGetValue(t1, out var hA1);
            foreach (var d in dates)
            {
                double topMag = (h0 + L0(d)) - (h0 + L0(t1)); // độ lún đỉnh ống theo đĩa từ (m)
                double? topLev = hasLev1 && topLevel.TryGetValue(d, out var hAi) ? hAi - hA1 : null;
                double? delta = topLev is { } tl ? topMag - tl : null;
                top.Add((d, topMag * 1000, topLev * 1000, delta * 1000));
                foreach (var p in points)
                {
                    if (!by[d].TryGetValue(p, out var lp) || !by[t1].TryGetValue(p, out var lp1)) continue;
                    var hp = h0 + (L0(d) - lp); var hp1 = h0 + (L0(t1) - lp1);
                    var sRaw = (hp - hp1) * 1000;
                    double? corr = delta is { } dl && L0(d) > 0 ? -dl * 1000 * (L0(d) - lp) / L0(d) : null;
                    rows.Add(new ExMagRow(p, d, lp, hp, sRaw, corr, sRaw + (corr ?? 0)));
                }
            }
            if (!hasLev1) notes.Add(Lx.T("Không có độ cao thủy chuẩn đỉnh ống ở kỳ đầu: chỉ tính lún theo đĩa từ (không hiệu chỉnh sai số khép).", "No levelled top height at the first epoch: settlement from magnets only (no closure correction)."));
        }
        else
        {
            foreach (var d in dates) if (!topLevel.ContainsKey(d)) throw new ToolException(Lx.T($"Kỳ {d:dd/MM/yyyy} thiếu độ cao thủy chuẩn đỉnh ống – trường hợp đáy ống không ổn định bắt buộc thủy chuẩn đỉnh ống mỗi kỳ.", $"Epoch {d:yyyy-MM-dd} lacks the levelled top height – the unstable-bottom case needs levelling of the top every epoch."));
            foreach (var d in dates)
            {
                top.Add((d, null, (topLevel[d] - topLevel[t1]) * 1000, null));
                foreach (var p in points)
                {
                    if (!by[d].TryGetValue(p, out var lp) || !by[t1].TryGetValue(p, out var lp1)) continue;
                    var hp = topLevel[d] - lp; var hp1 = topLevel[t1] - lp1;
                    var s = (hp - hp1) * 1000;
                    rows.Add(new ExMagRow(p, d, lp, hp, s, null, s));
                }
            }
        }
        return new ExMagResult(stable ? "STABLE" : "UNSTABLE", rows, top, notes);
    }
}

// ================================================================ 3. Inclinometer kết hợp trắc địa miệng ống (§3.3–3.4, (3.27)–(3.36))
public sealed record ExIclRead(DateTimeOffset T, double Depth, double A, double B);
public sealed record ExIclGeo(DateTimeOffset T, double Qx, double Qy);
public sealed record ExIclRow(DateTimeOffset T, double Depth, double QA, double QB, double? CorrA, double? CorrB, double FinalA, double FinalB);
public sealed record ExIclTop(DateTimeOffset T, double TopA, double TopB, double? GeoA, double? GeoB, double? OmegaA, double? OmegaB);
public sealed record ExIclResult(IReadOnlyList<ExIclRow> Rows, IReadOnlyList<ExIclTop> Top, double DepthTop, double DepthBottom, IReadOnlyList<(DateTimeOffset T, double Mean, double Sd)> Checksum, IReadOnlyList<string> Notes);

public static class ExIncl
{
    /// <summary>Độ lệch một đoạn từ số đọc hai chiều (3.28)–(3.31): d = L·(A₀ − A₁₈₀)/(2·IC) (mm, L m) – IC: hằng số đầu đo (số đọc = IC·sinθ).</summary>
    public static double Segment(double a0, double a180, double intervalM, double ic) => intervalM * 1000 * (a0 - a180) / (2 * ic);

    /// <summary>
    /// reads: độ lệch đoạn (mm) theo trục A, B tại từng độ sâu (đã quy từ số đọc thô, hoặc nhập thẳng chuyển dịch tích lũy nếu cumulativeGiven).
    /// Tích lũy từ đáy (3.32): D(d) = Σ_{d' ≥ d} d_i; chuyển dịch q(d) = D_i(d) − D_1(d).
    /// Miệng ống đo trắc địa q_X, q_Y (mm) → hệ Inclinometer với α = góc từ trục X_TĐ tới trục A (3.33): q_A = q_X·cosα + q_Y·sinα, q_B = −q_X·sinα + q_Y·cosα.
    /// ω = q_ICL(miệng) − q_TĐ-ICL (3.34). Đáy ổn định: q' = q − (H_i/H)·ω (3.35), H_i = D_đáy − d, H = D_đáy − D_miệng. Đáy không ổn định: q' = q − ω (≡ (3.36)).
    /// </summary>
    /// <param name="displacementGiven">true: A, B là chuyển dịch đã tính so với kỳ gốc (mm, như bảng xuất của phần mềm hãng) – chấp nhận một kỳ; false: A, B là độ lệch từng đoạn (mm), kỳ sớm nhất là kỳ gốc.</param>
    /// <param name="geo">Chuyển dịch tâm miệng ống đo bằng trắc địa so với kỳ gốc (mm, hệ trắc địa).</param>
    public static ExIclResult Compute(IReadOnlyList<ExIclRead> reads, IReadOnlyList<ExIclGeo> geo, double alphaDeg, bool bottomStable, bool displacementGiven,
        IReadOnlyList<(DateTimeOffset T, double Mean, double Sd)>? checksum = null)
    {
        var dates = reads.Select(r => r.T).Distinct().OrderBy(t => t).ToList();
        if (dates.Count < (displacementGiven ? 1 : 2)) throw new ToolException(Lx.T("Cần ít nhất 2 kỳ đo Inclinometer (kỳ gốc và một kỳ sau).", "At least 2 inclinometer epochs are needed (baseline and one later)."));
        var depths = reads.Select(r => r.Depth).Distinct().OrderBy(d => d).ToList();
        if (depths.Count < 2) throw new ToolException(Lx.T("Cần số đọc ở ít nhất 2 độ sâu.", "Readings at 2 depths at least are needed."));
        double dTop = depths[0], dBot = depths[^1], hTot = dBot - dTop;
        var notes = new List<string>();
        Dictionary<double, (double A, double B)> Cum(DateTimeOffset t)
        {
            var seg = reads.Where(r => r.T == t).GroupBy(r => r.Depth).ToDictionary(g => g.Key, g => (g.Last().A, g.Last().B));
            if (seg.Count != depths.Count) throw new ToolException(Lx.T($"Kỳ {t:dd/MM/yyyy} có {seg.Count} độ sâu, toàn bộ số liệu có {depths.Count} – các kỳ phải đọc cùng các độ sâu.", $"Epoch {t:yyyy-MM-dd} has {seg.Count} depths but the data set has {depths.Count} – all epochs must read the same depths."));
            if (displacementGiven) return seg;
            var o = new Dictionary<double, (double, double)>(); double sa = 0, sb = 0;
            foreach (var d in depths.OrderByDescending(x => x)) { sa += seg[d].A; sb += seg[d].B; o[d] = (sa, sb); }
            return o;
        }
        var c1 = displacementGiven ? depths.ToDictionary(d => d, _ => (A: 0.0, B: 0.0)) : Cum(dates[0]);
        double ca = Math.Cos(ExStat.Rad(alphaDeg)), sa_ = Math.Sin(ExStat.Rad(alphaDeg));
        var rows = new List<ExIclRow>(); var tops = new List<ExIclTop>();
        foreach (var t in dates)
        {
            var ci = Cum(t);
            var gi = geo.Where(g => g.T == t).Select(g => (ExIclGeo?)g).FirstOrDefault();
            double topA = ci[dTop].A - c1[dTop].A, topB = ci[dTop].B - c1[dTop].B;
            double? gA = null, gB = null, wA = null, wB = null;
            if (gi is { } gg && (displacementGiven || t != dates[0]))
            {
                gA = gg.Qx * ca + gg.Qy * sa_; gB = -gg.Qx * sa_ + gg.Qy * ca; wA = topA - gA; wB = topB - gB;
            }
            tops.Add(new ExIclTop(t, topA, topB, gA, gB, wA, wB));
            foreach (var d in depths)
            {
                double qa = ci[d].A - c1[d].A, qb = ci[d].B - c1[d].B;
                double? kA = null, kB = null;
                if (wA is { } oa && wB is { } ob)
                {
                    var ratio = bottomStable ? (hTot > 0 ? (dBot - d) / hTot : 1) : 1;
                    kA = -ratio * oa; kB = -ratio * ob;
                }
                rows.Add(new ExIclRow(t, d, qa, qb, kA, kB, qa + (kA ?? 0), qb + (kB ?? 0)));
            }
        }
        if (geo.Count == 0) notes.Add(Lx.T("Không có chuyển dịch miệng ống đo bằng trắc địa: kết quả là chuyển dịch Inclinometer so với đáy ống (chưa hiệu chỉnh).", "No geodetic top displacement: results are inclinometer displacements relative to the casing bottom (uncorrected)."));
        return new ExIclResult(rows, tops, dTop, dBot, checksum ?? [], notes);
    }
}

// ================================================================ 4. Chuyển dịch ngang tường vây (§3.2.7, §3.2.8, §4.2.2, §4.2.3)
public sealed record ExWallPt(string Code, double X, double Y, double Qx, double Qy, double? Mqx, double? Mqy, double? NormalAzDeg, bool InModel);
public sealed record ExWallLocal(string Code, double Q, double AzDeg, double? QNormal, double? QTangent);
public sealed record ExHelmert(double Ax, double Ay, double AlphaRad, double DeltaM, double X0, double Y0, ExFit Fit, ExFTest? Test);
public sealed record ExStationObs(string Point, string Station, double Xs, double Ys, double X, double Y, double MsMm, double MbSec);
public sealed record ExFused(string Point, int Count, double X, double Y, double Mx, double My, double? Mu, IReadOnlyList<(string Station, double Vx, double Vy)> Residuals);

public static class ExWall
{
    /// <summary>Tham số cục bộ (3.8)–(3.13): Q = √(q_X² + q_Y²), phương vị; theo pháp tuyến tường φ: q_φ = q_X·cosφ + q_Y·sinφ, q_T = q_X·sinφ − q_Y·cosφ.</summary>
    public static ExWallLocal Local(ExWallPt p)
    {
        double? qn = null, qt = null;
        if (p.NormalAzDeg is { } f) { var r = ExStat.Rad(f); qn = p.Qx * Math.Cos(r) + p.Qy * Math.Sin(r); qt = p.Qx * Math.Sin(r) - p.Qy * Math.Cos(r); }
        return new ExWallLocal(p.Code, Math.Sqrt(p.Qx * p.Qx + p.Qy * p.Qy), ExStat.Azimuth(p.Qx, p.Qy), qn, qt);
    }

    /// <summary>
    /// Mô hình chuyển dịch chung trong mặt phẳng ngang (4.13)–(4.23): q_X = a_X − Ȳ·α + X̄·δm, q_Y = a_Y + X̄·α + Ȳ·δm (X̄, Ȳ quy về trọng tâm, m; q mm ⇒ α, δm theo 10⁻³).
    /// m_MH = √([v²]/(2n − 4)) (4.21); kiểm định F với bậc tự do (2n − 4, 2n).
    /// </summary>
    public static ExHelmert Helmert(IReadOnlyList<ExWallPt> pts)
    {
        var m = pts.Where(p => p.InModel).ToList();
        if (m.Count < 2) throw new ToolException(Lx.T("Mô hình mặt phẳng ngang cần ít nhất 2 điểm (4 tham số); nên ≥ 3 điểm để có độ dư.", "The horizontal-plane model needs at least 2 points (4 parameters); ≥ 3 points give redundancy."));
        double x0 = m.Average(p => p.X), y0 = m.Average(p => p.Y);
        var rows = new List<double[]>(); var l = new List<double>();
        foreach (var p in m) { double xc = p.X - x0, yc = p.Y - y0; rows.Add([1, 0, -yc, xc]); l.Add(p.Qx); rows.Add([0, 1, xc, yc]); l.Add(p.Qy); }
        var fit = ExStat.Fit(rows, l);
        var sig = m.All(p => p.Mqx is > 0 && p.Mqy is > 0) ? m.SelectMany(p => new[] { p.Mqx!.Value, p.Mqy!.Value }).ToList() : [];
        var test = ExStat.FTest(fit.MMh, 2 * m.Count - 4, sig);
        return new ExHelmert(fit.Coef[0], fit.Coef[1], fit.Coef[2] * 1e-3, fit.Coef[3] * 1e-3, x0, y0, fit, test);
    }

    public static (double Qx, double Qy) HelmertAt(ExHelmert h, double x, double y)
    { double xc = x - h.X0, yc = y - h.Y0, a = h.AlphaRad * 1e3, dm = h.DeltaM * 1e3; return (h.Ax - yc * a + xc * dm, h.Ay + xc * a + yc * dm); }

    /// <summary>
    /// Hợp số liệu nhiều trạm toàn đạc tự động (3.14)–(3.22): mỗi trạm cho (x, y); S, α tính từ tọa độ trạm; K_xy = J·diag(m_S², (m_β/ρ)²)·Jᵀ (3.17)–(3.18),
    /// P = K⁻¹ (3.19); tọa độ hợp nhất x̂ = (ΣP)⁻¹·ΣP·x (bình phương tối thiểu (3.21)–(3.22)); sai số trung phương từ (ΣP)⁻¹ (mm), μ hậu nghiệm khi ≥ 2 trạm.
    /// </summary>
    public static IReadOnlyList<ExFused> Fuse(IReadOnlyList<ExStationObs> obs)
    {
        const double Rho = 206264.806;
        var outp = new List<ExFused>();
        foreach (var g in obs.GroupBy(o => o.Point.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            double p11 = 0, p12 = 0, p22 = 0, b1 = 0, b2 = 0; var mats = new List<(ExStationObs O, double A, double B, double C)>();
            foreach (var o in g)
            {
                double dx = o.X - o.Xs, dy = o.Y - o.Ys, s = Math.Sqrt(dx * dx + dy * dy);
                if (!(s > 0)) throw new ToolException(Lx.T($"Điểm {g.Key}: trùng tọa độ trạm {o.Station}.", $"Point {g.Key}: coincides with station {o.Station}."));
                if (!(o.MsMm > 0) || !(o.MbSec > 0)) throw new ToolException(Lx.T($"Điểm {g.Key}, trạm {o.Station}: sai số đo cạnh m_S và đo góc m_β phải dương.", $"Point {g.Key}, station {o.Station}: distance and angle errors m_S, m_β must be positive."));
                double ca = dx / s, sa = dy / s, ms = o.MsMm, mb = o.MbSec / Rho * s * 1000; // mm
                double k11 = ca * ca * ms * ms + sa * sa * mb * mb, k12 = ca * sa * (ms * ms - mb * mb), k22 = sa * sa * ms * ms + ca * ca * mb * mb;
                var det = k11 * k22 - k12 * k12; double q11 = k22 / det, q12 = -k12 / det, q22 = k11 / det;
                p11 += q11; p12 += q12; p22 += q22; b1 += q11 * o.X + q12 * o.Y; b2 += q12 * o.X + q22 * o.Y;
                mats.Add((o, q11, q12, q22));
            }
            var dP = p11 * p22 - p12 * p12; double c11 = p22 / dP, c12 = -p12 / dP, c22 = p11 / dP;
            double xh = c11 * b1 + c12 * b2, yh = c12 * b1 + c22 * b2;
            var res = mats.Select(m => (m.O.Station, (xh - m.O.X) * 1000, (yh - m.O.Y) * 1000)).ToList();
            double? mu = null;
            if (mats.Count >= 2)
            {
                double omega = 0;
                foreach (var m in mats) { double vx = (xh - m.O.X) * 1000, vy = (yh - m.O.Y) * 1000; omega += m.A * vx * vx + 2 * m.B * vx * vy + m.C * vy * vy; }
                mu = Math.Sqrt(omega / (2 * mats.Count - 2));
            }
            outp.Add(new ExFused(g.Key, mats.Count, xh, yh, Math.Sqrt(c11), Math.Sqrt(c22), mu, res));
        }
        return outp;
    }
}

// ================================================================ 5. Mô hình biến dạng: không gian, thời gian, tương quan (§4.2–4.4)
public sealed record ExSpPt(string Code, double X, double Y, double S, double? Ms, bool InModel);
public sealed record ExSpaceModel(string Kind, ExFit Fit, ExFTest? Test, double? TiltRad, double? DirDeg, double CentroidX, double CentroidY, double ValueAtCentroid);
public sealed record ExPolyRow(int Degree, ExFit Fit, ExFTest? Test);
public sealed record ExExpFit(double Stp, double Alpha, double MMh, ExFTest? Test);
public sealed record ExCorr(int N, double R, double? SigmaR, double? Z, double? SigmaZ, bool Established, double A, double B, string Strength);

public static class ExModel
{
    /// <summary>Hàng thiết kế: PLANE S = a·x + b·y + c (4.2); LINE S = a·x + b (4.10)/(4.24); PARABOLA S = a₀ + a₁x + a₂y + a₃x² + a₄xy + a₅y² (4.11); VPLANE q = a·X + b·H + c (4.25).</summary>
    public static double[] Row(string kind, double x, double y) => kind switch
    {
        "LINE" => [x, 1],
        "PARABOLA" => [1, x, y, x * x, x * y, y * y],
        _ => [x, y, 1],
    };
    public static int Params(string kind) => kind switch { "LINE" => 2, "PARABOLA" => 6, _ => 3 };

    /// <summary>Mô hình không gian + m_MH (4.6) + F (4.30); mặt phẳng: góc nghiêng lớn nhất θ = atan(√(a² + b²)·10⁻³) (S mm, x y m) và phương vị dốc xuống của S (4.8)–(4.9).</summary>
    public static ExSpaceModel Space(IReadOnlyList<ExSpPt> pts, string kind)
    {
        var m = pts.Where(p => p.InModel).ToList(); var k = Params(kind);
        if (m.Count < k) throw new ToolException(Lx.T($"Mô hình cần ít nhất {k} điểm tham gia, mới có {m.Count}.", $"The model needs at least {k} participating points, got {m.Count}."));
        var fit = ExStat.Fit([.. m.Select(p => Row(kind, p.X, p.Y))], [.. m.Select(p => p.S)]);
        var test = m.All(p => p.Ms is > 0) ? ExStat.FTest(fit.MMh, m.Count - k, [.. m.Select(p => p.Ms!.Value)]) : null;
        double cx = m.Average(p => p.X), cy = m.Average(p => p.Y);
        double? tilt = null, dir = null;
        if (kind is "PLANE" or "VPLANE") { var g = Math.Sqrt(fit.Coef[0] * fit.Coef[0] + fit.Coef[1] * fit.Coef[1]); tilt = Math.Atan(g * 1e-3); dir = g > 0 ? ExStat.Azimuth(-fit.Coef[0], -fit.Coef[1]) : null; }
        else if (kind == "LINE") tilt = Math.Atan(fit.Coef[0] * 1e-3);
        return new ExSpaceModel(kind, fit, test, tilt, dir, cx, cy, fit.At(Row(kind, cx, cy)).Value);
    }

    /// <summary>Đa thức theo thời gian (4.42): bậc 0 … maxDeg; m_MH (4.38), F = m_MH²/m₀² với bậc tự do (n − k, n) (4.40).</summary>
    public static IReadOnlyList<ExPolyRow> Polynomials(IReadOnlyList<double> t, IReadOnlyList<double> s, IReadOnlyList<double>? ms, int maxDeg)
    {
        var o = new List<ExPolyRow>();
        for (var d = 0; d <= maxDeg && d + 1 < t.Count; d++)
        {
            var fit = ExStat.Fit([.. t.Select(x => Enumerable.Range(0, d + 1).Select(j => Math.Pow(x, j)).ToArray())], s);
            o.Add(new ExPolyRow(d, fit, ms is { Count: > 0 } ? ExStat.FTest(fit.MMh, t.Count - (d + 1), ms) : null));
        }
        if (o.Count == 0) throw new ToolException(Lx.T("Cần ít nhất 2 chu kỳ để lập mô hình đa thức.", "At least 2 epochs are needed for a polynomial model."));
        return o;
    }

    /// <summary>Chọn bậc: "đa thức có số bậc nhỏ nhất mà sai số mô hình tương đương sai số đo" ⇒ bậc nhỏ nhất qua kiểm định F; không có sai số đo ⇒ bậc nhỏ nhất mà m_MH không giảm quá 10 % khi tăng bậc.</summary>
    public static int ChooseDegree(IReadOnlyList<ExPolyRow> rows)
    {
        var pass = rows.FirstOrDefault(r => r.Test is { Pass: true });
        if (pass is not null) return pass.Degree;
        for (var i = 0; i + 1 < rows.Count; i++) if (double.IsFinite(rows[i].Fit.MMh) && rows[i + 1].Fit.MMh > 0.9 * rows[i].Fit.MMh) return rows[i].Degree;
        return rows[^1].Degree;
    }

    public static double[] PolyRow(double t, int deg) => [.. Enumerable.Range(0, deg + 1).Select(j => Math.Pow(t, j))];

    /// <summary>Hàm mũ (4.41): S(t) = S_tp·(1 − e^(−α·t)) – t tính từ chu kỳ đầu (S = 0); α dò lưới log, S_tp bình phương tối thiểu.</summary>
    public static ExExpFit? Exponential(IReadOnlyList<double> t, IReadOnlyList<double> s, IReadOnlyList<double>? ms)
    {
        if (t.Count < 3 || t.Max() <= 0) return null;
        double best = double.PositiveInfinity, bA = double.NaN, bS = double.NaN; var span = t.Max();
        for (var i = 0; i <= 400; i++)
        {
            var a = Math.Pow(10, -3 + 5.0 * i / 400) / span;
            double num = 0, den = 0;
            for (var j = 0; j < t.Count; j++) { var f = 1 - Math.Exp(-a * t[j]); num += f * s[j]; den += f * f; }
            if (den <= 0) continue;
            var stp = num / den; double vv = 0;
            for (var j = 0; j < t.Count; j++) { var r = stp * (1 - Math.Exp(-a * t[j])) - s[j]; vv += r * r; }
            if (vv < best) { best = vv; bA = a; bS = stp; }
        }
        if (!double.IsFinite(bA)) return null;
        var mmh = t.Count > 2 ? Math.Sqrt(best / (t.Count - 2)) : double.NaN;
        return new ExExpFit(bS, bA, mmh, ms is { Count: > 0 } ? ExStat.FTest(mmh, t.Count - 2, ms) : null);
    }

    /// <summary>
    /// Tương quan tuyến tính đơn (4.43)–(4.53): r_XY; n ≥ 50: σ_r = (1 − r²)/√n, thiết lập nếu |r| ≥ 3σ_r; n &lt; 50: Z = ½·ln((1 + r)/(1 − r)), σ_Z = 1/√(n − 3), thiết lập nếu |Z| ≥ 3σ_Z.
    /// Hồi quy Y = a·X + b; mức độ: |r| &lt; 0,3 yếu, 0,3–0,7 vừa, ≥ 0,7 mạnh.
    /// </summary>
    public static ExCorr Correlation(IReadOnlyList<double> x, IReadOnlyList<double> y)
    {
        var n = x.Count;
        if (n < 4) throw new ToolException(Lx.T("Phân tích tương quan cần ít nhất 4 cặp số liệu.", "Correlation analysis needs at least 4 pairs."));
        double mx = x.Average(), my = y.Average(), sxy = 0, sxx = 0, syy = 0;
        for (var i = 0; i < n; i++) { sxy += (x[i] - mx) * (y[i] - my); sxx += (x[i] - mx) * (x[i] - mx); syy += (y[i] - my) * (y[i] - my); }
        if (sxx <= 0 || syy <= 0) throw new ToolException(Lx.T("Một trong hai đại lượng không đổi – không tính được hệ số tương quan.", "One of the variables is constant – the correlation coefficient is undefined."));
        var r = sxy / Math.Sqrt(sxx * syy); var a = sxy / sxx; var b = my - a * mx;
        double? sr = null, z = null, sz = null; bool ok;
        if (n >= 50) { sr = (1 - r * r) / Math.Sqrt(n); ok = Math.Abs(r) >= 3 * sr.Value; }
        else { var rr = Math.Clamp(r, -0.999999999, 0.999999999); z = 0.5 * Math.Log((1 + rr) / (1 - rr)); sz = 1 / Math.Sqrt(n - 3); ok = Math.Abs(z.Value) >= 3 * sz.Value; }
        var ar = Math.Abs(r);
        return new ExCorr(n, r, sr, z, sz, ok, a, b, ar >= 0.7 ? "STRONG" : ar >= 0.3 ? "MODERATE" : "WEAK");
    }
}

// ================================================================ 6. Hư hại công trình lân cận (§4.5: Cording et al. 2001, Burland 1995, Boone 1996 – Bảng 4.1)
public sealed record ExSpan(string Name, double L, double? H, double Av, double Bv, double? Al, double? Bl, double? Cl, double? Dl, double? CrackMm);
public sealed record ExSpanResult(string Name, double Slope, double? Tilt, double? Beta, double? EpsTop, double? EpsFoot, double DeltaMm, int ClassBeta, int ClassDelta, int? ClassCrack, int Class);

public static class ExDamage
{
    /// <summary>
    /// Độ dốc S = (A_v − B_v)/L (4.54); độ nghiêng T = [(C_l − A_l) + (D_l − B_l)]/(2H) (4.55 – cặp đỉnh/chân cùng cột theo Cording; thiếu một cột thì dùng cột còn lại);
    /// biến dạng góc β = S − T (4.56); biến dạng ngang ε_lat(T) = (C_l − D_l)/L (4.57), ε_lat(F) = (A_l − B_l)/L (4.58). L, H m; chuyển dịch mm ⇒ tỉ số không thứ nguyên.
    /// Cấp hư hại Boone (Bảng 4.1) theo |β| (khi không có T dùng Δ/L – Burland (4.59)), theo lún lệch |Δ| và bề rộng vết nứt; cấp chung = cấp lớn nhất.
    /// </summary>
    public static ExSpanResult Assess(ExSpan s)
    {
        if (!(s.L > 0)) throw new ToolException(Lx.T($"Nhịp {s.Name}: chiều dài L phải dương.", $"Span {s.Name}: length L must be positive."));
        double k = 1.0 / (s.L * 1000);
        var slope = (s.Av - s.Bv) * k;
        double? tilt = null;
        if (s.H is > 0)
        {
            var parts = new List<double>();
            if (s.Cl is { } c && s.Al is { } a) parts.Add(c - a);
            if (s.Dl is { } d && s.Bl is { } b) parts.Add(d - b);
            if (parts.Count > 0) tilt = parts.Average() / (s.H.Value * 1000);
        }
        double? beta = tilt is { } t ? slope - t : null;
        double? et = s.Cl is { } c2 && s.Dl is { } d2 ? (c2 - d2) * k : null, ef = s.Al is { } a2 && s.Bl is { } b2 ? (a2 - b2) * k : null;
        var delta = Math.Abs(s.Av - s.Bv);
        var cb = ClassBeta(Math.Abs(beta ?? slope)); var cd = ClassDelta(delta / 10); int? cc = s.CrackMm is { } w ? ClassCrack(w) : null;
        return new ExSpanResult(s.Name, slope, tilt, beta, et, ef, delta, cb, cd, cc, Math.Max(Math.Max(cb, cd), cc ?? 0));
    }

    public static int ClassBeta(double b) => b < 1.0 / 300 ? 0 : b < 1.0 / 240 ? 1 : b < 1.0 / 175 ? 2 : b < 1.0 / 120 ? 3 : b < 1.0 / 70 ? 4 : 5;
    public static int ClassDelta(double cm) => cm < 3 ? 0 : cm < 4 ? 1 : cm < 5 ? 2 : cm < 8 ? 3 : cm < 13 ? 4 : 5;
    public static int ClassCrack(double mm) => mm <= 0.1 ? 0 : mm <= 1 ? 1 : mm <= 5 ? 2 : mm <= 15 ? 3 : mm <= 25 ? 4 : 5;
}
