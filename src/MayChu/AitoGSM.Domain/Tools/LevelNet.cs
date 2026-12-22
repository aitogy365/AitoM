namespace AitoGSM.Domain.Tools;

/// <summary>Trị đo chênh cao: H(To) − H(From) = DhM (m); Weight = số trạm máy (theo trạm) hoặc chiều dài km (theo chiều dài).</summary>
public sealed record LnObs(string From, string To, double DhM, double Weight);
/// <summary>Điểm độ cao gốc: phụ thuộc = mốc cố định; tự do = mốc chuẩn, độ cao chu kỳ trước (đánh giá ổn định).</summary>
public sealed record LnBenchmark(string Point, double HM);
/// <summary>Tuyến kiểm tra khép: dãy điểm (khép kín khi điểm đầu = điểm cuối; nối hai điểm gốc khác nhau = tuyến phụ thuộc).</summary>
public sealed record LnRoute(IReadOnlyList<string> Points);

/// <summary>
/// Free: bình sai tự do + đánh giá ổn định mốc chuẩn. ByStation: trọng số p = 1/n (Mo mm/trạm) – false: p = 1/L (Mo mm/√km).
/// ClosureCoef: hạn sai khép = ClosureCoef·√[n] (hoặc √L) mm. StabilityMm: tiêu chuẩn ổn định S (mm). AutoDatum: tự loại mốc không ổn định khỏi định vị.
/// AutoRoutes: không khai tuyến → tự tạo các tuyến khép (≤ MaxRoutePoints điểm). CheckInvalid: báo điểm treo, đoạn đo lặp lệch lớn.
/// PrevSigmaMm (TL-13): sai số trung phương độ cao mốc chuẩn chu kỳ trước (mm, coi độc lập) – null: coi chu kỳ trước cùng độ chính xác chu kỳ này
/// (Σ_trước = Mo²·Q); 0: coi độ cao chu kỳ trước không sai số. Alpha: mức ý nghĩa kiểm định đồng dạng F.
/// </summary>
public sealed record LnOptions(bool Free = false, bool ByStation = true, double ClosureCoef = 2, double StabilityMm = 1, bool AutoDatum = true,
    bool AutoRoutes = true, int MaxRoutePoints = 30, bool CheckInvalid = true, bool PreferForward = true, bool AcceptPartial = true, bool Legacy = false,
    double? PrevSigmaMm = null, double Alpha = 0.05);

public sealed record LnPoint(string Point, double HM, double SigmaMm, bool Benchmark);
public sealed record LnResidual(int Index, string From, string To, double DhM, double VM, double AdjM, double SigmaMm, double Weight);
/// <summary>
/// Code (tiêu chuẩn S – TCVN 9360:2024 (15)): STABLE · SUBSIDENCE (lún) · UPLIFT (trồi) · UNRESOLVED (còn 2 mốc định vị lệch ±x &gt; S – không phân định được). InDatum: dùng định vị lưới.
/// TL-13 – kiểm định thống kê từng mốc: SigmaDevMm = σ của độ lệch (sai số chu kỳ này + chu kỳ trước, S-chuyển đổi về tập định vị);
/// T = δ²/σδ² ~ F(1, f); FCrit = F(1 − α; 1, f); Moved = T &gt; FCrit (dịch chuyển có ý nghĩa thống kê).
/// </summary>
public sealed record LnStability(string Point, double HM, double DevMm, double SigmaMm, string Code, string Status, bool InDatum,
    double? SigmaDevMm = null, double? T = null, double? FCrit = null, bool? Moved = null);
/// <summary>
/// TL-13 – kiểm định đồng dạng trên tập mốc chuẩn: T = δᵀ·Σ⁺·δ/(k − 1) ~ F(k − 1, f), Σ = Mo²·Q (chu kỳ này) + Σ_trước, S-chuyển đổi về trọng tâm tập mốc
/// (Σ⁺ qua Σ + 11ᵀ/k vì δ có tổng 0). Bác bỏ → loại mốc mà bỏ đi làm T giảm nhiều nhất, lặp tới khi đạt hoặc còn 2 mốc
/// (Unresolved = còn 2 mốc vẫn không đạt – không phân định được). K0/T0/Crit0: lần thử đầu trên mọi mốc; Datum: tập đồng dạng cuối; Excluded: mốc bị loại theo thứ tự.
/// </summary>
public sealed record LnCongruence(int K0, double T0, double Crit0, double T, double Crit, int Dof, double Alpha, bool Ok, bool Unresolved,
    IReadOnlyList<string> Datum, IReadOnlyList<string> Excluded, double? PrevSigmaMm, IReadOnlyList<string> Steps);
/// <summary>Kind: LOOP – vòng khép kín · FIXED – tuyến phụ thuộc nối hai điểm gốc cố định (lưới phụ thuộc) · COMPARE – lưới tự do, tuyến nối hai mốc chuẩn:
/// W = chênh lệch so với độ cao chu kỳ trước, chỉ để so sánh chu kỳ, KHÔNG kết luận đạt / không đạt (TL-12) · OPEN – tuyến hở không tính được khép.</summary>
public sealed record LnRouteCheck(int Index, IReadOnlyList<string> Points, int Segments, double SumWeight, double? WhMm, double LimitMm, bool Ok,
    IReadOnlyList<string> Suspects, string? Note, string Kind = "LOOP");
public sealed record LnResult(bool Free, bool ByStation, int Benchmarks, int NewPoints, int Observations, double ClosureCoef,
    IReadOnlyList<LnBenchmark> Initial, IReadOnlyList<LnStability> Stability, double StabilityMm, IReadOnlyList<LnPoint> Points,
    IReadOnlyList<LnResidual> Residuals, double Mo, int Dof, LnPoint? MaxH, LnPoint? MinH, LnResidual? MaxDh, LnResidual? MinDh,
    int Stable, int Unstable, IReadOnlyList<LnRouteCheck> Routes, bool RoutesGenerated, IReadOnlyList<string> Warnings, IReadOnlyList<string> Steps,
    bool Standard = false, double SigmaPrioriMm = 0, GlobalTest? Global = null, IReadOnlyList<ObsTest>? Tests = null, LnCongruence? Congruence = null);

/// <summary>
/// Bình sai lưới độ cao theo mẫu HHMaps 2019 và TCVN 9360:2024 (chủ dự án 28/11/2026).
/// Phụ thuộc: mốc gốc cố định, bình sai gián tiếp chặt chẽ (Phụ lục H). Tự do: lưới tự do định vị theo các mốc chuẩn ổn định –
/// tổng độ lệch độ cao của các mốc ổn định so với độ cao chu kỳ trước bằng 0; mốc có |độ lệch| &gt; S bị loại khỏi định vị, lặp tới khi các mốc
/// định vị đều ổn định (10.2.3 công thức (14)/(15), Phụ lục G). Sai số: Mo = √([pvv]/(n − k)) (16), m_H = Mo·√(1/P_H) (17).
/// </summary>
public static class LevelNet
{
    public static LnResult Adjust(IReadOnlyList<LnObs> obsIn, IReadOnlyList<LnBenchmark> benchIn, IReadOnlyList<LnRoute>? routesIn, LnOptions o)
    {
        if (!(o.ClosureCoef > 0)) throw new ToolException(Lx.T("Chỉ tiêu sai số khép phải dương.", "The closure tolerance coefficient must be positive."));
        if (o.Free && !(o.StabilityMm > 0)) throw new ToolException(Lx.T("Tiêu chuẩn độ ổn định phải dương.", "The stability criterion must be positive."));
        var obs = new List<LnObs>();
        for (var i = 0; i < obsIn.Count; i++)
        {
            var b = obsIn[i];
            var f = b.From?.Trim() ?? ""; var t = b.To?.Trim() ?? "";
            if (f.Length == 0 || t.Length == 0) throw new ToolException(Lx.T($"Chênh cao {i + 1}: thiếu tên điểm.", $"Height difference {i + 1}: missing point name."));
            if (f == t) throw new ToolException(Lx.T($"Chênh cao {i + 1}: điểm trước và điểm sau trùng nhau ({f}).", $"Height difference {i + 1}: from and to point are the same ({f})."));
            if (!double.IsFinite(b.DhM)) throw new ToolException(Lx.T($"Chênh cao {i + 1}: giá trị không hợp lệ.", $"Height difference {i + 1}: invalid value."));
            if (!(b.Weight > 0)) throw new ToolException(o.ByStation
                ? Lx.T($"Chênh cao {i + 1} ({f}→{t}): số trạm máy phải dương.", $"Height difference {i + 1} ({f}→{t}): number of stations must be positive.")
                : Lx.T($"Chênh cao {i + 1} ({f}→{t}): chiều dài phải dương.", $"Height difference {i + 1} ({f}→{t}): length must be positive."));
            obs.Add(new LnObs(f, t, b.DhM, b.Weight));
        }
        if (obs.Count == 0) throw new ToolException(Lx.T("Chưa có chênh cao đo.", "No measured height differences."));
        var bench = new List<LnBenchmark>(); var benchRow = new Dictionary<string, int>();
        for (var bi = 0; bi < benchIn.Count; bi++)
        {
            var b = benchIn[bi];
            var p = b.Point?.Trim() ?? "";
            if (p.Length == 0) continue;
            benchRow.TryAdd(p, bi);
            if (!double.IsFinite(b.HM)) throw new ToolException(Lx.T($"Độ cao gốc {p} không hợp lệ.", $"Invalid reference height for {p}."));
            if (bench.Any(x => x.Point == p)) throw new ToolException(Lx.T($"Điểm gốc {p} khai hai lần.", $"Reference point {p} is listed twice."));
            bench.Add(new LnBenchmark(p, b.HM));
        }
        var names = obs.SelectMany(b => new[] { b.From, b.To }).Distinct().ToList();
        var warnings = new List<string>(); var steps = new List<string>();
        // 03/12/2026 (chủ dự án): kiểm tra điều kiện trước – điểm gốc thừa, phần lưới hở được tách ra và chỉ rõ dòng; người dùng xác nhận thì bình sai phần đạt
        var screen = Screen(ref obs, ref names, bench, benchRow, o.Free);
        if (screen.Issues.Count > 0 && !o.AcceptPartial) throw new NetNeedsConfirmException(screen);
        warnings.AddRange(screen.Issues.Select(x => x.Message));
        if (bench.Count == 0) throw new ToolException(o.Free
            ? Lx.T("Bình sai tự do cần ít nhất 1 mốc chuẩn có độ cao (chu kỳ trước) để định vị lưới.", "A free adjustment needs at least 1 benchmark with a (previous-epoch) height to position the network.")
            : Lx.T("Bình sai phụ thuộc cần ít nhất 1 điểm gốc.", "A dependent adjustment needs at least 1 fixed point."));
        var benchSet = bench.ToDictionary(b => b.Point, b => b.HM);
        if (o.CheckInvalid) warnings.AddRange(Check(obs, benchSet, o));
        // TL-14 (thấp): số trạm / chiều dài gần 0 so với các trị đo khác → trọng số gần vô hạn, trị đo gần như không được kiểm tra (r ≈ 0, MDB = ∞)
        {
            var ws = obs.Select(b => b.Weight).OrderBy(x => x).ToList();
            var med = ws[ws.Count / 2];
            var tiny = obs.Select((b, i) => (b, i)).Where(x => x.b.Weight < 1e-3 * med).ToList();
            if (tiny.Count > 0)
                warnings.Add(Lx.T($"{(o.ByStation ? "Số trạm" : "Chiều dài")} rất nhỏ so với các chênh cao khác (trung vị {med:0.###}): {string.Join(", ", tiny.Take(6).Select(x => $"{x.i + 1} ({x.b.From}→{x.b.To}, {x.b.Weight:g3})"))}{(tiny.Count > 6 ? ", …" : "")} – trọng số gần vô hạn, trị đo gần như không được kiểm tra (số thừa r ≈ 0, MDB = ∞); kiểm tra đơn vị / số liệu.",
                    $"{(o.ByStation ? "Station count" : "Length")} very small compared with the other height differences (median {med:0.###}): {string.Join(", ", tiny.Take(6).Select(x => $"{x.i + 1} ({x.b.From}→{x.b.To}, {x.b.Weight:g3})"))}{(tiny.Count > 6 ? ", …" : "")} – near-infinite weight, the observation is practically unchecked (redundancy r ≈ 0, MDB = ∞); check units / data."));
        }

        // ---------------- bình sai: phụ thuộc – ẩn = điểm mới; tự do – ẩn = mọi điểm trừ một mốc neo tạm (sau đó định vị theo mốc ổn định)
        var anchor = o.Free ? bench[0].Point : null;
        var fixedNow = o.Free ? new Dictionary<string, double> { [anchor!] = benchSet[anchor!] } : benchSet;
        var unknown = names.Where(x => !fixedNow.ContainsKey(x)).OrderBy(x => x, NameOrder.Instance).ToList();
        if (unknown.Count == 0) throw new ToolException(Lx.T("Không có điểm cần xác định độ cao.", "There is no point whose height needs to be determined."));
        int n = obs.Count, u = unknown.Count;
        if (n <= u) throw new ToolException(Lx.T($"Lưới không có trị đo thừa ({n} chênh cao, {u} ẩn) – không bình sai được.", $"The network has no redundant observations ({n} height differences, {u} unknowns) – it cannot be adjusted."));
        var col = unknown.Select((x, i) => (x, i)).ToDictionary(t => t.x, t => t.i);
        // 03/12/2026: hệ phương trình chuẩn thưa – Cholesky trong bao (EnvelopeSpd), thay QR đặc O(u³) (lưới 2 439 điểm mất ~50 s → HTTP 504).
        // N = AᵀPA chỉ khác 0 trên đường chéo và cặp điểm có chênh cao chung; Q cần đường chéo (sai số điểm) + cặp có trị đo chung (sai số chênh cao) – đều nằm trong bao.
        var env = new EnvelopeSpd(u, 1, obs.Where(b => col.ContainsKey(b.From) && col.ContainsKey(b.To)).Select(b => (col[b.From], col[b.To])));
        var nb = new double[u];
        for (var i = 0; i < n; i++)
        {
            var b = obs[i]; var rhs = b.DhM * 1000; var p = 1 / b.Weight;
            var hasT = col.TryGetValue(b.To, out var jt); var hasF = col.TryGetValue(b.From, out var jf);
            if (!hasT) rhs -= fixedNow[b.To] * 1000;
            if (!hasF) rhs += fixedNow[b.From] * 1000;
            if (hasT) { env.Add(jt, jt, p); nb[jt] += p * rhs; }
            if (hasF) { env.Add(jf, jf, p); nb[jf] -= p * rhs; }
            if (hasT && hasF) env.Add(jt, jf, -p);
        }
        if (env.Factor() >= 0) throw new ToolException(Lx.T("Hệ phương trình suy biến (thiếu số liệu hoặc ẩn không xác định được) – kiểm tra số liệu / điểm gốc.", "The equation system is singular (missing data or undetermined unknowns) – check the data / fixed points."));
        var xs = env.Solve(nb);
        env.SelectedInverse();
        var all = names.OrderBy(x => x, NameOrder.Instance).ToList();
        int m = all.Count;
        var idx = all.Select((x, i) => (x, i)).ToDictionary(t => t.x, t => t.i);
        var colOf = all.Select(x => col.TryGetValue(x, out var c) ? c : -1).ToArray();
        var h = new double[m];
        for (var i = 0; i < m; i++) h[i] = colOf[i] >= 0 ? xs[colOf[i]] : fixedNow[all[i]] * 1000;
        double omega = 0;
        foreach (var b in obs) { var v = h[idx[b.To]] - h[idx[b.From]] - b.DhM * 1000; omega += v * v / b.Weight; }
        var dof = n - u;
        var mo = Math.Sqrt(omega / dof);
        // Q trước S-chuyển đổi (chỉ phần tử trong bao); lưới tự do: Q' = S·Q·Sᵀ, S = I − 1·e_Dᵀ/k → Q'ᵢₖ = Qᵢₖ − rᵢ − rₖ + c
        double Q0(int i, int k) => colOf[i] < 0 || colOf[k] < 0 ? 0 : env.Inverse(colOf[i], colOf[k]);
        double[]? rS = null; double cS = 0;
        double Q(int i, int k) => rS is null ? Q0(i, k) : Q0(i, k) - rS[i] - rS[k] + cS;
        var stab = new List<LnStability>();
        var stable = 0; var unstableCount = 0;
        LnCongruence? congruence = null;
        if (o.Free)
        {
            // định vị theo tập mốc ổn định D: dịch toàn lưới sao cho Σ_D (H − H0) = 0; Q = S·Q·Sᵀ (S-chuyển đổi về trọng tâm D)
            var datum = bench.Select(b => b.Point).ToList();
            double Dev(string p, double shift) => h[idx[p]] + shift - benchSet[p] * 1000;
            double Shift(List<string> d) => -d.Average(p => h[idx[p]] - benchSet[p] * 1000);
            var shift = Shift(datum);
            steps.Add(Lx.T($"Định vị lần 1 theo {datum.Count} mốc chuẩn ({string.Join(", ", datum)}).", $"Positioning 1 on {datum.Count} benchmarks ({string.Join(", ", datum)})."));
            var unresolved = false;
            while (o.AutoDatum && datum.Count > 1)
            {
                var worst = datum.OrderByDescending(p => Math.Abs(Dev(p, shift))).First();
                var dv = Dev(worst, shift);
                if (Math.Abs(dv) <= o.StabilityMm) break;
                if (datum.Count == 2)
                {
                    // TL-13: hai mốc định vị lệch ±x (tổng bằng 0) – không có căn cứ chọn mốc nào dịch chuyển; trước đây loại theo thứ tự tên (tùy tiện)
                    unresolved = true;
                    steps.Add(Lx.T($"Còn 2 mốc định vị ({string.Join(", ", datum)}) lệch ±{Math.Abs(dv):0.00} mm > S = {o.StabilityMm:0.00} mm → không phân định được mốc nào dịch chuyển; giữ cả hai.",
                        $"2 positioning benchmarks left ({string.Join(", ", datum)}) deviate ±{Math.Abs(dv):0.00} mm > S = {o.StabilityMm:0.00} mm → cannot tell which one moved; both kept."));
                    break;
                }
                datum.Remove(worst);
                shift = Shift(datum);
                steps.Add(Lx.T($"{worst} lệch {dv:0.00} mm > S = {o.StabilityMm:0.00} mm → loại khỏi định vị; định vị lại theo {string.Join(", ", datum)}.",
                    $"{worst} deviates {dv:0.00} mm > S = {o.StabilityMm:0.00} mm → excluded; repositioned on {string.Join(", ", datum)}."));
            }
            for (var i = 0; i < m; i++) h[i] += shift;
            // cột Q của từng mốc chuẩn: Q·e_b = N⁻¹e_b (một lần giải hệ thưa mỗi mốc – không lập Q đặc); mốc neo tạm: cột Q bằng 0
            int kb = bench.Count;
            var bi = bench.Select(b => idx[b.Point]).ToArray();
            var qcol = new double[]?[kb];
            for (var a = 0; a < kb; a++)
            {
                if (colOf[bi[a]] < 0) continue;
                var e = new double[u]; e[colOf[bi[a]]] = 1;
                qcol[a] = env.Solve(e);
            }
            var inDatum = datum.Select(d => bench.FindIndex(b => b.Point == d)).ToList();
            rS = new double[m];
            foreach (var a in inDatum)
                if (qcol[a] is { } qd) for (var i = 0; i < m; i++) if (colOf[i] >= 0) rS[i] += qd[colOf[i]] / datum.Count;
            cS = datum.Average(d => rS[idx[d]]);
            // TL-13: kiểm định thống kê – Σ của độ lệch δ = H − H_trước (mm²): Mo²·Q (chu kỳ này) + Σ_trước
            double Qb(int a, int b) => qcol[a] is { } c && colOf[bi[b]] >= 0 ? c[colOf[bi[b]]] : 0;
            var prev = o.PrevSigmaMm;
            double Sig(int a, int b) => mo * mo * Qb(a, b) * (prev is null ? 2 : 1) + (prev is > 0 && a == b ? prev.Value * prev.Value : 0);
            var cong = kb >= 2 ? Congruence(bench, kb, i => h[bi[i]] - bench[i].HM * 1000, Sig, dof, o, steps) : null;
            // từng mốc: S-chuyển đổi Σ về trọng tâm tập định vị D (theo tiêu chuẩn S) – cùng gốc với cột «Độ lệch»
            double[] rD = new double[kb]; for (var a = 0; a < kb; a++) rD[a] = inDatum.Average(e => Sig(a, e));
            var cD = inDatum.Average(e => rD[e]);
            var f1 = Dist.FUpper(o.Alpha, 1, dof);
            for (var a = 0; a < kb; a++)
            {
                var b = bench[a]; var i = bi[a]; var dev = h[i] - b.HM * 1000;
                var inD = datum.Contains(b.Point);
                var code = unresolved && inD ? "UNRESOLVED" : Math.Abs(dev) <= o.StabilityMm ? "STABLE" : dev < 0 ? "SUBSIDENCE" : "UPLIFT";
                if (code == "STABLE") stable++; else unstableCount++;
                var sd2 = Sig(a, a) - 2 * rD[a] + cD;
                double? sd = null, t = null, fc = null; bool? moved = null;
                if (sd2 > 1e-12 && double.IsFinite(f1)) { sd = Math.Sqrt(sd2); t = dev * dev / sd2; fc = f1; moved = t > f1; }
                stab.Add(new LnStability(b.Point, h[i] / 1000, dev, mo * Math.Sqrt(Math.Max(0, Q(i, i))), code, StatusText(code), inD, sd, t, fc, moved));
            }
            if (unresolved)
                warnings.Add(Lx.T($"Hai mốc định vị {string.Join(" và ", datum)} lệch nhau quá tiêu chuẩn S nhưng không phân định được mốc nào dịch chuyển (độ lệch luôn ±x khi chỉ còn 2 mốc) – cần bổ sung mốc chuẩn hoặc dùng mốc ổn định đã biết.",
                    $"The two positioning benchmarks {string.Join(" and ", datum)} disagree by more than S but it cannot be resolved which one moved (deviations are always ±x with 2 marks) – add benchmarks or use a known stable mark."));
            if (datum.Count == 1 && bench.Count > 1)
                warnings.Add(Lx.T("Chỉ còn 1 mốc chuẩn dùng định vị – kết luận ổn định kém tin cậy, nên kiểm tra lại số liệu hoặc bổ sung mốc chuẩn.",
                    "Only 1 benchmark is left for positioning – the stability conclusion is weak; check the data or add benchmarks."));
            if (cong is { Unresolved: true })
                warnings.Add(Lx.T($"Kiểm định đồng dạng: còn 2 mốc ({string.Join(", ", cong.Datum)}) vẫn không đạt – không phân định được mốc nào dịch chuyển; cần bổ sung mốc chuẩn.",
                    $"Congruence test: 2 benchmarks left ({string.Join(", ", cong.Datum)}) still fail – it cannot be resolved which one moved; add benchmarks."));
            // tiêu chuẩn S và kiểm định thống kê kết luận khác nhau → nêu rõ để kỹ sư xem xét
            var diff = stab.Where(s => s.Moved is { } mv && mv != (s.Code is "SUBSIDENCE" or "UPLIFT")).Where(s => s.Code != "UNRESOLVED").Select(s => s.Point).ToList();
            if (diff.Count > 0)
                warnings.Add(Lx.T($"Tiêu chuẩn S và kiểm định thống kê F kết luận khác nhau ở mốc {string.Join(", ", diff)} – S là ngưỡng cố định theo TCVN 9360:2024, F xét sai số thực của lưới; kỹ sư xem xét.",
                    $"The S criterion and the statistical F test disagree for {string.Join(", ", diff)} – S is a fixed TCVN 9360:2024 threshold, F accounts for the actual network precision; engineer to review."));
            congruence = cong;
        }

        var pts = all.Select((p, i) => new LnPoint(p, h[i] / 1000, !o.Free && benchSet.ContainsKey(p) ? 0 : mo * Math.Sqrt(Math.Max(0, Q(i, i))), benchSet.ContainsKey(p))).ToList();
        var res = new List<LnResidual>();
        for (var i = 0; i < n; i++)
        {
            var b = obs[i];
            int it = idx[b.To], jf = idx[b.From];
            var adj = (h[it] - h[jf]) / 1000;
            var qq = Q(it, it) + Q(jf, jf) - 2 * Q(it, jf);
            res.Add(new LnResidual(i + 1, b.From, b.To, b.DhM, adj - b.DhM, adj, mo * Math.Sqrt(Math.Max(0, qq)), b.Weight));
        }
        // 11/12/2026 (chủ dự án – chuẩn quốc tế, sửa từ AitoMap): kiểm định – σ tiên nghiệm trên 1 trạm / 1 km = hệ số sai số khép / 2 (giới hạn khép = 2 × sai số
        // trung phương – QCVN 11:2008, TCVN 9364:2012); toàn cục χ² = Σ v²/(σ0²·w); số thừa r = 1 − qq/w; w = v / (σ0·√w·√r) – Baarda
        GlobalTest? global = null; var tests = new List<ObsTest>(); double s0 = 0;
        if (!o.Legacy)
        {
            s0 = o.ClosureCoef / 2;
            steps.Add(Lx.T($"Giả thiết: σ0 tiên nghiệm = hệ số sai số khép / 2 = {s0:0.00}{(o.ByStation ? " mm/√trạm" : " mm/√km")} (hạn sai khép coi bằng 2 lần sai số trung phương – QCVN 11:2008, TCVN 9364:2012); dùng cho kiểm định χ², w và MDB.",
                $"Assumption: a-priori σ0 = closure coefficient / 2 = {s0:0.00}{(o.ByStation ? " mm/√station" : " mm/√km")} (closure tolerance taken as 2 × standard error – QCVN 11:2008, TCVN 9364:2012); used for the χ², w and MDB tests."));
            double sumR = 0;
            for (var i = 0; i < n; i++)
            {
                var b = obs[i]; int it = idx[b.To], jf = idx[b.From];
                var qq = Q(it, it) + Q(jf, jf) - 2 * Q(it, jf);
                double rr = Math.Clamp(1 - qq / b.Weight, 0.0, 1.0), sg = s0 * Math.Sqrt(b.Weight), v = res[i].VM * 1000;
                sumR += rr;
                var w = rr > 1e-6 ? v / (sg * Math.Sqrt(rr)) : 0;
                var mdb = rr > 1e-6 ? PlanNet.BaardaDelta * sg / Math.Sqrt(rr) : double.PositiveInfinity;
                tests.Add(new ObsTest("DH", Lx.T($"chênh cao {i + 1} ({b.From}→{b.To})", $"height difference {i + 1} ({b.From}→{b.To})"), i, v, sg, rr, w, mdb, Math.Abs(w) > PlanNet.BaardaW));
            }
            var stat = omega / (s0 * s0);
            double lo = PlanNet.Chi2Inv(0.025, dof), hi = PlanNet.Chi2Inv(0.975, dof);
            global = new GlobalTest(stat, lo, hi, stat / dof, stat >= lo && stat <= hi);
            steps.Add(Lx.T($"Kiểm định toàn cục χ² (95 %): Σv²/(σ0²·w) = {global.Stat:0.00} với σ0 = {s0:0.00}{(o.ByStation ? " mm/trạm" : " mm/km")}, khoảng chấp nhận [{global.Lo:0.00}; {global.Hi:0.00}], {dof} bậc tự do – {(global.Ok ? "đạt." : "KHÔNG đạt.")} Tổng số thừa Σr = {sumR:0.000}.",
                $"Global χ² test (95 %): Σv²/(σ0²·w) = {global.Stat:0.00} with σ0 = {s0:0.00}{(o.ByStation ? " mm/station" : " mm/km")}, acceptance [{global.Lo:0.00}; {global.Hi:0.00}], {dof} degrees of freedom – {(global.Ok ? "passed." : "FAILED.")} Sum of redundancies Σr = {sumR:0.000}."));
            if (global.Stat > global.Hi)
                warnings.Add(Lx.T($"Kiểm định toàn cục χ² không đạt: hệ số phương sai {global.Variance:0.00} > 1 – sai số đo thực tế lớn hơn cấp hạng đã chọn hoặc có sai số thô.",
                    $"Global χ² test failed: variance factor {global.Variance:0.00} > 1 – the actual accuracy is worse than the selected grade or there is a blunder."));
            // TL-14 (M2): đo tìm từng bước (Baarda) – mỗi lần chỉ kết luận MỘT trị đo (|w| lớn nhất); các trị đo khác vượt 3,29 thường do ảnh hưởng lan
            var over = tests.Where(t => t.Outlier).OrderByDescending(t => Math.Abs(t.W)).ThenBy(t => t.Index).ToList();
            if (over.Count > 0)
            {
                var top = over[0];
                foreach (var t in over.Skip(1)) tests[t.Index] = t with { Outlier = false, Spill = true };
                warnings.Add(Lx.T($"Nghi sai số thô (Baarda, |w| lớn nhất > 3,29): {top.Label} – w = {top.W:0.00}, số thừa r = {top.R:0.00}. Kiểm tra / loại trị đo này rồi bình sai lại (mỗi lần chỉ loại một trị đo).",
                    $"Suspected blunder (Baarda, largest |w| > 3.29): {top.Label} – w = {top.W:0.00}, redundancy r = {top.R:0.00}. Check / remove this observation and adjust again (one observation at a time)."));
                if (over.Count > 1)
                    warnings.Add(Lx.T($"{over.Count - 1} trị đo khác cũng có |w| > 3,29 ({string.Join(", ", over.Skip(1).Take(6).Select(t => t.Index + 1))}{(over.Count > 7 ? ", …" : "")}) – có thể do ảnh hưởng lan từ chênh cao {top.Index + 1}; xem lại sau khi xử lý trị đo đó.",
                        $"{over.Count - 1} other observations also have |w| > 3.29 ({string.Join(", ", over.Skip(1).Take(6).Select(t => t.Index + 1))}{(over.Count > 7 ? ", …" : "")}) – possibly spill-over from height difference {top.Index + 1}; re-check after handling it."));
            }
        }
        // thành quả: phụ thuộc – điểm mới; tự do – mọi điểm (mốc chuẩn ở bảng ổn định, vẫn liệt kê để dùng làm gốc chu kỳ sau)
        var newPts = pts.Where(p => !p.Benchmark).ToList();
        var shown = o.Free ? pts : newPts;
        var routes = routesIn is { Count: > 0 } ? routesIn.Select(r => r.Points.Select(x => x.Trim()).Where(x => x.Length > 0).ToList()).Where(r => r.Count >= 2).ToList()
            : o.AutoRoutes ? AutoRoutes(obs, benchSet, o.MaxRoutePoints) : [];
        var checks = Routes(routes, obs, benchSet, o);
        return new LnResult(o.Free, o.ByStation, bench.Count, newPts.Count, n, o.ClosureCoef, bench, stab, o.StabilityMm,
            o.Free ? pts : newPts, res, mo, dof,
            shown.Count == 0 ? null : shown.MaxBy(p => p.SigmaMm), shown.Count == 0 ? null : shown.MinBy(p => p.SigmaMm),
            res.MaxBy(r => r.SigmaMm), res.MinBy(r => r.SigmaMm), stable, unstableCount, checks, !(routesIn is { Count: > 0 }) && o.AutoRoutes, warnings, steps,
            !o.Legacy, s0, global, tests, congruence);
    }

    /// <summary>
    /// TL-13: kiểm định đồng dạng tập mốc chuẩn (cùng logic LevelingNetwork.Stability nhưng Σ lấy từ hệ thưa): T = δᵀ·(Σ_S + s·11ᵀ/k)⁻¹·δ/(k − 1) ~ F(k − 1, f),
    /// δ quy về trọng tâm tập (tổng 0), Σ_S = S·Σ·Sᵀ. Bác bỏ → loại mốc mà bỏ đi làm T nhỏ nhất, lặp tới khi đạt hoặc còn 2 mốc. Σ k×k nhỏ (số mốc chuẩn).
    /// </summary>
    private static LnCongruence? Congruence(List<LnBenchmark> bench, int k0, Func<int, double> rawDev, Func<int, int, double> sig, int dof, LnOptions o, List<string> steps)
    {
        double T(List<int> set)
        {
            var k = set.Count;
            var mean = set.Average(rawDev);
            var d = set.Select(a => rawDev(a) - mean).ToArray();
            var r = set.Select(a => set.Average(e => sig(a, e))).ToArray();
            var c = r.Average();
            var s = new double[k, k];
            for (var i = 0; i < k; i++) for (var j = 0; j < k; j++) s[i, j] = sig(set[i], set[j]) - r[i] - r[j] + c;
            double tr = 0; for (var i = 0; i < k; i++) tr += s[i, i];
            if (!(tr > 1e-12)) throw new ToolException(Lx.T("Σ suy biến", "Σ singular"));
            for (var i = 0; i < k; i++) for (var j = 0; j < k; j++) s[i, j] += tr / k / k; // + (tr/k)·11ᵀ/k: khử hạng thiếu 1 (δ có tổng 0 nên không đổi T)
            return LinAlg.Quad(d, LinAlg.InverseSpd(s)) / (k - 1);
        }
        double Crit(int k) => Dist.FUpper(o.Alpha, k - 1, dof);
        string Names(IEnumerable<int> set) => string.Join(", ", set.Select(a => bench[a].Point));
        var list = new List<string>();
        var prev = o.PrevSigmaMm is null ? Lx.T("chu kỳ trước coi cùng độ chính xác chu kỳ này", "previous epoch assumed as precise as this one")
            : o.PrevSigmaMm == 0 ? Lx.T("độ cao chu kỳ trước coi không sai số", "previous-epoch heights assumed error-free")
            : Lx.T($"sai số độ cao chu kỳ trước {o.PrevSigmaMm:0.00} mm", $"previous-epoch height error {o.PrevSigmaMm:0.00} mm");
        try
        {
            var set = Enumerable.Range(0, k0).ToList(); var excluded = new List<string>();
            double t = T(set), crit = Crit(set.Count);
            double t0 = t, crit0 = crit;
            list.Add(Lx.T($"Kiểm định đồng dạng F (α = {o.Alpha:0.00}, {prev}) trên {k0} mốc chuẩn ({Names(set)}): T = {t:0.000}, F tới hạn = {crit:0.000} → {(t <= crit ? "ĐẠT – các mốc đồng dạng" : "KHÔNG ĐẠT – có mốc dịch chuyển")}.",
                $"Congruence F test (α = {o.Alpha:0.00}, {prev}) on {k0} benchmarks ({Names(set)}): T = {t:0.000}, critical F = {crit:0.000} → {(t <= crit ? "PASSED – benchmarks congruent" : "FAILED – a benchmark has moved")}."));
            while (t > crit && set.Count > 2)
            {
                var best = set.Select(a => (a, tv: T([.. set.Where(x => x != a)]))).OrderBy(z => z.tv).ThenBy(z => bench[z.a].Point, NameOrder.Instance).First();
                set.Remove(best.a); excluded.Add(bench[best.a].Point);
                t = best.tv; crit = Crit(set.Count);
                list.Add(Lx.T($"Loại {bench[best.a].Point} → T = {t:0.000}, F tới hạn = {crit:0.000} → {(t <= crit ? "ĐẠT" : "vẫn chưa đạt")}.",
                    $"Exclude {bench[best.a].Point} → T = {t:0.000}, critical F = {crit:0.000} → {(t <= crit ? "PASSED" : "still not passed")}."));
            }
            var unresolved = t > crit;
            if (unresolved) list.Add(Lx.T($"Còn 2 mốc ({Names(set)}) vẫn không đạt – không phân định được mốc nào dịch chuyển.", $"2 benchmarks left ({Names(set)}) still fail – cannot resolve which one moved."));
            steps.AddRange(list);
            return new LnCongruence(k0, t0, crit0, t, crit, dof, o.Alpha, !unresolved, unresolved, [.. set.Select(a => bench[a].Point)], excluded, o.PrevSigmaMm, list);
        }
        catch (ToolException)
        {
            steps.Add(Lx.T("Không kiểm định đồng dạng được (sai số trung phương bằng 0 hoặc ma trận suy biến).", "Congruence test not possible (zero standard error or singular matrix)."));
            return null;
        }
    }

    public static string StatusText(string code) => code switch
    {
        "STABLE" => Lx.T("Ổn định", "Stable"),
        "SUBSIDENCE" => Lx.T("Lún", "Subsidence"),
        "UNRESOLVED" => Lx.T("Không phân định được", "Cannot be resolved"),
        _ => Lx.T("Trồi", "Uplift"),
    };

    /// <summary>Tiêu chuẩn ổn định mốc chuẩn theo TCVN 9360:2024 công thức (15): S = t·ms/√(1+k²), t = 2, k = 2.</summary>
    public static double StabilityCriterion(double msMm, double t = 2, double k = 2) => t * msMm / Math.Sqrt(1 + k * k);

    // ------------------------------------------------------------------ tuyến khép
    private static List<LnRouteCheck> Routes(List<List<string>> routes, List<LnObs> obs, Dictionary<string, double> bench, LnOptions o)
    {
        var list = new List<(List<string> Pts, int Seg, double W, double? Wh, double Lim, string? Note, List<string> Segs, string Kind)>();
        // TL-15: tra trị đo theo cặp điểm (từ điển) thay cho quét toàn bộ trị đo ở mỗi đoạn tuyến
        var byPair = obs.GroupBy(b => (b.From, b.To)).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var r in routes)
        {
            double sum = 0, w = 0; string? note = null; var segs = new List<string>();
            for (var i = 0; i + 1 < r.Count; i++)
            {
                var (p1, p2) = (r[i], r[i + 1]);
                var fw = byPair.GetValueOrDefault((p1, p2)) ?? [];
                var bw = byPair.GetValueOrDefault((p2, p1)) ?? [];
                if (fw.Count == 0 && bw.Count == 0) { note = Lx.T($"không có chênh cao đo giữa {p1} và {p2}", $"no measured height difference between {p1} and {p2}"); break; }
                // ưu tiên trị đo thuận (đúng chiều tuyến); có cả hai chiều mà không ưu tiên → dùng cả hai.
                // TL-14 (M3): đoạn đo nhiều lần → trung bình trọng số p = 1/w của MỌI lần đo được chọn (trước đây chỉ lấy lần đầu); trọng số tương đương 1/Σp.
                var use = fw.Count > 0 && (o.PreferForward || bw.Count == 0) ? fw.Select(b => (Dh: b.DhM, b.Weight))
                    : fw.Count == 0 ? bw.Select(b => (Dh: -b.DhM, b.Weight))
                    : fw.Select(b => (Dh: b.DhM, b.Weight)).Concat(bw.Select(b => (Dh: -b.DhM, b.Weight)));
                double sp = 0, spd = 0;
                foreach (var (d, wt) in use) { sp += 1 / wt; spd += d / wt; }
                double dh = spd / sp, ww = 1 / sp;
                sum += dh; w += ww;
                segs.Add($"{p1} → {p2}");
            }
            double? wh = null; var kind = "OPEN";
            if (note is null)
            {
                var closed = r[0] == r[^1];
                if (closed) { wh = sum * 1000; kind = "LOOP"; }
                else if (bench.TryGetValue(r[0], out var h0) && bench.TryGetValue(r[^1], out var h1))
                {
                    wh = (sum - (h1 - h0)) * 1000;
                    // TL-12: lưới tự do – độ cao mốc chuẩn là của CHU KỲ TRƯỚC, không phải giá trị không sai số; W gồm cả chuyển dịch thật của mốc
                    // → chỉ là so sánh chu kỳ, không dùng để kết luận chất lượng đo (chất lượng đo kiểm bằng vòng khép kín).
                    kind = o.Free ? "COMPARE" : "FIXED";
                    if (o.Free) note = Lx.T("so sánh chu kỳ: W = chênh lệch so với độ cao chu kỳ trước (gồm cả chuyển dịch của mốc) – không đánh giá đạt / không đạt",
                        "epoch comparison: W = difference from the previous-epoch heights (includes benchmark movement) – no pass / fail");
                }
                else note = Lx.T("tuyến hở, hai đầu không phải điểm gốc – không tính được sai số khép", "open route whose ends are not reference points – no closure computed");
            }
            list.Add((r, r.Count - 1, w, wh, o.ClosureCoef * Math.Sqrt(w), note, segs, kind));
        }
        // đoạn đo nghi ngờ: xuất hiện ở ≥ 2 tuyến vượt hạn (tuyến so sánh chu kỳ không tính)
        var bad = list.Where(x => x.Kind != "COMPARE" && x.Wh is { } v && Math.Abs(v) > x.Lim).ToList();
        string Key(string s) { var p = s.Split(" → "); return string.CompareOrdinal(p[0], p[1]) < 0 ? p[0] + "|" + p[1] : p[1] + "|" + p[0]; }
        var counts = bad.SelectMany(x => x.Segs.Select(Key).Distinct()).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
        return list.Select((x, i) =>
        {
            var ok = x.Kind == "COMPARE" || x.Wh is not { } v || Math.Abs(v) <= x.Lim;
            var sus = ok ? [] : x.Segs.Where(s => counts.GetValueOrDefault(Key(s)) >= 2)
                .Select(s => Lx.T($"Đoạn: {s}, lần xuất hiện: {counts[Key(s)]}", $"Segment: {s}, occurrences: {counts[Key(s)]}")).ToList();
            return new LnRouteCheck(i + 1, x.Pts, x.Seg, x.W, x.Wh, x.Lim, ok, sus, x.Note, x.Kind);
        }).ToList();
    }

    /// <summary>Tự tạo tuyến kiểm tra: các vòng khép cơ bản (cây khung theo số trạm) + đường nối các điểm gốc liên tiếp (lưới tự do: chỉ so sánh chu kỳ); mỗi tuyến ≤ maxPoints điểm.</summary>
    private static List<List<string>> AutoRoutes(List<LnObs> obs, Dictionary<string, double> bench, int maxPoints)
    {
        var adj = new Dictionary<string, List<(string To, double W)>>();
        foreach (var b in obs)
        {
            if (!adj.TryGetValue(b.From, out var x)) adj[b.From] = x = [];
            if (!adj.TryGetValue(b.To, out var y)) adj[b.To] = y = [];
            x.Add((b.To, b.Weight)); y.Add((b.From, b.Weight));
        }
        List<string>? Path(string s, string t, string? skipA = null, string? skipB = null)
        {
            var dist = new Dictionary<string, double> { [s] = 0 }; var prev = new Dictionary<string, string>();
            var pq = new PriorityQueue<string, double>(); pq.Enqueue(s, 0);
            while (pq.TryDequeue(out var v, out var dv))
            {
                if (dv > dist[v]) continue;
                if (v == t) break;
                foreach (var (w, ww) in adj[v])
                {
                    if ((v == skipA && w == skipB) || (v == skipB && w == skipA)) continue;
                    var nd = dv + ww;
                    if (!dist.TryGetValue(w, out var od) || nd < od) { dist[w] = nd; prev[w] = v; pq.Enqueue(w, nd); }
                }
            }
            if (!dist.ContainsKey(t)) return null;
            var path = new List<string> { t };
            while (path[^1] != s) path.Add(prev[path[^1]]);
            path.Reverse();
            return path;
        }
        var routes = new List<List<string>>(); var seen = new HashSet<string>();
        // TL-15 (M1): trước đây mỗi trị đo chạy Dijkstra toàn lưới (O(trị đo² …), 10 000 điểm mất 7,7 s). Nay đồ thị chỉ số nguyên, cạnh = cặp điểm (gộp đo lặp):
        // (1) cây khung BFS; mỗi cạnh NGOÀI cây (= một vòng độc lập) đóng bằng đường ngắn nhất (theo số đoạn) không qua chính cạnh đó – BFS có giới hạn
        //     maxPoints đoạn, dừng ngay khi tới đích; (2) cạnh trong cây chưa nằm trong vòng nào → tìm thêm như (1); bỏ vòng trùng (cùng tập điểm).
        var id = new Dictionary<string, int>(); var nm = new List<string>();
        int Id(string s) { if (!id.TryGetValue(s, out var k)) { k = nm.Count; id[s] = k; nm.Add(s); } return k; }
        var pairOf = new Dictionary<(int, int), int>(); var ea = new List<int>(); var eb = new List<int>();
        foreach (var b in obs)
        {
            int a = Id(b.From), c = Id(b.To); var key = a < c ? (a, c) : (c, a);
            if (pairOf.ContainsKey(key)) continue;
            pairOf[key] = ea.Count; ea.Add(a); eb.Add(c);   // chiều của lần đo đầu tiên (giữ hướng tuyến như trước)
        }
        int nv = nm.Count, ne = ea.Count;
        var g = new List<(int V, int E)>[nv];
        for (var i = 0; i < nv; i++) g[i] = [];
        for (var e = 0; e < ne; e++) { g[ea[e]].Add((eb[e], e)); g[eb[e]].Add((ea[e], e)); }
        var inTree = new bool[ne]; var reached = new bool[nv];
        for (var s0 = 0; s0 < nv; s0++)
        {
            if (reached[s0]) continue;
            var q0 = new Queue<int>(); q0.Enqueue(s0); reached[s0] = true;
            while (q0.Count > 0) { var v = q0.Dequeue(); foreach (var (w, e) in g[v]) if (!reached[w]) { reached[w] = true; inTree[e] = true; q0.Enqueue(w); } }
        }
        var stamp = new int[nv]; var hop = new int[nv]; var prevV = new int[nv]; var prevE = new int[nv]; var cur = 0;
        var queue = new int[nv];
        // đường ngắn nhất s → t (số đoạn ≤ limit) không đi qua cạnh skip; trả về các đỉnh s … t và các cạnh
        List<int>? Bfs(int s, int t, int skip, int limit, List<int> edges)
        {
            cur++; int head = 0, tail = 0; queue[tail++] = s; stamp[s] = cur; hop[s] = 0;
            while (head < tail)
            {
                var v = queue[head++];
                if (v == t) break;
                if (hop[v] >= limit) continue;
                foreach (var (w, e) in g[v])
                {
                    if (e == skip || stamp[w] == cur) continue;
                    stamp[w] = cur; hop[w] = hop[v] + 1; prevV[w] = v; prevE[w] = e; queue[tail++] = w;
                }
            }
            if (stamp[t] != cur) return null;
            var path = new List<int> { t }; edges.Clear();
            while (path[^1] != s) { edges.Add(prevE[path[^1]]); path.Add(prevV[path[^1]]); }
            path.Reverse();
            return path;
        }
        var covered = new bool[ne]; var pe = new List<int>();
        void Close(int e)
        {
            // vòng: Từ → Đến → … → Từ (đường từ Đến về Từ không qua cạnh e) – tối đa maxPoints điểm khác nhau = maxPoints đoạn
            var p = Bfs(eb[e], ea[e], e, maxPoints - 1, pe);
            if (p is null || p.Count + 1 < 4) return;
            var loop = new List<string>(p.Count + 1) { nm[ea[e]] }; loop.AddRange(p.Select(x => nm[x]));
            var key = string.Join("|", loop.Skip(1).OrderBy(x => x, StringComparer.Ordinal));
            if (!seen.Add(key)) return;
            routes.Add(loop); covered[e] = true; foreach (var x in pe) covered[x] = true;
        }
        for (var e = 0; e < ne; e++) if (!inTree[e]) Close(e);
        for (var e = 0; e < ne; e++) if (!covered[e]) Close(e);
        var bl = bench.Keys.OrderBy(x => x, NameOrder.Instance).ToList();
        for (var i = 0; i + 1 < bl.Count; i++)
            if (Path(bl[i], bl[i + 1]) is { } pp && pp.Count - 1 <= maxPoints) routes.Add(pp);
        return routes;
    }

    /// <summary>Điểm treo (chỉ một chênh cao – không được kiểm tra) và đoạn đo lặp lệch nhau quá hạn sai.</summary>
    private static List<string> Check(List<LnObs> obs, Dictionary<string, double> bench, LnOptions o)
    {
        var w = new List<string>();
        var deg = obs.SelectMany(b => new[] { b.From, b.To }).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
        var hang = deg.Where(kv => kv.Value == 1 && !bench.ContainsKey(kv.Key)).Select(kv => kv.Key).OrderBy(x => x, NameOrder.Instance).ToList();
        if (hang.Count > 0) w.Add(Lx.T($"Điểm treo (chỉ có một chênh cao, độ cao không được kiểm tra): {string.Join(", ", hang)}.",
            $"Hanging points (single height difference, height not checked): {string.Join(", ", hang)}."));
        foreach (var g in obs.GroupBy(b => string.CompareOrdinal(b.From, b.To) < 0 ? b.From + "|" + b.To : b.To + "|" + b.From).Where(g => g.Count() > 1))
        {
            var vals = g.Select(b => string.CompareOrdinal(b.From, b.To) < 0 ? b.DhM : -b.DhM).ToList();
            var diff = (vals.Max() - vals.Min()) * 1000;
            var lim = o.ClosureCoef * Math.Sqrt(2 * g.Average(b => b.Weight));
            if (diff > lim) w.Add(Lx.T($"Đoạn {g.Key.Replace("|", " – ")} đo {g.Count()} lần lệch nhau {diff:0.00} mm > {lim:0.00} mm – kiểm tra sổ đo.",
                $"Segment {g.Key.Replace("|", " – ")} measured {g.Count()} times differs by {diff:0.00} mm > {lim:0.00} mm – check the field book."));
        }
        return w;
    }

    /// <summary>
    /// Kiểm tra điều kiện bình sai (03/12/2026), giữ chỉ số dòng gốc: (1) điểm gốc không có trong chênh cao đo; (2) phần lưới không nối / không có điểm gốc
    /// (phụ thuộc: giữ mọi phần có gốc; tự do: phần nhiều mốc chuẩn nhất). Danh sách trả về chỉ còn phần đạt.
    /// </summary>
    private static NetScreenResult Screen(ref List<LnObs> obs, ref List<string> names, List<LnBenchmark> bench, Dictionary<string, int> benchRow, bool free)
    {
        int obsTotal = obs.Count, ptsTotal = names.Count, fixTotal = bench.Count;
        var issues = new List<NetIssue>();
        var nm = names; var allNames = names.ToList();
        foreach (var b in bench.Where(b => !nm.Contains(b.Point)).OrderBy(b => b.Point, NameOrder.Instance).ToList())
        {
            var sim = NetHints.Similar(b.Point, allNames);
            issues.Add(new NetIssue("extra-fixed", [b.Point], [new NetRef("bench", benchRow.GetValueOrDefault(b.Point))],
                Lx.T($"Điểm gốc {b.Point} không có trong chênh cao đo nào – không dùng.", $"Reference point {b.Point} appears in no height difference – not used."),
                sim.Count > 0 ? Lx.T($"Có thể chính là {string.Join(" / ", sim)} trong bảng chênh cao (gõ khác) – sửa cho thống nhất.", $"Probably the same as {string.Join(" / ", sim)} in the observations (typed differently) – make them match.")
                              : Lx.T("Kiểm tra tên điểm, hoặc xóa dòng nếu không dùng.", "Check the point name, or delete the row if unused.")));
            bench.Remove(b);
        }
        var adj = names.ToDictionary(p => p, _ => new List<string>());
        foreach (var b in obs) { adj[b.From].Add(b.To); adj[b.To].Add(b.From); }
        var parts = NetParts.Of(names, adj);
        if (parts.Count > 1)
        {
            var known = bench.Select(b => b.Point).ToHashSet();
            var keep = free ? parts.Where(p => p.Any(known.Contains)).OrderByDescending(p => p.Count(known.Contains)).ThenByDescending(p => p.Count).Take(1).ToList()
                : parts.Where(p => p.Any(known.Contains)).ToList();
            if (keep.Count > 0)
            {
                var keepSet = keep.SelectMany(p => p).ToHashSet();
                var o0 = obs;
                foreach (var p in parts.Where(p => !keep.Contains(p)))
                {
                    var ps = p.ToHashSet();
                    var refs = Enumerable.Range(0, o0.Count).Where(r => ps.Contains(o0[r].From)).Select(r => new NetRef("obs", r)).ToList();
                    var sim = p.SelectMany(x => NetHints.Similar(x, keepSet).Select(y => $"{x} ↔ {y}")).Take(4).ToList();
                    var why = p.Any(known.Contains) ? Lx.T("ít mốc chuẩn hơn phần chính (lưới tự do chỉ bình sai một phần)", "fewer benchmarks than the main part (a free network adjusts one part)")
                        : Lx.T("không có điểm gốc và không nối với lưới chính", "no reference point and not linked to the main network");
                    issues.Add(new NetIssue("open-part", p, refs,
                        Lx.T($"Phần lưới {p.Count} điểm ({string.Join(", ", p.Take(12))}{(p.Count > 12 ? " …" : "")}) {why} – không tính, loại {refs.Count} chênh cao.",
                             $"Network part of {p.Count} points ({string.Join(", ", p.Take(12))}{(p.Count > 12 ? " …" : "")}): {why} – not computed, {refs.Count} height differences excluded."),
                        sim.Count > 0 ? Lx.T($"Tên gần giống với phần chính (có thể gõ khác): {string.Join("; ", sim)}.", $"Names similar to the main part (possibly typed differently): {string.Join("; ", sim)}.")
                                      : Lx.T("Kiểm tra chênh cao nối phần này vào lưới (dòng đang báo lỗi bị bỏ qua) hoặc bổ sung điểm gốc.", "Check the height differences linking this part (flagged rows are skipped) or add a reference point.")));
                }
                obs = [.. obs.Where(b => keepSet.Contains(b.From))];
                names = [.. names.Where(keepSet.Contains)];
                bench.RemoveAll(b => !keepSet.Contains(b.Point));
            }
        }
        return new NetScreenResult(obsTotal, obs.Count, ptsTotal, names.Count, fixTotal, bench.Count, issues);
    }
}

/// <summary>Sắp xếp tên điểm như HHMaps ("Sắp xếp lại thứ tự theo tên điểm"): so sánh theo ký tự (N10 sau N1, trước N2).</summary>
public sealed class NameOrder : IComparer<string>
{
    public static readonly NameOrder Instance = new();
    public int Compare(string? x, string? y) => string.CompareOrdinal(x, y);
}

/// <summary>Chẩn đoán lưới tách rời (03/12/2026): liệt kê từng phần (số điểm, số điểm gốc, vài tên), tên gần giống giữa các phần (gõ khác nhau) – thay cho danh sách 10 điểm khó dò.</summary>
public static class NetParts
{
    public static List<List<string>> Of(List<string> pts, Dictionary<string, List<string>> adj)
    {
        var seen = new HashSet<string>(); var parts = new List<List<string>>();
        foreach (var s0 in pts)
        {
            if (!seen.Add(s0)) continue;
            var part = new List<string>(); var st = new Stack<string>(); st.Push(s0);
            while (st.Count > 0) { var v = st.Pop(); part.Add(v); foreach (var nb in adj[v]) if (seen.Add(nb)) st.Push(nb); }
            part.Sort(NameOrder.Instance); parts.Add(part);
        }
        return [.. parts.OrderByDescending(p => p.Count)];
    }

    private static string Key(string s) => new([.. s.ToUpperInvariant().Where(char.IsLetterOrDigit).Select(c => c == 'O' ? '0' : c)]);

    public static string Message(List<List<string>> parts, HashSet<string> known, string obsKind)
    {
        var sb = new System.Text.StringBuilder(Lx.T($"Lưới bị tách thành {parts.Count} phần – không có {obsKind} nào nối giữa các phần:",
            $"The network is split into {parts.Count} parts – no {obsKind} links them:"));
        for (var i = 0; i < parts.Count && i < 8; i++)
        {
            var p = parts[i]; var k = p.Count(known.Contains);
            var sample = string.Join(", ", p.Take(8)) + (p.Count > 8 ? ", …" : "");
            sb.Append(Lx.T($"\n• Phần {i + 1}: {p.Count} điểm ({k} điểm gốc) – {sample}", $"\n• Part {i + 1}: {p.Count} points ({k} fixed) – {sample}"));
        }
        if (parts.Count > 8) sb.Append(Lx.T($"\n• … và {parts.Count - 8} phần nhỏ khác", $"\n• … and {parts.Count - 8} more small parts"));
        // tên gần giống ở các phần khác nhau (khác dấu gạch, khoảng trắng, hoa/thường, O/0)
        var where = new Dictionary<string, (string Name, int Part)>();
        var pairs = new List<string>();
        for (var i = 0; i < parts.Count; i++)
            foreach (var n in parts[i])
            {
                var key = Key(n);
                if (key.Length == 0) continue;
                if (where.TryGetValue(key, out var o) && o.Part != i && pairs.Count < 8) pairs.Add($"{o.Name} ↔ {n}");
                else where.TryAdd(key, (n, i));
            }
        if (pairs.Count > 0) sb.Append(Lx.T($"\nTên gần giống ở hai phần khác nhau (có thể gõ khác nhau): {string.Join("; ", pairs)}.", $"\nSimilar names in different parts (possible typos): {string.Join("; ", pairs)}."));
        sb.Append(Lx.T("\nKiểm tra: trị đo nối các phần có nằm trong các ô đang báo lỗi (dòng lỗi bị bỏ qua) không; tên điểm có gõ thống nhất không.",
            "\nCheck whether the linking observations sit in rows flagged as invalid (those rows are skipped) and that point names are typed consistently."));
        return sb.ToString();
    }
}
