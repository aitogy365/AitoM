namespace AitoMonitoring.Domain.Tools;

/// <summary>Trị đo tọa độ một điểm trên vỏ bồn/tháp (máy toàn đạc không gương, quét 3D…). Ring: tên vòng (trống cho mọi điểm = tự gộp vòng theo Z).
/// X, Y, Z (m) – mặc định hệ trắc địa Việt Nam: X hướng Bắc, Y hướng Đông (đổi bằng <see cref="TkTiltOptions.XNorth"/>).</summary>
public sealed record TkCoord(string? Ring, string Point, double X, double Y, double Z);

/// <summary>
/// HeightM: chiều cao thân bồn/tháp để quy đỉnh lệch (trống = Z cao nhất − Z chân); DiameterM: đường kính danh định (trống = đường kính khớp trung bình);
/// BaseZ: cao độ chân thân (trống = Z thấp nhất); Criterion: API653 (H/100 ≤ 5 in) · API650 (H/200) · CUSTOM (H/CustomN);
/// Method: phương pháp khớp vòng tròn dùng cho kết quả chính – KASA · PRATT · TAUBIN · HYPER · LSQ (bình phương nhỏ nhất hình học) · ROBUST (Tukey);
/// XNorth: true – X Bắc, Y Đông (VN-2000); false – X Đông, Y Bắc (E, N).
/// </summary>
public sealed record TkTiltOptions(double? HeightM = null, double? DiameterM = null, double? BaseZ = null, string Criterion = "API653", double? CustomN = null,
    string Method = "LSQ", bool XNorth = true);

/// <summary>Kết quả một phương pháp khớp vòng tròn. Tọa độ tâm theo hệ người dùng; RmsMm – trung phương khoảng cách hình học |ρᵢ − R|;
/// DCenterMm – tâm lệch so với bình phương nhỏ nhất hình học; σ chỉ có ở LSQ / ROBUST (từ ma trận Qxx).</summary>
public sealed record TkCircle(string Method, double XcM, double YcM, double RM, double RmsMm, double DCenterMm, double DRMm, double? SigmaXcMm, double? SigmaYcMm, double? SigmaRMm);

/// <summary>
/// Một điểm đo: AzDeg – phương vị điểm nhìn từ tâm vòng (0° Bắc, theo chiều kim đồng hồ); DevMm = ρᵢ − R so với vòng tròn khớp (+ lồi ra ngoài, − lõm vào trong);
/// DevNomMm – so với bán kính danh định; LocalMm – phần còn lại sau khi loại ô-van (lồi/lõm cục bộ); StdRes – phần dư chuẩn hóa của bình phương nhỏ nhất hình học;
/// Weight – trọng số Tukey (0 = điểm bị loại khi khớp bền vững); Flag – |StdRes| &gt; 2,5 hoặc Weight = 0.
/// </summary>
public sealed record TkCoordPt(string Point, double X, double Y, double Z, double AzDeg, double RadiusM, double DevMm, double? DevNomMm, double? LocalMm, double? StdRes,
    double? Weight, bool Flag, double TolMm, bool Ok);

/// <summary>
/// Vòng tròn nội suy tại một cao độ: tâm (XcM, YcM), bán kính RM theo phương pháp chính; σ từ bình phương nhỏ nhất; DxMm/DyMm/OffMm/OffDirDeg – tâm lệch so với tâm vòng chân;
/// LineResMm – tâm lệch khỏi trục thẳng khớp (độ cong trục); OvalMm = D_max − D_min (≥ 5 điểm) ở phương vị OvalAxisDeg; MaxOutMm/MaxInMm – lồi/lõm lớn nhất so với vòng tròn khớp.
/// </summary>
public sealed record TkRing(int Index, string Name, int N, double ZM, double HM, double XcM, double YcM, double RM, double DM, double? SigmaXcMm, double? SigmaYcMm, double? SigmaRMm,
    double? MuMm, int Dof, double DxMm, double DyMm, double OffMm, double OffDirDeg, double? LineResMm, double? OvalMm, double? OvalAxisDeg, bool? OvalSignificant,
    double MaxOutMm, double MaxInMm, double? MaxLocalMm, double TolMm, bool Ok, int Flagged, int Outliers, double MaxGapDeg, double ZSpreadM,
    IReadOnlyList<TkCircle> Methods, IReadOnlyList<TkCoordPt> Points);

/// <summary>Độ nghiêng trục: Ratio (tỉ số, ± σ), DirDeg – phương vị hướng ngả, TopOffsetMm = Ratio·H; TxMmPerM/TyMmPerM – thành phần theo X, Y (mm/m);
/// Significant – kiểm định χ² (95 %) độ nghiêng khác 0; Method: RINGS (tâm các vòng – bình phương nhỏ nhất có trọng số) · JOINT (bình sai đồng thời mọi điểm, trục thẳng chung + bán kính từng vòng) · TOP_BOTTOM.</summary>
public sealed record TkAxisFit(string Method, int N, double Ratio, double? SigmaRatio, double DirDeg, double? SigmaDirDeg, double TopOffsetMm, double? SigmaTopMm,
    bool? Significant, double? MuMm, double TxMmPerM, double TyMmPerM, bool Ok);

public sealed record TkTiltResult(string Method, string Criterion, bool XNorth, double HeightM, double BaseZ, double? RnomM, double DMeanM, double TolMm, double LimitMm,
    IReadOnlyList<TkRing> Rings, TkAxisFit? Axis, IReadOnlyList<TkAxisFit> AxisMethods, double? MaxLineResMm, double MaxOutMm, double MaxInMm, double? MaxOvalMm,
    int RingOver, int Flagged, int MinPoints, int Points, string Verdict, IReadOnlyList<string> Conclusions, IReadOnlyList<string> Warnings);

/// <summary>Kết quả API 653 (04/12/2026 – 2 thẻ): Settle – lún đáy bồn bằng đường cosin tối ưu; Tilt – độ nghiêng và lồi lõm từ tọa độ các vòng.</summary>
public sealed record TkOut(TkResult? Settle, TkTiltResult? Tilt);

/// <summary>
/// Thẻ 2 – độ nghiêng và độ lồi lõm thân bồn/tháp từ trị đo tọa độ theo các vòng (chủ dự án 04/12/2026).
/// Mỗi vòng: ước lượng vòng tròn tối ưu bằng các phương pháp đại số Kåsa, Pratt, Taubin, Hyper (Al-Sharadqah &amp; Chernov 2009 – không chệch bậc hai),
/// bình phương nhỏ nhất hình học (Levenberg–Marquardt, khoảng cách trực giao, có sai số từ Qxx) và bình phương nhỏ nhất bền vững (IRLS trọng số Tukey, thang MAD);
/// trục: đường thẳng qua tâm các vòng (bình phương nhỏ nhất có trọng số 1/σ²) đối chiếu bình sai đồng thời mọi điểm (trục thẳng chung + bán kính từng vòng) và tâm đỉnh – chân;
/// lồi lõm: độ lệch hướng kính từng điểm so với vòng tròn khớp, tách ô-van (điều hòa bậc 2) và lồi/lõm cục bộ; dung sai bán kính API 650 7.5.3 / API 653 10.5.3.
/// </summary>
public static class TankTilt
{
    public static readonly string[] Methods = ["KASA", "PRATT", "TAUBIN", "HYPER", "LSQ", "ROBUST"];
    /// <summary>Gộp vòng theo Z khi không đặt tên vòng: điểm cách điểm thấp nhất của nhóm ≤ 0,3 m cùng một vòng.</summary>
    public const double BandM = 0.3;
    public const double FlagStdRes = 2.5, TukeyC = 4.685;
    /// <summary>Cao độ ≤ 0,5 m trên chân thân coi là "1 ft trên mối hàn chân" – dung sai bán kính theo bảng; cao hơn dùng 3 lần (API 653 10.5.3).</summary>
    public const double BaseLevelM = 0.5;

    public static string MethodName(string m) => m switch
    {
        "KASA" => "Kåsa",
        "PRATT" => "Pratt",
        "TAUBIN" => "Taubin",
        "HYPER" => "Hyper",
        "LSQ" => Lx.T("Bình phương nhỏ nhất hình học", "Geometric least squares"),
        "ROBUST" => Lx.T("Bình phương nhỏ nhất bền vững (Tukey)", "Robust least squares (Tukey)"),
        "RINGS" => Lx.T("Tâm các vòng – bình phương nhỏ nhất có trọng số", "Ring centres – weighted least squares"),
        "JOINT" => Lx.T("Bình sai đồng thời mọi điểm (trục thẳng chung)", "Joint adjustment of all points (common straight axis)"),
        "TOP_BOTTOM" => Lx.T("Tâm vòng đỉnh – tâm vòng chân", "Top ring centre – bottom ring centre"),
        _ => m,
    };

    public static TkTiltResult Evaluate(IReadOnlyList<TkCoord> input, TkTiltOptions o)
    {
        if (input.Count == 0) throw new ToolException(Lx.T("Chưa có trị đo tọa độ.", "No coordinate data entered."));
        foreach (var p in input)
            if (!double.IsFinite(p.X) || !double.IsFinite(p.Y) || !double.IsFinite(p.Z))
                throw new ToolException(Lx.T($"Điểm {p.Point}: tọa độ không hợp lệ.", $"Point {p.Point}: invalid coordinates."));
        var method = Methods.Contains((o.Method ?? "").ToUpperInvariant()) ? o.Method!.ToUpperInvariant() : "LSQ";
        var crit = (o.Criterion ?? "API653").ToUpperInvariant() switch { "API650" => "API650", "CUSTOM" => "CUSTOM", _ => "API653" };
        if (crit == "CUSTOM" && !(o.CustomN > 0)) throw new ToolException(Lx.T("Tiêu chí tự nhập: nhập N > 0 (giới hạn H/N).", "Custom criterion: enter N > 0 (limit H/N)."));
        if (o.DiameterM is { } dn && !(dn > 0)) throw new ToolException(Lx.T("Đường kính danh định phải dương.", "The nominal diameter must be positive."));
        if (o.HeightM is { } hh && !(hh > 0)) throw new ToolException(Lx.T("Chiều cao thân phải dương.", "The shell height must be positive."));

        var warn = new List<string>(); var concl = new List<string>();
        // gốc cục bộ: tọa độ VN-2000 cỡ 10⁶ m – trừ trọng tâm trước khi tính (ổn định số)
        double x0 = input.Average(p => p.X), y0 = input.Average(p => p.Y);
        var baseZ = o.BaseZ ?? input.Min(p => p.Z);

        // ---- gộp vòng
        var named = input.Count(p => !string.IsNullOrWhiteSpace(p.Ring));
        if (named > 0 && named < input.Count)
            throw new ToolException(Lx.T("Cột Vòng: nhập tên vòng cho mọi điểm hoặc để trống tất cả (tự gộp vòng theo cao độ Z).",
                "Ring column: name the ring of every point or leave all empty (rings grouped by Z automatically)."));
        var groups = new List<(string Name, List<TkCoord> Pts)>();
        if (named > 0)
            foreach (var g in input.GroupBy(p => p.Ring!.Trim(), StringComparer.OrdinalIgnoreCase)) groups.Add((g.Key, [.. g]));
        else
            foreach (var p in input.OrderBy(p => p.Z))
                if (groups.Count > 0 && p.Z - groups[^1].Pts[0].Z <= BandM + 1e-9) groups[^1].Pts.Add(p); else groups.Add(("", [p]));
        groups = [.. groups.OrderBy(g => g.Pts.Average(p => p.Z))];
        for (var i = 0; i < groups.Count; i++) if (groups[i].Name == "") groups[i] = ($"V{i + 1}", groups[i].Pts);

        // ---- khớp từng vòng (tọa độ cục bộ)
        var fits = new List<RingFit>();
        foreach (var (name, pts) in groups)
        {
            var dup = pts.GroupBy(p => (p.Point ?? "").Trim(), StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Key != "" && g.Count() > 1);
            if (dup is not null) throw new ToolException(Lx.T($"Vòng {name}: trùng tên điểm {dup.Key}.", $"Ring {name}: duplicate point name {dup.Key}."));
            if (pts.Count < 3) { warn.Add(Lx.T($"Vòng {name}: chỉ có {pts.Count} điểm – cần ít nhất 3 điểm để xác định vòng tròn (bỏ qua).", $"Ring {name}: only {pts.Count} point(s) – at least 3 are needed (skipped).")); continue; }
            double[] x = [.. pts.Select(p => p.X - x0)], y = [.. pts.Select(p => p.Y - y0)];
            var f = FitRing(name, pts, x, y);
            if (f is null) { warn.Add(Lx.T($"Vòng {name}: các điểm gần thẳng hàng – không xác định được vòng tròn (bỏ qua).", $"Ring {name}: points nearly collinear – no circle (skipped).")); continue; }
            var az = pts.Select((p, i) => Az(x[i] - f.Lsq.Xc, y[i] - f.Lsq.Yc, o.XNorth)).OrderBy(a => a).ToList();
            var gap = az.Select((a, i) => i == 0 ? a + 360 - az[^1] : a - az[i - 1]).Max();
            if (gap > 240) { warn.Add(Lx.T($"Vòng {name}: các điểm dồn một phía (khoảng trống {gap:0}°) – tâm không xác định tin cậy (bỏ qua).", $"Ring {name}: points on one side only (gap {gap:0}°) – centre not reliable (skipped).")); continue; }
            f.MaxGap = gap;
            fits.Add(f);
        }
        if (fits.Count == 0) throw new ToolException(Lx.T("Không có vòng nào đủ điều kiện khớp vòng tròn (mỗi vòng ≥ 3 điểm trải quanh chu vi).", "No ring can be fitted (each ring needs ≥ 3 points spread around the circumference)."));

        var height = o.HeightM ?? Math.Max(input.Max(p => p.Z) - baseZ, 1e-6);
        var rnom = o.DiameterM / 2;
        var dMean = 2 * fits.Average(f => f.Get(method).R);
        var tol = Tank653.RadiusTolMm(o.DiameterM ?? dMean);
        var limit = crit switch { "API650" => height / 200 * 1000, "CUSTOM" => height / o.CustomN!.Value * 1000, _ => Math.Min(height / 100 * 1000, 5 * Tank653.In * 1000) };
        var minPts = Tank653.MinStations(o.DiameterM ?? dMean);

        // ---- trục: tâm các vòng (phương pháp chính)
        var axes = new List<TkAxisFit>();
        TkAxisFit? axis = null; double[]? lineRes = null;
        var span = fits.Max(f => f.Z) - fits.Min(f => f.Z);
        if (fits.Count >= 2 && span > 0.5)
        {
            (axis, lineRes) = RingsAxis(fits, method, baseZ, height, limit, o.XNorth);
            axes.Add(axis);
            if (Joint(fits, method, baseZ, height, limit, o.XNorth) is { } j) axes.Add(j);
            var bot = fits.MinBy(f => f.Z)!; var top = fits.MaxBy(f => f.Z)!;
            var cb = bot.Get(method); var ct = top.Get(method); var dz = top.Z - bot.Z;
            double tx = (ct.Xc - cb.Xc) / dz * 1000, ty = (ct.Yc - cb.Yc) / dz * 1000, t = Math.Sqrt(tx * tx + ty * ty);
            axes.Add(new TkAxisFit("TOP_BOTTOM", 2, t / 1000, null, Az(tx, ty, o.XNorth), null, t / 1000 * height * 1000, null, null, null, tx, ty, t / 1000 * height * 1000 <= limit + 1e-9));
        }
        else warn.Add(Lx.T("Chưa tính được độ nghiêng trục: cần ít nhất 2 vòng có cao độ cách nhau > 0,5 m.", "Axis tilt not computed: at least 2 rings more than 0.5 m apart in height are needed."));

        // ---- vòng: lồi lõm, ô-van, đánh giá
        var b0 = fits.MinBy(f => f.Z)!.Get(method);
        var rings = new List<TkRing>();
        for (var k = 0; k < fits.Count; k++)
        {
            var f = fits[k]; var c = f.Get(method);
            var h = f.Z - baseZ;
            var tl = h <= BaseLevelM + 1e-9 ? tol : 3 * tol;
            var n = f.X.Length;
            var dev = new double[n]; var az = new double[n];
            for (var i = 0; i < n; i++) { dev[i] = Math.Sqrt(Sq(f.X[i] - c.Xc) + Sq(f.Y[i] - c.Yc)) - c.R; az[i] = Az(f.X[i] - c.Xc, f.Y[i] - c.Yc, o.XNorth); }
            // ô-van: dev = a + p·cos2θ + q·sin2θ (θ theo phương vị)
            double? oval = null, ovAx = null; bool? ovSig = null; double[]? local = null;
            if (n >= 5)
            {
                var a = new double[n, 3];
                for (var i = 0; i < n; i++) { var t = az[i] * Math.PI / 180; a[i, 0] = 1; a[i, 1] = Math.Cos(2 * t); a[i, 2] = Math.Sin(2 * t); }
                try
                {
                    var ls = LinAlg.LeastSquares(a, dev);
                    double pp = ls.X[1], qq = ls.X[2], amp = Math.Sqrt(pp * pp + qq * qq);
                    oval = 4 * amp * 1000; ovAx = Tank653.Norm(0.5 * Math.Atan2(qq, pp) * 180 / Math.PI) % 180;
                    local = [.. Enumerable.Range(0, n).Select(i => dev[i] - (ls.X[0] + pp * a[i, 1] + qq * a[i, 2]))];
                    var mean = dev.Average();
                    double ssr = local.Sum(v => v * v), ss0 = dev.Sum(v => Sq(v - mean));
                    if (n > 3 && ssr > 1e-18) ovSig = (ss0 - ssr) / 2 / (ssr / (n - 3)) > ExStat.FCrit(0.05, 2, n - 3);
                    else if (n > 3) ovSig = amp > 1e-9;
                }
                catch (ToolException) { /* góc phân bố suy biến cho điều hòa bậc 2 */ }
            }
            var pts = new List<TkCoordPt>(); var flagged = 0; var outl = 0; var ok = true;
            for (var i = 0; i < n; i++)
            {
                double? devNom = rnom is { } rn ? (dev[i] + c.R - rn) * 1000 : null;
                var w = f.Robust?.W[i];
                var sr = f.StdRes?[i];
                var flag = (sr is { } s && Math.Abs(s) > FlagStdRes) || (w is { } ww && ww <= 0);
                if (flag) flagged++;
                if (w is { } w0 && w0 <= 0) outl++;
                var pOk = Math.Abs(dev[i] * 1000) <= tl + 1e-9 && (devNom is null || Math.Abs(devNom.Value) <= tl + 1e-9);
                if (!pOk) ok = false;
                var src = f.Src[i];
                pts.Add(new TkCoordPt(src.Point, src.X, src.Y, src.Z, az[i], dev[i] + c.R, dev[i] * 1000, devNom, local?[i] * 1000, sr, w, flag, tl, pOk));
            }
            double dx = (c.Xc - b0.Xc) * 1000, dy = (c.Yc - b0.Yc) * 1000;
            var methods = Methods.Where(m => f.Has(m)).Select(m =>
            {
                var e = f.Get(m);
                var rms = Math.Sqrt(Enumerable.Range(0, n).Average(i => Sq(Math.Sqrt(Sq(f.X[i] - e.Xc) + Sq(f.Y[i] - e.Yc)) - e.R))) * 1000;
                return new TkCircle(m, e.Xc + x0, e.Yc + y0, e.R, rms, Math.Sqrt(Sq(e.Xc - f.Lsq.Xc) + Sq(e.Yc - f.Lsq.Yc)) * 1000, (e.R - f.Lsq.R) * 1000, e.Sx * 1000, e.Sy * 1000, e.Sr * 1000);
            }).ToList();
            rings.Add(new TkRing(k + 1, f.Name, n, f.Z, h, c.Xc + x0, c.Yc + y0, c.R, 2 * c.R, c.Sx * 1000, c.Sy * 1000, c.Sr * 1000, f.Mu * 1000, n - 3,
                dx, dy, Math.Sqrt(dx * dx + dy * dy), Az(dx, dy, o.XNorth), lineRes?[k], oval, ovAx, ovSig, dev.Max() * 1000, dev.Min() * 1000,
                local?.Max(Math.Abs) * 1000, tl, ok, flagged, outl, f.MaxGap, f.Src.Max(p => p.Z) - f.Src.Min(p => p.Z), methods, pts));
        }

        var few = rings.Where(r => r.N < minPts).Select(r => r.Name).ToList();
        if (few.Count > 0)
            warn.Add(Lx.T($"Vòng {string.Join(", ", few)} có ít hơn {minPts} điểm (số trạm tối thiểu ISO 7507-2 Bảng 1, khoảng cách ≤ 32 ft) – nên đo dày hơn để thấy lồi/lõm cục bộ.",
                $"Ring(s) {string.Join(", ", few)} have fewer than {minPts} points (ISO 7507-2 Table 1 minimum, spacing ≤ 32 ft) – measure more points to capture local bulges/dents."));
        var tiltedRings = rings.Where(r => r.ZSpreadM > 0.5).Select(r => r.Name).ToList();
        if (tiltedRings.Count > 0)
            warn.Add(Lx.T($"Vòng {string.Join(", ", tiltedRings)}: cao độ các điểm chênh nhau > 0,5 m – nên đo mỗi vòng ở cùng một cao độ (bình sai đồng thời đã tính theo Z từng điểm).",
                $"Ring(s) {string.Join(", ", tiltedRings)}: point heights differ by > 0.5 m – measure each ring at one level (the joint adjustment uses each point's Z)."));

        // ---- kết luận
        var rt = (double v) => v > 1e-12 ? $"1/{1 / v:0}" : "0";
        if (axis is not null)
        {
            var pm = axis.SigmaTopMm is { } st ? $" ± {st:0.0}" : "";
            var sig = axis.Significant switch
            {
                true => Lx.T(" (kiểm định χ² mức 95 %: nghiêng có ý nghĩa)", " (χ² test at 95 %: significant)"),
                false => Lx.T(" (kiểm định χ² mức 95 %: chưa phân biệt được với sai số đo)", " (χ² test at 95 %: not distinguishable from measurement error)"),
                _ => "",
            };
            concl.Add(axis.Ok
                ? Lx.T($"Độ nghiêng trục: {rt(axis.Ratio)} ({axis.Ratio * 1000:0.000} mm/m) về phương vị {axis.DirDeg:0.0}°; đỉnh lệch so với chân {axis.TopOffsetMm:0.0}{pm} mm ≤ giới hạn {limit:0.0} mm – ĐẠT{sig}.",
                    $"Axis tilt: {rt(axis.Ratio)} ({axis.Ratio * 1000:0.000} mm/m) towards azimuth {axis.DirDeg:0.0}°; top offset {axis.TopOffsetMm:0.0}{pm} mm ≤ limit {limit:0.0} mm – ACCEPTABLE{sig}.")
                : Lx.T($"Độ nghiêng trục: {rt(axis.Ratio)} ({axis.Ratio * 1000:0.000} mm/m) về phương vị {axis.DirDeg:0.0}°; đỉnh lệch so với chân {axis.TopOffsetMm:0.0}{pm} mm > giới hạn {limit:0.0} mm – KHÔNG ĐẠT{sig}.",
                    $"Axis tilt: {rt(axis.Ratio)} ({axis.Ratio * 1000:0.000} mm/m) towards azimuth {axis.DirDeg:0.0}°; top offset {axis.TopOffsetMm:0.0}{pm} mm > limit {limit:0.0} mm – NOT ACCEPTABLE{sig}."));
            if (axes.FirstOrDefault(a => a.Method == "JOINT") is { } jt)
            {
                var dAng = Math.Abs(((jt.DirDeg - axis.DirDeg) % 360 + 540) % 360 - 180);
                var dTop = Math.Abs(jt.TopOffsetMm - axis.TopOffsetMm);
                concl.Add(dTop <= Math.Max(2, 0.1 * axis.TopOffsetMm) && (dAng <= 10 || axis.TopOffsetMm < 5)
                    ? Lx.T($"Bình sai đồng thời mọi điểm cho kết quả phù hợp: đỉnh lệch {jt.TopOffsetMm:0.0} mm, phương vị {jt.DirDeg:0.0}° (chênh {dTop:0.0} mm, {dAng:0}°).",
                        $"The joint adjustment of all points agrees: top offset {jt.TopOffsetMm:0.0} mm, azimuth {jt.DirDeg:0.0}° (difference {dTop:0.0} mm, {dAng:0}°).")
                    : Lx.T($"Bình sai đồng thời mọi điểm KHÁC kết quả tâm các vòng: đỉnh lệch {jt.TopOffsetMm:0.0} mm, phương vị {jt.DirDeg:0.0}° (chênh {dTop:0.0} mm, {dAng:0}°) – trục có thể cong hoặc vòng thiếu điểm; xem độ cong trục và bảng so sánh phương pháp.",
                        $"The joint adjustment DIFFERS from the ring-centre result: top offset {jt.TopOffsetMm:0.0} mm, azimuth {jt.DirDeg:0.0}° (difference {dTop:0.0} mm, {dAng:0}°) – the axis may be bent or rings sparse; see axis straightness and the method comparison."));
            }
            if (lineRes is { Length: > 2 })
                concl.Add(Lx.T($"Độ cong trục: tâm các vòng lệch khỏi trục thẳng khớp lớn nhất {lineRes.Max(Math.Abs):0.0} mm.",
                    $"Axis straightness: ring centres deviate from the fitted straight axis by up to {lineRes.Max(Math.Abs):0.0} mm."));
        }
        var maxOut = rings.Max(r => r.MaxOutMm); var maxIn = rings.Min(r => r.MaxInMm);
        var over = rings.Count(r => !r.Ok);
        var ovMax = rings.Where(r => r.OvalMm is not null).MaxBy(r => r.OvalMm);
        var ovTxt = ovMax is null ? "" : Lx.T($"; độ ô-van lớn nhất D_max − D_min = {ovMax.OvalMm:0.0} mm (vòng {ovMax.Name}, trục lớn {ovMax.OvalAxisDeg:0}°{(ovMax.OvalSignificant switch { true => ", có ý nghĩa", false => ", chưa có ý nghĩa thống kê", _ => "" })})",
            $"; largest ovality D_max − D_min = {ovMax.OvalMm:0.0} mm (ring {ovMax.Name}, major axis {ovMax.OvalAxisDeg:0}°{(ovMax.OvalSignificant switch { true => ", significant", false => ", not statistically significant", _ => "" })})");
        concl.Add(over == 0
            ? Lx.T($"Độ lồi lõm vỏ: lồi lớn nhất +{maxOut:0.0} mm, lõm lớn nhất {maxIn:0.0} mm so với vòng tròn khớp – trong dung sai bán kính (±{tol:0} mm ở chân, ±{3 * tol:0} mm ở cao hơn){ovTxt}.",
                $"Shell bulges/dents: largest bulge +{maxOut:0.0} mm, largest dent {maxIn:0.0} mm from the fitted circle – within the radius tolerance (±{tol:0} mm at the base, ±{3 * tol:0} mm higher){ovTxt}.")
            : Lx.T($"Độ lồi lõm vỏ: {over} vòng có điểm vượt dung sai bán kính (lồi lớn nhất +{maxOut:0.0} mm, lõm lớn nhất {maxIn:0.0} mm){ovTxt} – kiểm tra vùng lồi/lõm, ảnh hưởng mái phao và bộ làm kín.",
                $"Shell bulges/dents: {over} ring(s) have points beyond the radius tolerance (bulge +{maxOut:0.0} mm, dent {maxIn:0.0} mm){ovTxt} – inspect, check floating roof and seals."));
        var flaggedAll = rings.Sum(r => r.Flagged);
        if (flaggedAll > 0)
        {
            var list = string.Join(", ", rings.SelectMany(r => r.Points.Where(p => p.Flag).Select(p => $"{r.Name}/{p.Point} ({p.DevMm:+0.0;-0.0} mm)")));
            warn.Add(Lx.T($"Điểm có phần dư chuẩn hóa > {FlagStdRes} hoặc bị loại khi khớp bền vững: {list} – có thể là số đo thô hoặc lồi/lõm cục bộ thật; kiểm tra lại tại hiện trường.",
                $"Points with standardized residual > {FlagStdRes} or rejected by the robust fit: {list} – a blunder or a real local bulge/dent; re-check in the field."));
        }
        var fail = axis is { Ok: false } || over > 0;
        var verdict = fail ? "FAIL" : axis is null ? "REVIEW" : "PASS";
        return new TkTiltResult(method, crit, o.XNorth, height, baseZ, rnom, dMean, tol, limit, rings, axis, axes, lineRes?.Max(Math.Abs), maxOut, maxIn, ovMax?.OvalMm,
            over, flaggedAll, minPts, input.Count, verdict, concl, warn);
    }

    // ============================================================ khớp vòng tròn
    private sealed record Circ(double Xc, double Yc, double R, double? Sx = null, double? Sy = null, double? Sr = null);
    private sealed class RingFit
    {
        public required string Name; public required List<TkCoord> Src; public required double[] X, Y; public double Z;
        public required Circ Lsq; public double? Mu; public double[]? StdRes; public (Circ C, double[] W)? Robust; public double MaxGap;
        public Dictionary<string, Circ> Alg = [];
        public bool Has(string m) => m switch { "LSQ" => true, "ROBUST" => Robust is not null, _ => Alg.ContainsKey(m) };
        public Circ Get(string m) => m switch { "LSQ" => Lsq, "ROBUST" => Robust?.C ?? Lsq, _ => Alg.TryGetValue(m, out var c) ? c : Lsq };
    }

    private static double Sq(double v) => v * v;
    /// <summary>Phương vị (độ, 0° Bắc theo chiều kim đồng hồ) của véc-tơ (dX, dY) trong hệ người dùng.</summary>
    private static double Az(double dx, double dy, bool xNorth) => Tank653.Norm((xNorth ? Math.Atan2(dy, dx) : Math.Atan2(dx, dy)) * 180 / Math.PI);

    private static RingFit? FitRing(string name, List<TkCoord> src, double[] x, double[] y)
    {
        var alg = new Dictionary<string, Circ>();
        foreach (var m in new[] { "KASA", "PRATT", "TAUBIN", "HYPER" }) if (Algebraic(m, x, y) is { } c) alg[m] = c;
        var init = alg.GetValueOrDefault("HYPER") ?? alg.GetValueOrDefault("TAUBIN") ?? alg.GetValueOrDefault("KASA");
        if (init is null) return null;
        var g = Geometric(x, y, null, init);
        if (g is null) return null;
        var f = new RingFit { Name = name, Src = src, X = x, Y = y, Z = src.Average(p => p.Z), Lsq = g.Value.C, Mu = g.Value.Mu, StdRes = g.Value.StdRes, Alg = alg };
        if (x.Length >= 5) f.Robust = RobustFit(x, y, g.Value.C);
        return f;
    }

    /// <summary>
    /// Khớp vòng tròn đại số A(x² + y²) + Bx + Cy + D = 0 trên dữ liệu đã trừ trọng tâm và chuẩn hóa thang: Kåsa – bình phương nhỏ nhất với A = 1;
    /// Pratt / Taubin / Hyper – cực tiểu aᵀMa với ràng buộc aᵀNa = 1 (bài toán trị riêng suy rộng), nghiệm là căn không âm nhỏ nhất của det(M − ηN) tìm bằng Newton từ η = 0 (Chernov).
    /// </summary>
    private static Circ? Algebraic(string m, double[] x, double[] y)
    {
        int n = x.Length; double mx = x.Average(), my = y.Average();
        var s = Math.Sqrt(Enumerable.Range(0, n).Average(i => Sq(x[i] - mx) + Sq(y[i] - my)));
        if (!(s > 1e-9)) return null;
        double[] u = [.. x.Select(v => (v - mx) / s)], w = [.. y.Select(v => (v - my) / s)];
        double A, B, C, D;
        if (m == "KASA")
        {
            var a = new double[n, 3]; var l = new double[n];
            for (var i = 0; i < n; i++) { a[i, 0] = u[i]; a[i, 1] = w[i]; a[i, 2] = 1; l[i] = -(u[i] * u[i] + w[i] * w[i]); }
            double[] r;
            try { r = LinAlg.LeastSquares(a, l).X; } catch (ToolException) { return null; }
            (A, B, C, D) = (1, r[0], r[1], r[2]);
        }
        else
        {
            var M = new double[4, 4];
            for (var i = 0; i < n; i++)
            {
                double[] v = [u[i] * u[i] + w[i] * w[i], u[i], w[i], 1];
                for (var p = 0; p < 4; p++) for (var q = 0; q < 4; q++) M[p, q] += v[p] * v[q] / n;
            }
            var mz = M[0, 3];
            double[,] N = m switch
            {
                "PRATT" => new double[,] { { 0, 0, 0, -2 }, { 0, 1, 0, 0 }, { 0, 0, 1, 0 }, { -2, 0, 0, 0 } },
                "TAUBIN" => new double[,] { { 4 * mz, 0, 0, 0 }, { 0, 1, 0, 0 }, { 0, 0, 1, 0 }, { 0, 0, 0, 0 } },
                _ => new double[,] { { 8 * mz, 0, 0, 2 }, { 0, 1, 0, 0 }, { 0, 0, 1, 0 }, { 2, 0, 0, 0 } },   // Hyper = 2·N_Taubin − N_Pratt
            };
            double P(double eta) { var k = new double[4, 4]; for (var p = 0; p < 4; p++) for (var q = 0; q < 4; q++) k[p, q] = M[p, q] - eta * N[p, q]; return Det4(k); }
            // det(M − ηN) là đa thức bậc ≤ 4: nội suy hệ số từ 5 nút, Newton từ 0
            double[] nodes = [-2, -1, 0, 1, 2];
            var V = new double[5, 5]; var pv = new double[5];
            for (var i = 0; i < 5; i++) { for (var j = 0; j < 5; j++) V[i, j] = Math.Pow(nodes[i], j); pv[i] = P(nodes[i]); }
            double[] co;
            try { co = LinAlg.LeastSquares(V, pv).X; } catch (ToolException) { return null; }
            double Pol(double t) => co[0] + t * (co[1] + t * (co[2] + t * (co[3] + t * co[4])));
            double Der(double t) => co[1] + t * (2 * co[2] + t * (3 * co[3] + t * 4 * co[4]));
            double eta = 0, val = Pol(0);
            for (var it = 0; it < 100; it++)
            {
                var d = Der(eta);
                if (d == 0 || !double.IsFinite(d)) break;
                var nx = eta - val / d;
                if (!double.IsFinite(nx) || nx == eta) break;
                var nv = Pol(nx);
                if (Math.Abs(nv) >= Math.Abs(val)) break;
                eta = nx; val = nv;
            }
            var K = new double[4, 4];
            for (var p = 0; p < 4; p++) for (var q = 0; q < 4; q++) K[p, q] = M[p, q] - eta * N[p, q];
            var a = NullVector(K);
            if (a is null) return null;
            (A, B, C, D) = (a[0], a[1], a[2], a[3]);
        }
        if (Math.Abs(A) < 1e-12) return null;
        var disc = B * B + C * C - 4 * A * D;
        if (!(disc > 0)) return null;
        double uc = -B / (2 * A), vc = -C / (2 * A), r0 = Math.Sqrt(disc) / (2 * Math.Abs(A));
        var res = new Circ(mx + s * uc, my + s * vc, s * r0);
        return double.IsFinite(res.Xc) && double.IsFinite(res.Yc) && res.R > 0 ? res : null;
    }

    /// <summary>Véc-tơ không gian rỗng của ma trận đối xứng 4×4 suy biến: hàng phần phụ đại số có chuẩn lớn nhất (adj(K)·K = det(K)·I = 0).</summary>
    private static double[]? NullVector(double[,] k)
    {
        double[]? best = null; double bn = 0;
        for (var i = 0; i < 4; i++)
        {
            var c = new double[4];
            for (var j = 0; j < 4; j++) c[j] = ((i + j) % 2 == 0 ? 1 : -1) * Minor3(k, i, j);
            var nn = c.Sum(v => v * v);
            if (nn > bn) { bn = nn; best = c; }
        }
        return bn > 0 ? best : null;
    }
    private static double Minor3(double[,] k, int r, int c)
    {
        var m = new double[3, 3]; var ii = 0;
        for (var i = 0; i < 4; i++)
        {
            if (i == r) continue;
            var jj = 0;
            for (var j = 0; j < 4; j++) { if (j == c) continue; m[ii, jj++] = k[i, j]; }
            ii++;
        }
        return m[0, 0] * (m[1, 1] * m[2, 2] - m[1, 2] * m[2, 1]) - m[0, 1] * (m[1, 0] * m[2, 2] - m[1, 2] * m[2, 0]) + m[0, 2] * (m[1, 0] * m[2, 1] - m[1, 1] * m[2, 0]);
    }
    private static double Det4(double[,] k) { double d = 0; for (var j = 0; j < 4; j++) d += (j % 2 == 0 ? 1 : -1) * k[0, j] * Minor3(k, 0, j); return d; }

    /// <summary>Bình phương nhỏ nhất hình học (khoảng cách trực giao dᵢ = ρᵢ − R), Levenberg–Marquardt; có trọng số w (IRLS) nếu cho.
    /// Trả tâm, bán kính, σ = μ·√Qxx, μ = √(Σw·d²/(Σ[w&gt;0] − 3)) và phần dư chuẩn hóa dᵢ/(μ·√(1 − hᵢᵢ)).</summary>
    private static (Circ C, double? Mu, double[]? StdRes)? Geometric(double[] x, double[] y, double[]? w, Circ init)
    {
        var n = x.Length;
        double xc = init.Xc, yc = init.Yc, r = init.R, lam = 1e-3;
        double W(int i) => w?[i] ?? 1;
        double Cost(double a, double b, double c) { double s = 0; for (var i = 0; i < n; i++) s += W(i) * Sq(Math.Sqrt(Sq(x[i] - a) + Sq(y[i] - b)) - c); return s; }
        var cost = Cost(xc, yc, r);
        for (var it = 0; it < 200; it++)
        {
            var nm = new double[3, 3]; var g = new double[3];
            for (var i = 0; i < n; i++)
            {
                var rho = Math.Sqrt(Sq(x[i] - xc) + Sq(y[i] - yc));
                if (rho < 1e-12) continue;
                double[] j = [-(x[i] - xc) / rho, -(y[i] - yc) / rho, -1];
                var d = rho - r;
                for (var p = 0; p < 3; p++) { g[p] += W(i) * j[p] * d; for (var q = 0; q < 3; q++) nm[p, q] += W(i) * j[p] * j[q]; }
            }
            var done = false;
            for (var tries = 0; tries < 30; tries++)
            {
                var a = (double[,])nm.Clone();
                for (var p = 0; p < 3; p++) a[p, p] += lam * Math.Max(nm[p, p], 1e-12);
                var st = Solve3(a, [-g[0], -g[1], -g[2]]);
                if (st is null) { lam *= 10; continue; }
                double nx = xc + st[0], ny = yc + st[1], nr = r + st[2];
                var nc = Cost(nx, ny, nr);
                if (nc <= cost)
                {
                    var small = Math.Abs(st[0]) + Math.Abs(st[1]) + Math.Abs(st[2]) < 1e-12 * Math.Max(1, Math.Abs(r));
                    xc = nx; yc = ny; r = nr; lam = Math.Max(lam / 10, 1e-12);
                    done = small || Math.Abs(cost - nc) <= 1e-16 * Math.Max(1, cost);
                    cost = nc;
                    goto stepped;
                }
                lam *= 10;
            }
            break;
        stepped:
            if (done) break;
        }
        if (!double.IsFinite(xc) || !double.IsFinite(yc) || !(r > 0)) return null;
        // Qxx tại nghiệm
        var J = new double[n, 3]; var nn = new double[3, 3];
        for (var i = 0; i < n; i++)
        {
            var rho = Math.Max(1e-12, Math.Sqrt(Sq(x[i] - xc) + Sq(y[i] - yc)));
            J[i, 0] = -(x[i] - xc) / rho; J[i, 1] = -(y[i] - yc) / rho; J[i, 2] = -1;
            for (var p = 0; p < 3; p++) for (var q = 0; q < 3; q++) nn[p, q] += W(i) * J[i, p] * J[i, q];
        }
        var Q = Inv3(nn);
        var used = w is null ? n : w.Count(v => v > 0);
        double? mu = used > 3 ? Math.Sqrt(cost / (used - 3)) : null;
        if (Q is null || mu is null) return (new Circ(xc, yc, r), mu, null);
        var m = mu.Value;
        var sr = new double[n];
        for (var i = 0; i < n; i++)
        {
            double h = 0; for (var p = 0; p < 3; p++) for (var q = 0; q < 3; q++) h += W(i) * J[i, p] * J[i, q] * Q[p, q];
            var d = Math.Sqrt(Sq(x[i] - xc) + Sq(y[i] - yc)) - r;
            sr[i] = m > 1e-12 && 1 - h > 1e-9 ? d / (m * Math.Sqrt(1 - h)) : 0;
        }
        return (new Circ(xc, yc, r, m * Math.Sqrt(Q[0, 0]), m * Math.Sqrt(Q[1, 1]), m * Math.Sqrt(Q[2, 2])), mu, sr);
    }

    /// <summary>Bình phương nhỏ nhất bền vững: IRLS trọng số Tukey wᵢ = (1 − (dᵢ/c)²)², c = 4,685·s, s = 1,4826·MAD (sàn 0,1 mm) – điểm lồi/lõm mạnh hoặc số đo thô không kéo lệch tâm.</summary>
    private static (Circ C, double[] W)? RobustFit(double[] x, double[] y, Circ start)
    {
        var n = x.Length; var c = start; var w = Enumerable.Repeat(1.0, n).ToArray();
        for (var it = 0; it < 50; it++)
        {
            var d = Enumerable.Range(0, n).Select(i => Math.Sqrt(Sq(x[i] - c.Xc) + Sq(y[i] - c.Yc)) - c.R).ToArray();
            var med = Median(d);
            var s = Math.Max(1e-4, 1.4826 * Median([.. d.Select(v => Math.Abs(v - med))]));
            var k = TukeyC * s;
            var nw = d.Select(v => Math.Abs(v) < k ? Sq(1 - Sq(v / k)) : 0).ToArray();
            if (nw.Count(v => v > 0) < 4) break;
            w = nw;
            if (Geometric(x, y, w, c) is not { } g) break;
            var moved = Math.Abs(g.C.Xc - c.Xc) + Math.Abs(g.C.Yc - c.Yc) + Math.Abs(g.C.R - c.R);
            c = g.C;
            if (moved < 1e-9) break;
        }
        return (c, w);
    }

    private static double Median(double[] v) { var s = v.OrderBy(t => t).ToArray(); var m = s.Length / 2; return s.Length % 2 == 1 ? s[m] : 0.5 * (s[m - 1] + s[m]); }

    // ============================================================ trục
    /// <summary>Đường thẳng tâm vòng theo cao độ – bình phương nhỏ nhất có trọng số 1/σ²(tâm) cho từng thành phần X, Y; sai số độ dốc theo lan truyền sai số.</summary>
    private static (TkAxisFit Fit, double[] LineRes) RingsAxis(List<RingFit> fits, string method, double baseZ, double height, double limit, bool xNorth)
    {
        var cs = fits.Select(f => f.Get(method)).ToList();
        var sig = fits.Select(f => f.Lsq.Sx is { } a && f.Lsq.Sy is { } b ? Math.Sqrt((a * a + b * b) / 2) : (double?)null).ToList();
        var weighted = sig.All(s => s is not null);
        double[] w = [.. sig.Select(s => weighted ? 1 / Sq(Math.Max(1e-4, s!.Value)) : 1.0)];
        double[] h = [.. fits.Select(f => f.Z - baseZ)];
        var m = fits.Count;
        double sw = w.Sum(), hm = Enumerable.Range(0, m).Sum(i => w[i] * h[i]) / sw;
        var sxx = Enumerable.Range(0, m).Sum(i => w[i] * Sq(h[i] - hm));
        (double T, double? S, double C0) Slope(Func<int, double> f)
        {
            var cm = Enumerable.Range(0, m).Sum(i => w[i] * f(i)) / sw;
            var t = Enumerable.Range(0, m).Sum(i => w[i] * (h[i] - hm) * (f(i) - cm)) / sxx;
            double? s0 = m > 2 ? Enumerable.Range(0, m).Sum(i => w[i] * Sq(f(i) - cm - t * (h[i] - hm))) / (m - 2) : null;
            double? sg = weighted ? Math.Sqrt(Math.Max(1, s0 ?? 1) / sxx) : s0 is { } ss ? Math.Sqrt(ss / sxx) : null;   // a priori từ σ tâm, nâng nếu phân tán thực tế lớn hơn
            return (t, sg, cm - t * hm);
        }
        var (tx, sx, cx0) = Slope(i => cs[i].Xc * 1000); var (ty, sy, cy0) = Slope(i => cs[i].Yc * 1000);   // mm/m
        var res = Enumerable.Range(0, m).Select(i => Math.Sqrt(Sq(cs[i].Xc * 1000 - cx0 - tx * h[i]) + Sq(cs[i].Yc * 1000 - cy0 - ty * h[i]))).ToArray();
        return (Make("RINGS", m, tx, ty, sx, sy, null, height, limit, xNorth), res);
    }

    private static TkAxisFit Make(string method, int n, double tx, double ty, double? sx, double? sy, double? mu, double height, double limit, bool xNorth)
    {
        var t = Math.Sqrt(tx * tx + ty * ty);
        double? sT = sx is { } a && sy is { } b && t > 1e-12 ? Math.Sqrt(Sq(tx * a) + Sq(ty * b)) / t : null;
        double? sD = sx is { } a2 && sy is { } b2 && t > 1e-12 ? Math.Sqrt(Sq(ty * a2) + Sq(tx * b2)) / (t * t) * 180 / Math.PI : null;
        bool? sig = sx is { } p && sy is { } q && p > 0 && q > 0 ? tx * tx / (p * p) + ty * ty / (q * q) > Dist.ChiSquareQuantile(0.95, 2) : null;
        var top = t / 1000 * height * 1000;
        return new TkAxisFit(method, n, t / 1000, sT / 1000, Az(tx, ty, xNorth), sD, top, sT is { } st ? st / 1000 * height * 1000 : null, sig, mu, tx, ty, top <= limit + 1e-9);
    }

    /// <summary>Bình sai đồng thời mọi điểm: trục thẳng X = X₀ + tₓ·h, Y = Y₀ + t_y·h (h = Z − Z chân của từng điểm) và bán kính riêng từng vòng;
    /// phần dư = khoảng cách ngang từ điểm tới trục − Rᵢ; Gauss–Newton, σ từ μ·√Qxx.</summary>
    private static TkAxisFit? Joint(List<RingFit> fits, string method, double baseZ, double height, double limit, bool xNorth)
    {
        var m = fits.Count; var k = 4 + m;
        var obs = fits.SelectMany((f, ri) => Enumerable.Range(0, f.X.Length).Select(i => (Ri: ri, X: f.X[i], Y: f.Y[i], H: f.Src[i].Z - baseZ))).ToList();
        var n = obs.Count;
        if (n <= k) return null;
        // khởi đầu từ tâm vòng
        var cs = fits.Select(f => f.Get(method)).ToList();
        double[] hh = [.. fits.Select(f => f.Z - baseZ)];
        double hm = hh.Average(), sxx = hh.Sum(v => Sq(v - hm));
        double Fit1(Func<int, double> g, out double c0) { var gm = Enumerable.Range(0, m).Average(g); var t = Enumerable.Range(0, m).Sum(i => (hh[i] - hm) * (g(i) - gm)) / sxx; c0 = gm - t * hm; return t; }
        var p = new double[k];
        p[2] = Fit1(i => cs[i].Xc, out p[0]); p[3] = Fit1(i => cs[i].Yc, out p[1]);
        for (var i = 0; i < m; i++) p[4 + i] = cs[i].R;
        LsqResult? last = null;
        for (var it = 0; it < 30; it++)
        {
            var a = new double[n, k]; var l = new double[n];
            for (var j = 0; j < n; j++)
            {
                var (ri, x, y, h) = obs[j];
                double dx = x - p[0] - p[2] * h, dy = y - p[1] - p[3] * h, rho = Math.Max(1e-12, Math.Sqrt(dx * dx + dy * dy));
                a[j, 0] = -dx / rho; a[j, 1] = -dy / rho; a[j, 2] = -dx * h / rho; a[j, 3] = -dy * h / rho; a[j, 4 + ri] = -1;
                l[j] = -(rho - p[4 + ri]);
            }
            try { last = LinAlg.LeastSquares(a, l); } catch (ToolException) { return null; }
            for (var q = 0; q < k; q++) p[q] += last.X[q];
            if (last.X.Max(Math.Abs) < 1e-11) break;
        }
        if (last is null || p.Any(v => !double.IsFinite(v))) return null;
        double vv = 0;
        foreach (var (ri, x, y, h) in obs) vv += Sq(Math.Sqrt(Sq(x - p[0] - p[2] * h) + Sq(y - p[1] - p[3] * h)) - p[4 + ri]);
        var mu = Math.Sqrt(vv / (n - k));
        return Make("JOINT", n, p[2] * 1000, p[3] * 1000, mu * Math.Sqrt(last.Qxx[2, 2]) * 1000, mu * Math.Sqrt(last.Qxx[3, 3]) * 1000, mu * 1000, height, limit, xNorth);
    }

    // ============================================================ đại số 3×3
    private static double[]? Solve3(double[,] a, double[] b)
    {
        var m = new double[3, 4];
        for (var i = 0; i < 3; i++) { for (var j = 0; j < 3; j++) m[i, j] = a[i, j]; m[i, 3] = b[i]; }
        for (var c = 0; c < 3; c++)
        {
            var p = c; for (var r = c + 1; r < 3; r++) if (Math.Abs(m[r, c]) > Math.Abs(m[p, c])) p = r;
            if (Math.Abs(m[p, c]) < 1e-300) return null;
            for (var j = 0; j < 4; j++) (m[c, j], m[p, j]) = (m[p, j], m[c, j]);
            for (var r = 0; r < 3; r++) if (r != c) { var f = m[r, c] / m[c, c]; for (var j = 0; j < 4; j++) m[r, j] -= f * m[c, j]; }
        }
        return [m[0, 3] / m[0, 0], m[1, 3] / m[1, 1], m[2, 3] / m[2, 2]];
    }
    private static double[,]? Inv3(double[,] a)
    {
        var o = new double[3, 3];
        for (var c = 0; c < 3; c++)
        {
            var e = new double[3]; e[c] = 1;
            var x = Solve3(a, e);
            if (x is null) return null;
            for (var r = 0; r < 3; r++) o[r, c] = x[r];
        }
        return o;
    }
}
