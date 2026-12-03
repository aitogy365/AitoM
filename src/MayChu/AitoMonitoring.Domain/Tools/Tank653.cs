namespace AitoMonitoring.Domain.Tools;

/// <summary>Điểm đo lún thành bồn (chân thành – hình chiếu các điểm trên tấm đáy nhô ra, Hình B.1). AngleDeg trống = chia đều theo thứ tự.
/// ElevM: cao độ đo (m); InitialM: cao độ lần đo đầu/ban đầu (m) – có đủ cho mọi điểm thì đánh giá theo độ lún (Elev − Initial).</summary>
public sealed record TkShellPoint(string Point, double? AngleDeg, double ElevM, double? InitialM = null);
/// <summary>Vùng lún mép (B.2.3, Hình B.6): R – bề rộng vùng lún tính từ thành tới điểm gãy (m); B – độ lún mép đo (mm);
/// ParallelWeld: có mối hàn chồng đáy gần song song (±20°) với thành → giới hạn Bew (Hình B.11), ngược lại Be (Hình B.12).
/// AllowMm: giới hạn cho phép tra từ đồ thị (mm) – trống = chưa tra.</summary>
public sealed record TkEdge(string Area, double? AngleDeg, double RM, double BMm, bool ParallelWeld, double? AllowMm = null);
/// <summary>Lún (lõm/phồng) cục bộ đáy xa thành (B.2.5, Hình B.8): R – bán kính vòng tròn nội tiếp vùng lún (m); B – độ lõm/phồng đo (mm).</summary>
public sealed record TkBulge(string Area, double RM, double BMm);
/// <summary>Số đọc độ thẳng đứng / độ tròn (máy toàn đạc đặt sát thành tại trạm – tài liệu "Plumbness &amp; Roundness of Storage Tanks", chủ dự án 28/11/2026):
/// LevelM – độ cao điểm đọc trên thành (m); DistMm – khoảng cách ngang từ máy tới thành (mm); RefRadiusM – bán kính đo từ tâm bồn tại mức tham chiếu
/// (chỉ cần ở một dòng của trạm; trống = bán kính danh định). Bán kính tại độ cao h: R(h) = x + d(h), x = R_ref − d_ref (hằng số của trạm).</summary>
public sealed record TkShapeReading(string Station, double? AngleDeg, double LevelM, double DistMm, double? RefRadiusM = null);

/// <summary>
/// Bồn chứa: DiameterM, HeightM (chiều cao thành). YieldMPa: giới hạn chảy thép thành (không rõ vật liệu: 30 000 psi = 206,8 MPa – API 653 4.3.3);
/// EMPa: mô-đun đàn hồi (29·10⁶ psi = 199 948 MPa). RemoveWorst: cho phép bỏ tối đa 2 điểm xấu nhất khỏi khớp cosin khi R² &lt; R2Min (như Leica Cyclone 3DR).
/// StartAngleDeg / Clockwise: chia đều góc khi không nhập góc.
/// </summary>
public sealed record TkOptions(double DiameterM, double HeightM, double YieldMPa = 206.8, double EMPa = 199_948, bool RemoveWorst = true, double R2Min = 0.9,
    double StartAngleDeg = 0, bool Clockwise = true, bool NewConstruction = false, double? RefCircumferenceM = null);

/// <summary>Số điểm đo tối thiểu: thành N ≥ max(8, D/10 ft), khoảng cách ≤ 32 ft (12.5.2, Hình B.1); đáy: ≥ 4 đường kính (8 bán kính),
/// khoảng cách theo chu vi ≤ 32 ft, dọc bán kính ≤ 10 ft (Hình B.2).</summary>
public sealed record TkPlan(int ShellMin, double ShellSpacingM, double MaxSpacingM, int Radii, int PointsPerRadius, double RadialSpacingM, int BottomPoints);
/// <summary>Điểm: ValueM – giá trị đưa vào khớp (cao độ hoặc độ lún); TiltM – giá trị trên đường cosin (mặt nghiêng); Ui = Value − Tilt;
/// Si = Ui − ½(Ui−1 + Ui+1); SmaxMm = L²·Y·11/(2·E·H) với L = cung ngắn hơn trong hai cung kề (an toàn).</summary>
public sealed record TkPointRes(int Index, string Point, double AngleDeg, double ElevM, double? SettleMm, double ValueM, double TiltM, double UiMm, double SiMm,
    double ArcM, double SmaxMm, bool Removed, bool Ok);
/// <summary>Đường cosin tối ưu U(θ) = A0 + B·cosθ + C·sinθ: A0 – lún đều (m), biên độ nghiêng Amp (m), hướng điểm thấp nhất LowDirDeg, độ nghiêng 2·Amp/D.</summary>
public sealed record TkCosine(double A0M, double BM, double CM, double AmpM, double LowDirDeg, double Tilt, double R2, double R2All, int Used,
    IReadOnlyList<string> Removed, bool Valid);
/// <summary>Code: OK · INSPECT (≥ 75 % giới hạn và &gt; 2 in – kiểm tra mối hàn) · OVER · NO_LIMIT (chưa tra Hình B.11/B.12).</summary>
public sealed record TkEdgeRes(int Index, string Area, double? AngleDeg, double RM, double BMm, string Kind, double? AllowMm, double? Ratio, string Code, string Status);
public sealed record TkBulgeRes(int Index, string Area, double RM, double BMm, double AllowMm, double Ratio, bool Ok);
/// <summary>Một độ cao đọc tại trạm: bán kính R(h), lệch bán kính so với danh định DevRMm, độ nghiêng so với số đọc thấp nhất LeanMm (+ ra ngoài).</summary>
/// <remarks>TolMm: dung sai bán kính áp cho độ cao này – ở chân thành (≤ 0,5 m, đo 1 ft trên mối hàn chân) theo bảng; cao hơn: 3 lần (API 653 10.5.3).</remarks>
public sealed record TkLevelRes(double LevelM, double DistMm, double RadiusM, double DevRMm, double LeanMm, bool RoundOk, double TolMm = 0);
/// <summary>Trạm: PlumbMm = lệch đỉnh so với chân (số đọc cao nhất − thấp nhất), giới hạn PlumbLimitMm; MaxRoundMm = |lệch bán kính| lớn nhất.</summary>
public sealed record TkStationRes(int Index, string Station, double AngleDeg, double BottomM, double TopM, double PlumbMm, bool PlumbOk, double MaxRoundMm, bool RoundOk,
    IReadOnlyList<TkLevelRes> Levels);
/// <summary>MinStations: số trạm tối thiểu ISO 7507-2 Bảng 1 (và khoảng cách ≤ 32 ft); RnomM: bán kính danh định (D/2 hoặc chu vi tham chiếu/2π);
/// TolMm: dung sai bán kính API 650/653 theo D; PlumbLimitMm: H/100 ≤ 5 in (API 653) hoặc H/200 (API 650).</summary>
public sealed record TkShape(int MinStations, double RnomM, double TolMm, double PlumbLimitMm, bool NewConstruction, IReadOnlyList<TkStationRes> Stations,
    double MaxPlumbMm, double MaxRoundMm, int PlumbOver, int RoundOver);
public sealed record TkResult(double DiameterM, double HeightM, double YieldMPa, double EMPa, bool BySettlement, TkPlan Plan, TkCosine? Cosine,
    IReadOnlyList<TkPointRes> Points, double? MaxAbsSiMm, int ShellOver, IReadOnlyList<TkEdgeRes> Edges, IReadOnlyList<TkBulgeRes> Bulges,
    string Verdict, IReadOnlyList<string> Conclusions, IReadOnlyList<string> Warnings, TkShape? Shape = null)
{
    /// <summary>Độ nghiêng trục thân bồn + độ méo theo cao độ (03/12/2026) – có khi nhập số đọc thẳng đứng/độ tròn.</summary>
    public TkGeom? Geometry { get; init; }
}

/// <summary>
/// Một trạm trên vòng đo. DevNomMm – lệch bán kính so với danh định (bản đồ độ lệch trải phẳng); DevMm – lệch so với vòng tròn khớp (đã loại lệch tâm – méo);
/// LocalMm – phần dư sau khi loại cả ô-van (lồi/lõm cục bộ); StdRes – phần dư chuẩn hóa vᵢ/(μ·√q_vv,ii); Flag – |StdRes| &gt; 2,5: nghi số đọc thô HOẶC lồi/lõm thật (kiểm tra hiện trường, không tự loại).
/// </summary>
public sealed record TkRingPt(string Station, double AngleDeg, double LevelM, double RadiusM, double DevNomMm, double DevMm, double? LocalMm, double? StdRes, bool Flag);
/// <summary>
/// Vòng đo tại một cao độ – bình phương nhỏ nhất CHẶT CHẼ (Gauss–Newton, mô hình vòng tròn chính xác r(θ) = cₓcosθ + c_y sinθ + √(R² − (cₓsinθ − c_y cosθ)²)
/// [+ p·cos2θ + q·sin2θ khi ≥ 5 trạm]); μ = √([vv]/(n − k)), sai số tham số từ μ·√Qxx; ô-van ΔD = 4·√(p² + q²) ± σ, có ý nghĩa khi kiểm định đồng thời (p, q) vượt F₀.₉₅(2, n − k).
/// </summary>
public sealed record TkRingRes(int Index, double LevelM, int N, int Dof, int Iterations, double RFitM, double? SigmaRMm, double CxMm, double CyMm, double CenterMm, double CenterDirDeg,
    double? SigmaCenterMm, double? OvalMm, double? SigmaOvalMm, bool? OvalSignificant, double? OvalAxisDeg, double MaxDevMm, double? MaxLocalMm, double? MuMm,
    double TolMm, bool Ok, int Flagged, IReadOnlyList<TkRingPt> Points);
/// <summary>
/// Trục thân bồn: tâm các vòng theo cao độ khớp thẳng bằng bình phương nhỏ nhất CÓ TRỌNG SỐ (1/σ² tâm từng vòng) → độ nghiêng Ratio ± SigmaRatio, hướng DirDeg ± SigmaDirDeg
/// (cùng hệ góc với trạm – phía thân ngả về), đỉnh lệch so với chân TopOffsetMm = Ratio·H ± σ so với giới hạn LimitMm (H/100 ≤ 5 in – API 653; H/200 – API 650).
/// Significant: kiểm định đồng thời (tₓ, t_y) vượt χ²₀.₉₅(2). SettleRatio/SettleDirDeg: nghiêng phẳng suy từ lún thành để đối chiếu nguyên nhân.
/// </summary>
public sealed record TkAxis(int Rings, double Ratio, double? SigmaRatio, double DirDeg, double? SigmaDirDeg, double TopOffsetMm, double? SigmaTopMm, bool? Significant, bool Weighted,
    double LimitMm, bool Ok, double? SettleRatio, double? SettleDirDeg, string Agreement);
public sealed record TkGeom(double RnomM, IReadOnlyList<TkRingRes> Rings, TkAxis? Axis, double? MaxOvalMm, double MaxDevMm, int RingOver, int Flagged);

/// <summary>
/// Đánh giá lún bồn chứa theo API 653 Phụ lục B (chủ dự án 28/11/2026, bố cục kết quả như Leica Cyclone 3DR "Differential Settlements"):
/// lún thành – tách lún đều + nghiêng phẳng bằng đường cosin tối ưu (bình phương nhỏ nhất, hợp lệ khi R² ≥ 0,9; được bỏ 2 điểm xấu nhất),
/// lún lệch ngoài mặt phẳng Si so với Smax = L²·Y·11/(2·E·H) (B.3.2); lún mép Be/Bew (B.2.3, Hình B.11/B.12 – giới hạn do người dùng tra);
/// lún cục bộ đáy xa thành B ≤ 0,37·R (B in, R ft – B.3.3); số điểm đo tối thiểu (12.5.2).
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
    public static double RadiusTolMm(double d) => d < 12 ? 13 : d < 45 ? 19 : d < 75 ? 25 : 32;
    /// <summary>Số đọc ở độ cao ≤ 0,5 m coi là "1 ft trên mối hàn chân thành" – dùng dung sai bảng; cao hơn dùng 3 lần dung sai (API 653 10.5.3).</summary>
    public const double BaseLevelM = 0.5;

    public static TkShape Shape(IReadOnlyList<TkShapeReading> rd, TkOptions o)
    {
        var rnom = o.RefCircumferenceM is { } c && c > 0 ? c / (2 * Math.PI) : o.DiameterM / 2;
        var tol = RadiusTolMm(o.DiameterM);
        var lim = o.NewConstruction ? o.HeightM / 200 * 1000 : Math.Min(o.HeightM / 100 * 1000, 5 * In * 1000);
        var groups = rd.Select((x, i) => (x, i)).GroupBy(t => string.IsNullOrWhiteSpace(t.x.Station) ? "?" : t.x.Station.Trim()).ToList();
        if (groups.Any(g => g.Key == "?")) throw new ToolException(Lx.T("Độ thẳng đứng/độ tròn: thiếu tên trạm.", "Plumbness/roundness: missing station name."));
        var st = new List<TkStationRes>();
        var idx = 0;
        foreach (var g in groups)
        {
            var rows = g.Select(t => t.x).OrderBy(x => x.LevelM).ToList();
            foreach (var x in rows)
                if (!double.IsFinite(x.LevelM) || !double.IsFinite(x.DistMm) || x.DistMm < 0)
                    throw new ToolException(Lx.T($"Trạm {g.Key}: độ cao hoặc khoảng cách đọc không hợp lệ.", $"Station {g.Key}: invalid level or distance reading."));
            if (rows.Select(x => x.LevelM).Distinct().Count() != rows.Count) throw new ToolException(Lx.T($"Trạm {g.Key}: hai số đọc trùng độ cao.", $"Station {g.Key}: two readings at the same level."));
            var angle = rows.Select(x => x.AngleDeg).FirstOrDefault(a => a is not null) ?? 360.0 * idx / groups.Count;
            var refRow = rows.FirstOrDefault(x => x.RefRadiusM is not null) ?? rows[0];
            var xr = (refRow.RefRadiusM ?? rnom) - refRow.DistMm / 1000;                // x = R_ref − d_ref
            var bottom = rows[0];
            var lv = rows.Select(x =>
            {
                var r = xr + x.DistMm / 1000;
                var dev = (r - rnom) * 1000;
                var tl = x.LevelM <= BaseLevelM ? tol : 3 * tol;
                return new TkLevelRes(x.LevelM, x.DistMm, r, dev, x.DistMm - bottom.DistMm, Math.Abs(dev) <= tl + 1e-9, tl);
            }).ToList();
            var plumb = rows.Count > 1 ? rows[^1].DistMm - bottom.DistMm : 0;
            var maxR = lv.Max(x => Math.Abs(x.DevRMm));
            idx++;
            st.Add(new TkStationRes(idx, g.Key, ((angle % 360) + 360) % 360, bottom.LevelM, rows[^1].LevelM, plumb, Math.Abs(plumb) <= lim + 1e-9, maxR, lv.All(x => x.RoundOk), lv));
        }
        st = [.. st.OrderBy(x => x.AngleDeg).Select((x, i) => x with { Index = i + 1 })];
        return new TkShape(MinStations(o.DiameterM), rnom, tol, lim, o.NewConstruction, st, st.Max(x => Math.Abs(x.PlumbMm)), st.Max(x => x.MaxRoundMm),
            st.Count(x => !x.PlumbOk), st.Count(x => !x.RoundOk));
    }

    public static TkResult Evaluate(IReadOnlyList<TkShellPoint> shellIn, IReadOnlyList<TkEdge>? edgesIn, IReadOnlyList<TkBulge>? bulgesIn, TkOptions o,
        IReadOnlyList<TkShapeReading>? shapeIn = null)
    {
        if (!(o.DiameterM > 0)) throw new ToolException(Lx.T("Đường kính bồn phải dương.", "The tank diameter must be positive."));
        if (!(o.HeightM > 0)) throw new ToolException(Lx.T("Chiều cao thành bồn phải dương.", "The shell height must be positive."));
        if (!(o.YieldMPa > 0) || !(o.EMPa > 0)) throw new ToolException(Lx.T("Giới hạn chảy Y và mô-đun E phải dương.", "Yield strength Y and modulus E must be positive."));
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
        TkCosine? cos = null; var res = new List<TkPointRes>(); double? maxSi = null; var over = 0;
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
            while (o.RemoveWorst && r2 < o.R2Min && removed.Count < 2 && used.Count - 1 >= 8)
            {
                var worst = used.OrderByDescending(i => Math.Abs(v[i] - (a0 + b * Math.Cos(th[i]) + c * Math.Sin(th[i])))).First();
                used.Remove(worst); removed.Add(worst);
                (a0, b, c) = Fit(th, v, used);
                r2 = R2(th, v, used, a0, b, c);
            }
            var amp = Math.Sqrt(b * b + c * c);
            var low = ((Math.Atan2(c, b) * 180 / Math.PI + 180) % 360 + 360) % 360;
            var valid = r2 >= o.R2Min;
            cos = new TkCosine(a0, b, c, amp, low, 2 * amp / o.DiameterM, r2, r2All, used.Count, [.. removed.Select(i => pts[i].P)], valid);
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
                var si = ui[i] - 0.5 * (ui[ip] + ui[inx]);
                var l = Math.Min(Arc(ip, i), Arc(i, inx));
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

        // ---------------- lún mép
        var edges = new List<TkEdgeRes>();
        foreach (var (e, i) in (edgesIn ?? []).Select((e, i) => (e, i)))
        {
            var name = string.IsNullOrWhiteSpace(e.Area) ? $"E{i + 1}" : e.Area.Trim();
            if (!(e.RM > 0)) throw new ToolException(Lx.T($"Lún mép {name}: bề rộng vùng lún R phải dương.", $"Edge settlement {name}: the settled width R must be positive."));
            if (!(e.BMm >= 0)) throw new ToolException(Lx.T($"Lún mép {name}: độ lún B phải ≥ 0.", $"Edge settlement {name}: B must be ≥ 0."));
            if (e.AllowMm is { } al && !(al > 0)) throw new ToolException(Lx.T($"Lún mép {name}: giới hạn cho phép phải dương.", $"Edge settlement {name}: the allowable value must be positive."));
            var kind = e.ParallelWeld ? "Bew" : "Be";
            double? ratio = e.AllowMm is { } a ? e.BMm / a : null;
            var code = ratio is null ? "NO_LIMIT" : ratio > 1 + 1e-12 ? "OVER" : ratio >= 0.75 && e.BMm > 2 * In * 1000 ? "INSPECT" : "OK";
            edges.Add(new TkEdgeRes(i + 1, name, e.AngleDeg, e.RM, e.BMm, kind, e.AllowMm, ratio, code, EdgeStatus(code, kind)));
        }
        if (edges.Count > 0)
        {
            if (edges.Any(x => x.Code == "OVER")) concl.Add(Lx.T($"Lún mép: {edges.Count(x => x.Code == "OVER")} vùng vượt giới hạn cho phép – cần sửa chữa hoặc phân tích ứng suất chặt chẽ (B.3.4, B.4).",
                $"Edge settlement: {edges.Count(x => x.Code == "OVER")} area(s) exceed the allowable – repair or rigorous stress analysis needed (B.3.4, B.4)."));
            if (edges.Any(x => x.Code == "INSPECT")) concl.Add(Lx.T("Lún mép ≥ 75 % giới hạn và > 2 in (50,8 mm): kiểm tra bằng mắt và MT/PT các mối hàn trong vùng để tìm nứt (B.3.4).",
                "Edge settlement ≥ 75 % of the limit and > 2 in (50.8 mm): inspect the welds in the area visually and by MT/PT for cracks (B.3.4)."));
            if (edges.Any(x => x.Code == "NO_LIMIT")) warn.Add(Lx.T("Lún mép: có vùng chưa nhập giới hạn cho phép – tra Hình B.11 (Bew, mối hàn chồng song song thành) hoặc Hình B.12 (Be) theo R và đường kính bồn.",
                "Edge settlement: some areas have no allowable entered – read Figure B.11 (Bew, lap weld parallel to the shell) or Figure B.12 (Be) for R and the tank diameter."));
            if (edges.All(x => x.Code is "OK")) concl.Add(Lx.T("Lún mép: mọi vùng trong giới hạn cho phép.", "Edge settlement: all areas within the allowable."));
            concl.Add(Lx.T("Lưu ý B.2.3.4: Bew chặt hơn Be – đánh giá trước mọi vùng theo Bew; tấm đáy biến dạng dẻo vĩnh cửu > 2–3 % phải thay (B.4.2).",
                "Note B.2.3.4: Bew is more conservative than Be – evaluate all areas against Bew first; bottom plate with permanent strain > 2–3 % should be replaced (B.4.2)."));
        }

        // ---------------- lún cục bộ đáy xa thành
        var bulges = new List<TkBulgeRes>();
        foreach (var (g, i) in (bulgesIn ?? []).Select((g, i) => (g, i)))
        {
            var name = string.IsNullOrWhiteSpace(g.Area) ? $"B{i + 1}" : g.Area.Trim();
            if (!(g.RM > 0)) throw new ToolException(Lx.T($"Lún đáy {name}: bán kính R phải dương.", $"Bottom settlement {name}: radius R must be positive."));
            if (!(g.BMm >= 0)) throw new ToolException(Lx.T($"Lún đáy {name}: độ lõm/phồng B phải ≥ 0.", $"Bottom settlement {name}: B must be ≥ 0."));
            var allow = 0.37 * (g.RM / Ft) * In * 1000;   // BB (in) = 0,37·R (ft)
            bulges.Add(new TkBulgeRes(i + 1, name, g.RM, g.BMm, allow, g.BMm / allow, g.BMm <= allow + 1e-9));
        }
        if (bulges.Count > 0)
            concl.Add(bulges.All(x => x.Ok)
                ? Lx.T("Lún cục bộ đáy xa thành: mọi vùng B ≤ 0,37·R (API 653 B.3.3).", "Localized bottom settlement remote from the shell: every area B ≤ 0.37·R (API 653 B.3.3).")
                : Lx.T($"Lún cục bộ đáy xa thành: {bulges.Count(x => !x.Ok)} vùng vượt 0,37·R – cần sửa chữa (B.3.3, mục 9.10).", $"Localized bottom settlement: {bulges.Count(x => !x.Ok)} area(s) exceed 0.37·R – repair needed (B.3.3, §9.10)."));

        // ---------------- độ thẳng đứng, độ tròn
        TkShape? shape = null;
        if (shapeIn is { Count: > 0 })
        {
            shape = Shape(shapeIn, o);
            if (shape.Stations.Count < shape.MinStations)
                warn.Add(Lx.T($"Số trạm đo thẳng đứng/độ tròn {shape.Stations.Count} < tối thiểu {shape.MinStations} (ISO 7507-2 Bảng 1, khoảng cách ≤ 32 ft).",
                    $"{shape.Stations.Count} plumbness/roundness stations < the minimum {shape.MinStations} (ISO 7507-2 Table 1, spacing ≤ 32 ft)."));
            if (shape.Stations.Any(x => x.Levels.Count < 2))
                warn.Add(Lx.T("Có trạm chỉ có 1 số đọc – mỗi tầng thành cần ít nhất 2 số đọc (20–25 % và 80 % chiều cao tầng) và 1 số đọc ở mức chất lỏng thiết kế lớn nhất.",
                    "Some stations have a single reading – each shell course needs at least 2 readings (20–25 % and 80 % of the course) plus one at the maximum design liquid level."));
            concl.Add(shape.PlumbOver == 0
                ? Lx.T($"Độ thẳng đứng: mọi trạm đạt (lớn nhất {shape.MaxPlumbMm:0.0} mm ≤ {shape.PlumbLimitMm:0.0} mm – {(o.NewConstruction ? "API 650: H/200" : "API 653: H/100, ≤ 5 in")}).",
                    $"Plumbness: all stations OK (largest {shape.MaxPlumbMm:0.0} mm ≤ {shape.PlumbLimitMm:0.0} mm – {(o.NewConstruction ? "API 650: H/200" : "API 653: H/100, ≤ 5 in")}).")
                : Lx.T($"Độ thẳng đứng: {shape.PlumbOver} trạm vượt {shape.PlumbLimitMm:0.0} mm (lớn nhất {shape.MaxPlumbMm:0.0} mm).", $"Plumbness: {shape.PlumbOver} station(s) exceed {shape.PlumbLimitMm:0.0} mm (largest {shape.MaxPlumbMm:0.0} mm)."));
            concl.Add(shape.RoundOver == 0
                ? Lx.T($"Độ tròn: mọi số đọc trong dung sai bán kính (±{shape.TolMm:0} mm ở 1 ft trên mối hàn chân, ±{3 * shape.TolMm:0} mm ở cao hơn – API 653 10.5.3); |ΔR| lớn nhất {shape.MaxRoundMm:0.0} mm.",
                    $"Roundness: every reading within the radius tolerance (±{shape.TolMm:0} mm at 1 ft above the bottom weld, ±{3 * shape.TolMm:0} mm higher – API 653 10.5.3); largest |ΔR| {shape.MaxRoundMm:0.0} mm.")
                : Lx.T($"Độ tròn: {shape.RoundOver} trạm có số đọc vượt dung sai bán kính (±{shape.TolMm:0} mm ở chân, ±{3 * shape.TolMm:0} mm ở cao hơn); |ΔR| lớn nhất {shape.MaxRoundMm:0.0} mm.",
                    $"Roundness: {shape.RoundOver} station(s) exceed the radius tolerance (±{shape.TolMm:0} mm at the base, ±{3 * shape.TolMm:0} mm higher); largest |ΔR| {shape.MaxRoundMm:0.0} mm."));
            concl.Add(Lx.T("Độ thẳng đứng trong từng tầng thành không vượt dung sai cán thép ASTM A6/A20 (độ phẳng, độ gợn sóng) – kiểm tra theo hồ sơ vật liệu.",
                "Out-of-plumbness within a single course shall not exceed the ASTM A6/A20 mill tolerances (flatness, waviness) – check against the material records."));
        }

        TkGeom? geom = null;
        if (shape is not null)
        {
            geom = Geometry(shape, cos is { Valid: true } ? cos : null, o);
            if (geom.Axis is { } ax)
            {
                var rt = 1 / Math.Max(ax.Ratio, 1e-12);
                var pm = ax.SigmaTopMm is { } st ? $" ± {st:0.0}" : "";
                var sigTxt = ax.Significant switch
                {
                    true => Lx.T(" (kiểm định χ² mức 95 %: nghiêng có ý nghĩa)", " (χ² test at 95 %: significant)"),
                    false => Lx.T(" (kiểm định χ² mức 95 %: chưa phân biệt được với sai số đo)", " (χ² test at 95 %: not distinguishable from measurement error)"),
                    _ => "",
                };
                concl.Add(ax.Ok
                    ? Lx.T($"Độ nghiêng thân bồn: trục nghiêng 1/{rt:0} về hướng {ax.DirDeg:0}°, đỉnh lệch {ax.TopOffsetMm:0.0}{pm} mm so với chân ≤ {ax.LimitMm:0.0} mm – đạt{sigTxt}.",
                        $"Shell tilt: axis tilts 1/{rt:0} towards {ax.DirDeg:0}°, top offset {ax.TopOffsetMm:0.0}{pm} mm ≤ {ax.LimitMm:0.0} mm – acceptable{sigTxt}.")
                    : Lx.T($"Độ nghiêng thân bồn: trục nghiêng 1/{rt:0} về hướng {ax.DirDeg:0}°, đỉnh lệch {ax.TopOffsetMm:0.0}{pm} mm > {ax.LimitMm:0.0} mm – KHÔNG ĐẠT{sigTxt}.",
                        $"Shell tilt: axis tilts 1/{rt:0} towards {ax.DirDeg:0}°, top offset {ax.TopOffsetMm:0.0}{pm} mm > {ax.LimitMm:0.0} mm – NOT ACCEPTABLE{sigTxt}."));
                if (ax.Agreement.Length > 0) concl.Add(ax.Agreement);
            }
            else warn.Add(Lx.T("Chưa tính được độ nghiêng trục thân bồn: cần ít nhất 2 vòng đo (2 cao độ cách nhau > 0,5 m), mỗi vòng ≥ 3 trạm phân bố quanh chu vi.",
                "Shell axis tilt not computed: at least 2 rings (levels > 0.5 m apart) with ≥ 3 stations around the circumference are needed."));
            if (geom.Rings.Count > 0)
            {
                var big = geom.Rings.Where(x => x.OvalMm is not null).MaxBy(x => x.OvalMm);
                var ovs = big is null ? "" : Lx.T($"; độ ô-van lớn nhất D_max − D_min = {big.OvalMm:0.0}{(big.SigmaOvalMm is { } so ? $" ± {so:0.0}" : "")} mm (vòng {big.Index}{(big.OvalSignificant switch { true => ", có ý nghĩa", false => ", chưa có ý nghĩa thống kê", _ => "" })})",
                    $"; largest ovality D_max − D_min = {big.OvalMm:0.0}{(big.SigmaOvalMm is { } so2 ? $" ± {so2:0.0}" : "")} mm (ring {big.Index}{(big.OvalSignificant switch { true => ", significant", false => ", not statistically significant", _ => "" })})");
                concl.Add(geom.RingOver == 0
                    ? Lx.T($"Độ méo thân bồn: sau khi loại lệch tâm, méo lớn nhất {geom.MaxDevMm:0.0} mm – trong dung sai bán kính{ovs}.",
                        $"Shell distortion: after removing the centre offset, the largest distortion {geom.MaxDevMm:0.0} mm is within the radius tolerance{ovs}.")
                    : Lx.T($"Độ méo thân bồn: {geom.RingOver} vòng có méo vượt dung sai bán kính (lớn nhất {geom.MaxDevMm:0.0} mm){ovs} – kiểm tra vùng lồi/lõm, ảnh hưởng mái phao và bộ làm kín.",
                        $"Shell distortion: {geom.RingOver} ring(s) exceed the radius tolerance (largest {geom.MaxDevMm:0.0} mm){ovs} – inspect bulges/dents, floating roof and seals."));
                if (geom.Flagged > 0)
                {
                    var list = string.Join(", ", geom.Rings.SelectMany(r => r.Points.Where(x => x.Flag).Select(x => $"{x.Station} @ {x.LevelM:0.0} m ({x.StdRes:0.0}σ)")));
                    warn.Add(Lx.T($"Số đọc có phần dư chuẩn hóa > {FlagStdRes}: {list} – có thể là số đọc thô hoặc lồi/lõm cục bộ thật; kiểm tra lại tại hiện trường (phần mềm không tự loại).",
                        $"Readings with standardized residual > {FlagStdRes}: {list} – a blunder or a real local bulge/dent; re-check in the field (not removed automatically)."));
                }
            }
            else warn.Add(Lx.T("Chưa tính được độ méo: cần các trạm đọc ở cùng cao độ (lệch ≤ 0,3 m), mỗi cao độ ≥ 3 trạm trải ≥ 120° quanh chu vi.",
                "Distortion not computed: stations must read at common levels (within 0.3 m), ≥ 3 stations spread ≥ 120° around the circumference."));
        }

        if (res.Count == 0 && edges.Count == 0 && bulges.Count == 0 && shape is null) throw new ToolException(Lx.T("Chưa có số liệu đo (lún thành, lún mép, lún đáy hoặc thẳng đứng/độ tròn).", "No data entered (shell, edge, bottom settlement or plumbness/roundness)."));
        var fail = over > 0 || edges.Any(x => x.Code == "OVER") || bulges.Any(x => !x.Ok) || shape is { PlumbOver: > 0 } || shape is { RoundOver: > 0 } || geom?.Axis is { Ok: false };
        var pending = (cos is { Valid: false }) || edges.Any(x => x.Code is "NO_LIMIT" or "INSPECT");
        var verdict = fail ? "FAIL" : pending ? "REVIEW" : "PASS";
        return new TkResult(o.DiameterM, o.HeightM, o.YieldMPa, o.EMPa, bySettle, plan, cos, res, maxSi, over, edges, bulges, verdict, concl, warn, shape) { Geometry = geom };
    }

    /// <summary>Gộp số đọc theo cao độ: một nhóm gồm các số đọc cách số đọc thấp nhất của nhóm ≤ 0,3 m; mỗi trạm lấy số đọc gần cao độ trung bình nhóm nhất.</summary>
    public const double RingBandM = 0.3;

    /// <summary>Độ nghiêng trục thân bồn và độ méo từng vòng (xem TkRingRes, TkAxis).</summary>
    public static TkGeom Geometry(TkShape sh, TkCosine? cos, TkOptions o)
    {
        var all = sh.Stations.SelectMany(st => st.Levels.Select(l => (St: st.Station, A: st.AngleDeg, L: l.LevelM, R: l.RadiusM, Tol: l.TolMm))).OrderBy(x => x.L).ToList();
        var bands = new List<List<(string St, double A, double L, double R, double Tol)>>();
        foreach (var x in all)
            if (bands.Count > 0 && x.L - bands[^1][0].L <= RingBandM + 1e-9) bands[^1].Add(x); else bands.Add([x]);
        var rings = new List<TkRingRes>();
        foreach (var b in bands)
        {
            var mean = b.Average(x => x.L);
            var pts = b.GroupBy(x => x.St).Select(g => g.MinBy(x => Math.Abs(x.L - mean))).OrderBy(x => x.A).ToList();
            if (pts.Count < 3) continue;
            var gaps = pts.Select((x, i) => i == 0 ? x.A + 360 - pts[^1].A : x.A - pts[i - 1].A).ToList();
            if (gaps.Max() > 240) continue;                              // trạm dồn một phía – không xác định được tâm
            var ring = FitRing(pts.Select(x => (x.St, x.A, x.L, x.R)).ToList(), sh.RnomM, pts.Max(x => x.Tol), rings.Count + 1, mean);
            if (ring is not null) rings.Add(ring);
        }
        TkAxis? ax = null;
        if (rings.Count >= 2 && rings.Max(x => x.LevelM) - rings.Min(x => x.LevelM) > 0.5) ax = Axis(rings, cos, o, sh.PlumbLimitMm);
        return new TkGeom(sh.RnomM, rings, ax, rings.Where(x => x.OvalMm is not null).Select(x => x.OvalMm).Max(), rings.Count > 0 ? rings.Max(x => x.MaxDevMm) : 0,
            rings.Count(x => !x.Ok), rings.Sum(x => x.Flagged));
    }

    /// <summary>Ngưỡng phần dư chuẩn hóa để cảnh báo số đọc (nghi thô hoặc lồi/lõm cục bộ thật).</summary>
    public const double FlagStdRes = 2.5;

    /// <summary>Bình phương nhỏ nhất chặt chẽ cho một vòng: khởi đầu bằng mô hình điều hòa tuyến tính, lặp Gauss–Newton với mô hình vòng tròn chính xác.</summary>
    private static TkRingRes? FitRing(List<(string St, double A, double L, double R)> pts, double rnom, double tol, int index, double level)
    {
        var n = pts.Count; var oval = n >= 5; var k = oval ? 5 : 3;
        double[] th = [.. pts.Select(x => x.A * Math.PI / 180)];
        double[] obs = [.. pts.Select(x => x.R)];
        double[] Row(int i, double[] x)
        {
            double c = Math.Cos(th[i]), s = Math.Sin(th[i]), u = x[1] * s - x[2] * c, sq = Math.Sqrt(Math.Max(1e-12, x[0] * x[0] - u * u));
            var r = new double[k];
            r[0] = x[0] / sq; r[1] = c - u * s / sq; r[2] = s + u * c / sq;
            if (oval) { r[3] = Math.Cos(2 * th[i]); r[4] = Math.Sin(2 * th[i]); }
            return r;
        }
        double Model(int i, double[] x, bool withOval = true)
        {
            double c = Math.Cos(th[i]), s = Math.Sin(th[i]), u = x[1] * s - x[2] * c;
            var r = x[1] * c + x[2] * s + Math.Sqrt(Math.Max(0, x[0] * x[0] - u * u));
            if (oval && withOval) r += x[3] * Math.Cos(2 * th[i]) + x[4] * Math.Sin(2 * th[i]);
            return r;
        }
        // khởi đầu: r ≈ R + cₓcosθ + c_y sinθ (+ p cos2θ + q sin2θ)
        var a0 = new double[n, k];
        for (var i = 0; i < n; i++) { a0[i, 0] = 1; a0[i, 1] = Math.Cos(th[i]); a0[i, 2] = Math.Sin(th[i]); if (oval) { a0[i, 3] = Math.Cos(2 * th[i]); a0[i, 4] = Math.Sin(2 * th[i]); } }
        double[] x;
        try { x = LinAlg.LeastSquares(a0, obs).X; } catch (ToolException) { return null; }
        if (x.Any(v => !double.IsFinite(v)) || x[0] <= 0) return null;
        LsqResult? last = null; var it = 0;
        for (; it < 15; it++)
        {
            var a = new double[n, k]; var l = new double[n];
            for (var i = 0; i < n; i++) { var r = Row(i, x); for (var j = 0; j < k; j++) a[i, j] = r[j]; l[i] = obs[i] - Model(i, x); }
            try { last = LinAlg.LeastSquares(a, l); } catch (ToolException) { return null; }
            for (var j = 0; j < k; j++) x[j] += last.X[j];
            if (last.X.Max(Math.Abs) < 1e-10) { it++; break; }
        }
        if (last is null || x.Any(v => !double.IsFinite(v))) return null;
        // ma trận thiết kế tại nghiệm cuối → Qxx, phần dư v = mô hình − đo
        var af = new double[n, k];
        for (var i = 0; i < n; i++) { var r = Row(i, x); for (var j = 0; j < k; j++) af[i, j] = r[j]; }
        LsqResult fin;
        try { fin = LinAlg.LeastSquares(af, new double[n]); } catch (ToolException) { return null; }
        var q = fin.Qxx;
        double[] v = [.. Enumerable.Range(0, n).Select(i => Model(i, x) - obs[i])];
        var dof = n - k;
        double? mu = dof > 0 ? Math.Sqrt(v.Sum(e => e * e) / dof) : null;
        double? Sig(double[] g) { if (mu is not { } m) return null; double acc = 0; for (var i = 0; i < g.Length; i++) for (var j = 0; j < g.Length; j++) acc += g[i] * g[j] * q[i, j]; return m * Math.Sqrt(Math.Max(0, acc)); }
        double rr = x[0], cx = x[1], cy = x[2], e = Math.Sqrt(cx * cx + cy * cy);
        double? sigR = Sig([1, 0, 0, .. new double[k - 3]]);
        double? sigC = e > 1e-12 ? Sig([0, cx / e, cy / e, .. new double[k - 3]]) : Sig([0, Math.Sqrt(0.5), Math.Sqrt(0.5), .. new double[k - 3]]);
        double? ovalMm = null, sigOval = null, ovalAxis = null; bool? ovalSig = null;
        if (oval)
        {
            double pp = x[3], qq = x[4], amp = Math.Sqrt(pp * pp + qq * qq);
            ovalMm = 4 * amp * 1000;
            ovalAxis = Norm(0.5 * Math.Atan2(qq, pp) * 180 / Math.PI) % 180;
            var g = amp > 1e-12 ? new[] { 0, 0, 0, pp / amp, qq / amp } : new[] { 0, 0, 0, Math.Sqrt(0.5), Math.Sqrt(0.5) };
            if (Sig(g) is { } sa && mu is { } mm && mm > 1e-15)
            {
                sigOval = 4 * sa * 1000;
                // kiểm định đồng thời (p, q): F = [p q]·Q_pq⁻¹·[p q]ᵀ / (2μ²) ~ F(2, n − k) – không lệch như phép thử theo biên độ (Rayleigh)
                double a11 = q[3, 3], a12 = q[3, 4], a22 = q[4, 4], det = a11 * a22 - a12 * a12;
                if (det > 0) { var f = (pp * pp * a22 - 2 * pp * qq * a12 + qq * qq * a11) / det / (2 * mm * mm); ovalSig = f > ExStat.FCrit(0.05, 2, dof); }
            }
        }
        var rp = new List<TkRingPt>(); var flagged = 0;
        for (var i = 0; i < n; i++)
        {
            var circ = Model(i, x, false);
            double hii = 0; for (var aIdx = 0; aIdx < k; aIdx++) for (var bIdx = 0; bIdx < k; bIdx++) hii += af[i, aIdx] * af[i, bIdx] * q[aIdx, bIdx];
            var qvv = 1 - hii;
            double? w = mu is { } m && m > 1e-12 && qvv > 1e-9 ? -v[i] / (m * Math.Sqrt(qvv)) : null;
            var flag = w is { } ww && Math.Abs(ww) > FlagStdRes;
            if (flag) flagged++;
            rp.Add(new TkRingPt(pts[i].St, pts[i].A, pts[i].L, obs[i], (obs[i] - rnom) * 1000, (obs[i] - circ) * 1000, oval ? -v[i] * 1000 : null, w, flag));
        }
        var maxDev = rp.Max(t => Math.Abs(t.DevMm));
        return new TkRingRes(index, level, n, dof, it, rr, sigR * 1000, cx * 1000, cy * 1000, e * 1000, Norm(Math.Atan2(cy, cx) * 180 / Math.PI), sigC * 1000,
            ovalMm, sigOval, ovalSig, ovalAxis, maxDev, oval ? rp.Max(t => Math.Abs(t.LocalMm!.Value)) : null, mu * 1000, tol, maxDev <= tol + 1e-9, flagged, rp);
    }

    /// <summary>Đường thẳng tâm vòng theo cao độ – bình phương nhỏ nhất có trọng số 1/σ²(tâm) cho từng thành phần cₓ, c_y; sai số độ dốc theo lan truyền sai số.</summary>
    private static TkAxis Axis(List<TkRingRes> rings, TkCosine? cos, TkOptions o, double limit)
    {
        // trọng số 1/σ² tâm vòng; sàn σ = 0,1 mm (vòng tham chiếu có thể có σ = 0 – trọng số vô hạn làm mất cân bằng)
        var weighted = rings.All(x => x.SigmaCenterMm is not null);
        double[] w = [.. rings.Select(x => weighted ? 1 / Math.Pow(Math.Max(0.1, x.SigmaCenterMm!.Value), 2) : 1.0)];
        double[] h = [.. rings.Select(x => x.LevelM)];
        var m = rings.Count;
        double sw = w.Sum(), hm = Enumerable.Range(0, m).Sum(i => w[i] * h[i]) / sw;
        double sxx = Enumerable.Range(0, m).Sum(i => w[i] * (h[i] - hm) * (h[i] - hm));
        (double T, double? S) Slope(Func<TkRingRes, double> f)
        {
            double cm = Enumerable.Range(0, m).Sum(i => w[i] * f(rings[i])) / sw;
            var t = Enumerable.Range(0, m).Sum(i => w[i] * (h[i] - hm) * (f(rings[i]) - cm)) / sxx;
            double? sig = null;
            var s0 = m > 2 ? Enumerable.Range(0, m).Sum(i => w[i] * Math.Pow(f(rings[i]) - cm - t * (h[i] - hm), 2)) / (m - 2) : (double?)null;
            if (weighted) sig = Math.Sqrt(Math.Max(1, s0 ?? 1) / sxx);          // a priori từ σ tâm, nâng nếu phân tán thực tế lớn hơn
            else if (s0 is { } ss) sig = Math.Sqrt(ss / sxx);
            return (t, sig);
        }
        var (tx, stx) = Slope(r => r.CxMm); var (ty, sty) = Slope(r => r.CyMm);  // mm / m
        var T = Math.Sqrt(tx * tx + ty * ty);
        var ratio = T / 1000;
        var dir = Norm(Math.Atan2(ty, tx) * 180 / Math.PI);
        double? sT = stx is { } a && sty is { } b && T > 1e-12 ? Math.Sqrt(Math.Pow(tx * a, 2) + Math.Pow(ty * b, 2)) / T : null;
        double? sDir = stx is { } a2 && sty is { } b2 && T > 1e-12 ? Math.Sqrt(Math.Pow(ty * a2, 2) + Math.Pow(tx * b2, 2)) / (T * T) * 180 / Math.PI : null;
        var top = ratio * o.HeightM * 1000;
        double? sTop = sT is { } st ? st / 1000 * o.HeightM * 1000 : null;
        // kiểm định đồng thời (tₓ, t_y): χ² = tₓ²/σₓ² + t_y²/σ_y² so với χ²₀.₉₅(2) = 5,99
        bool? sig = stx is { } sx && sty is { } sy && sx > 0 && sy > 0 ? tx * tx / (sx * sx) + ty * ty / (sy * sy) > Dist.ChiSquareQuantile(0.95, 2) : null;
        var agree = ""; double? sr = null, sd = null;
        if (cos is not null)
        {
            sr = cos.Tilt; sd = cos.LowDirDeg;
            var dAng = Math.Abs(((dir - cos.LowDirDeg) % 360 + 540) % 360 - 180);
            var big = Math.Max(ratio, cos.Tilt);
            double r1 = 1 / Math.Max(ratio, 1e-12), r2 = 1 / Math.Max(cos.Tilt, 1e-12);
            agree = big < 1.0 / 2000
                ? Lx.T("Nghiêng thân và nghiêng phẳng do lún thành đều rất nhỏ (< 1/2000).", "Both shell tilt and the settlement planar tilt are very small (< 1/2000).")
                : dAng <= 30 && Math.Abs(ratio - cos.Tilt) <= 0.5 * big
                    ? Lx.T($"Nghiêng thân (1/{r1:0}, {dir:0}°) phù hợp nghiêng phẳng suy từ lún thành (1/{r2:0}, về điểm thấp {cos.LowDirDeg:0}°): thân bồn ngả theo lún nghiêng cứng của móng.",
                        $"Shell tilt (1/{r1:0}, {dir:0}°) agrees with the planar tilt from shell settlement (1/{r2:0}, towards the low point {cos.LowDirDeg:0}°): the shell follows a rigid foundation tilt.")
                    : Lx.T($"Nghiêng thân (1/{r1:0}, {dir:0}°) KHÁC nghiêng phẳng suy từ lún thành (1/{r2:0}, {cos.LowDirDeg:0}°): nghiêng không chỉ do lún móng – xem xét biến dạng thân, sai số chế tạo/lắp dựng; kiểm tra hai bộ số liệu dùng chung hệ góc.",
                        $"Shell tilt (1/{r1:0}, {dir:0}°) DIFFERS from the planar tilt from shell settlement (1/{r2:0}, {cos.LowDirDeg:0}°): the lean is not only foundation settlement – check shell deformation, fabrication/erection errors and that both data sets share the same angle reference.");
        }
        return new TkAxis(m, ratio, sT / 1000, dir, sDir, top, sTop, sig, weighted, limit, top <= limit + 1e-9, sr, sd, agree);
    }

    private static double Norm(double deg) => ((deg % 360) + 360) % 360;

    public static string EdgeStatus(string code, string kind) => code switch
    {
        "OK" => Lx.T("Đạt", "Acceptable"),
        "OVER" => Lx.T("Vượt giới hạn", "Exceeds limit"),
        "INSPECT" => Lx.T("Đạt – kiểm tra MT/PT mối hàn", "Acceptable – MT/PT weld inspection"),
        _ => Lx.T($"Chưa tra {(kind == "Bew" ? "Hình B.11" : "Hình B.12")}", $"Read {(kind == "Bew" ? "Figure B.11" : "Figure B.12")}"),
    };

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
        var x = Solve3(n, y) ?? throw new ToolException(Lx.T("Các điểm thành bồn phân bố không đủ quanh chu vi để khớp đường cosin.", "The shell points are not spread enough around the circumference for the cosine fit."));
        return (x[0], x[1], x[2]);
    }

    private static double R2(double[] th, double[] v, List<int> used, double a, double b, double c)
    {
        var mean = used.Average(i => v[i]);
        double ss = 0, st = 0;
        foreach (var i in used) { var e = v[i] - (a + b * Math.Cos(th[i]) + c * Math.Sin(th[i])); ss += e * e; st += (v[i] - mean) * (v[i] - mean); }
        return st < 1e-18 ? 1 : 1 - ss / st;
    }

    private static double[]? Solve3(double[,] a, double[] b)
    {
        var m = new double[3, 4];
        for (var i = 0; i < 3; i++) { for (var j = 0; j < 3; j++) m[i, j] = a[i, j]; m[i, 3] = b[i]; }
        for (var c = 0; c < 3; c++)
        {
            var p = c; for (var r = c + 1; r < 3; r++) if (Math.Abs(m[r, c]) > Math.Abs(m[p, c])) p = r;
            if (Math.Abs(m[p, c]) < 1e-12) return null;
            for (var j = 0; j < 4; j++) (m[c, j], m[p, j]) = (m[p, j], m[c, j]);
            for (var r = 0; r < 3; r++) if (r != c) { var f = m[r, c] / m[c, c]; for (var j = 0; j < 4; j++) m[r, j] -= f * m[c, j]; }
        }
        return [m[0, 3] / m[0, 0], m[1, 3] / m[1, 1], m[2, 3] / m[2, 2]];
    }
}
