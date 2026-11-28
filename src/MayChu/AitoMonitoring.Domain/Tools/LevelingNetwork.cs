namespace AitoMonitoring.Domain.Tools;

/// <summary>Chênh cao đo: H(To) − H(From) = Dh (m), chiều dài tuyến L (km) để tính trọng số.</summary>
public sealed record LevelObs(string From, string To, double Dh, double LengthKm);
/// <summary>Điểm gốc cố định (độ cao đã biết, m).</summary>
public sealed record LevelFixed(string Point, double Height);
/// <summary>σ_km: sai số trung phương chênh cao trên 1 km (mm/√km). Fixed rỗng → lưới tự do (gốc = trọng tâm các điểm, độ cao gần đúng ApproxHeight).</summary>
public sealed record LevelOptions(double SigmaKmMm = 1.0, double Alpha = 0.05, double ApproxHeight = 0);

public sealed record LevelPoint(string Point, double Height, double SigmaMm, bool Fixed);
/// <summary>Suspect: trị đo có |w| lớn nhất và vượt tới hạn (Baarda – mỗi lần chỉ kết luận MỘT trị đo); OverCritical: vượt tới hạn (có thể do ảnh hưởng lan từ trị đo nghi sai).</summary>
public sealed record LevelResidual(int Index, string From, string To, double Dh, double LengthKm, double VMm, double AdjustedDh, double Redundancy, double W, bool Suspect, bool OverCritical = false);
public sealed record LevelResult(IReadOnlyList<LevelPoint> Points, IReadOnlyList<LevelResidual> Residuals, int N, int Unknowns, int Dof, bool FreeNetwork,
    double S0, double Chi2, double Chi2Lo, double Chi2Hi, bool GlobalTestPassed, double WCritical, IReadOnlyList<string> Notes)
{
    /// <summary>Q của các ẩn (mm²/đơn vị trọng số), theo thứ tự Points – dùng cho kiểm định ổn định.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public double[,] Q { get; init; } = new double[0, 0];
    [System.Text.Json.Serialization.JsonIgnore] public double Omega { get; init; }
}

/// <summary>Code: STABLE (mốc ổn định – gốc) · REF_MOVED (mốc gốc dịch chuyển có ý nghĩa) · REF_SMALL (mốc gốc bị loại, dịch nhỏ) · MOVED · NOT_PROVEN.</summary>
public sealed record StabilityPoint(string Point, double D1, double D2, double DisplacementMm, double SigmaMm, double TestValue, double Critical, string Status, string Code = "");
public sealed record StabilityResult(LevelResult Epoch1, LevelResult Epoch2, IReadOnlyList<string> Datum, IReadOnlyList<string> Unstable,
    double GlobalT, double GlobalCritical, bool CongruentAfter, double S0Pooled, int DofPooled, IReadOnlyList<StabilityPoint> Points, IReadOnlyList<string> Steps, IReadOnlyList<string> Notes);

/// <summary>
/// Bình sai lưới thủy chuẩn (độ cao) theo bình phương tối thiểu, trọng số p = 1/(σ_km²·L):
/// điểm gốc cố định hoặc lưới tự do (S-chuyển đổi về trọng tâm), sai số trung phương, kiểm định toàn cục χ² (σ0 tiên nghiệm = 1),
/// phát hiện sai số thô theo phép thử w của Baarda (giá trị tới hạn 3,29 ứng α0 = 0,001, β = 80 %), số dư thừa rᵢ.
/// Kiểm định ổn định mốc giữa hai chu kỳ: phép thử đồng dạng F trên tập mốc gốc, loại dần mốc làm giảm thống kê nhiều nhất
/// (định vị điểm không ổn định), sau đó thử từng điểm F(1, f).
/// </summary>
public static class LevelingNetwork
{
    public const double WCritical = 3.29;

    /// <summary>Tên kết luận theo mã (dùng chung lưới độ cao và lưới mặt bằng).</summary>
    public static string StatusText(string code) => code switch
    {
        "STABLE" => Lx.T("Mốc ổn định (dùng làm gốc)", "Stable benchmark (reference)"),
        "REF_MOVED" => Lx.T("Mốc gốc KHÔNG ổn định – dịch chuyển có ý nghĩa", "Reference NOT stable – significant displacement"),
        "REF_SMALL" => Lx.T("Mốc gốc bị loại – dịch chuyển nhỏ", "Reference excluded – small displacement"),
        "MOVED" => Lx.T("Dịch chuyển có ý nghĩa", "Significant displacement"),
        _ => Lx.T("Chưa đủ căn cứ dịch chuyển", "No significant displacement"),
    };

    public static LevelResult Adjust(IReadOnlyList<LevelObs> obs, IReadOnlyList<LevelFixed> fixedPts, LevelOptions o, IReadOnlyList<string>? order = null)
    {
        if (!(o.SigmaKmMm > 0)) throw new ToolException(Lx.T("Sai số trung phương trên 1 km phải dương.", "The standard deviation per km must be positive."));
        if (obs.Count == 0) throw new ToolException(Lx.T("Chưa có trị đo chênh cao.", "No height difference observations."));
        for (var i = 0; i < obs.Count; i++)
        {
            var b = obs[i];
            if (string.IsNullOrWhiteSpace(b.From) || string.IsNullOrWhiteSpace(b.To)) throw new ToolException(Lx.T($"Trị đo {i + 1}: thiếu tên điểm.", $"Observation {i + 1}: missing point name."));
            if (b.From == b.To) throw new ToolException(Lx.T($"Trị đo {i + 1}: điểm đầu và cuối trùng nhau ({b.From}).", $"Observation {i + 1}: start and end point are the same ({b.From})."));
            if (!(b.LengthKm > 0)) throw new ToolException(Lx.T($"Trị đo {i + 1} ({b.From}→{b.To}): chiều dài tuyến phải dương.", $"Observation {i + 1} ({b.From}→{b.To}): line length must be positive."));
            if (!double.IsFinite(b.Dh)) throw new ToolException(Lx.T($"Trị đo {i + 1}: chênh cao không hợp lệ.", $"Observation {i + 1}: invalid height difference."));
        }
        var all = order?.ToList() ?? obs.SelectMany(b => new[] { b.From, b.To }).Distinct().ToList();
        foreach (var f in fixedPts) if (!all.Contains(f.Point)) throw new ToolException(Lx.T($"Điểm gốc {f.Point} không có trong trị đo.", $"Fixed point {f.Point} does not appear in the observations."));
        Connected(all, obs);
        var free = fixedPts.Count == 0;
        var fixedSet = fixedPts.ToDictionary(f => f.Point, f => f.Height);
        // lưới tự do: cố định tạm điểm đầu (0 mm), sau đó S-chuyển đổi về trọng tâm
        var anchor = free ? all[0] : null;
        var unknown = all.Where(x => !fixedSet.ContainsKey(x) && x != anchor).ToList();
        if (unknown.Count == 0) throw new ToolException(Lx.T("Không có điểm cần xác định độ cao.", "There is no point whose height needs to be determined."));
        int n = obs.Count, u = unknown.Count;
        var col = unknown.Select((x, i) => (x, i)).ToDictionary(t => t.x, t => t.i);
        var a = new double[n, u]; var l = new double[n]; var pw = new double[n];
        for (var i = 0; i < n; i++)
        {
            var b = obs[i];
            var rhs = b.Dh * 1000; // mm
            if (col.TryGetValue(b.To, out var jt)) a[i, jt] = 1; else rhs += (fixedSet.TryGetValue(b.To, out var ht) ? -ht * 1000 : 0);
            if (col.TryGetValue(b.From, out var jf)) a[i, jf] = -1; else rhs += (fixedSet.TryGetValue(b.From, out var hf) ? hf * 1000 : 0);
            l[i] = rhs;
            pw[i] = 1 / (o.SigmaKmMm * o.SigmaKmMm * b.LengthKm);
        }
        var ls = n > u ? LinAlg.LeastSquares(a, l, pw) : throw new ToolException(Lx.T($"Lưới không có trị đo thừa ({n} trị đo, {u} ẩn) – không bình sai được, cần đo thêm tuyến khép.", $"The network has no redundant observations ({n} observations, {u} unknowns) – it cannot be adjusted; measure closing lines."));
        // véc-tơ độ cao (mm) theo thứ tự all + Q đầy đủ
        int m = all.Count;
        var xh = new double[m]; var q = new double[m, m];
        for (var i = 0; i < m; i++)
        {
            var pi = all[i];
            xh[i] = col.TryGetValue(pi, out var ci) ? ls.X[ci] : fixedSet.TryGetValue(pi, out var h) ? h * 1000 : 0;
            for (var k = 0; k < m; k++)
                if (col.TryGetValue(pi, out var a1) && col.TryGetValue(all[k], out var a2)) q[i, k] = ls.Qxx[a1, a2];
        }
        if (free)
        {
            // S-chuyển đổi về trọng tâm mọi điểm: x_S = S·x, Q_S = S·Q·Sᵀ, S = I − 1·(1/m)·1ᵀ
            var mean = xh.Average();
            for (var i = 0; i < m; i++) xh[i] = xh[i] - mean + o.ApproxHeight * 1000;
            q = STransform(q, Enumerable.Range(0, m).ToList());
        }
        var dof = ls.Dof;
        var s0 = Math.Sqrt(ls.Omega / dof);
        var chi2 = ls.Omega; // σ0 tiên nghiệm = 1
        double lo = Dist.ChiSquareQuantile(o.Alpha / 2, dof), hi = Dist.ChiSquareQuantile(1 - o.Alpha / 2, dof);
        var pass = chi2 >= lo && chi2 <= hi;
        var pts = all.Select((pt, i) => new LevelPoint(pt, xh[i] / 1000, fixedSet.ContainsKey(pt) ? 0 : s0 * Math.Sqrt(Math.Max(0, q[i, i])), fixedSet.ContainsKey(pt))).ToList();
        // Qvv = P⁻¹ − A·Qxx·Aᵀ (đường chéo)
        var res = new List<LevelResidual>();
        for (var i = 0; i < n; i++)
        {
            double aqa = 0;
            for (var j = 0; j < u; j++) for (var k = 0; k < u; k++) aqa += a[i, j] * ls.Qxx[j, k] * a[i, k];
            var qvv = Math.Max(1e-15, 1 / pw[i] - aqa);
            var r = qvv * pw[i];
            var w = ls.V[i] / Math.Sqrt(qvv);
            var b = obs[i];
            res.Add(new LevelResidual(i + 1, b.From, b.To, b.Dh, b.LengthKm, ls.V[i], b.Dh + ls.V[i] / 1000, r, r < 1e-6 ? 0 : w, false, r >= 1e-6 && Math.Abs(w) > WCritical));
        }
        // phát hiện sai số thô từng bước (Baarda): chỉ kết luận trị đo có |w| lớn nhất
        var top = res.Where(x => x.OverCritical).OrderByDescending(x => Math.Abs(x.W)).FirstOrDefault();
        if (top is not null) res[top.Index - 1] = top with { Suspect = true };
        var notes = new List<string>();
        if (!pass) notes.Add(chi2 > hi
            ? Lx.T($"Kiểm định toàn cục KHÔNG đạt: χ² = {chi2:0.00} > {hi:0.00} – sai số đo lớn hơn độ chính xác khai báo ({o.SigmaKmMm} mm/√km) hoặc có sai số thô.",
                   $"Global test FAILED: χ² = {chi2:0.00} > {hi:0.00} – measurement errors exceed the declared precision ({o.SigmaKmMm} mm/√km) or there is a blunder.")
            : Lx.T($"Kiểm định toàn cục: χ² = {chi2:0.00} < {lo:0.00} – độ chính xác khai báo ({o.SigmaKmMm} mm/√km) có thể quá bi quan.",
                   $"Global test: χ² = {chi2:0.00} < {lo:0.00} – the declared precision ({o.SigmaKmMm} mm/√km) may be too pessimistic."));
        var worst = res.FirstOrDefault(r => r.Suspect);
        if (worst is not null)
        {
            notes.Add(Lx.T($"Nghi sai số thô ở trị đo {worst.Index} ({worst.From}→{worst.To}): |w| = {Math.Abs(worst.W):0.00} > {WCritical}. Loại trị đo này rồi bình sai lại (mỗi lần chỉ loại một trị đo).",
                $"Suspected blunder in observation {worst.Index} ({worst.From}→{worst.To}): |w| = {Math.Abs(worst.W):0.00} > {WCritical}. Remove it and adjust again (one observation at a time)."));
            var spill = res.Count(r => r.OverCritical && !r.Suspect);
            if (spill > 0) notes.Add(Lx.T($"{spill} trị đo khác cũng vượt tới hạn – thường do ảnh hưởng lan từ trị đo {worst.Index}; kiểm tra lại sau khi loại trị đo này.",
                $"{spill} other observations also exceed the critical value – usually spill-over from observation {worst.Index}; re-check after removing it."));
        }
        var weak = res.Where(r => r.Redundancy < 0.1).ToList();
        if (weak.Count > 0) notes.Add(Lx.T($"{weak.Count} trị đo có số dư thừa < 0,1 (ít được kiểm tra – sai số thô ở đó khó phát hiện): {string.Join(", ", weak.Take(6).Select(r => r.Index))}.",
            $"{weak.Count} observations have redundancy < 0.1 (poorly controlled – blunders there are hard to detect): {string.Join(", ", weak.Take(6).Select(r => r.Index))}."));
        if (free) notes.Add(Lx.T("Lưới tự do: độ cao xác định so với trọng tâm các điểm (cộng độ cao gần đúng khai báo) – dùng để so sánh chu kỳ, không phải độ cao tuyệt đối.",
            "Free network: heights refer to the centroid of all points (plus the declared approximate height) – for comparing epochs, not absolute heights."));
        return new LevelResult(pts, res, n, u, dof, free, s0, chi2, lo, hi, pass, WCritical, notes) { Q = q, Omega = ls.Omega };
    }

    /// <summary>S-chuyển đổi hiệp phương sai lưới độ cao về gốc là trọng tâm tập datum D: Q_S = S·Q·Sᵀ, S = I − 1·e_Dᵀ/|D|.</summary>
    public static double[,] STransform(double[,] q, IReadOnlyList<int> datum)
    {
        int m = q.GetLength(0), k = datum.Count;
        var s = new double[m, m];
        for (var i = 0; i < m; i++) { s[i, i] = 1; foreach (var d in datum) s[i, d] -= 1.0 / k; }
        var t = new double[m, m]; var r = new double[m, m];
        for (var i = 0; i < m; i++) for (var j = 0; j < m; j++) { double acc = 0; for (var x = 0; x < m; x++) acc += s[i, x] * q[x, j]; t[i, j] = acc; }
        for (var i = 0; i < m; i++) for (var j = 0; j < m; j++) { double acc = 0; for (var x = 0; x < m; x++) acc += t[i, x] * s[j, x]; r[i, j] = acc; }
        return r;
    }

    private static void Connected(List<string> pts, IReadOnlyList<LevelObs> obs)
    {
        var adj = pts.ToDictionary(p => p, _ => new List<string>());
        foreach (var b in obs) { adj[b.From].Add(b.To); adj[b.To].Add(b.From); }
        var seen = new HashSet<string> { pts[0] }; var st = new Stack<string>(); st.Push(pts[0]);
        while (st.Count > 0) foreach (var nb in adj[st.Pop()]) if (seen.Add(nb)) st.Push(nb);
        var lost = pts.Where(p => !seen.Contains(p)).ToList();
        if (lost.Count > 0) throw new ToolException(Lx.T($"Lưới bị tách rời – các điểm không nối với phần còn lại: {string.Join(", ", lost.Take(10))}.", $"The network is disconnected – points not linked to the rest: {string.Join(", ", lost.Take(10))}."));
    }

    /// <summary>
    /// Kiểm định ổn định giữa hai chu kỳ: mỗi chu kỳ bình sai tự do; d = x₂ − x₁ trên điểm chung; phép thử đồng dạng
    /// T = d_Dᵀ·Q_DD⁺·d_D / ((k−1)·s0²) ~ F(k−1, f₁+f₂) trên tập mốc gốc D (S-chuyển đổi về trọng tâm D).
    /// Bác bỏ → loại mốc mà bỏ đi làm T giảm nhiều nhất, lặp lại tới khi đạt (định vị mốc dịch chuyển).
    /// Mỗi điểm còn lại: T_i = d_i²/(s0²·Q_ii) ~ F(1, f).
    /// </summary>
    public static StabilityResult Stability(IReadOnlyList<LevelObs> e1, IReadOnlyList<LevelObs> e2, IReadOnlyList<string>? reference, LevelOptions o)
    {
        var p1 = e1.SelectMany(b => new[] { b.From, b.To }).Distinct().ToList();
        var p2 = e2.SelectMany(b => new[] { b.From, b.To }).Distinct().ToHashSet();
        var common = p1.Where(p2.Contains).ToList();
        if (common.Count < 3) throw new ToolException(Lx.T("Hai chu kỳ cần ít nhất 3 điểm chung để kiểm định ổn định.", "The two epochs need at least 3 common points for the stability test."));
        // cùng thứ tự điểm: điểm chung trước (điểm neo tạm = điểm chung đầu tiên cho cả hai chu kỳ)
        List<string> Order(IEnumerable<string> pts) => common.Concat(pts.Where(x => !common.Contains(x))).ToList();
        var r1 = Adjust(e1, [], o with { ApproxHeight = 0 }, Order(p1));
        var r2 = Adjust(e2, [], o with { ApproxHeight = 0 }, Order(p2));
        int c = common.Count;
        var d = new double[c]; var qd = new double[c, c];
        for (var i = 0; i < c; i++)
        {
            d[i] = (r2.Points[i].Height - r1.Points[i].Height) * 1000;
            for (var k = 0; k < c; k++) qd[i, k] = r1.Q[i, k] + r2.Q[i, k];
        }
        var f = r1.Dof + r2.Dof;
        var s02 = (r1.Omega + r2.Omega) / f;
        var datum = (reference is { Count: > 0 } ? reference.Where(common.Contains).Distinct().ToList() : common.ToList());
        if (datum.Count < 2) throw new ToolException(Lx.T("Cần ít nhất 2 mốc gốc nằm trong cả hai chu kỳ.", "At least 2 reference benchmarks must be in both epochs."));
        var steps = new List<string>();
        var unstable = new List<string>();
        double T(List<string> dset)
        {
            var idx = dset.Select(x => common.IndexOf(x)).ToList();
            var k = idx.Count;
            var mean = idx.Average(i => d[i]);
            var dd = idx.Select(i => d[i] - mean).ToArray();
            var qs = STransform(qd, idx);
            var qdd = new double[k, k];
            for (var i = 0; i < k; i++) for (var j = 0; j < k; j++) qdd[i, j] = qs[idx[i], idx[j]] + 1.0 / k; // Q + 11ᵀ/k (khử hạng thiếu 1)
            return LinAlg.Quad(dd, LinAlg.InverseSpd(qdd)) / ((k - 1) * s02);
        }
        double Crit(int k) => Dist.FQuantile(1 - o.Alpha, k - 1, f);
        var t = T(datum); var crit = Crit(datum.Count);
        var t0 = t; var crit0 = crit;
        steps.Add(Lx.T($"Kiểm định đồng dạng trên {datum.Count} mốc gốc ({string.Join(", ", datum)}): T = {t:0.000}, F tới hạn = {crit:0.000} → {(t <= crit ? "ĐẠT – các mốc gốc ổn định" : "KHÔNG ĐẠT – có mốc gốc dịch chuyển")}.",
            $"Congruence test on {datum.Count} reference benchmarks ({string.Join(", ", datum)}): T = {t:0.000}, critical F = {crit:0.000} → {(t <= crit ? "PASSED – the references are stable" : "FAILED – a reference benchmark has moved")}."));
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
        // S-chuyển đổi về tập mốc ổn định, thử từng điểm
        var didx = datum.Select(x => common.IndexOf(x)).ToList();
        var mu = didx.Average(i => d[i]);
        var qsf = STransform(qd, didx);
        var c1 = Dist.FQuantile(1 - o.Alpha, 1, f);
        var points = common.Select((pt, i) =>
        {
            var di = d[i] - mu; var qi = Math.Max(1e-15, qsf[i, i]);
            var ti = di * di / (s02 * qi);
            var code = datum.Contains(pt) ? "STABLE" : unstable.Contains(pt) ? (ti > c1 ? "REF_MOVED" : "REF_SMALL") : ti > c1 ? "MOVED" : "NOT_PROVEN";
            return new StabilityPoint(pt, r1.Points[i].Height * 1000, r2.Points[i].Height * 1000, di, Math.Sqrt(s02 * qi), ti, c1, StatusText(code), code);
        }).ToList();
        if (f == 0) notes.Add(Lx.T("Hai chu kỳ không có trị đo thừa – không kiểm định được.", "The two epochs have no redundant observations – no test possible."));
        notes.Add(Lx.T($"Chuyển dịch tính so với trọng tâm các mốc ổn định ({string.Join(", ", datum)}); dương = điểm đi lên.", $"Displacements refer to the centroid of the stable benchmarks ({string.Join(", ", datum)}); positive = upward."));
        return new StabilityResult(r1, r2, datum, unstable, t0, crit0, t <= crit, Math.Sqrt(s02), f, points, steps, notes);
    }
}
