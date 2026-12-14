using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace AitoMonitoring.Domain.Tools;

// =====================================================================================================================================
// AitoGeodesy – dựng sơ đồ lưới độ cao (SRS sdl.md R01, chủ dự án 03/12/2026).
// Toàn bộ lưới trên MỘT TỜ dọc: thử A4 → A3 → A2 → A1 → A0 → khổ tùy chỉnh (+10 %/bước, ≤ 2 × A0); không chia trang, không thu chữ.
// Mô hình hình học tính bằng mm (gốc trên-trái, y xuống) – xem trước (SVG trình duyệt) và xuất (PDF/SVG máy chủ) dùng chung.
// Không đổi số liệu nguồn: không bình sai, không gộp đo đi/về, không chọn lại mốc gốc.
// =====================================================================================================================================

/// <summary>Đo chữ bằng phông thật (mm). Ascent: từ đỉnh hộp chữ tới đường chân chữ.</summary>
public interface ITextMeasure { (double W, double H, double Ascent) Measure(string text, double pt, bool bold = false); }

public sealed record LdPoint(string Id, string Code, bool Fixed, double? H = null, double? X = null, double? Y = null, string? Group = null);
public sealed record LdEdge(string Id, string From, string To, double? DeltaH = null, double? LengthM = null, double? Stations = null);
/// <summary>Vị trí mốc người dùng đã kéo/khóa (mm trên trang).</summary>
public sealed record LdPin(string Id, double X, double Y);
/// <param name="LabelMode">stations | m | km</param>
/// <param name="Paper">auto | A4 | A3 | A2 | A1 | A0</param>
public sealed record LdOptions(string LabelMode = "stations", int Decimals = 3, string Paper = "auto", bool ShowHeights = true, bool UseCoordinates = false,
    string? Title = null, string? Anchor = null, IReadOnlyList<LdPin>? Pins = null, int MaxSteps = 7);

public sealed record LdText(string Text, double X, double Y, double W, double H, double Ascent, double Pt);
public sealed record LdArrow(double X, double Y, double AngleDeg);
public sealed record LdNodeOut(string Id, string Code, bool Fixed, double X, double Y, double R, LdText Name, LdText? Height, bool Pinned);
public sealed record LdEdgeOut(string Id, string From, string To, double[] P, LdText Label, List<LdArrow> Arrows, bool SelfLoop);
public sealed record LdAnalysis(int Points, int Edges, int Components, int Cycles, int Bridges, int Junctions, int Ends, List<string> ComponentKinds, int Crossings);
public sealed record LdBox(double X, double Y, double W, double H);
public sealed record LdResult(bool Ok, string Paper, double PageW, double PageH, bool Custom, string PaperReason, LdBox Area, LdBox Header, LdBox Footer,
    List<LdNodeOut> Nodes, List<LdEdgeOut> Edges, string Title, string Subtitle, string Note, LdAnalysis Analysis, List<string> Warnings, List<string> Errors,
    string Layout, string Algorithm, string SourceHash, double StrokeMm, double ArrowLenMm, double ArrowWidthMm);

public static class LevelDiagram
{
    public const string Algorithm = "AitoGeodesy-LD R01";
    // ---- kích thước đồ họa khởi tạo (mục 4 SRS) – tham số thiết kế, không phải tiêu chuẩn sai số đo
    public const double ML = 15, MR = 10, MT = 10, MB = 10, HeadMm = 15, FootMm = 12;
    public const double NamePt = 10, LabelPt = 9, R = 1.75, Stroke = 0.35, ArrL = 3, ArrW = 2, Gap = 1.5;
    public static readonly (string Name, double W, double H)[] Papers = [("A4", 210, 297), ("A3", 297, 420), ("A2", 420, 594), ("A1", 594, 841), ("A0", 841, 1189)];
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private sealed class Node
    {
        public int I; public required LdPoint P; public double X, Y; public bool Pinned; public int Comp = -1;
        public readonly List<int> Edges = [];
        public (double W, double H, double A) NameSz, HSz; public string? HText;
    }
    private sealed class Edge
    {
        public int I; public required LdEdge E; public int U, V; public bool Bridge;
        public string Label = ""; public (double W, double H, double A) LabSz;
        public double[] P = new double[8]; public double[] Sx = [], Sy = [], Cum = [];
        public int Lane, Lanes = 1; public double Bulge; // bulge: lệch ngang tương đối (cung không liền kề)
    }
    private sealed record Comp(int Index, List<int> Nodes, List<int> Edges, string Kind, bool HasFixed);

    // ================================================================================================================ điểm vào
    public static LdResult Build(IReadOnlyList<LdPoint> points, IReadOnlyList<LdEdge> edges, LdOptions o, ITextMeasure tm, CancellationToken ct = default)
    {
        var warnings = new List<string>();
        // ---------- FR-01 kiểm tra quan hệ (lỗi chặn: trả theo dòng)
        var errs = new List<string>();
        var nodes = new List<Node>(); var byId = new Dictionary<string, int>(StringComparer.Ordinal);
        var codes = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < points.Count; i++)
        {
            var p = points[i];
            var id = p.Id?.Trim() ?? ""; var code = string.IsNullOrWhiteSpace(p.Code) ? id : p.Code.Trim();
            if (id.Length == 0) { errs.Add(Lx.T($"Mốc dòng {i + 1}: thiếu mã.", $"Point row {i + 1}: missing id.")); continue; }
            if (byId.ContainsKey(id)) { errs.Add(Lx.T($"Mốc dòng {i + 1}: trùng mã {id}.", $"Point row {i + 1}: duplicate id {id}.")); continue; }
            if (!codes.Add(code)) { errs.Add(Lx.T($"Mốc dòng {i + 1}: trùng tên hiển thị {code}.", $"Point row {i + 1}: duplicate display name {code}.")); continue; }
            if (p.Fixed && p.H is { } hh && !double.IsFinite(hh)) errs.Add(Lx.T($"Mốc gốc {code}: độ cao không hợp lệ.", $"Fixed point {code}: invalid height."));
            if (p.Fixed && p.H is null) warnings.Add(Lx.T($"Mốc gốc {code} thiếu độ cao.", $"Fixed point {code} has no height."));
            byId[id] = nodes.Count; nodes.Add(new Node { I = nodes.Count, P = p with { Id = id, Code = code } });
        }
        var es = new List<Edge>(); var eIds = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < edges.Count; i++)
        {
            var e = edges[i];
            var id = string.IsNullOrWhiteSpace(e.Id) ? $"e{i + 1}" : e.Id.Trim();
            if (!eIds.Add(id)) { errs.Add(Lx.T($"Đoạn dòng {i + 1}: trùng mã đoạn {id}.", $"Segment row {i + 1}: duplicate id {id}.")); continue; }
            var f = e.From?.Trim() ?? ""; var t = e.To?.Trim() ?? "";
            // mốc chưa khai trong bảng mốc → tự thêm như mốc cần xác định (dữ liệu từ bảng chênh cao chỉ có tên điểm)
            foreach (var x in new[] { f, t })
            {
                if (x.Length == 0) { errs.Add(Lx.T($"Đoạn dòng {i + 1}: thiếu mốc đầu/cuối.", $"Segment row {i + 1}: missing from/to point.")); goto next; }
                if (!byId.ContainsKey(x))
                {
                    if (!codes.Add(x)) { errs.Add(Lx.T($"Đoạn dòng {i + 1}: mốc {x} trùng tên hiển thị.", $"Segment row {i + 1}: point {x} clashes with a display name.")); goto next; }
                    byId[x] = nodes.Count; nodes.Add(new Node { I = nodes.Count, P = new LdPoint(x, x, false) });
                }
            }
            if (e.DeltaH is { } dh && !double.IsFinite(dh)) errs.Add(Lx.T($"Đoạn dòng {i + 1}: chênh cao không hợp lệ.", $"Segment row {i + 1}: invalid height difference."));
            if (e.LengthM is { } lm && !(lm > 0)) warnings.Add(Lx.T($"Đoạn dòng {i + 1} ({f}→{t}): chiều dài không dương – nhãn hiện (—).", $"Segment row {i + 1} ({f}→{t}): non-positive length – label shows (—)."));
            if (e.Stations is { } sc && !(sc > 0 && Math.Abs(sc - Math.Round(sc)) < 1e-9)) warnings.Add(Lx.T($"Đoạn dòng {i + 1} ({f}→{t}): số trạm không phải số nguyên dương – nhãn hiện (—).", $"Segment row {i + 1} ({f}→{t}): station count is not a positive integer – label shows (—)."));
            if (f == t) warnings.Add(Lx.T($"Đoạn {id}: điểm đầu và điểm cuối cùng là {f} – cần kiểm tra (vòng thực tế phải qua các mốc trung gian); vẫn vẽ, không tự xóa.", $"Segment {id}: from and to are both {f} – check it (a real loop goes through intermediate points); drawn, not removed."));
            es.Add(new Edge { I = es.Count, E = e with { Id = id, From = f, To = t }, U = byId[f], V = byId[t] });
        next:;
        }
        if (errs.Count > 0) throw new ToolException(string.Join("\n", errs.Take(30)) + (errs.Count > 30 ? Lx.T($"\n… và {errs.Count - 30} lỗi khác.", $"\n… and {errs.Count - 30} more.") : ""));
        if (nodes.Count == 0) throw new ToolException(Lx.T("Chưa có mốc / đoạn đo để dựng sơ đồ.", "No points / segments to draw."));
        foreach (var e in es) { nodes[e.U].Edges.Add(e.I); if (e.V != e.U) nodes[e.V].Edges.Add(e.I); }

        // ---------- FR-02 phân tích cấu trúc
        var comps = Components(nodes, es);
        var bridges = Bridges(nodes, es);
        foreach (var b in bridges) es[b].Bridge = true;
        int ends = nodes.Count(n => Deg(n, es) == 1), junctions = nodes.Count(n => Deg(n, es) >= 3);
        var cyc = es.Count - nodes.Count + comps.Count;
        foreach (var c in comps.Where(c => !c.HasFixed && c.Nodes.Count > 1))
            warnings.Add(Lx.T($"Nhóm {c.Index + 1} ({nodes[c.Nodes[0]].P.Code}…) chưa có mốc gốc – vẫn vẽ, không tự nối với nhóm khác.", $"Group {c.Index + 1} ({nodes[c.Nodes[0]].P.Code}…) has no fixed point – drawn, not joined to other groups."));
        if (comps.Count > 1) warnings.Add(Lx.T($"Lưới gồm {comps.Count} nhóm rời – xếp riêng trên cùng tờ, không tự nối.", $"The network has {comps.Count} separate groups – laid out side by side on one sheet, not joined."));

        // ---------- nhãn + đo chữ bằng phông thật
        var mode = (o.LabelMode ?? "stations").ToLowerInvariant();
        var dec = Math.Clamp(o.Decimals, 0, 4);
        foreach (var n in nodes)
        {
            n.NameSz = tm.Measure(n.P.Code, NamePt, true);
            if (o.ShowHeights && n.P.Fixed && n.P.H is { } h) { n.HText = Vn(h, 3); /* gọn – chân trang chú thích "số dưới tên mốc gốc là độ cao gốc (m)" */ n.HSz = tm.Measure(n.HText, LabelPt); }
        }
        foreach (var e in es) { e.Label = EdgeLabel(e.E, mode, dec); e.LabSz = tm.Measure(e.Label, LabelPt); }
        var note = mode == "stations" ? Lx.T("Số trong ngoặc là số trạm máy.", "Numbers in brackets are instrument station counts.")
            : Lx.T($"Số trong ngoặc là chiều dài đo, đơn vị {(mode == "m" ? "m" : "km")}.", $"Numbers in brackets are measured lengths, in {(mode == "m" ? "m" : "km")}.");
        if (nodes.Any(n => n.HText is not null)) note += Lx.T(" Số dưới tên mốc gốc là độ cao gốc (m).", " The number under a fixed point's name is its known height (m).");
        var useXy = o.UseCoordinates && nodes.All(n => n.P.X is { } x && n.P.Y is { } y && double.IsFinite(x) && double.IsFinite(y));
        if (o.UseCoordinates && !useXy) warnings.Add(Lx.T("Không đủ tọa độ cho mọi mốc – dùng sơ đồ quy ước.", "Not every point has coordinates – using the schematic layout."));
        var subtitle = useXy ? Lx.T("Sơ đồ giữ tương quan mặt bằng (biến đổi đồng dạng chung)", "Layout keeps the plan geometry (single similarity transform)")
            : Lx.T("Sơ đồ quan hệ đo nối, không theo tỷ lệ – độ dài nét không phải chiều dài đo", "Schematic of measured connections, not to scale – line length is not measured length");
        var hash = SourceHash(nodes, es);
        var title = string.IsNullOrWhiteSpace(o.Title) ? Lx.T("SƠ ĐỒ LƯỚI ĐỘ CAO", "LEVELLING NETWORK DIAGRAM") : o.Title!.Trim();

        // ---------- FR-06 chọn khổ: nhỏ → lớn; khổ khóa thì chỉ khổ đó (không đạt → báo đề xuất)
        var sizes = new List<(string Name, double W, double H, bool Custom)>();
        var locked = Papers.FirstOrDefault(p => string.Equals(p.Name, o.Paper, StringComparison.OrdinalIgnoreCase));
        if (locked.Name is not null) sizes.Add((locked.Name, locked.W, locked.H, false));
        else
        {
            sizes.AddRange(Papers.Select(p => (p.Name, p.W, p.H, false)));
            for (var k = 1; k <= o.MaxSteps; k++) { var f = Math.Pow(1.1, k); sizes.Add(($"{Math.Round(841 * f)} × {Math.Round(1189 * f)} mm", Math.Round(841 * f), Math.Round(1189 * f), true)); }
        }
        Attempt? best = null; string? firstFail = null;
        var cache = new Dictionary<int, (double[] X, double[] Y)>(); // bố trí stress theo nhóm – tính một lần, các khổ/độ dãn chỉ nhân tỷ lệ
        foreach (var sz in sizes)
        {
            ct.ThrowIfCancellationRequested();
            var a = TryPaper(sz, nodes, es, comps, o, useXy, cache, ct);
            // hòa số lỗi cứng → giữ khổ lớn hơn (bản xem trước sát khả năng nhất)
            if (best is null || a.Hard < best.Hard || (a.Hard == best.Hard && a.Soft <= best.Soft)) best = a;
            if (a.Hard == 0) { best = a; break; }
            firstFail = $"{sz.Name}: {a.Reason}"; // lý do khổ ngay trước không đạt
        }
        var ok = best!.Hard == 0;
        var errors = new List<string>();
        string reason;
        if (ok)
            reason = best.Size.Name == sizes[0].Name
                ? Lx.T($"{best.Size.Name} dọc – đủ để tên mốc, nhãn và mũi tên đọc rõ ở cỡ chữ quy định.", $"{best.Size.Name} portrait – names, labels and arrows are legible at the specified sizes.")
                : Lx.T($"{best.Size.Name} dọc để tên mốc và mũi tên đọc rõ ({firstFail}).", $"{best.Size.Name} portrait so names and arrows stay legible ({firstFail}).");
        else
        {
            reason = Lx.T($"Chưa tìm được bố cục đạt trên {best.Size.Name}: {best.Reason}.", $"No legible layout on {best.Size.Name}: {best.Reason}.");
            if (locked.Name is not null)
            {
                var nextIdx = Array.FindIndex(Papers, p => p.Name == locked.Name) + 1;
                errors.Add(nextIdx < Papers.Length
                    ? Lx.T($"Khổ {locked.Name} quá chật – cần tăng khổ (đề xuất {Papers[nextIdx].Name} hoặc chọn Tự động). Không chia trang, không thu nhỏ chữ.", $"{locked.Name} is too small – use a larger sheet ({Papers[nextIdx].Name} or Auto). No page splitting, no font shrinking.")
                    : Lx.T("A0 quá chật – chọn Tự động để dùng khổ tùy chỉnh.", "A0 is too small – choose Auto to allow a custom sheet."));
            }
            else errors.Add(Lx.T($"Lưới quá dày cho cả khổ tùy chỉnh lớn nhất ({best.Size.Name}). Bản xem trước có chỗ chồng chữ – không xuất. Đề xuất: tách sơ đồ theo nhóm công trình hoặc rút bớt điểm phụ.",
                $"The network is too dense even for the largest custom sheet ({best.Size.Name}). The preview has overlaps – not exported. Suggestion: draw groups separately."));
        }
        var kinds = comps.Select(c => c.Kind).ToList();
        return Output(best, nodes, es, title, subtitle, note, reason, warnings, errors, ok, hash,
            new LdAnalysis(nodes.Count, es.Count, comps.Count, cyc, bridges.Count, junctions, ends, kinds, best.Crossings));
    }

    // ================================================================================================================ nhãn
    public static string EdgeLabel(LdEdge e, string mode, int dec) => mode switch
    {
        "m" => e.LengthM is { } m && m > 0 ? $"({Vn(m, dec)})" : "(—)",
        "km" => e.LengthM is { } k && k > 0 ? $"({Vn(k / 1000, dec)})" : "(—)",
        _ => e.Stations is { } s && s > 0 && Math.Abs(s - Math.Round(s)) < 1e-9 ? $"({(long)Math.Round(s)})" : "(—)",
    };
    /// <summary>Số thập phân dấu phẩy tiếng Việt; chỉ làm tròn hiển thị.</summary>
    public static string Vn(double v, int dec) => v.ToString("F" + dec, Inv).Replace('.', ',');

    private static string SourceHash(List<Node> nodes, List<Edge> es)
    {
        var sb = new StringBuilder(Algorithm);
        foreach (var n in nodes.OrderBy(n => n.P.Id, StringComparer.Ordinal)) sb.Append('|').Append(n.P.Id).Append(':').Append(n.P.Code).Append(n.P.Fixed ? '*' : '-');
        foreach (var e in es.OrderBy(e => e.E.Id, StringComparer.Ordinal)) sb.Append('|').Append(e.E.Id).Append(':').Append(e.E.From).Append('>').Append(e.E.To);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..16];
    }

    // ================================================================================================================ phân tích đồ thị
    private static int Deg(Node n, List<Edge> es) => n.Edges.Sum(i => es[i].U == es[i].V ? 2 : 1);
    private static int Other(Edge e, int n) => e.U == n ? e.V : e.U;

    private static List<Comp> Components(List<Node> nodes, List<Edge> es)
    {
        var res = new List<Comp>();
        foreach (var start in nodes.OrderByDescending(n => n.P.Fixed).ThenBy(n => n.P.Code, NameOrder.Instance).Select(n => n.I))
        {
            if (nodes[start].Comp >= 0) continue;
            var ci = res.Count; var list = new List<int>(); var q = new Queue<int>(); q.Enqueue(start); nodes[start].Comp = ci;
            while (q.Count > 0)
            {
                var v = q.Dequeue(); list.Add(v);
                foreach (var ei in nodes[v].Edges) { var w = Other(es[ei], v); if (nodes[w].Comp < 0) { nodes[w].Comp = ci; q.Enqueue(w); } }
            }
            var el = es.Where(e => nodes[e.U].Comp == ci).Select(e => e.I).ToList();
            var degs = list.Select(v => Deg(nodes[v], es)).ToList();
            var r = el.Count - list.Count + 1;
            var hasFixed = list.Any(v => nodes[v].P.Fixed);
            string kind;
            if (list.Count == 1) kind = el.Count == 0 ? Lx.T("mốc đơn", "single point") : Lx.T("đoạn tự khép", "self loop");
            else if (r == 0 && degs.Max() <= 2)
            {
                var endsFixed = list.Where((v, i) => degs[i] == 1).All(v => nodes[v].P.Fixed);
                kind = endsFixed ? Lx.T("tuyến nối gốc", "route between fixed points") : Lx.T("tuyến đơn", "single route");
            }
            else if (r == 1 && degs.All(d => d == 2)) kind = Lx.T("vòng kín", "closed loop");
            else if (r == 0) kind = Lx.T("hệ thống có điểm nút (cây)", "junction system (tree)");
            else if (r == 1) kind = Lx.T("vòng kín có nhánh", "loop with branches");
            else kind = Lx.T($"lưới nhiều vòng ({r} vòng độc lập)", $"multi-loop network ({r} independent loops)");
            if (!hasFixed) kind += Lx.T(" – chưa có mốc gốc", " – no fixed point");
            res.Add(new Comp(ci, list, el, kind, hasFixed));
        }
        return res;
    }

    /// <summary>Cầu (Tarjan lặp, theo mã cạnh – đúng với cạnh song song).</summary>
    private static List<int> Bridges(List<Node> nodes, List<Edge> es)
    {
        int n = nodes.Count, t = 0;
        var tin = new int[n]; var low = new int[n]; Array.Fill(tin, -1);
        var res = new List<int>();
        for (var s = 0; s < n; s++)
        {
            if (tin[s] >= 0) continue;
            var st = new Stack<(int V, int PE, int K)>(); st.Push((s, -1, 0)); tin[s] = low[s] = t++;
            while (st.Count > 0)
            {
                var (v, pe, k) = st.Pop();
                if (k < nodes[v].Edges.Count)
                {
                    st.Push((v, pe, k + 1));
                    var ei = nodes[v].Edges[k];
                    if (ei == pe) continue;
                    var w = Other(es[ei], v);
                    if (tin[w] < 0) { tin[w] = low[w] = t++; st.Push((w, ei, 0)); }
                    else low[v] = Math.Min(low[v], tin[w]);
                }
                else if (pe >= 0)
                {
                    var p = Other(es[pe], v);
                    low[p] = Math.Min(low[p], low[v]);
                    if (low[v] > tin[p]) res.Add(pe);
                }
            }
        }
        return res;
    }

    // ================================================================================================================ thử một khổ giấy
    private sealed class Attempt
    {
        public (string Name, double W, double H, bool Custom) Size;
        public int Hard; public double Soft; public string Reason = ""; public int Crossings;
        public double[] X = [], Y = []; public string Layout = "";
        public List<LdText?> Names = [], Heights = []; public List<LdText> Labels = []; public List<List<LdArrow>> Arrows = [];
        public List<double[]> Curves = []; public LdBox Area = new(0, 0, 0, 0);
    }

    private static Attempt TryPaper((string Name, double W, double H, bool Custom) sz, List<Node> nodes, List<Edge> es, List<Comp> comps, LdOptions o, bool useXy,
        Dictionary<int, (double[] X, double[] Y)> cache, CancellationToken ct)
    {
        var area = new LdBox(ML, MT + HeadMm, sz.W - ML - MR, sz.H - MT - MB - HeadMm - FootMm);
        Attempt? best = null;
        var pins = o.Pins?.Where(p => double.IsFinite(p.X) && double.IsFinite(p.Y)).GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.Last()) ?? [];
        var manual = pins.Count > 0 && nodes.All(n => pins.ContainsKey(n.P.Id));
        // phương án bố trí: dãn dần (không thu nhỏ chữ – chỉ tăng khoảng cách)
        // kiểu bố trí: 0 – theo cấu trúc (stress cho lưới vòng/nút); 1 – uốn khúc cho nhóm lớn dạng tuyến có nối tắt. Thử cả hai, giữ phương án ít lỗi, ít giao
        // uốn khúc chỉ đáng thử cho nhóm lớn có vòng nhưng phần lớn là chuỗi mốc bậc 2 (tuyến dài có nối tắt); lưới ô thì stress luôn tốt hơn
        var modes = !manual && !useXy && comps.Any(c => c.Nodes.Count > 30 && c.Edges.Count >= c.Nodes.Count && ChainShare(c.Nodes.Select(v => Deg(nodes[v], es)).ToList()) >= 0.6) ? new[] { 0, 1 } : [0];
        foreach (var mode in modes)
        {
            if (best is { Hard: 0 }) break;   // kiểu trước đã đạt ở khổ này
            foreach (var spread in manual ? new[] { 1.0 } : [1.0, 1.25, 1.6, 2.1, 2.8])
            {
                ct.ThrowIfCancellationRequested();
                var placed = manual ? PlaceManual(nodes, pins, area) : Place(nodes, es, comps, area, spread, useXy, o.Anchor, mode, cache);
                if (placed is null) { best ??= Fail(sz, area, Lx.T("hình vượt vùng in", "drawing exceeds the printable area") + (LastWhy is null ? "" : $" – {LastWhy}")); break; }
                foreach (var n in nodes) if (pins.TryGetValue(n.P.Id, out var pn)) { n.X = pn.X; n.Y = pn.Y; n.Pinned = true; } else n.Pinned = false;
                var a = Decorate(sz, area, nodes, es, ct);
                a.Layout = placed;
                if (best is null || a.Hard < best.Hard || (a.Hard == best.Hard && a.Soft < best.Soft)) best = a;
                if (a.Hard == 0) break;
            }
        }
        return best!;
    }

    private static Attempt Fail((string, double, double, bool) sz, LdBox area, string why) => new() { Size = sz, Hard = int.MaxValue / 2, Reason = why, Area = area };

    private static string? PlaceManual(List<Node> nodes, Dictionary<string, LdPin> pins, LdBox area)
    {
        foreach (var n in nodes) { var p = pins[n.P.Id]; n.X = p.X; n.Y = p.Y; }
        return nodes.All(n => n.X >= area.X && n.X <= area.X + area.W && n.Y >= area.Y && n.Y <= area.Y + area.H) ? "manual" : null;
    }

    // ================================================================================================================ FR-03 bố trí
    private static double MaxNameW(List<Node> nodes, IEnumerable<int> ids) => ids.Select(i => Math.Max(nodes[i].NameSz.W, nodes[i].HText is null ? 0 : nodes[i].HSz.W)).DefaultIfEmpty(10).Max();
    private static double MaxLabW(List<Edge> es, IEnumerable<int> ids) => ids.Select(i => es[i].LabSz.W).DefaultIfEmpty(6).Max();

    /// <summary>Bố trí mọi nhóm vào vùng vẽ. Trả tên kiểu bố trí hoặc null nếu không vừa.</summary>
    private static string? Place(List<Node> nodes, List<Edge> es, List<Comp> comps, LdBox area, double spread, bool useXy, string? anchor, int mode,
        Dictionary<int, (double[] X, double[] Y)> cache)
    {
        if (useXy) return PlaceXy(nodes, area) ? "xy" : null;
        var boxes = new List<(Comp C, double W, double H, double Pad)>();
        var kinds = new List<string>();
        foreach (var c in comps)
        {
            var nameW = MaxNameW(nodes, c.Nodes); var labW = MaxLabW(es, c.Edges);
            var lineH = nodes[c.Nodes[0]].NameSz.H;
            var hasH = c.Nodes.Count(i => nodes[i].HText is not null) > 0.3 * c.Nodes.Count; // tên 2 dòng (có độ cao gốc) chỉ quyết định bước dọc khi chiếm phần lớn
            var padOf = nameW + Gap * 3 + R;
            var codeW = c.Nodes.Max(i => nodes[i].NameSz.W);
            var s = Math.Clamp(Math.Max(nameW, labW) * 1.25 + 4, 14, 45) * spread;      // độ dài cạnh mong muốn
            var py = Math.Max(2 * R + 2 * Gap + ArrL + 1.6, (hasH ? 2 * lineH + 1 : lineH) + 2 * Gap) * spread; // bước dọc của tuyến: đủ mũi tên + khoảng hở
            string kind;
            var degs = c.Nodes.Select(v => Deg(nodes[v], es)).ToList();
            var r = c.Edges.Count - c.Nodes.Count + 1;
            if (c.Nodes.Count == 1) { var v = nodes[c.Nodes[0]]; v.X = 0; v.Y = 0; kind = "single"; }
            else if (r == 1 && degs.All(d => d == 2) && c.Nodes.Count >= 3) { Oval(nodes, es, c, s, anchor); kind = "oval"; }
            else if (r == 0 && degs.Max() <= 2) { if (!Serpentine(nodes, es, c, PathOrder(nodes, es, c, anchor), py, codeW, labW, area.H - 2 * padOf)) return null; kind = "route"; }
            else if (c.Nodes.Count <= 700 && ChainShare(degs) < 0.92 && !(mode == 1 && c.Nodes.Count > 30))
            {
                if (!cache.TryGetValue(c.Index, out var cp))
                {
                    Stress(nodes, es, c, s / spread, anchor);
                    cache[c.Index] = cp = (c.Nodes.Select(i => nodes[i].X).ToArray(), c.Nodes.Select(i => nodes[i].Y).ToArray());
                }
                for (var k = 0; k < c.Nodes.Count; k++) { nodes[c.Nodes[k]].X = cp.X[k] * spread; nodes[c.Nodes[k]].Y = cp.Y[k] * spread; }
                foreach (var ei in c.Edges) es[ei].Bulge = 0;
                kind = "stress";
            }
            else { if (!Serpentine(nodes, es, c, r > 0 ? BandOrder(nodes, es, c, anchor) : DfsOrder(nodes, es, c, anchor), py, codeW, labW, area.H - 2 * padOf)) return null; kind = "serpentine"; }
            kinds.Add(kind);
            var (minX, minY, maxX, maxY) = Bounds(nodes, c.Nodes);
            var pad = padOf;
            foreach (var i in c.Nodes) { nodes[i].X -= minX; nodes[i].Y -= minY; }
            boxes.Add((c, maxX - minX, maxY - minY, pad));
        }
        // xếp kệ: nhóm lớn trước, từ trái sang phải, hết chỗ thì xuống hàng
        double x = 0, y = 0, rowH = 0;
        var order = boxes.Select((b, i) => (b, i)).OrderByDescending(t => t.b.W * t.b.H).ThenBy(t => t.i).ToList();
        var pos = new (double X, double Y)[boxes.Count];
        foreach (var (b, i) in order)
        {
            double bw = b.W + 2 * b.Pad, bh = b.H + 2 * b.Pad;
            if (bw > area.W || bh > area.H) { LastWhy = Lx.T($"nhóm {b.C.Index + 1} cần {bw:0} × {bh:0} mm, vùng vẽ {area.W:0} × {area.H:0} mm", $"group {b.C.Index + 1} needs {bw:0} × {bh:0} mm, drawing area {area.W:0} × {area.H:0} mm"); return null; }
            if (x > 0 && x + bw > area.W) { x = 0; y += rowH; rowH = 0; }
            pos[i] = (x + b.Pad, y + b.Pad);
            x += bw; rowH = Math.Max(rowH, bh);
        }
        var totalH = y + rowH;
        if (totalH > area.H) { LastWhy = Lx.T($"các nhóm cần cao {totalH:0} mm, vùng vẽ {area.H:0} mm", $"groups need {totalH:0} mm height, drawing area {area.H:0} mm"); return null; }
        for (var i = 0; i < boxes.Count; i++)
            foreach (var v in boxes[i].C.Nodes) { nodes[v].X += pos[i].X; nodes[v].Y += pos[i].Y; }
        // lưới nhỏ: phóng khoảng cách (không phóng chữ) cho dễ đọc, cạnh ≤ ~45 mm; rồi canh giữa vùng vẽ
        var all = comps.SelectMany(c => c.Nodes).ToList();
        var (x0, y0, x1, y1) = Bounds(nodes, all);
        var maxPad = boxes.Max(b => b.Pad);
        double cw = x1 - x0, ch = y1 - y0;
        if (!kinds.Any(k => k is "route" or "serpentine") && all.Count > 1)
        {
            var sAvg = AvgEdge(nodes, es, comps);
            var cap = sAvg > 1e-9 ? Math.Max(1, 45 * spread / sAvg) : 1;
            var k = Math.Min(cap, Math.Min(cw > 1e-9 ? (area.W - 2 * maxPad) / cw : cap, ch > 1e-9 ? (area.H - 2 * maxPad) / ch : cap));
            if (k > 1) { foreach (var v in all) { nodes[v].X = x0 + (nodes[v].X - x0) * k; nodes[v].Y = y0 + (nodes[v].Y - y0) * k; } cw *= k; ch *= k; }
        }
        double offX = area.X + (area.W - cw) / 2 - x0, offY = area.Y + Math.Max(maxPad, (area.H - ch) / 2) - y0;
        if (ch + 2 * maxPad > area.H) offY = area.Y + (area.H - ch) / 2 - y0;
        foreach (var v in all) { nodes[v].X += offX; nodes[v].Y += offY; }
        return string.Join("+", kinds.Distinct());
    }

    [ThreadStatic] private static string? LastWhy;
    private static double AvgEdge(List<Node> nodes, List<Edge> es, List<Comp> comps)
    {
        var l = es.Where(e => e.U != e.V).Select(e => Math.Sqrt((nodes[e.U].X - nodes[e.V].X) * (nodes[e.U].X - nodes[e.V].X) + (nodes[e.U].Y - nodes[e.V].Y) * (nodes[e.U].Y - nodes[e.V].Y))).ToList();
        return l.Count == 0 ? 0 : l.Average();
    }
    private static double ChainShare(List<int> degs) => degs.Count(d => d == 2) / (double)degs.Count;

    private static (double, double, double, double) Bounds(List<Node> nodes, IEnumerable<int> ids)
    {
        double a = double.MaxValue, b = double.MaxValue, c = double.MinValue, d = double.MinValue;
        foreach (var i in ids) { a = Math.Min(a, nodes[i].X); b = Math.Min(b, nodes[i].Y); c = Math.Max(c, nodes[i].X); d = Math.Max(d, nodes[i].Y); }
        return (a, b, c, d);
    }

    /// <summary>Giữ tương quan mặt bằng: MỘT phép đồng dạng (tịnh tiến + tỷ lệ đều, trục Y bắc lên trên), không dịch riêng từng mốc.</summary>
    private static bool PlaceXy(List<Node> nodes, LdBox area)
    {
        // quy ước trắc địa VN: X bắc, Y đông → trang: ngang = Y, dọc = −X
        double minE = nodes.Min(n => n.P.Y!.Value), maxE = nodes.Max(n => n.P.Y!.Value), minN = nodes.Min(n => n.P.X!.Value), maxN = nodes.Max(n => n.P.X!.Value);
        var pad = MaxNameW(nodes, nodes.Select(n => n.I)) + 3 * Gap;
        double w = Math.Max(maxE - minE, 1e-9), h = Math.Max(maxN - minN, 1e-9);
        var k = Math.Min((area.W - 2 * pad) / w, (area.H - 2 * pad) / h);
        if (!(k > 0)) return false;
        foreach (var n in nodes)
        {
            n.X = area.X + pad + (n.P.Y!.Value - minE) * k + (area.W - 2 * pad - w * k) / 2;
            n.Y = area.Y + pad + (maxN - n.P.X!.Value) * k + (area.H - 2 * pad - h * k) / 2;
        }
        // mốc trùng/ quá gần ở tỷ lệ này → cần khổ lớn hơn (kiểm tra ở bước đặt nhãn)
        return true;
    }

    private static int AnchorOf(List<Node> nodes, List<Edge> es, Comp c, string? anchor)
    {
        if (anchor is not null) { var a = c.Nodes.FirstOrDefault(i => nodes[i].P.Id == anchor || nodes[i].P.Code == anchor, -1); if (a >= 0) return a; }
        var fx = c.Nodes.Where(i => nodes[i].P.Fixed).OrderByDescending(i => Deg(nodes[i], es)).ThenBy(i => nodes[i].P.Code, NameOrder.Instance).ToList();
        if (fx.Count > 0) return fx[0];
        return c.Nodes.OrderByDescending(i => Deg(nodes[i], es)).ThenBy(i => nodes[i].P.Code, NameOrder.Instance).First();
    }

    /// <summary>Tuyến đơn: bắt đầu ở đầu mút (ưu tiên mốc gốc / mốc neo), đi hết tuyến.</summary>
    private static List<int> PathOrder(List<Node> nodes, List<Edge> es, Comp c, string? anchor)
    {
        var endsL = c.Nodes.Where(i => Deg(nodes[i], es) == 1).ToList();
        var a = AnchorOf(nodes, es, c, anchor);
        var start = endsL.Contains(a) ? a : endsL.OrderByDescending(i => nodes[i].P.Fixed).ThenBy(i => nodes[i].P.Code, NameOrder.Instance).First();
        var order = new List<int> { start }; var seen = new HashSet<int> { start };
        while (true)
        {
            var v = order[^1];
            var nx = nodes[v].Edges.Select(ei => Other(es[ei], v)).Where(w => !seen.Contains(w)).Distinct().ToList();
            if (nx.Count == 0) break;
            order.Add(nx[0]); seen.Add(nx[0]);
        }
        return order;
    }

    /// <summary>Thứ tự duyệt sâu trên cây khung từ một đầu đường kính; nhánh ngắn trước để trục chính liền mạch.</summary>
    private static List<int> DfsOrder(List<Node> nodes, List<Edge> es, Comp c, string? anchor)
    {
        int Far(int s)
        {
            var d = new Dictionary<int, int> { [s] = 0 }; var q = new Queue<int>(); q.Enqueue(s); var last = s;
            while (q.Count > 0) { var v = q.Dequeue(); last = v; foreach (var ei in nodes[v].Edges) { var w = Other(es[ei], v); if (d.TryAdd(w, d[v] + 1)) q.Enqueue(w); } }
            return last;
        }
        var a = AnchorOf(nodes, es, c, anchor);
        var start = nodes[a].P.Fixed && Deg(nodes[a], es) == 1 ? a : Far(Far(a));
        // kích thước cây con (để đi nhánh ngắn trước)
        var parent = new Dictionary<int, int> { [start] = -1 }; var bfs = new List<int> { start };
        for (var k = 0; k < bfs.Count; k++) foreach (var ei in nodes[bfs[k]].Edges) { var w = Other(es[ei], bfs[k]); if (parent.TryAdd(w, bfs[k])) bfs.Add(w); }
        var size = bfs.ToDictionary(v => v, _ => 1);
        for (var k = bfs.Count - 1; k > 0; k--) size[parent[bfs[k]]] += size[bfs[k]];
        var children = bfs.ToDictionary(v => v, _ => new List<int>());
        foreach (var v in bfs.Skip(1)) children[parent[v]].Add(v);
        var order = new List<int>(); var st = new Stack<int>(); st.Push(start);
        while (st.Count > 0)
        {
            var v = st.Pop(); order.Add(v);
            foreach (var w in children[v].OrderByDescending(w => size[w]).ThenByDescending(w => nodes[w].P.Code, NameOrder.Instance)) st.Push(w); // đẩy lớn trước → nhỏ ra trước
        }
        return order;
    }

    /// <summary>Thứ tự dải hẹp (Cuthill–McKee từ mốc ngoại biên): cạnh nối tắt chỉ nối các mốc gần nhau trong thứ tự → cung ngắn.</summary>
    private static List<int> BandOrder(List<Node> nodes, List<Edge> es, Comp c, string? anchor)
    {
        int Far(int s0)
        {
            var d = new Dictionary<int, int> { [s0] = 0 }; var q = new Queue<int>(); q.Enqueue(s0); var last = s0;
            while (q.Count > 0) { var v = q.Dequeue(); last = v; foreach (var ei in nodes[v].Edges) { var w = Other(es[ei], v); if (d.TryAdd(w, d[v] + 1)) q.Enqueue(w); } }
            return last;
        }
        var a = AnchorOf(nodes, es, c, anchor);
        var start = Far(Far(a));
        if (nodes[a].P.Fixed && Deg(nodes[a], es) <= 2) start = a;
        var order = new List<int> { start }; var seen = new HashSet<int> { start };
        for (var k = 0; k < order.Count; k++)
            foreach (var w in nodes[order[k]].Edges.Select(ei => Other(es[ei], order[k])).Distinct().Where(w => !seen.Contains(w))
                         .OrderBy(w => Deg(nodes[w], es)).ThenBy(w => nodes[w].P.Code, NameOrder.Instance).ToList())
                if (seen.Add(w)) order.Add(w);
        return order;
    }

    /// <summary>Uốn khúc dọc (trên xuống, sang cột, dưới lên…) – tuyến dài vẫn trên một tờ; cột rộng theo tên mốc + nhãn đo bằng phông thật.</summary>
    private static bool Serpentine(List<Node> nodes, List<Edge> es, Comp c, List<int> order, double py, double nameW, double labW, double maxH)
    {
        var colW = labW + 2 * Gap + 2 * R + 2 * Gap + nameW + 2 * Gap;
        var k = Math.Max(1, (int)Math.Floor(maxH / py) + 1);
        if (order.Count <= k) k = order.Count;
        for (var i = 0; i < order.Count; i++)
        {
            int col = i / k, row = i % k;
            if (col % 2 == 1) row = k - 1 - row;
            nodes[order[i]].X = col * colW; nodes[order[i]].Y = row * py;
        }
        // cạnh không nối hai mốc liền kề trong thứ tự → cung lồi (tránh đè lên chuỗi)
        var idx = new Dictionary<int, int>(); for (var i = 0; i < order.Count; i++) idx[order[i]] = i;
        foreach (var ei in c.Edges)
        {
            var e = es[ei];
            if (e.U != e.V && Math.Abs(idx[e.U] - idx[e.V]) != 1) e.Bulge = 0.35 * (ei % 2 == 0 ? 1 : -1);
            else e.Bulge = 0;
        }
        return true;
    }

    /// <summary>Vòng đơn dạng ôvan, theo thứ tự vòng, mốc neo bên trái.</summary>
    private static void Oval(List<Node> nodes, List<Edge> es, Comp c, double s, string? anchor)
    {
        var a = AnchorOf(nodes, es, c, anchor);
        var order = new List<int> { a }; var seen = new HashSet<int> { a }; var prevE = -1;
        while (true)
        {
            var v = order[^1];
            var next = nodes[v].Edges.Where(ei => ei != prevE).Select(ei => (ei, w: Other(es[ei], v))).FirstOrDefault(t => !seen.Contains(t.w), (ei: -1, w: -1));
            if (next.ei < 0) break;
            order.Add(next.w); seen.Add(next.w); prevE = next.ei;
        }
        var n = order.Count;
        var per = n * s;                       // chu vi ≈ n·s; ôvan ngang tỷ lệ 1,45 : 1
        double ry = per / (2 * Math.PI * 1.25), rx = ry * 1.45;
        for (var i = 0; i < n; i++)
        {
            var t = Math.PI + 2 * Math.PI * i / n;   // bắt đầu bên trái, đi theo chiều kim đồng hồ (trên trước)
            nodes[order[i]].X = rx * Math.Cos(t); nodes[order[i]].Y = -ry * Math.Sin(t);
        }
        foreach (var ei in c.Edges) es[ei].Bulge = 0;
    }

    /// <summary>Stress majorization (SMACOF) với khoảng cách đồ thị × s; khởi tạo tròn theo thứ tự duyệt rộng từ mốc neo (tất định).</summary>
    private static void Stress(List<Node> nodes, List<Edge> es, Comp c, double s, string? anchor)
    {
        var ids = c.Nodes; int n = ids.Count;
        var loc = new Dictionary<int, int>(); for (var i = 0; i < n; i++) loc[ids[i]] = i;
        var d = new int[n, n];
        var a = AnchorOf(nodes, es, c, anchor);
        var bfsOrder = new List<int>();
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++) d[i, j] = -1;
            var q = new Queue<int>(); q.Enqueue(i); d[i, i] = 0;
            while (q.Count > 0) { var v = q.Dequeue(); foreach (var ei in nodes[ids[v]].Edges) { var w = loc[Other(es[ei], ids[v])]; if (d[i, w] < 0) { d[i, w] = d[i, v] + 1; q.Enqueue(w); } } }
            if (ids[i] == a) { var order = Enumerable.Range(0, n).OrderBy(j => d[i, j]).ThenBy(j => nodes[ids[j]].P.Code, NameOrder.Instance); bfsOrder.AddRange(order); }
        }
        var el = c.Edges.Where(ei => es[ei].U != es[ei].V).Select(ei => (loc[es[ei].U], loc[es[ei].V])).Distinct().ToList();
        var adj = Enumerable.Range(0, n).Select(_ => new List<int>()).ToArray();
        foreach (var (u0, v0) in el) { adj[u0].Add(v0); adj[v0].Add(u0); }
        // ---- các phương án khởi tạo (tất định); chọn phương án ít giao cắt nhất rồi ít ứng suất nhất
        var inits = new List<(double[] X, double[] Y, bool Refine)>();
        var rad = n * s / (2 * Math.PI);
        { var x0 = new double[n]; var y0 = new double[n]; for (var k = 0; k < n; k++) { var t = 2 * Math.PI * k / n; x0[bfsOrder[k]] = rad * Math.Cos(t); y0[bfsOrder[k]] = rad * Math.Sin(t); } inits.Add((x0, y0, true)); }
        var cycle = LongCycle(adj, loc[a], n);
        if (cycle.Count >= 3)
        {
            // Tutte: vòng dài nhất lên ôvan, mốc còn lại = trung bình láng giềng (lưới phẳng 3-liên thông → không giao cắt)
            var x0 = new double[n]; var y0 = new double[n]; var fix = new bool[n];
            var cr = Math.Max(cycle.Count * s / (2 * Math.PI), s);
            for (var k = 0; k < cycle.Count; k++) { var t = Math.PI + 2 * Math.PI * k / cycle.Count; x0[cycle[k]] = cr * 1.3 * Math.Cos(t); y0[cycle[k]] = -cr * Math.Sin(t); fix[cycle[k]] = true; }
            for (var k = 0; k < n; k++) if (!fix[k]) { x0[k] = 1e-3 * k; y0[k] = 1e-3 * (k % 7); }
            for (var it = 0; it < 400; it++)
                for (var k = 0; k < n; k++)
                {
                    if (fix[k] || adj[k].Count == 0) continue;
                    double sx = 0, sy = 0; foreach (var w in adj[k]) { sx += x0[w]; sy += y0[w]; }
                    x0[k] = sx / adj[k].Count; y0[k] = sy / adj[k].Count;
                }
            inits.Add(((double[])x0.Clone(), (double[])y0.Clone(), true));
            inits.Add((x0, y0, false));
        }
        double[] x = [], y = []; var bestKey = (int.MaxValue, double.MaxValue);
        foreach (var (ix, iy, refine) in inits)
        {
            var (cx, cy) = refine ? Smacof(d, ix, iy, s) : (ix, iy);
            var cross = StraightCrossings(el, cx, cy);
            var energy = Energy(d, cx, cy, s);
            // mốc dồn cụm (Tutte trên đồ thị không phẳng) → loại: không đếm được giao cắt đúng khi mốc trùng nhau
            var md = double.MaxValue;
            for (var p1 = 0; p1 < n && md >= 0.25 * s; p1++) for (var p2 = p1 + 1; p2 < n; p2++) md = Math.Min(md, Math.Sqrt((cx[p1] - cx[p2]) * (cx[p1] - cx[p2]) + (cy[p1] - cy[p2]) * (cy[p1] - cy[p2])));
            if (md < 0.25 * s) cross += 1_000_000;
            // khoảng cách nhỏ nhất quá bé (Tutte dồn cụm) → phạt
            if (!refine) energy *= 1.5;
            if ((cross, energy).CompareTo(bestKey) < 0) { bestKey = (cross, energy); x = cx; y = cy; }
        }
        // xoay trục chính theo chiều dọc (tờ dọc), mốc neo lên trên-trái
        double mx = x.Average(), my = y.Average(), sxx = 0, syy = 0, sxy = 0;
        for (var i = 0; i < n; i++) { var dx = x[i] - mx; var dy = y[i] - my; sxx += dx * dx; syy += dy * dy; sxy += dx * dy; }
        var th = 0.5 * Math.Atan2(2 * sxy, sxx - syy);           // hướng trục chính
        var rot = Math.PI / 2 - th;
        double cs = Math.Cos(rot), sn = Math.Sin(rot);
        for (var i = 0; i < n; i++) { var dx = x[i] - mx; var dy = y[i] - my; x[i] = dx * cs - dy * sn; y[i] = dx * sn + dy * cs; }
        var ai = loc[a];
        if (y[ai] > 0) for (var i = 0; i < n; i++) y[i] = -y[i];
        if (x[ai] > 0) for (var i = 0; i < n; i++) x[i] = -x[i];
        // giãn để hai mốc gần nhất cách ≥ 0,5·s
        var minD = double.MaxValue;
        for (var i = 0; i < n; i++) for (var j = i + 1; j < n; j++) minD = Math.Min(minD, Math.Sqrt((x[i] - x[j]) * (x[i] - x[j]) + (y[i] - y[j]) * (y[i] - y[j])));
        var k2 = minD < 0.5 * s && minD > 1e-9 ? Math.Min(3, 0.5 * s / minD) : 1; // có giới hạn: hai mốc gần trùng không được thổi phồng cả lưới
        for (var i = 0; i < n; i++) { nodes[ids[i]].X = x[i] * k2; nodes[ids[i]].Y = y[i] * k2; }
        foreach (var ei in c.Edges) es[ei].Bulge = 0;
    }


    private static (double[], double[]) Smacof(int[,] d, double[] x0, double[] y0, double s)
    {
        var n = x0.Length; var x = (double[])x0.Clone(); var y = (double[])y0.Clone();
        var nx = new double[n]; var ny = new double[n];
        for (var it = 0; it < 300; it++)
        {
            double moved = 0;
            for (var i = 0; i < n; i++)
            {
                double sx = 0, sy = 0, sw = 0;
                for (var j = 0; j < n; j++)
                {
                    if (i == j || d[i, j] <= 0) continue;
                    var dij = d[i, j] * s; var w = 1.0 / (dij * dij);
                    var dx = x[i] - x[j]; var dy = y[i] - y[j]; var dist = Math.Sqrt(dx * dx + dy * dy);
                    if (dist < 1e-9) { dx = 1e-3 * (i - j); dy = 1e-3; dist = Math.Sqrt(dx * dx + dy * dy); }
                    sx += w * (x[j] + dij * dx / dist); sy += w * (y[j] + dij * dy / dist); sw += w;
                }
                if (sw == 0) { nx[i] = x[i]; ny[i] = y[i]; continue; }
                nx[i] = sx / sw; ny[i] = sy / sw;
                moved = Math.Max(moved, Math.Abs(nx[i] - x[i]) + Math.Abs(ny[i] - y[i]));
            }
            (x, nx) = (nx, x); (y, ny) = (ny, y);
            if (moved < 0.01 * s) break;
        }
        return (x, y);
    }

    private static double Energy(int[,] d, double[] x, double[] y, double s)
    {
        double e = 0; var n = x.Length;
        for (var i = 0; i < n; i++) for (var j = i + 1; j < n; j++)
        {
            if (d[i, j] <= 0) continue;
            var dij = d[i, j] * s; var dist = Math.Sqrt((x[i] - x[j]) * (x[i] - x[j]) + (y[i] - y[j]) * (y[i] - y[j]));
            e += (dist - dij) * (dist - dij) / (dij * dij);
        }
        return e;
    }

    private static int StraightCrossings(List<(int, int)> el, double[] x, double[] y)
    {
        var c = 0;
        for (var i = 0; i < el.Count; i++)
            for (var j = i + 1; j < el.Count; j++)
            {
                var (a, b) = el[i]; var (p, q) = el[j];
                if (a == p || a == q || b == p || b == q) continue;
                if (Inter(x[a], y[a], x[b], y[b], x[p], y[p], x[q], y[q])) c++;
            }
        return c;
    }

    /// <summary>Vòng đơn dài: DFS có ngân sách (lưới nhỏ) hoặc vòng cơ sở dài nhất theo cây khung duyệt rộng; trả theo thứ tự vòng.</summary>
    private static List<int> LongCycle(List<int>[] adj, int start, int n)
    {
        var best = new List<int>();
        // vòng cơ sở từ cây BFS
        var par = Enumerable.Repeat(-1, n).ToArray(); var dep = new int[n]; var seen = new bool[n];
        var q = new Queue<int>(); q.Enqueue(start); seen[start] = true;
        while (q.Count > 0) { var v = q.Dequeue(); foreach (var w in adj[v]) if (!seen[w]) { seen[w] = true; par[w] = v; dep[w] = dep[v] + 1; q.Enqueue(w); } }
        for (var a = 0; a < n; a++)
            foreach (var b in adj[a])
            {
                if (a > b || par[a] == b || par[b] == a || !seen[a] || !seen[b]) continue;
                var pa = new List<int> { a }; var pb = new List<int> { b };
                while (pa[^1] != pb[^1])
                {
                    if (dep[pa[^1]] >= dep[pb[^1]]) pa.Add(par[pa[^1]]); else pb.Add(par[pb[^1]]);
                }
                pb.RemoveAt(pb.Count - 1); pb.Reverse();
                var cyc = pa.Concat(pb).ToList();
                if (cyc.Count > best.Count) best = cyc;
            }
        // lưới nhỏ: tìm vòng dài hơn bằng DFS có ngân sách
        if (n <= 60)
        {
            var budget = 200_000; var path = new List<int>(); var on = new bool[n];
            void Dfs(int v, int root)
            {
                if (--budget < 0) return;
                path.Add(v); on[v] = true;
                foreach (var w in adj[v])
                {
                    if (w == root && path.Count >= 3 && path.Count > best.Count) best = [.. path];
                    if (!on[w] && w > root) Dfs(w, root);
                    if (budget < 0) break;
                }
                path.RemoveAt(path.Count - 1); on[v] = false;
            }
            for (var r0 = 0; r0 < n && budget > 0; r0++) Dfs(r0, r0);
        }
        return best;
    }

    // ================================================================================================================ 5.3–5.5 cung, mũi tên, nhãn, kiểm tra
    private sealed class Grid
    {
        private readonly double _cell; private readonly Dictionary<long, List<int>> _m = [];
        public readonly List<(double X0, double Y0, double X1, double Y1, int Kind, int Owner, int Owner2)> Items = [];
        public Grid(double cell) { _cell = cell; }
        public Grid Clone() { var c = new Grid(_cell); c.Items.AddRange(Items); foreach (var (k, l) in _m) c._m[k] = [.. l]; return c; }
        private long Key(int a, int b) => ((long)a << 32) ^ (uint)b;
        public int Add(double x0, double y0, double x1, double y1, int kind, int owner, int owner2 = -1)
        {
            var id = Items.Count; Items.Add((Math.Min(x0, x1), Math.Min(y0, y1), Math.Max(x0, x1), Math.Max(y0, y1), kind, owner, owner2));
            var it = Items[id];
            for (var a = (int)Math.Floor(it.X0 / _cell); a <= (int)Math.Floor(it.X1 / _cell); a++)
                for (var b = (int)Math.Floor(it.Y0 / _cell); b <= (int)Math.Floor(it.Y1 / _cell); b++)
                {
                    if (!_m.TryGetValue(Key(a, b), out var l)) _m[Key(a, b)] = l = [];
                    l.Add(id);
                }
            return id;
        }
        public IEnumerable<int> Query(double x0, double y0, double x1, double y1)
        {
            var seen = new HashSet<int>();
            for (var a = (int)Math.Floor(x0 / _cell); a <= (int)Math.Floor(x1 / _cell); a++)
                for (var b = (int)Math.Floor(y0 / _cell); b <= (int)Math.Floor(y1 / _cell); b++)
                    if (_m.TryGetValue(Key(a, b), out var l)) foreach (var i in l) if (seen.Add(i)) yield return i;
        }
    }
    // loại vật cản
    private const int KNode = 0, KSeg = 1, KText = 2, KArrow = 3;

    private static Attempt Decorate((string Name, double W, double H, bool Custom) sz, LdBox area, List<Node> nodes, List<Edge> es, CancellationToken ct)
    {
        var a = new Attempt { Size = sz, Area = area };
        int hard = 0; double soft = 0; var reasons = new SortedDictionary<string, int>(StringComparer.Ordinal);
        void Bad(string why, int k = 1) { hard += k; reasons[why] = reasons.GetValueOrDefault(why) + k; }
        // ---- ra ngoài vùng in / mốc quá gần
        foreach (var n in nodes) if (n.X < area.X || n.X > area.X + area.W || n.Y < area.Y || n.Y > area.Y + area.H) Bad(Lx.T("mốc ra ngoài vùng in", "point outside the printable area"));
        var g = new Grid(5);
        foreach (var n in nodes) g.Add(n.X - R, n.Y - R, n.X + R, n.Y + R, KNode, n.I);
        foreach (var n in nodes)
            foreach (var j in g.Query(n.X - 2 * R - Gap, n.Y - 2 * R - Gap, n.X + 2 * R + Gap, n.Y + 2 * R + Gap))
            {
                var it = g.Items[j]; if (it.Owner <= n.I) continue;
                var m = nodes[it.Owner];
                if (Math.Sqrt((m.X - n.X) * (m.X - n.X) + (m.Y - n.Y) * (m.Y - n.Y)) < 2 * R + Gap) Bad(Lx.T("mốc quá gần nhau", "points too close"));
            }
        // ---- cung Bézier (5.3)
        Curves(nodes, es);
        foreach (var e in es)
        {
            for (var k = 0; k + 1 < e.Sx.Length; k++) g.Add(e.Sx[k], e.Sy[k], e.Sx[k + 1], e.Sy[k + 1], KSeg, e.I);
            if (e.U != e.V)
            {
                var chord = Math.Sqrt((nodes[e.V].X - nodes[e.U].X) * (nodes[e.V].X - nodes[e.U].X) + (nodes[e.V].Y - nodes[e.U].Y) * (nodes[e.V].Y - nodes[e.U].Y));
                if (chord < 2 * R + ArrL + 2) Bad(Lx.T("đoạn quá ngắn để đặt mũi tên", "segment too short for its arrow"));
            }
        }
        // ---- đường đè lên mốc không liên quan (điều kiện cứng)
        foreach (var n in nodes)
            foreach (var j in g.Query(n.X - R - 0.6, n.Y - R - 0.6, n.X + R + 0.6, n.Y + R + 0.6))
            {
                var it = g.Items[j]; if (it.Kind != KSeg) continue;
                var e = es[it.Owner]; if (e.U == n.I || e.V == n.I) continue;
                if (SegDist(n.X, n.Y, it) < R + 0.6) { Bad(Lx.T("đường đè lên mốc không liên quan", "a line crosses an unrelated point")); break; }
            }
        // ---- giao cắt (đếm, vẽ vượt nét có viền trắng)
        a.Crossings = CountCrossings(es, g);
        soft += a.Crossings * 5;
        ct.ThrowIfCancellationRequested();
        // ---- mũi tên (5.4): 40–70 % chiều dài cung, theo tiếp tuyến
        a.Arrows = es.Select(_ => new List<LdArrow>()).ToList();
        foreach (var e in es)
        {
            var tried = new[] { 0.5, 0.42, 0.58, 0.46, 0.54, 0.65, 0.35, 0.7 };
            LdArrow? pick = null; var pickBox = (0.0, 0.0, 0.0, 0.0);
            foreach (var f in tried)
            {
                var (px, py, ang) = AtLength(e, f);
                var hb = ArrL / 2 + 0.3;
                var box = (px - hb, py - hb, px + hb, py + hb);
                var clash = g.Query(box.Item1, box.Item2, box.Item3, box.Item4).Any(j =>
                {
                    var it = g.Items[j];
                    if (it.Kind == KSeg) return it.Owner != e.I && SegRect(it, box);
                    if (it.Kind == KNode) return Overlap(it, box, 0.3);
                    return Overlap(it, box, 0.3);
                });
                if (!clash) { pick = new LdArrow(px, py, ang); pickBox = box; break; }
                pick ??= new LdArrow(px, py, ang);
            }
            if (pickBox == (0.0, 0.0, 0.0, 0.0)) { soft += 3; var hb = ArrL / 2 + 0.3; pickBox = (pick!.X - hb, pick.Y - hb, pick.X + hb, pick.Y + hb); }
            a.Arrows[e.I].Add(pick!);
            g.Add(pickBox.Item1, pickBox.Item2, pickBox.Item3, pickBox.Item4, KArrow, e.I);
            // đường dài: lặp mũi tên cùng chiều mỗi ~70 mm
            var len = e.Cum.Length > 0 ? e.Cum[^1] : 0;
            if (len > 140)
                foreach (var f in new[] { 0.2, 0.8 })
                {
                    var (px, py, ang) = AtLength(e, f);
                    a.Arrows[e.I].Add(new LdArrow(px, py, ang));
                    g.Add(px - ArrL / 2, py - ArrL / 2, px + ArrL / 2, py + ArrL / 2, KArrow, e.I);
                }
        }
        // ---- chữ: hai thứ tự (tên trước / nhãn trước) – giữ phương án ít lỗi hơn
        var g0 = g.Clone();
        var t1 = Texts(g, nodes, es, area, false);
        if (t1.NameFail + t1.LabelFail > 0)
        {
            var t2 = Texts(g0.Clone(), nodes, es, area, true);
            if (t2.NameFail + t2.LabelFail < t1.NameFail + t1.LabelFail) t1 = t2;
        }
        a.Names = t1.Names; a.Heights = t1.Heights; a.Labels = t1.Labels;
        if (t1.NameFail > 0) Bad(Lx.T("không đủ chỗ đặt tên mốc", "no room for a point name"), t1.NameFail);
        if (t1.LabelFail > 0) Bad(Lx.T("không đủ chỗ đặt nhãn đoạn", "no room for a segment label"), t1.LabelFail);
        a.X = nodes.Select(n => n.X).ToArray(); a.Y = nodes.Select(n => n.Y).ToArray();
        a.Curves = es.Select(e => (double[])e.P.Clone()).ToList();
        a.Hard = hard; a.Soft = soft;
        a.Reason = reasons.Count == 0 ? "" : string.Join("; ", reasons.Select(kv => $"{kv.Key} ({kv.Value})"));
        return a;
    }


    private sealed record TextPlan(List<LdText?> Names, List<LdText?> Heights, List<LdText> Labels, int NameFail, int LabelFail);

    private static TextPlan Texts(Grid g, List<Node> nodes, List<Edge> es, LdBox area, bool labelsFirst)
    {
        var names = nodes.Select(_ => (LdText?)null).ToList(); var heights = nodes.Select(_ => (LdText?)null).ToList();
        var labels = es.Select(_ => new LdText("", 0, 0, 0, 0, 0, LabelPt)).ToList();
        int nf = 0, lf = 0;
        void Names()
        {
            // tên mốc: 8 hướng (xa các cạnh nối), rồi tăng khoảng cách
            foreach (var n in nodes.OrderByDescending(n => n.HText is not null).ThenByDescending(n => Deg(n, es)).ThenBy(n => n.P.Code, NameOrder.Instance))
            {
                var w = Math.Max(n.NameSz.W, n.HText is null ? 0 : n.HSz.W);
                var h = n.NameSz.H + (n.HText is null ? 0 : n.HSz.H);
                var dirs = Enumerable.Range(0, 8).Select(k => k * Math.PI / 4).ToList();
                var inc = n.Edges.Select(ei => { var e = es[ei]; var (tx, ty) = TangentAt(e, n.I); return Math.Atan2(ty, tx); }).ToList();
                double Score(double ang) => inc.Count == 0 ? (ang == 0 ? 0 : 1 + ang) : -inc.Min(t => Math.Abs(Math.IEEERemainder(ang - t, 2 * Math.PI)));
                // làm tròn điểm để hai hướng tương đương (trái/phải của tuyến dọc) không bị nhiễu số; hòa → phải, dưới, trên, trái
                var ordered = dirs.OrderBy(x => Math.Round(Score(x), 2)).ThenBy(x => x == 0 ? 0 : x == Math.PI / 2 ? 1 : x == 3 * Math.PI / 2 ? 2 : 3).ThenBy(x => x).ToList();
                (double X, double Y)? at = null;
                foreach (var dist in new[] { R + Gap, R + Gap * 2.2, R + Gap * 4, R + Gap * 7 })
                {
                    foreach (var ang in ordered)
                    {
                        var (bx, by) = BoxAt(n.X, n.Y, ang, dist, w, h);
                        var box = (bx, by, bx + w, by + h);
                        if (!InArea(box, area) || Clashes(g, box, Gap, -1)) continue;
                        at = (bx, by); break;
                    }
                    if (at is not null) break;
                }
                if (at is null) { nf++; var (bx, by) = BoxAt(n.X, n.Y, 0, R + Gap, w, h); at = (bx, by); }
                var (x0, y0) = at.Value;
                names[n.I] = new LdText(n.P.Code, x0, y0, n.NameSz.W, n.NameSz.H, n.NameSz.A, NamePt);
                if (n.HText is not null) heights[n.I] = new LdText(n.HText, x0, y0 + n.NameSz.H, n.HSz.W, n.HSz.H, n.HSz.A, LabelPt);
                g.Add(x0, y0, x0 + w, y0 + h, KText, n.I);
            }
        }
        void Labels()
        {
            // nhãn đoạn: 50/35/65 % chiều dài cung (rồi 25/75 %), hai phía, tăng khoảng cách
            foreach (var e in es)
            {
                double w = e.LabSz.W, h = e.LabSz.H;
                LdText? lab = null;
                foreach (var mult in new[] { 1.0, 1.8, 3.0, 4.5 })
                {
                    foreach (var f in new[] { 0.5, 0.35, 0.65, 0.25, 0.75 })
                    {
                        foreach (var side in SidesFor(e, f))
                        {
                            var (px, py, ang) = AtLength(e, f);
                            var nxv = -Math.Sin(ang * Math.PI / 180) * side; var nyv = Math.Cos(ang * Math.PI / 180) * side;
                            var ext = Math.Abs(nxv) * w / 2 + Math.Abs(nyv) * h / 2;     // khoảng theo pháp tuyến tới mép hộp chữ
                            var off = (Gap + Stroke / 2) * mult + ext;
                            var cx = px + nxv * off; var cy = py + nyv * off;
                            var box = (cx - w / 2, cy - h / 2, cx + w / 2, cy + h / 2);
                            if (!InArea(box, area) || Clashes(g, box, Gap, -1)) continue;
                            lab = new LdText(e.Label, box.Item1, box.Item2, w, h, e.LabSz.A, LabelPt); break;
                        }
                        if (lab is not null) break;
                    }
                    if (lab is not null) break;
                }
                if (lab is null)
                {
                    lf++;
                    var (px, py, _) = AtLength(e, 0.5); lab = new LdText(e.Label, px + Gap, py, w, h, e.LabSz.A, LabelPt);
                }
                labels[e.I] = lab;
                g.Add(lab.X, lab.Y, lab.X + w, lab.Y + h, KText, -1, e.I);
            }
        }
        if (labelsFirst) { Labels(); Names(); } else { Names(); Labels(); }
        return new TextPlan(names, heights, labels, nf, lf);
    }

    /// <summary>Phía đặt nhãn: đoạn gần dọc → bên trái trước (tên mốc ở bên phải); đoạn gần ngang → bên dưới trước.</summary>
    private static int[] SidesFor(Edge e, double f)
    {
        var (_, _, ang) = AtLength(e, f);
        var th = ang * Math.PI / 180; double nx = -Math.Sin(th), ny = Math.Cos(th);
        var vertical = Math.Abs(Math.Sin(th)) > 0.7;
        var plusFirst = vertical ? nx < 0 : ny > 0;
        return plusFirst ? [1, -1] : [-1, 1];
    }

    private static bool InArea((double X0, double Y0, double X1, double Y1) b, LdBox area) =>
        b.X0 >= area.X - 0.01 && b.Y0 >= area.Y - 0.01 && b.X1 <= area.X + area.W + 0.01 && b.Y1 <= area.Y + area.H + 0.01;

    private static (double X, double Y) BoxAt(double cx, double cy, double ang, double dist, double w, double h)
    {
        // điểm neo trên vòng bán kính dist theo hướng ang; hộp chữ dựng ra phía ngoài
        double dx = Math.Cos(ang), dy = Math.Sin(ang);
        var px = cx + dx * dist; var py = cy + dy * dist;
        var bx = dx > 0.3 ? px : dx < -0.3 ? px - w : px - w / 2;
        var by = dy > 0.3 ? py : dy < -0.3 ? py - h : py - h / 2;
        return (bx, by);
    }

    private static bool Clashes(Grid g, (double X0, double Y0, double X1, double Y1) box, double gap, int ignoreEdge)
    {
        var q = (box.X0 - gap, box.Y0 - gap, box.X1 + gap, box.Y1 + gap);
        foreach (var j in g.Query(q.Item1, q.Item2, q.Item3, q.Item4))
        {
            var it = g.Items[j];
            if (it.Kind == KSeg) { if (it.Owner != ignoreEdge && SegRect(it, q)) return true; }
            else if (Overlap(it, q, 0)) return true;
        }
        return false;
    }

    private static bool Overlap((double X0, double Y0, double X1, double Y1, int, int, int) it, (double X0, double Y0, double X1, double Y1) b, double pad) =>
        it.X0 - pad < b.X1 && it.X1 + pad > b.X0 && it.Y0 - pad < b.Y1 && it.Y1 + pad > b.Y0;

    private static bool SegRect((double X0, double Y0, double X1, double Y1, int Kind, int Owner, int O2) s, (double X0, double Y0, double X1, double Y1) r)
    {
        // đoạn thẳng lưu theo hộp bao (x0,y0)-(x1,y1) mất hướng chéo → dùng kiểm tra Liang–Barsky trên hai đường chéo có thể; đoạn mẫu ngắn (≤ 2 mm) nên xét hộp bao là đủ chặt
        return s.X0 < r.X1 && s.X1 > r.X0 && s.Y0 < r.Y1 && s.Y1 > r.Y0;
    }

    private static double SegDist(double px, double py, (double X0, double Y0, double X1, double Y1, int, int, int) s)
    {
        // khoảng cách tới hộp bao đoạn mẫu (đoạn ngắn) – xấp xỉ bảo thủ
        var dx = Math.Max(Math.Max(s.X0 - px, 0), px - s.X1); var dy = Math.Max(Math.Max(s.Y0 - py, 0), py - s.Y1);
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static int CountCrossings(List<Edge> es, Grid g)
    {
        var pairs = new HashSet<(int, int)>();
        foreach (var e in es)
            for (var k = 0; k + 1 < e.Sx.Length; k++)
            {
                double ax = e.Sx[k], ay = e.Sy[k], bx = e.Sx[k + 1], by = e.Sy[k + 1];
                foreach (var j in g.Query(Math.Min(ax, bx), Math.Min(ay, by), Math.Max(ax, bx), Math.Max(ay, by)))
                {
                    var it = g.Items[j]; if (it.Kind != KSeg || it.Owner <= e.I) continue;
                    var f = es[it.Owner];
                    if (f.U == e.U || f.U == e.V || f.V == e.U || f.V == e.V) continue;
                    // tìm lại đoạn mẫu thật của f
                    for (var m = 0; m + 1 < f.Sx.Length; m++)
                        if (Inter(ax, ay, bx, by, f.Sx[m], f.Sy[m], f.Sx[m + 1], f.Sy[m + 1])) { pairs.Add((e.I, f.I)); break; }
                }
            }
        return pairs.Count;
    }

    private static bool Inter(double ax, double ay, double bx, double by, double cx, double cy, double dx, double dy)
    {
        double d1 = (dx - cx) * (ay - cy) - (dy - cy) * (ax - cx), d2 = (dx - cx) * (by - cy) - (dy - cy) * (bx - cx);
        double d3 = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax), d4 = (bx - ax) * (dy - ay) - (by - ay) * (dx - ax);
        return d1 * d2 < 0 && d3 * d4 < 0;
    }

    /// <summary>Cung Bézier bậc ba: điểm đầu/cuối ở biên ký hiệu; điểm điều khiển theo tiếp tuyến trơn qua mốc bậc 2 (Catmull–Rom), phân làn cạnh song song theo mã ổn định.</summary>
    private static void Curves(List<Node> nodes, List<Edge> es)
    {
        // phân làn: nhóm theo cặp mốc không thứ tự
        foreach (var grp in es.Where(e => e.U != e.V).GroupBy(e => (Math.Min(e.U, e.V), Math.Max(e.U, e.V))))
        {
            var l = grp.OrderBy(e => e.E.Id, StringComparer.Ordinal).ToList();
            for (var i = 0; i < l.Count; i++) { l[i].Lane = i; l[i].Lanes = l.Count; }
        }
        // tiếp tuyến tại mốc bậc 2 (hai láng giềng khác nhau, không song song)
        var tan = new (double X, double Y)?[nodes.Count];
        foreach (var n in nodes)
        {
            if (n.Edges.Count != 2) continue;
            var e1 = es[n.Edges[0]]; var e2 = es[n.Edges[1]];
            if (e1.Lanes > 1 || e2.Lanes > 1 || e1.Bulge != 0 || e2.Bulge != 0 || e1.U == e1.V || e2.U == e2.V) continue;
            var p = nodes[Other(e1, n.I)]; var q = nodes[Other(e2, n.I)];
            double tx = q.X - p.X, ty = q.Y - p.Y, l = Math.Sqrt(tx * tx + ty * ty);
            if (l > 1e-9) tan[n.I] = (tx / l, ty / l);
        }
        double[] Make(Edge e, double? bend)
        {
            var u = nodes[e.U]; var v = nodes[e.V];
            double[] P;
            if (e.U == e.V)
            {
                // đoạn tự khép: giọt nước phía trên mốc
                double s = 9;
                P = [u.X, u.Y, u.X - s, u.Y - s * 1.6, u.X + s, u.Y - s * 1.6, u.X, u.Y];
            }
            else
            {
                double dx = v.X - u.X, dy = v.Y - u.Y, L = Math.Sqrt(dx * dx + dy * dy);
                double ux = dx / L, uy = dy / L, nx = -uy, ny = ux;
                var off = bend is { } bb ? bb * L : e.Lanes > 1 ? (e.Lane - (e.Lanes - 1) / 2.0) * Math.Max(7, L * 0.28) : e.Bulge * L;
                // song song: định hướng làn theo mốc có chỉ số nhỏ để hai chiều đo ngược nhau không trùng làn
                if (bend is null && e.Lanes > 1 && e.U > e.V) off = -off;
                (double X, double Y) t1 = (ux, uy), t2 = (ux, uy);
                if (off == 0)
                {
                    if (tan[e.U] is { } a) t1 = a.X * ux + a.Y * uy >= 0 ? a : (-a.X, -a.Y);
                    if (tan[e.V] is { } b) t2 = b.X * ux + b.Y * uy >= 0 ? b : (-b.X, -b.Y);
                }
                double c1x = u.X + t1.X * L / 3 + nx * off * 1.33, c1y = u.Y + t1.Y * L / 3 + ny * off * 1.33;
                double c2x = v.X - t2.X * L / 3 + nx * off * 1.33, c2y = v.Y - t2.Y * L / 3 + ny * off * 1.33;
                P = [u.X, u.Y, c1x, c1y, c2x, c2y, v.X, v.Y];
            }
            // đưa P0/P3 ra biên ký hiệu theo hướng điểm điều khiển kề
            Trim(ref P[0], ref P[1], P[2], P[3]); Trim(ref P[6], ref P[7], P[4], P[5]);
            return P;
        }
        foreach (var e in es) { e.P = Make(e, null); Sample(e); }
        // sửa cung (5.5): đường đi qua mốc không liên quan → thử uốn hai phía, tăng dần
        var ng = new Grid(5);
        foreach (var n in nodes) ng.Add(n.X - R, n.Y - R, n.X + R, n.Y + R, KNode, n.I);
        bool Hits(Edge e)
        {
            for (var k = 0; k < e.Sx.Length; k++)
                foreach (var j in ng.Query(e.Sx[k] - R - 0.8, e.Sy[k] - R - 0.8, e.Sx[k] + R + 0.8, e.Sy[k] + R + 0.8))
                {
                    var id = ng.Items[j].Owner; if (id == e.U || id == e.V) continue;
                    var n = nodes[id];
                    if ((n.X - e.Sx[k]) * (n.X - e.Sx[k]) + (n.Y - e.Sy[k]) * (n.Y - e.Sy[k]) < (R + 0.8) * (R + 0.8)) return true;
                }
            return false;
        }
        foreach (var e in es)
        {
            if (e.U == e.V || !Hits(e)) continue;
            var keep = e.P;
            var fixedIt = false;
            foreach (var b in new[] { 0.12, -0.12, 0.22, -0.22, 0.35, -0.35, 0.5, -0.5 })
            {
                e.P = Make(e, (e.Lanes > 1 ? (e.Lane - (e.Lanes - 1) / 2.0) * 0.3 : 0) + b); Sample(e);
                if (!Hits(e)) { fixedIt = true; break; }
            }
            if (!fixedIt) { e.P = keep; Sample(e); }
        }
    }

    private static void Trim(ref double x, ref double y, double cx, double cy)
    {
        double dx = cx - x, dy = cy - y, l = Math.Sqrt(dx * dx + dy * dy);
        if (l < 1e-9) return;
        x += dx / l * R; y += dy / l * R;
    }

    private static void Sample(Edge e)
    {
        var P = e.P;
        var approx = Math.Sqrt((P[2] - P[0]) * (P[2] - P[0]) + (P[3] - P[1]) * (P[3] - P[1])) + Math.Sqrt((P[4] - P[2]) * (P[4] - P[2]) + (P[5] - P[3]) * (P[5] - P[3]))
                   + Math.Sqrt((P[6] - P[4]) * (P[6] - P[4]) + (P[7] - P[5]) * (P[7] - P[5]));
        var n = Math.Clamp((int)Math.Ceiling(approx / 1.5), 8, 600);   // đoạn mẫu ≤ ~1,5 mm (≪ khoảng hở 1,5 mm + nét)
        e.Sx = new double[n + 1]; e.Sy = new double[n + 1]; e.Cum = new double[n + 1];
        for (var i = 0; i <= n; i++)
        {
            var t = i / (double)n; var (x, y) = Bez(P, t);
            e.Sx[i] = x; e.Sy[i] = y;
            if (i > 0) e.Cum[i] = e.Cum[i - 1] + Math.Sqrt((x - e.Sx[i - 1]) * (x - e.Sx[i - 1]) + (y - e.Sy[i - 1]) * (y - e.Sy[i - 1]));
        }
    }

    public static (double X, double Y) Bez(double[] P, double t)
    {
        double a = (1 - t) * (1 - t) * (1 - t), b = 3 * (1 - t) * (1 - t) * t, c = 3 * (1 - t) * t * t, d = t * t * t;
        return (a * P[0] + b * P[2] + c * P[4] + d * P[6], a * P[1] + b * P[3] + c * P[5] + d * P[7]);
    }

    /// <summary>Điểm tại tỷ lệ f của CHIỀU DÀI CUNG + góc tiếp tuyến B'(t) (độ, hướng from → to).</summary>
    private static (double X, double Y, double Ang) AtLength(Edge e, double f)
    {
        var L = e.Cum[^1] * f;
        var i = Array.BinarySearch(e.Cum, L); if (i < 0) i = ~i;
        i = Math.Clamp(i, 1, e.Cum.Length - 1);
        var seg = e.Cum[i] - e.Cum[i - 1]; var r = seg > 1e-12 ? (L - e.Cum[i - 1]) / seg : 0;
        var x = e.Sx[i - 1] + (e.Sx[i] - e.Sx[i - 1]) * r; var y = e.Sy[i - 1] + (e.Sy[i] - e.Sy[i - 1]) * r;
        var t = (i - 1 + r) / (e.Cum.Length - 1);
        var (dx, dy) = Deriv(e.P, t);
        if (dx * dx + dy * dy < 1e-12) { dx = e.Sx[i] - e.Sx[i - 1]; dy = e.Sy[i] - e.Sy[i - 1]; }
        return (x, y, Math.Atan2(dy, dx) * 180 / Math.PI);
    }

    private static (double, double) Deriv(double[] P, double t)
    {
        double a = 3 * (1 - t) * (1 - t), b = 6 * (1 - t) * t, c = 3 * t * t;
        return (a * (P[2] - P[0]) + b * (P[4] - P[2]) + c * (P[6] - P[4]), a * (P[3] - P[1]) + b * (P[5] - P[3]) + c * (P[7] - P[5]));
    }

    private static (double X, double Y) TangentAt(Edge e, int node)
    {
        // hướng rời khỏi mốc
        if (e.Sx.Length < 2) return (1, 0);
        return e.U == node ? (e.Sx[1] - e.Sx[0], e.Sy[1] - e.Sy[0]) : (e.Sx[^2] - e.Sx[^1], e.Sy[^2] - e.Sy[^1]);
    }

    // ================================================================================================================ kết quả
    private static LdResult Output(Attempt a, List<Node> nodes, List<Edge> es, string title, string subtitle, string note, string reason, List<string> warnings, List<string> errors,
        bool ok, string hash, LdAnalysis an)
    {
        var header = new LdBox(ML, MT, a.Size.W - ML - MR, HeadMm);
        var footer = new LdBox(ML, a.Size.H - MB - FootMm, a.Size.W - ML - MR, FootMm);
        var outN = nodes.Select(n => new LdNodeOut(n.P.Id, n.P.Code, n.P.Fixed, a.X.Length > 0 ? a.X[n.I] : 0, a.Y.Length > 0 ? a.Y[n.I] : 0, R,
            a.Names.Count > 0 ? a.Names[n.I]! : new LdText(n.P.Code, 0, 0, 0, 0, 0, NamePt), a.Heights.Count > 0 ? a.Heights[n.I] : null, n.Pinned)).ToList();
        var outE = es.Select(e => new LdEdgeOut(e.E.Id, e.E.From, e.E.To, a.Curves.Count > 0 ? a.Curves[e.I] : e.P,
            a.Labels.Count > 0 ? a.Labels[e.I] : new LdText(e.Label, 0, 0, 0, 0, 0, LabelPt), a.Arrows.Count > 0 ? a.Arrows[e.I] : [], e.U == e.V)).ToList();
        return new LdResult(ok, a.Size.Name, a.Size.W, a.Size.H, a.Size.Custom, reason, a.Area, header, footer, outN, outE, title, subtitle, note, an, warnings, errors,
            a.Layout, Algorithm, hash, Stroke, ArrL, ArrW);
    }
}
