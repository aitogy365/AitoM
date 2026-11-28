namespace AitoMonitoring.Domain.Tools;

/// <summary>Điểm lưới mặt bằng: tọa độ E (Y – hướng Đông), N (X – hướng Bắc), m. Điểm gốc: Fixed = true, bắt buộc có tọa độ;
/// điểm cần xác định: tọa độ gần đúng (bỏ trống → tự tính từ trị đo).</summary>
public sealed record HzPointIn(string Name, double? E, double? N, bool Fixed = false);

/// <summary>
/// Trị đo mặt bằng. Kind: DIR – hướng đo tại At tới To (độ thập phân, trên bàn độ ngang, mỗi trạm một ẩn định hướng);
/// ANGLE – góc bằng tại At, từ hướng về From (điểm ngắm sau) quay thuận chiều kim đồng hồ tới To (độ thập phân);
/// DIST – cạnh nằm ngang At–To (m, đã quy về mặt chiếu).
/// </summary>
public sealed record HzObs(string Kind, string At, string To, double Value, string? From = null);

/// <summary>σ hướng (″) – góc = hiệu hai hướng nên σ góc = √2·σ hướng; σ cạnh = a (mm) + b (ppm)·D.</summary>
public sealed record HzOptions(double SigmaDirSec = 2, double SigmaDistMm = 2, double SigmaDistPpm = 2, double Alpha = 0.05);

/// <summary>Kết quả điểm: sai số trung phương E, N, vị trí (mm) và elip sai số (bán trục lớn A, nhỏ B, phương vị trục lớn – độ).</summary>
public sealed record HzPoint(string Point, double E, double N, bool Fixed, double SigmaEMm, double SigmaNMm, double SigmaPMm, double EllAMm, double EllBMm, double EllAzDeg, bool Provisional);
/// <summary>V, Sigma: giây (″) với DIR/ANGLE, mm với DIST. Observed/Adjusted: độ (DIR/ANGLE) hoặc m (DIST).</summary>
public sealed record HzResidual(int Index, string Kind, string At, string? From, string To, double Observed, double Adjusted, double V, double Sigma, double Redundancy, double W, bool Suspect, bool OverCritical);
public sealed record HzStation(string Station, double OrientationDeg, double SigmaSec);
public sealed record HzResult(IReadOnlyList<HzPoint> Points, IReadOnlyList<HzResidual> Residuals, IReadOnlyList<HzStation> Stations,
    int N, int Unknowns, int Defect, int Dof, bool FreeNetwork, int Iterations, double S0, double Chi2, double Chi2Lo, double Chi2Hi, bool GlobalTestPassed, double WCritical,
    IReadOnlyList<string> Notes)
{
    /// <summary>Q tọa độ (mm²/đơn vị trọng số), thứ tự Points, xen kẽ (E, N) – dùng cho kiểm định ổn định.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public double[,] Q { get; init; } = new double[0, 0];
    [System.Text.Json.Serialization.JsonIgnore] public double Omega { get; init; }
}

/// <summary>Chuyển dịch ngang của điểm (mm) so với tập mốc ổn định; Azimuth: phương vị véc-tơ chuyển dịch (độ). Code như lưới độ cao.</summary>
public sealed record HzStabilityPoint(string Point, double DEMm, double DNMm, double DisplacementMm, double AzimuthDeg, double SigmaMm, double TestValue, double Critical, string Status, string Code);
public sealed record HzStabilityResult(HzResult Epoch1, HzResult Epoch2, IReadOnlyList<string> Datum, IReadOnlyList<string> Unstable,
    double GlobalT, double GlobalCritical, bool CongruentAfter, double S0Pooled, int DofPooled, IReadOnlyList<HzStabilityPoint> Points, IReadOnlyList<string> Steps, IReadOnlyList<string> Notes);

/// <summary>
/// Bình sai lưới mặt bằng 2D (hướng, góc, cạnh) – chủ dự án 28/11/2026. Bình phương tối thiểu phi tuyến (Gauss–Newton, lặp tới khi số hiệu chỉnh &lt; 0,05 mm),
/// mỗi trạm có hướng đo một ẩn định hướng. Lưới có ≥ 2 điểm gốc cố định, hoặc lưới tự do (thiếu hạng 3: 2 tịnh tiến + 1 xoay; tỷ lệ do cạnh đo)
/// giải bằng nghịch đảo suy rộng rồi S-chuyển đổi về trọng tâm (ràng buộc trong trên tọa độ gần đúng). Sai số trung phương, elip sai số,
/// kiểm định χ², số dư thừa, phép thử w Baarda (3,29). Ổn định mốc 2D: hai chu kỳ bình sai tự do, phép thử đồng dạng
/// T = dᵀQ⁺d / ((2k−3)·s0²) ~ F(2k−3, f) trên tập mốc gốc (khử tịnh tiến + xoay), loại dần mốc dịch chuyển, thử từng điểm F(2, f).
/// Đơn vị nội bộ: tọa độ mm, định hướng ″, góc ″, cạnh mm.
/// </summary>
public static class HorizontalNetwork
{
    private const double Rho = 180 * 3600 / Math.PI; // ″/rad

    private static double Wrap180(double deg) { var x = (deg + 180) % 360; if (x < 0) x += 360; return x - 180; }
    private static double Norm360(double deg) { var x = deg % 360; return x < 0 ? x + 360 : x; }
    private static double Az(double e1, double n1, double e2, double n2) => Norm360(Math.Atan2(e2 - e1, n2 - n1) * 180 / Math.PI);

    public static HzResult Adjust(IReadOnlyList<HzPointIn> pointsIn, IReadOnlyList<HzObs> obsIn, HzOptions o, IReadOnlyList<string>? order = null, bool forceFree = false)
    {
        if (!(o.SigmaDirSec > 0)) throw new ToolException(Lx.T("Sai số hướng phải dương.", "The direction standard deviation must be positive."));
        if (!(o.SigmaDistMm > 0) || o.SigmaDistPpm < 0) throw new ToolException(Lx.T("Sai số cạnh: a phải dương, b không âm.", "Distance standard deviation: a must be positive, b non-negative."));
        if (obsIn.Count == 0) throw new ToolException(Lx.T("Chưa có trị đo.", "No observations."));
        var obs = new List<HzObs>();
        for (var i = 0; i < obsIn.Count; i++)
        {
            var b = obsIn[i];
            var kind = (b.Kind ?? "").Trim().ToUpperInvariant();
            var at = b.At?.Trim() ?? ""; var to = b.To?.Trim() ?? ""; var from = b.From?.Trim();
            if (kind is not ("DIR" or "ANGLE" or "DIST")) throw new ToolException(Lx.T($"Trị đo {i + 1}: loại phải là DIR (hướng), ANGLE (góc) hoặc DIST (cạnh).", $"Observation {i + 1}: kind must be DIR, ANGLE or DIST."));
            if (at.Length == 0 || to.Length == 0 || (kind == "ANGLE" && string.IsNullOrEmpty(from))) throw new ToolException(Lx.T($"Trị đo {i + 1}: thiếu tên điểm.", $"Observation {i + 1}: missing point name."));
            if (at == to || (kind == "ANGLE" && (from == at || from == to))) throw new ToolException(Lx.T($"Trị đo {i + 1}: tên điểm trùng nhau.", $"Observation {i + 1}: repeated point name."));
            if (!double.IsFinite(b.Value)) throw new ToolException(Lx.T($"Trị đo {i + 1}: giá trị không hợp lệ.", $"Observation {i + 1}: invalid value."));
            if (kind == "DIST" && !(b.Value > 0)) throw new ToolException(Lx.T($"Trị đo {i + 1} ({at}–{to}): cạnh phải dương.", $"Observation {i + 1} ({at}–{to}): distance must be positive."));
            obs.Add(new HzObs(kind, at, to, kind == "DIST" ? b.Value : Norm360(b.Value), kind == "ANGLE" ? from : null));
        }
        var used = obs.SelectMany(b => b.From is null ? new[] { b.At, b.To } : new[] { b.At, b.To, b.From }).Distinct().ToList();
        var names = (order ?? pointsIn.Select(p => p.Name.Trim())).Where(used.Contains).Distinct().Concat(used).Distinct().ToList();
        var byName = new Dictionary<string, HzPointIn>();
        foreach (var p in pointsIn)
        {
            var nm = p.Name?.Trim() ?? "";
            if (nm.Length == 0) continue;
            if (!byName.TryAdd(nm, p)) throw new ToolException(Lx.T($"Điểm {nm} khai báo hai lần.", $"Point {nm} is declared twice."));
            if (p.Fixed && (p.E is null || p.N is null)) throw new ToolException(Lx.T($"Điểm gốc {nm} thiếu tọa độ.", $"Fixed point {nm} has no coordinates."));
        }
        var fixedSet = forceFree ? new HashSet<string>() : byName.Values.Where(p => p.Fixed && used.Contains(p.Name.Trim())).Select(p => p.Name.Trim()).ToHashSet();
        if (fixedSet.Count == 1) throw new ToolException(Lx.T("Lưới mặt bằng cần ít nhất 2 điểm gốc (cố định vị trí và hướng), hoặc không có điểm gốc nào (lưới tự do).",
            "A horizontal network needs at least 2 fixed points (position and orientation), or none (free network)."));
        var free = fixedSet.Count == 0;
        var hasDist = obs.Any(b => b.Kind == "DIST");
        if (free && !hasDist) throw new ToolException(Lx.T("Lưới tự do cần ít nhất một cạnh đo để xác định tỷ lệ.", "A free network needs at least one measured distance to define the scale."));
        Connected(names, obs);

        var known = byName.Values.Where(p => p.E is not null && p.N is not null && used.Contains(p.Name.Trim())).ToDictionary(p => p.Name.Trim(), p => (E: p.E!.Value, N: p.N!.Value));
        var coord = Provisional(names, known, obs, out var computed);

        // ẩn: (E, N) của điểm không cố định, rồi định hướng của từng trạm có hướng đo
        var ptsU = names.Where(x => !fixedSet.Contains(x)).ToList();
        var stations = obs.Where(b => b.Kind == "DIR").Select(b => b.At).Distinct().ToList();
        var colP = ptsU.Select((x, i) => (x, i)).ToDictionary(t => t.x, t => 2 * t.i);
        var colW = stations.Select((x, i) => (x, i)).ToDictionary(t => t.x, t => 2 * ptsU.Count + t.i);
        int n = obs.Count, u = 2 * ptsU.Count + stations.Count, defect = free ? 3 : 0;
        var dof = n - u + defect;
        if (dof <= 0) throw new ToolException(Lx.T($"Lưới không có trị đo thừa ({n} trị đo, {u} ẩn, thiếu hạng {defect}) – cần đo thêm.",
            $"The network has no redundant observations ({n} observations, {u} unknowns, datum defect {defect}) – more measurements are needed."));
        var ori = new Dictionary<string, double>();
        foreach (var s in stations)
        {
            var list = obs.Where(b => b.Kind == "DIR" && b.At == s).Select(b => Wrap180(Az(coord[s].E, coord[s].N, coord[b.To].E, coord[b.To].N) - b.Value)).ToList();
            ori[s] = Norm360(list[0] + list.Average(x => Wrap180(x - list[0])));
        }

        var sig = obs.Select(b => b.Kind switch { "DIR" => o.SigmaDirSec, "ANGLE" => Math.Sqrt(2) * o.SigmaDirSec, _ => o.SigmaDistMm + o.SigmaDistPpm * b.Value / 1000 }).ToArray();
        var pw = sig.Select(s => 1 / (s * s)).ToArray();

        // một dòng của A (thưa) và trị tự do l = đo − tính
        (List<(int c, double v)> row, double l) Lin(HzObs b)
        {
            var row = new List<(int, double)>();
            void AzRow(string a, string t, double sign)
            {
                double de = coord[t].E - coord[a].E, dn = coord[t].N - coord[a].N, d2 = de * de + dn * dn;
                if (d2 < 1e-8) throw new ToolException(Lx.T($"Điểm {a} và {t} trùng vị trí – kiểm tra tọa độ.", $"Points {a} and {t} coincide – check the coordinates."));
                var k = Rho / 1000 / d2; // ″/mm
                if (colP.TryGetValue(t, out var ct)) { row.Add((ct, sign * dn * k)); row.Add((ct + 1, -sign * de * k)); }
                if (colP.TryGetValue(a, out var ca)) { row.Add((ca, -sign * dn * k)); row.Add((ca + 1, sign * de * k)); }
            }
            double AzOf(string a, string t) => Az(coord[a].E, coord[a].N, coord[t].E, coord[t].N);
            switch (b.Kind)
            {
                case "DIR":
                    AzRow(b.At, b.To, 1);
                    row.Add((colW[b.At], -1));
                    return (row, Wrap180(b.Value - (AzOf(b.At, b.To) - ori[b.At])) * 3600);
                case "ANGLE":
                    AzRow(b.At, b.To, 1); AzRow(b.At, b.From!, -1);
                    return (row, Wrap180(b.Value - (AzOf(b.At, b.To) - AzOf(b.At, b.From!))) * 3600);
                default:
                    {
                        double de = coord[b.To].E - coord[b.At].E, dn = coord[b.To].N - coord[b.At].N, d = Math.Sqrt(de * de + dn * dn);
                        if (d < 1e-4) throw new ToolException(Lx.T($"Điểm {b.At} và {b.To} trùng vị trí – kiểm tra tọa độ.", $"Points {b.At} and {b.To} coincide – check the coordinates."));
                        if (colP.TryGetValue(b.To, out var ct)) { row.Add((ct, de / d)); row.Add((ct + 1, dn / d)); }
                        if (colP.TryGetValue(b.At, out var ca)) { row.Add((ca, -de / d)); row.Add((ca + 1, -dn / d)); }
                        return (row, (b.Value - d) * 1000);
                    }
            }
        }

        // cơ sở không gian rỗng (tịnh tiến E, N + xoay quanh trọng tâm) – chỉ khi lưới tự do
        double[,] Datum()
        {
            var g = new double[u, 3];
            double ce = ptsU.Average(x => coord[x].E), cn = ptsU.Average(x => coord[x].N);
            foreach (var x in ptsU)
            {
                var c = colP[x];
                g[c, 0] = 1; g[c + 1, 1] = 1;
                g[c, 2] = (coord[x].N - cn) * 1000; g[c + 1, 2] = -(coord[x].E - ce) * 1000;
            }
            foreach (var s in stations) g[colW[s], 2] = Rho;
            return g;
        }

        List<(int c, double v)>[] rows = []; double[] l = []; double[,] q = new double[0, 0]; double[] x = [];
        void Solve()
        {
            rows = new List<(int, double)>[n]; l = new double[n];
            for (var i = 0; i < n; i++) (rows[i], l[i]) = Lin(obs[i]);
            var nm = new double[u, u]; var nv = new double[u];
            for (var i = 0; i < n; i++)
                foreach (var (c1, v1) in rows[i])
                {
                    nv[c1] += v1 * pw[i] * l[i];
                    foreach (var (c2, v2) in rows[i]) nm[c1, c2] += v1 * pw[i] * v2;
                }
            double[,]? g = null, sMat = null;
            if (free)
            {
                g = Orthonormal(Datum());
                double tr = 0; for (var i = 0; i < u; i++) tr += nm[i, i];
                var lam = tr / u;
                for (var i = 0; i < u; i++) for (var j = 0; j < u; j++) for (var k = 0; k < 3; k++) nm[i, j] += lam * g[i, k] * g[j, k];
            }
            var nDiag = Enumerable.Range(0, u).Select(i => nm[i, i]).ToArray();
            q = LinAlg.InverseSpd(nm);
            for (var i = 0; i < u; i++)
                if (!(q[i, i] * nDiag[i] < 1e10)) throw new ToolException(Lx.T("Lưới không xác định được (thiếu trị đo, điểm gốc thẳng hàng hoặc điểm chỉ có một hướng) – kiểm tra số liệu.",
                    "The network is not determinable (missing observations, collinear fixed points or points with a single sight) – check the data."));
            x = new double[u];
            for (var i = 0; i < u; i++) { double acc = 0; for (var j = 0; j < u; j++) acc += q[i, j] * nv[j]; x[i] = acc; }
            if (free)
            {
                sMat = SMatrix(Datum(), ptsU.Select(p => colP[p]).ToList(), u);
                x = MulV(sMat, x);
                q = Mul(Mul(sMat, q), Transpose(sMat));
            }
        }
        void Apply()
        {
            foreach (var p in ptsU) { var c = colP[p]; coord[p] = (coord[p].E + x[c] / 1000, coord[p].N + x[c + 1] / 1000); }
            foreach (var s in stations) ori[s] = Norm360(ori[s] + x[colW[s]] / 3600);
        }
        var it = 0;
        while (true)
        {
            it++;
            Solve();
            var dxMax = ptsU.Count == 0 ? 0 : ptsU.Max(p => Math.Max(Math.Abs(x[colP[p]]), Math.Abs(x[colP[p] + 1])));
            var dwMax = stations.Count == 0 ? 0 : stations.Max(s => Math.Abs(x[colW[s]]));
            Apply();
            if (dxMax < 0.05 && dwMax < 0.05) break;
            if (it >= 30) throw new ToolException(Lx.T("Bình sai không hội tụ sau 30 lần lặp – tọa độ gần đúng sai nhiều hoặc có sai số thô lớn (sai tên điểm, sai đơn vị góc).",
                "The adjustment did not converge in 30 iterations – approximate coordinates are far off or there is a large blunder (wrong point name, wrong angle unit)."));
        }
        // lần cuối: tính lại tại nghiệm hội tụ để lấy số hiệu chỉnh v = A·dx − l
        Solve();
        var v = new double[n];
        for (var i = 0; i < n; i++) { double acc = -l[i]; foreach (var (c, a) in rows[i]) acc += a * x[c]; v[i] = acc; }
        Apply();

        double omega = 0; for (var i = 0; i < n; i++) omega += pw[i] * v[i] * v[i];
        var s0 = Math.Sqrt(omega / dof);
        double lo = Dist.ChiSquareQuantile(o.Alpha / 2, dof), hi = Dist.ChiSquareQuantile(1 - o.Alpha / 2, dof);
        var pass = omega >= lo && omega <= hi;

        var res = new List<HzResidual>();
        for (var i = 0; i < n; i++)
        {
            double aqa = 0;
            foreach (var (c1, a1) in rows[i]) foreach (var (c2, a2) in rows[i]) aqa += a1 * q[c1, c2] * a2;
            var qvv = Math.Max(1e-15, 1 / pw[i] - aqa);
            var r = Math.Clamp(qvv * pw[i], 0, 1);
            var w = r < 1e-6 ? 0 : v[i] / Math.Sqrt(qvv);
            var b = obs[i];
            var adj = b.Kind == "DIST" ? b.Value + v[i] / 1000 : Norm360(b.Value + v[i] / 3600);
            res.Add(new HzResidual(i + 1, b.Kind, b.At, b.From, b.To, b.Value, adj, v[i], sig[i], r, w, false, r >= 1e-6 && Math.Abs(w) > LevelingNetwork.WCritical));
        }
        var top = res.Where(z => z.OverCritical).OrderByDescending(z => Math.Abs(z.W)).FirstOrDefault();
        if (top is not null) res[top.Index - 1] = top with { Suspect = true };

        // điểm + elip sai số; Q tọa độ đầy đủ theo thứ tự names
        var m = names.Count;
        var qc = new double[2 * m, 2 * m];
        for (var i = 0; i < m; i++)
            for (var k = 0; k < m; k++)
                if (colP.TryGetValue(names[i], out var ci) && colP.TryGetValue(names[k], out var ck))
                    for (var a = 0; a < 2; a++) for (var bb = 0; bb < 2; bb++) qc[2 * i + a, 2 * k + bb] = q[ci + a, ck + bb];
        var pts = names.Select((pt, i) =>
        {
            if (fixedSet.Contains(pt)) return new HzPoint(pt, coord[pt].E, coord[pt].N, true, 0, 0, 0, 0, 0, 0, false);
            double qee = qc[2 * i, 2 * i], qnn = qc[2 * i + 1, 2 * i + 1], qen = qc[2 * i, 2 * i + 1];
            var (ea, eb, az) = Ellipse(qee, qnn, qen, s0);
            return new HzPoint(pt, coord[pt].E, coord[pt].N, false, s0 * Math.Sqrt(Math.Max(0, qee)), s0 * Math.Sqrt(Math.Max(0, qnn)), s0 * Math.Sqrt(Math.Max(0, qee + qnn)), ea, eb, az, computed.Contains(pt));
        }).ToList();
        var sta = stations.Select(s => new HzStation(s, ori[s], s0 * Math.Sqrt(Math.Max(0, q[colW[s], colW[s]])))).ToList();

        var notes = new List<string>();
        if (!pass) notes.Add(omega > hi
            ? Lx.T($"Kiểm định toàn cục KHÔNG đạt: χ² = {omega:0.00} > {hi:0.00} – sai số đo lớn hơn độ chính xác khai báo (hướng {o.SigmaDirSec}″, cạnh {o.SigmaDistMm} mm + {o.SigmaDistPpm} ppm) hoặc có sai số thô.",
                   $"Global test FAILED: χ² = {omega:0.00} > {hi:0.00} – measurement errors exceed the declared precision (direction {o.SigmaDirSec}″, distance {o.SigmaDistMm} mm + {o.SigmaDistPpm} ppm) or there is a blunder.")
            : Lx.T($"Kiểm định toàn cục: χ² = {omega:0.00} < {lo:0.00} – độ chính xác khai báo có thể quá bi quan.", $"Global test: χ² = {omega:0.00} < {lo:0.00} – the declared precision may be too pessimistic."));
        var worst = res.FirstOrDefault(z => z.Suspect);
        if (worst is not null)
        {
            notes.Add(Lx.T($"Nghi sai số thô ở trị đo {worst.Index} ({Label(worst)}): |w| = {Math.Abs(worst.W):0.00} > {LevelingNetwork.WCritical}. Loại trị đo này rồi bình sai lại (mỗi lần chỉ loại một trị đo).",
                $"Suspected blunder in observation {worst.Index} ({Label(worst)}): |w| = {Math.Abs(worst.W):0.00} > {LevelingNetwork.WCritical}. Remove it and adjust again (one observation at a time)."));
            var spill = res.Count(z => z.OverCritical && !z.Suspect);
            if (spill > 0) notes.Add(Lx.T($"{spill} trị đo khác cũng vượt tới hạn – thường do ảnh hưởng lan từ trị đo {worst.Index}; kiểm tra lại sau khi loại trị đo này.",
                $"{spill} other observations also exceed the critical value – usually spill-over from observation {worst.Index}; re-check after removing it."));
        }
        var weak = res.Where(z => z.Redundancy < 0.1).ToList();
        if (weak.Count > 0) notes.Add(Lx.T($"{weak.Count} trị đo có số dư thừa < 0,1 (ít được kiểm tra – sai số thô ở đó khó phát hiện): {string.Join(", ", weak.Take(8).Select(z => z.Index))}.",
            $"{weak.Count} observations have redundancy < 0.1 (poorly controlled – blunders there are hard to detect): {string.Join(", ", weak.Take(8).Select(z => z.Index))}."));
        var big = pts.Where(p => !p.Fixed).OrderByDescending(p => p.EllAMm).FirstOrDefault();
        if (big is not null) notes.Add(Lx.T($"Điểm yếu nhất: {big.Point} – bán trục lớn elip sai số {big.EllAMm:0.0} mm (phương vị {big.EllAzDeg:0}°).",
            $"Weakest point: {big.Point} – error ellipse semi-major axis {big.EllAMm:0.0} mm (azimuth {big.EllAzDeg:0}°)."));
        if (computed.Count > 0) notes.Add(Lx.T($"Tọa độ gần đúng tự tính từ trị đo cho: {string.Join(", ", computed.Take(12))}{(computed.Count > 12 ? "…" : "")}.",
            $"Approximate coordinates computed from the observations for: {string.Join(", ", computed.Take(12))}{(computed.Count > 12 ? "…" : "")}."));
        if (free) notes.Add(Lx.T("Lưới tự do: tọa độ và sai số xác định theo ràng buộc trọng tâm (không tịnh tiến, không xoay so với tọa độ gần đúng) – dùng để đánh giá độ chính xác nội tại và so sánh chu kỳ.",
            "Free network: coordinates and precision refer to the centroid constraint (no translation or rotation relative to the approximate coordinates) – for internal precision and epoch comparison."));
        notes.Add(Lx.T($"Hội tụ sau {it} lần lặp.", $"Converged after {it} iterations."));
        return new HzResult(pts, res, sta, n, u, defect, dof, free, it, s0, omega, lo, hi, pass, LevelingNetwork.WCritical, notes) { Q = qc, Omega = omega };
    }

    private static string Label(HzResidual r) => r.Kind == "ANGLE" ? $"{r.From}–{r.At}–{r.To}" : r.Kind == "DIST" ? $"{r.At}–{r.To}" : $"{r.At}→{r.To}";

    /// <summary>Elip sai số từ khối Q 2×2 (mm²): bán trục (mm) và phương vị trục lớn (độ, 0–180, tính từ hướng Bắc).</summary>
    public static (double A, double B, double AzDeg) Ellipse(double qee, double qnn, double qen, double s0)
    {
        var mean = (qee + qnn) / 2;
        var rad = Math.Sqrt(Math.Pow((qee - qnn) / 2, 2) + qen * qen);
        var az = 0.5 * Math.Atan2(2 * qen, qnn - qee) * 180 / Math.PI;
        if (az < 0) az += 180;
        return (s0 * Math.Sqrt(Math.Max(0, mean + rad)), s0 * Math.Sqrt(Math.Max(0, mean - rad)), az);
    }

    /// <summary>Tọa độ gần đúng cho điểm chưa có: chuyền từ trạm đã biết tọa độ + định hướng (hướng/góc kèm cạnh). Không có điểm nào biết tọa độ → đặt trạm đầu tại (1000; 1000).</summary>
    private static Dictionary<string, (double E, double N)> Provisional(List<string> names, Dictionary<string, (double E, double N)> known, List<HzObs> obs, out List<string> computed)
    {
        var c = new Dictionary<string, (double E, double N)>(known);
        var ori = new Dictionary<string, double>();
        double? Dist(string a, string b)
        {
            var d = obs.Where(x => x.Kind == "DIST" && ((x.At == a && x.To == b) || (x.At == b && x.To == a))).Select(x => x.Value).ToList();
            return d.Count > 0 ? d.Average() : null;
        }
        (double, double) Polar(string s, double az, double d) => (c[s].E + d * Math.Sin(az * Math.PI / 180), c[s].N + d * Math.Cos(az * Math.PI / 180));
        if (c.Count == 0)
        {
            var s0 = obs.FirstOrDefault(x => x.Kind == "DIR")?.At ?? obs.FirstOrDefault(x => x.Kind == "ANGLE")?.At ?? obs[0].At;
            c[s0] = (1000, 1000);
            if (obs.Any(x => x.Kind == "DIR" && x.At == s0)) ori[s0] = 0;
            else if (obs.FirstOrDefault(x => x.Kind == "ANGLE" && x.At == s0 && Dist(s0, x.From!) is not null) is { } a) c[a.From!] = Polar(s0, 0, Dist(s0, a.From!)!.Value);
            else if (obs.FirstOrDefault(x => x.Kind == "DIST" && (x.At == s0 || x.To == s0)) is { } dd) c[dd.At == s0 ? dd.To : dd.At] = Polar(s0, 0, dd.Value);
        }
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var s in obs.Where(x => x.Kind == "DIR" && c.ContainsKey(x.At) && !ori.ContainsKey(x.At)).Select(x => x.At).Distinct().ToList())
            {
                var t = obs.FirstOrDefault(x => x.Kind == "DIR" && x.At == s && c.ContainsKey(x.To));
                if (t is null) continue;
                ori[s] = Norm360(Az(c[s].E, c[s].N, c[t.To].E, c[t.To].N) - t.Value);
                changed = true;
            }
            foreach (var b in obs)
            {
                if (!c.ContainsKey(b.At)) continue;
                double? az = null; string? p = null;
                if (b.Kind == "DIR" && !c.ContainsKey(b.To) && ori.TryGetValue(b.At, out var w)) { az = w + b.Value; p = b.To; }
                else if (b.Kind == "ANGLE" && c.ContainsKey(b.From!) && !c.ContainsKey(b.To)) { az = Az(c[b.At].E, c[b.At].N, c[b.From!].E, c[b.From!].N) + b.Value; p = b.To; }
                else if (b.Kind == "ANGLE" && c.ContainsKey(b.To) && !c.ContainsKey(b.From!)) { az = Az(c[b.At].E, c[b.At].N, c[b.To].E, c[b.To].N) - b.Value; p = b.From; }
                if (p is null || az is null || Dist(b.At, p) is not { } d) continue;
                c[p] = Polar(b.At, az.Value, d);
                changed = true;
            }
            if (changed) continue;
            // giao hội cạnh: điểm chưa biết có cạnh tới 2 điểm đã biết → 2 nghiệm, chọn nghiệm khớp góc/hướng đo
            foreach (var p in names.Where(x => !c.ContainsKey(x)))
            {
                var nb = obs.Where(x => x.Kind == "DIST" && (x.At == p || x.To == p)).Select(x => x.At == p ? x.To : x.At).Where(c.ContainsKey).Distinct().Take(2).ToList();
                if (nb.Count < 2) continue;
                var (pa, pb) = (c[nb[0]], c[nb[1]]);
                double ra = Dist(p, nb[0])!.Value, rb = Dist(p, nb[1])!.Value;
                double dx = pb.E - pa.E, dy = pb.N - pa.N, dab = Math.Sqrt(dx * dx + dy * dy);
                if (dab < 1e-6 || dab > ra + rb || dab < Math.Abs(ra - rb)) continue;
                var aa = (ra * ra - rb * rb + dab * dab) / (2 * dab);
                var h = Math.Sqrt(Math.Max(0, ra * ra - aa * aa));
                double me = pa.E + aa * dx / dab, mn = pa.N + aa * dy / dab;
                (double E, double N)[] cand = [(me + h * dy / dab, mn - h * dx / dab), (me - h * dy / dab, mn + h * dx / dab)];
                double Score((double E, double N) q)
                {
                    double s = 0; var k = 0;
                    double AzQ(string a, string t) => Az(a == p ? q.E : c[a].E, a == p ? q.N : c[a].N, t == p ? q.E : c[t].E, t == p ? q.N : c[t].N);
                    foreach (var x in obs.Where(x => x.Kind == "ANGLE" && (x.At == p || x.To == p || x.From == p)))
                    {
                        if (new[] { x.At, x.To, x.From! }.Any(z => z != p && !c.ContainsKey(z))) continue;
                        s += Math.Abs(Wrap180(AzQ(x.At, x.To) - AzQ(x.At, x.From!) - x.Value)); k++;
                    }
                    var dirs = obs.Where(x => x.Kind == "DIR" && x.At == p && c.ContainsKey(x.To)).ToList();
                    for (var i = 1; i < dirs.Count; i++) { s += Math.Abs(Wrap180(AzQ(p, dirs[i].To) - AzQ(p, dirs[0].To) - (dirs[i].Value - dirs[0].Value))); k++; }
                    foreach (var st in obs.Where(x => x.Kind == "DIR" && x.To == p && c.ContainsKey(x.At)).Select(x => x.At).Distinct())
                    {
                        var r0 = obs.First(x => x.Kind == "DIR" && x.At == st && x.To == p);
                        var other = obs.FirstOrDefault(x => x.Kind == "DIR" && x.At == st && x.To != p && c.ContainsKey(x.To));
                        if (other is null) continue;
                        s += Math.Abs(Wrap180(AzQ(st, p) - AzQ(st, other.To) - (r0.Value - other.Value))); k++;
                    }
                    return k == 0 ? double.NaN : s;
                }
                double s1 = Score(cand[0]), s2 = Score(cand[1]);
                if (double.IsNaN(s1) || double.IsNaN(s2) || Math.Abs(s1 - s2) < 1e-6) continue;
                c[p] = s1 < s2 ? cand[0] : cand[1];
                changed = true;
                break;
            }
        }
        var missing = names.Where(x => !c.ContainsKey(x)).ToList();
        if (missing.Count > 0) throw new ToolException(Lx.T($"Không tự tính được tọa độ gần đúng cho: {string.Join(", ", missing.Take(10))} – nhập tọa độ gần đúng (E, N) cho các điểm này.",
            $"Approximate coordinates could not be computed for: {string.Join(", ", missing.Take(10))} – enter approximate coordinates (E, N) for these points."));
        computed = names.Where(x => !known.ContainsKey(x)).ToList();
        return c;
    }

    private static void Connected(List<string> pts, List<HzObs> obs)
    {
        var adj = pts.ToDictionary(p => p, _ => new List<string>());
        foreach (var b in obs)
        {
            adj[b.At].Add(b.To); adj[b.To].Add(b.At);
            if (b.From is { } f) { adj[b.At].Add(f); adj[f].Add(b.At); }
        }
        var seen = new HashSet<string> { pts[0] }; var st = new Stack<string>(); st.Push(pts[0]);
        while (st.Count > 0) foreach (var nb in adj[st.Pop()]) if (seen.Add(nb)) st.Push(nb);
        var lost = pts.Where(p => !seen.Contains(p)).ToList();
        if (lost.Count > 0) throw new ToolException(Lx.T($"Lưới bị tách rời – các điểm không nối với phần còn lại: {string.Join(", ", lost.Take(10))}.", $"The network is disconnected – points not linked to the rest: {string.Join(", ", lost.Take(10))}."));
    }

    // ------------------------------------------------------------------ đại số tuyến tính nhỏ
    private static double[,] Orthonormal(double[,] g)
    {
        int r = g.GetLength(0), k = g.GetLength(1);
        var q = (double[,])g.Clone();
        for (var j = 0; j < k; j++)
        {
            for (var p = 0; p < j; p++)
            {
                double dot = 0; for (var i = 0; i < r; i++) dot += q[i, j] * q[i, p];
                for (var i = 0; i < r; i++) q[i, j] -= dot * q[i, p];
            }
            double nn = 0; for (var i = 0; i < r; i++) nn += q[i, j] * q[i, j];
            nn = Math.Sqrt(nn);
            if (nn < 1e-12) throw new ToolException(Lx.T("Các điểm trùng nhau hoặc thẳng hàng – không xác định được gốc lưới tự do.", "Points coincide or are collinear – the free-network datum cannot be defined."));
            for (var i = 0; i < r; i++) q[i, j] /= nn;
        }
        return q;
    }

    /// <summary>S = I − G·(BᵀG)⁻¹·Bᵀ, B = G giữ lại các dòng tọa độ của tập gốc (cột datumCols là cột E; N = E + 1).</summary>
    private static double[,] SMatrix(double[,] g, IReadOnlyList<int> datumCols, int size)
    {
        var k = g.GetLength(1);
        var b = new double[size, k];
        foreach (var c in datumCols) for (var j = 0; j < k; j++) { b[c, j] = g[c, j]; b[c + 1, j] = g[c + 1, j]; }
        var btg = Mul(Transpose(b), g);
        var inv = Inverse(btg);
        var gInv = Mul(g, inv);
        var s = Mul(gInv, Transpose(b));
        for (var i = 0; i < size; i++) for (var j = 0; j < size; j++) s[i, j] = (i == j ? 1 : 0) - s[i, j];
        return s;
    }

    private static double[,] Inverse(double[,] a)
    {
        var n = a.GetLength(0);
        var m = new double[n, 2 * n];
        for (var i = 0; i < n; i++) { for (var j = 0; j < n; j++) m[i, j] = a[i, j]; m[i, n + i] = 1; }
        for (var c = 0; c < n; c++)
        {
            var piv = c;
            for (var r = c + 1; r < n; r++) if (Math.Abs(m[r, c]) > Math.Abs(m[piv, c])) piv = r;
            if (Math.Abs(m[piv, c]) < 1e-300) throw new ToolException(Lx.T("Các điểm gốc thẳng hàng – không xác định được gốc.", "The reference points are collinear – the datum cannot be defined."));
            if (piv != c) for (var j = 0; j < 2 * n; j++) (m[c, j], m[piv, j]) = (m[piv, j], m[c, j]);
            var d = m[c, c];
            for (var j = 0; j < 2 * n; j++) m[c, j] /= d;
            for (var r = 0; r < n; r++)
                if (r != c && m[r, c] != 0) { var f = m[r, c]; for (var j = 0; j < 2 * n; j++) m[r, j] -= f * m[c, j]; }
        }
        var inv = new double[n, n];
        for (var i = 0; i < n; i++) for (var j = 0; j < n; j++) inv[i, j] = m[i, n + j];
        return inv;
    }

    private static double[,] Mul(double[,] a, double[,] b)
    {
        int r = a.GetLength(0), k = a.GetLength(1), c = b.GetLength(1);
        var o = new double[r, c];
        for (var i = 0; i < r; i++)
            for (var x = 0; x < k; x++)
            {
                var av = a[i, x];
                if (av == 0) continue;
                for (var j = 0; j < c; j++) o[i, j] += av * b[x, j];
            }
        return o;
    }

    private static double[] MulV(double[,] a, double[] v)
    {
        var o = new double[a.GetLength(0)];
        for (var i = 0; i < o.Length; i++) { double s = 0; for (var j = 0; j < v.Length; j++) s += a[i, j] * v[j]; o[i] = s; }
        return o;
    }

    private static double[,] Transpose(double[,] a)
    {
        int r = a.GetLength(0), c = a.GetLength(1);
        var t = new double[c, r];
        for (var i = 0; i < r; i++) for (var j = 0; j < c; j++) t[j, i] = a[i, j];
        return t;
    }

    // ------------------------------------------------------------------ ổn định mốc 2D
    /// <summary>
    /// Hai chu kỳ đo trên cùng bộ điểm (tọa độ gần đúng dùng chung). Mỗi chu kỳ bình sai tự do; d = X₂ − X₁ (mm) trên điểm chung;
    /// S-chuyển đổi về tập mốc gốc D (khử 2 tịnh tiến + xoay); phép thử đồng dạng T = d_Dᵀ·Q_DD⁺·d_D / ((2k−3)·s0²) ~ F(2k−3, f₁+f₂).
    /// Bác bỏ → loại mốc mà bỏ đi làm T giảm nhiều nhất, lặp tới khi đạt. Mỗi điểm: T_i = d_iᵀ·Q_ii⁻¹·d_i / (2·s0²) ~ F(2, f).
    /// </summary>
    public static HzStabilityResult Stability(IReadOnlyList<HzPointIn> points, IReadOnlyList<HzObs> e1, IReadOnlyList<HzObs> e2, IReadOnlyList<string>? reference, HzOptions o)
    {
        static IEnumerable<string> Names(IReadOnlyList<HzObs> e) => e.SelectMany(b => b.From is null ? new[] { b.At?.Trim() ?? "", b.To?.Trim() ?? "" } : new[] { b.At?.Trim() ?? "", b.To?.Trim() ?? "", b.From.Trim() });
        var p1 = Names(e1).Distinct().ToList();
        var p2 = Names(e2).ToHashSet();
        var common = p1.Where(p2.Contains).ToList();
        if (common.Count < 3) throw new ToolException(Lx.T("Hai chu kỳ cần ít nhất 3 điểm chung để kiểm định ổn định.", "The two epochs need at least 3 common points for the stability test."));
        List<string> Order(IEnumerable<string> pts) => common.Concat(pts.Where(x => !common.Contains(x))).ToList();
        HzResult r1, r2;
        try { r1 = Adjust(points, e1, o, Order(p1), forceFree: true); }
        catch (ToolException ex) { throw new ToolException(Lx.T("Chu kỳ 1: ", "Epoch 1: ") + ex.Message); }
        // chu kỳ 2 dùng tọa độ chu kỳ 1 làm gần đúng (cùng hệ, xoay giữa hai gốc tự do rất nhỏ)
        var approx2 = r1.Points.Select(p => new HzPointIn(p.Point, p.E, p.N)).Concat(points.Where(p => r1.Points.All(q => q.Point != p.Name.Trim()))).ToList();
        try { r2 = Adjust(approx2, e2, o, Order(p2), forceFree: true); }
        catch (ToolException ex) { throw new ToolException(Lx.T("Chu kỳ 2: ", "Epoch 2: ") + ex.Message); }
        int c = common.Count;
        var d = new double[2 * c]; var qd = new double[2 * c, 2 * c];
        for (var i = 0; i < c; i++)
        {
            d[2 * i] = (r2.Points[i].E - r1.Points[i].E) * 1000;
            d[2 * i + 1] = (r2.Points[i].N - r1.Points[i].N) * 1000;
        }
        for (var i = 0; i < 2 * c; i++) for (var k = 0; k < 2 * c; k++) qd[i, k] = r1.Q[i, k] + r2.Q[i, k];
        var f = r1.Dof + r2.Dof;
        var s02 = (r1.Omega + r2.Omega) / f;
        var datum = reference is { Count: > 0 } ? reference.Select(x => x.Trim()).Where(common.Contains).Distinct().ToList() : common.ToList();
        if (datum.Count < 2) throw new ToolException(Lx.T("Cần ít nhất 2 mốc gốc nằm trong cả hai chu kỳ.", "At least 2 reference benchmarks must be in both epochs."));

        // không gian rỗng trên các điểm chung (tọa độ chu kỳ 1)
        double ce = r1.Points.Take(c).Average(p => p.E), cn = r1.Points.Take(c).Average(p => p.N);
        var g = new double[2 * c, 3];
        for (var i = 0; i < c; i++)
        {
            g[2 * i, 0] = 1; g[2 * i + 1, 1] = 1;
            g[2 * i, 2] = (r1.Points[i].N - cn) * 1000; g[2 * i + 1, 2] = -(r1.Points[i].E - ce) * 1000;
        }
        (double[] ds, double[,] qs) Transform(List<string> dset)
        {
            var s = SMatrix(g, dset.Select(x => 2 * common.IndexOf(x)).ToList(), 2 * c);
            return (MulV(s, d), Mul(Mul(s, qd), Transpose(s)));
        }
        double T(List<string> dset)
        {
            var (ds, qs) = Transform(dset);
            var idx = dset.SelectMany(x => new[] { 2 * common.IndexOf(x), 2 * common.IndexOf(x) + 1 }).ToList();
            var k2 = idx.Count;
            var gd = new double[k2, 3];
            for (var i = 0; i < k2; i++) for (var j = 0; j < 3; j++) gd[i, j] = g[idx[i], j];
            gd = Orthonormal(gd);
            var qdd = new double[k2, k2]; double tr = 0;
            for (var i = 0; i < k2; i++) { for (var j = 0; j < k2; j++) qdd[i, j] = qs[idx[i], idx[j]]; tr += qdd[i, i]; }
            var lam = tr / k2;
            for (var i = 0; i < k2; i++) for (var j = 0; j < k2; j++) for (var z = 0; z < 3; z++) qdd[i, j] += lam * gd[i, z] * gd[j, z];
            var dd = idx.Select(i => ds[i]).ToArray();
            return LinAlg.Quad(dd, LinAlg.InverseSpd(qdd)) / ((k2 - 3) * s02);
        }
        double Crit(int k) => Dist.FQuantile(1 - o.Alpha, 2 * k - 3, f);
        var steps = new List<string>(); var unstable = new List<string>();
        var t = T(datum); var crit = Crit(datum.Count);
        var t0 = t; var crit0 = crit;
        steps.Add(Lx.T($"Kiểm định đồng dạng trên {datum.Count} mốc gốc ({string.Join(", ", datum)}), bậc tự do {2 * datum.Count - 3}: T = {t:0.000}, F tới hạn = {crit:0.000} → {(t <= crit ? "ĐẠT – các mốc gốc ổn định" : "KHÔNG ĐẠT – có mốc gốc dịch chuyển")}.",
            $"Congruence test on {datum.Count} reference benchmarks ({string.Join(", ", datum)}), {2 * datum.Count - 3} degrees of freedom: T = {t:0.000}, critical F = {crit:0.000} → {(t <= crit ? "PASSED – the references are stable" : "FAILED – a reference benchmark has moved")}."));
        while (t > crit && datum.Count > 2)
        {
            var best = datum.Select(x => (x, tv: T(datum.Where(y => y != x).ToList()))).OrderBy(z => z.tv).First();
            datum.Remove(best.x); unstable.Add(best.x);
            t = T(datum); crit = Crit(datum.Count);
            steps.Add(Lx.T($"Loại {best.x} khỏi tập mốc gốc → T = {t:0.000}, F tới hạn = {crit:0.000} → {(t <= crit ? "ĐẠT" : "vẫn chưa đạt")}.",
                $"Exclude {best.x} from the references → T = {t:0.000}, critical F = {crit:0.000} → {(t <= crit ? "PASSED" : "still not passed")}."));
        }
        var notes = new List<string>();
        if (t > crit) notes.Add(Lx.T("Chỉ còn 2 mốc gốc mà vẫn chưa đạt đồng dạng – không xác định được mốc ổn định; cần thêm mốc gốc hoặc kiểm tra số liệu.", "Only 2 references left and congruence still fails – stable benchmarks cannot be identified; add references or check the data."));
        var (dsF, qsF) = Transform(datum);
        var c2 = Dist.FQuantile(1 - o.Alpha, 2, f);
        var pts = common.Select((pt, i) =>
        {
            double de = dsF[2 * i], dn = dsF[2 * i + 1];
            double qee = qsF[2 * i, 2 * i], qnn = qsF[2 * i + 1, 2 * i + 1], qen = qsF[2 * i, 2 * i + 1];
            var eps = 1e-9 * Math.Max(1e-12, qee + qnn);
            double a = qee + eps, b = qnn + eps, det = a * b - qen * qen;
            var ti = det <= 0 ? 0 : (b * de * de - 2 * qen * de * dn + a * dn * dn) / det / (2 * s02);
            var code = datum.Contains(pt) ? "STABLE" : unstable.Contains(pt) ? (ti > c2 ? "REF_MOVED" : "REF_SMALL") : ti > c2 ? "MOVED" : "NOT_PROVEN";
            return new HzStabilityPoint(pt, de, dn, Math.Sqrt(de * de + dn * dn), Az(0, 0, de, dn), Math.Sqrt(s02 * Math.Max(0, qee + qnn)), ti, c2, LevelingNetwork.StatusText(code), code);
        }).ToList();
        notes.Add(Lx.T($"Chuyển dịch ngang tính so với các mốc ổn định ({string.Join(", ", datum)}) – đã khử tịnh tiến và xoay giữa hai chu kỳ; phương vị tính từ hướng Bắc theo chiều kim đồng hồ.",
            $"Horizontal displacements refer to the stable benchmarks ({string.Join(", ", datum)}) – translation and rotation between epochs removed; azimuth clockwise from North."));
        return new HzStabilityResult(r1, r2, datum, unstable, t0, crit0, t <= crit, Math.Sqrt(s02), f, pts, steps, notes);
    }
}
