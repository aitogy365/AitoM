using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using RS = AitoGSM.Infrastructure.BaoCao.ReportStyle;

namespace AitoGSM.Infrastructure.BaoCao;

/// <summary>
/// Xuất PDF từ CÙNG ReportDocument với bản xem trước (REP-B4-002): bìa, mục lục, đầu/chân trang, số trang, bảng tự xuống trang (lặp tiêu đề cột),
/// biểu đồ vector có đứt nét ở khoảng thiếu. A4 mặc định, A3 tùy chọn (REP-B5-005).
/// Trình bày theo chuẩn báo cáo AitoGrout (ReportStyle – QĐ chủ dự án 27/11/2026): Roboto Condensed chữ / Roboto Mono số-giờ-mã, cỡ 18/12/11/9 pt,
/// đầu bảng navy chữ trắng + dòng xen kẽ, lề 1,8/2,0/1,8 cm, đầu trang (dự án | mã báo cáo), chân trang (AitoGSM • lúc lập | Trang i / n),
/// khối ký cuối báo cáo. Nội dung / cấu trúc mục giữ nguyên.
/// </summary>
public static class PdfReportRenderer
{
    private static readonly double ML = RS.Pt(RS.MarginLrCm), MT = RS.Pt(RS.MarginTopCm), MB = RS.Pt(RS.MarginBottomCm);
    private static XColor C(string hex) => XColor.FromArgb(Convert.ToInt32(hex[..2], 16), Convert.ToInt32(hex[2..4], 16), Convert.ToInt32(hex[4..], 16));
    private static readonly XColor Ink = C(RS.Ink), Muted = C(RS.Muted), Navy = C(RS.Navy), Alt = C(RS.Alt), GridC = C(RS.Grid), Red = C(RS.Red),
        Series = C(RS.ChartSeries), ChartGrid = C(RS.ChartGrid), ChartMinor = C(RS.ChartMinor), Axis = C(RS.ChartAxis), White = XColors.White;

    private sealed class Ctx(PdfDocument doc, PageSize size)
    {
        public bool En { get; init; }
        public PdfDocument Doc { get; } = doc;
        public PdfPage Page = null!;
        public XGraphics G = null!;
        public double Y;
        public double W => Page.Width.Point - 2 * ML;
        public double Bottom => Page.Height.Point - MB;
        public readonly List<(string Title, int Page)> Toc = [];
        public void NewPage()
        {
            G?.Dispose();
            Page = Doc.AddPage(); Page.Size = size;
            G = XGraphics.FromPdfPage(Page);
            Y = MT;
        }
        public void Need(double h) { if (Y + h > Bottom) NewPage(); }
    }

    /// <summary>Nhúng NGUYÊN phông: bản cắt gọn làm mất glyph ghép hai dấu (ắ, ế, ầ, ấ…) – phát hiện khi soát tệp thử 24/11/2026.</summary>
    private static readonly XPdfFontOptions FontOptions = new(PdfFontEncoding.Unicode, PdfFontEmbedding.EmbedCompleteFontFile);
    private static XFont F(double size, bool bold = false) => new(RS.FamilyText, size, bold ? XFontStyleEx.Bold : XFontStyleEx.Regular, FontOptions);
    private static XFont M(double size, bool bold = false) => new(RS.FamilyMono, size, bold ? XFontStyleEx.Bold : XFontStyleEx.Regular, FontOptions);

    public static byte[] Render(ReportDocument d, bool a3, bool toc, bool pageNumbers)
    {
        EmbeddedFontResolver.Ensure();
        var doc = new PdfDocument();
        doc.Info.Title = $"{d.TemplateTitle} – {d.ProjectCode} – {d.Period.Label}";
        doc.Info.Author = "AitoGSM";
        var size = a3 ? PageSize.A3 : PageSize.A4;
        var c = new Ctx(doc, size) { En = d.En };

        // Bìa – lấy từ dự án hiện hành, không điền thông tin giả (REP-B4-003)
        c.NewPage();
        c.Y = c.Page.Height.Point * 0.28;
        Text(c, d.TemplateTitle, F(RS.Title + 4, true), Navy);
        c.Y += 6;
        Text(c, $"{d.ProjectCode} – {d.ProjectName}", F(RS.Title - 2, true), Ink);
        if (d.CustomerName is { } cn) Text(c, cn, F(RS.Subtitle), Muted);
        c.Y += 18;
        if (d.Tool)
        {
            Text(c, d.L("Kết quả tính toán", "Calculation results"), F(RS.Heading + 1, true), Ink);
            Text(c, $"{d.L("Lập lúc", "Generated")} {Local(d.GeneratedAt, d.Period.TimeZone)} ({d.Period.TimeZone}) · AitoGSM Tools", F(RS.Body), Muted);
            if (d.Promo is { } promo) { c.Y += 10; Text(c, promo, F(RS.Body, true), C("1684E8")); }
            foreach (var w in d.Warnings) Text(c, w, F(RS.Note), Red);
        }
        else
        {
            Text(c, d.Period.Label, F(RS.Heading + 1, true), Ink);
            Text(c, $"{d.L("Dữ liệu chốt đến", "Data frozen at")} {Local(d.Period.CutoffUtc, d.Period.TimeZone)} ({d.Period.TimeZone})", F(RS.Body), Muted);
            if (!d.Period.Complete) Text(c, d.L("Kỳ chưa kết thúc – số liệu tính đến thời điểm chốt.", "Period not yet ended – data up to the cut-off."), F(RS.Note, true), Red);
            foreach (var w in d.Warnings.Where(w => !w.StartsWith("Kỳ chưa kết thúc", StringComparison.Ordinal) && !w.StartsWith("Period not yet ended", StringComparison.Ordinal))) Text(c, w, F(RS.Note), Red);
        }

        var tocIndex = doc.PageCount;
        var n = 0;
        foreach (var s in d.Sections)
        {
            n++;
            // báo cáo liền mạch (lưới độ cao kiểu HHMaps): mục sau nối tiếp mục trước, chỉ sang trang khi hết chỗ
            if (!d.Continuous || n == 1) c.NewPage(); else { c.Y += 14; c.Need(90); }
            c.Toc.Add(($"{n}. {s.Title}", doc.PageCount));
            Text(c, $"{n}. {s.Title}", F(RS.Title, true), Ink);
            c.Y += 4;
            if (s.Status is SectionStatus.NoData or SectionStatus.Unavailable or SectionStatus.Partial)
                Text(c, s.Status switch { SectionStatus.NoData => d.L("Không có dữ liệu (đã kiểm tra).", "No data (checked)."), SectionStatus.Unavailable => d.L("Không truy cập được nguồn dữ liệu.", "Data source not accessible."), _ => d.L("Dữ liệu không đầy đủ.", "Incomplete data.") },
                    F(RS.Note, true), Red);
            foreach (var b in s.Blocks) Draw(c, b, d.Period.TimeZone);
        }
        Sign(c, RS.RolesFor(d));
        c.G.Dispose();

        if (toc)
        {
            var page = doc.InsertPage(tocIndex);
            page.Size = size;
            using var g = XGraphics.FromPdfPage(page);
            var y = MT;
            g.DrawSafe(d.L("MỤC LỤC", "CONTENTS"), F(RS.Title, true), new XSolidBrush(Ink), new XPoint(ML, y + RS.Title)); y += 40;
            foreach (var (t, p) in c.Toc)
            {
                g.DrawSafe(t, F(RS.Body), new XSolidBrush(Ink), new XPoint(ML, y));
                g.DrawSafe((p + 1).ToString(), M(RS.Body), new XSolidBrush(Ink), new XRect(ML, y - RS.Body, page.Width.Point - 2 * ML, 14), XStringFormats.TopRight);
                y += 20;
            }
        }
        // Đầu trang (mọi trang trừ bìa) + chân trang
        var head = d.Tool ? $"AitoGSM Tools  /  {d.ProjectName}" : $"AitoGSM  /  {d.ProjectCode} — {d.ProjectName}";
        var code = d.Tool ? d.Template : $"{d.Template} · {d.Period.Label}";
        var foot = d.Tool ? $"AitoGSM Tools • {d.L("lập", "generated")} {Local(d.GeneratedAt, d.Period.TimeZone)}  |  {d.Promo ?? d.L("Kết quả phụ thuộc số liệu người dùng nhập", "Results depend on user-supplied data")}"
            : $"AitoGSM • {d.L("lập", "generated")} {Local(d.GeneratedAt, d.Period.TimeZone)}  |  {d.L("Dữ liệu vận hành", "Operational data")}";
        for (var i = 0; i < doc.PageCount; i++)
        {
            var p = doc.Pages[i];
            using var g = XGraphics.FromPdfPage(p, XGraphicsPdfPageOptions.Append);
            var w = p.Width.Point - 2 * ML;
            var top = RS.Pt(1.1) - RS.Header;
            if (i > 0)
            {
                g.DrawSafe(head, F(RS.Header, true), new XSolidBrush(Ink), new XRect(ML, top, w * 0.62, 10), XStringFormats.TopLeft);
                g.DrawSafe(code, M(RS.Header - 0.5), new XSolidBrush(Muted), new XRect(ML + w * 0.62, top, w * 0.38, 10), XStringFormats.TopRight);
                g.DrawLine(new XPen(GridC, 0.5), ML, top + 12, ML + w, top + 12);
            }
            var fy = p.Height.Point - RS.Pt(0.9) - RS.Footer;
            g.DrawSafe(foot, F(RS.Footer), new XSolidBrush(Muted), new XRect(ML, fy, w * 0.75, 10), XStringFormats.TopLeft);
            if (pageNumbers) g.DrawSafe($"{d.L("Trang", "Page")} {i + 1} / {doc.PageCount}", F(RS.Footer), new XSolidBrush(Muted), new XRect(ML, fy, w, 10), XStringFormats.TopRight);
        }
        using var ms = new MemoryStream();
        doc.Save(ms, false);
        return ms.ToArray();
    }

    /// <summary>Khối ký cuối báo cáo: mỗi bên tên vai trò (đậm), "Họ tên và chữ ký", chừa 1,5 cm – luôn đi cùng nhau, không tách trang.</summary>
    private static void Sign(Ctx c, string[] roles)
    {
        var h = 14 + 14 + RS.Pt(RS.SignSpaceCm) + 8;
        c.Y += 16;
        c.Need(h);
        var colW = c.W / roles.Length;
        for (var i = 0; i < roles.Length; i++)
        {
            var x = ML + i * colW;
            c.G.DrawSafe(roles[i], F(RS.Body, true), new XSolidBrush(Ink), new XRect(x, c.Y, colW, 14), XStringFormats.TopCenter);
            c.G.DrawSafe(RS.SignLineFor(c.En), F(RS.Body), new XSolidBrush(Muted), new XRect(x, c.Y + 15, colW, 14), XStringFormats.TopCenter);
        }
        c.Y += h;
    }

    private static void Text(Ctx c, string text, XFont f, XColor color, double indent = 0)
    {
        var lines = Wrap(c.G, text, f, c.W - indent);
        var lh = f.Size * 1.3;
        foreach (var l in lines)
        {
            c.Need(lh);
            c.G.DrawSafe(l, f, new XSolidBrush(color), new XRect(ML + indent, c.Y, c.W - indent, lh), XStringFormats.TopLeft);
            c.Y += lh;
        }
    }

    private static List<string> Wrap(XGraphics g, string text, XFont f, double width)
    {
        var res = new List<string>();
        foreach (var para in text.Split('\n'))
        {
            var cur = "";
            foreach (var word in para.Split(' '))
            {
                var t = cur.Length == 0 ? word : cur + " " + word;
                if (g.MeasureString(t, f).Width <= width || cur.Length == 0) { cur = t; continue; }
                res.Add(cur); cur = word;
            }
            res.Add(cur);
        }
        return res;
    }

    private static void Draw(Ctx c, Block b, string tz)
    {
        switch (b)
        {
            case ParagraphBlock p:
                c.Y += 3;
                Text(c, p.Kind == "expert" ? "▲ " + p.Text : p.Text, p.Kind == "normal" ? F(RS.Body) : F(RS.Note, p.Kind == "expert"), p.Kind == "normal" ? Ink : p.Kind == "expert" ? Red : Muted);
                c.Y += 3;
                break;
            case KeyValueBlock kv:
            {
                // 03/12/2026: cột nhãn rộng theo nhãn dài nhất (25–55 % bề rộng), nhãn dài quá thì xuống dòng – trước đây cố định 30 % nên nhãn dài đè lên giá trị
                var fk = F(RS.Body, true); var fv = F(RS.Body); var lh = RS.Body * 1.3; const double gap = 10;
                var kw = Math.Clamp(kv.Rows.Count == 0 ? 0 : kv.Rows.Max(r => c.G.MeasureString(r.Key, fk).Width) + gap, c.W * 0.25, c.W * 0.55);
                foreach (var (k, v) in kv.Rows)
                {
                    var kl = Wrap(c.G, k, fk, kw - gap);
                    var vl = Wrap(c.G, v, fv, c.W - kw);
                    var rows = Math.Max(kl.Count, vl.Count);
                    c.Need(rows * lh + 4);
                    for (var i = 0; i < kl.Count; i++) c.G.DrawSafe(kl[i], fk, new XSolidBrush(Muted), new XRect(ML, c.Y + i * lh, kw - gap, lh), XStringFormats.TopLeft);
                    for (var i = 0; i < vl.Count; i++) c.G.DrawSafe(vl[i], fv, new XSolidBrush(Ink), new XRect(ML + kw, c.Y + i * lh, c.W - kw, lh), XStringFormats.TopLeft);
                    c.Y += rows * lh + 4;
                }
                break;
            }
            case TableBlock t: Table(c, t); break;
            case ChartBlock ch: Chart(c, ch, tz); break;
            case PolarBlock pb: Polar(c, pb); break;
        }
    }

    private static string Cell(object? v) => v switch { null => "", double d => ReportBuilder.N(d), float f => ReportBuilder.N(f), long l => l.ToString("#,##0", ReportBuilder.Num), int i => i.ToString("#,##0", ReportBuilder.Num), _ => v.ToString() ?? "" };

    /// <summary>Bảng kiểu AitoGrout: đầu navy chữ trắng đậm (lặp mỗi trang), dòng xen kẽ, lưới mảnh; ô số Roboto Mono phải, ô mã/thời gian Roboto Mono giữa, chữ trái.</summary>
    private static void Table(Ctx c, TableBlock t)
    {
        var fh = F(RS.Table, true); var fb = F(RS.Table); var fm = M(RS.Table - 0.5);
        var lh = RS.Table * 1.25;
        if (t.Title is { } title) { c.Y += 4; c.Need(48); Text(c, title, F(RS.Heading, true), Ink); c.Y += 2; }
        XFont FontOf(int col, string s) => t.Numeric.Contains(col) || RS.IsIdLike(s) ? fm : fb;
        XStringFormat AlignOf(int col, string s) => t.Numeric.Contains(col) ? XStringFormats.TopRight : RS.IsIdLike(s) ? XStringFormats.TopCenter : XStringFormats.TopLeft;
        var widths = t.Columns.Select((h, i) => Math.Max(c.G.MeasureString(h, fh).Width, t.Rows.Take(200).Select(r => { var s = Cell(r[i]); return c.G.MeasureString(s, FontOf(i, s)).Width; }).DefaultIfEmpty(0).Max()) + 10).ToArray();
        var scale = c.W / widths.Sum();
        for (var i = 0; i < widths.Length; i++) widths[i] *= scale;
        var pen = new XPen(GridC, 0.4);
        void Grid(double y, double h) { var x = ML; foreach (var w in widths) { c.G.DrawRectangle(pen, x, y, w, h); x += w; } }
        void Header()
        {
            var lines = t.Columns.Select((h, i) => Wrap(c.G, h, fh, widths[i] - 8)).ToList();
            var h = lines.Max(l => l.Count) * lh + 8;
            c.Need(h + lh + 6);
            c.G.DrawRectangle(new XSolidBrush(Navy), ML, c.Y, c.W, h);
            var x = ML;
            for (var i = 0; i < widths.Length; i++)
            {
                var yy = c.Y + 4;
                foreach (var l in lines[i]) { c.G.DrawSafe(l, fh, new XSolidBrush(White), new XRect(x + 4, yy, widths[i] - 8, lh), XStringFormats.TopCenter); yy += lh; }
                x += widths[i];
            }
            Grid(c.Y, h);
            c.Y += h;
        }
        Header();
        var ri = 0;
        foreach (var r in t.Rows)
        {
            var texts = r.Select(Cell).ToList();
            var cells = texts.Select((s, i) => Wrap(c.G, s, FontOf(i, s), widths[i] - 8)).ToList();
            var h = cells.Max(l => l.Count) * lh + 6;
            if (c.Y + h > c.Bottom) { c.NewPage(); Header(); }
            var fill = t.Fill is { } fl && ri < fl.Count ? fl[ri] : null;
            if (ri++ % 2 == 1) c.G.DrawRectangle(new XSolidBrush(Alt), ML, c.Y, c.W, h);
            if (fill is not null) { var fx = ML; for (var i = 0; i < widths.Length; i++) { if (i < fill.Length && fill[i] is { Length: 6 } hex) c.G.DrawRectangle(new XSolidBrush(C(hex)), fx, c.Y, widths[i], h); fx += widths[i]; } }
            var x = ML;
            for (var i = 0; i < widths.Length; i++)
            {
                var yy = c.Y + 3;
                foreach (var l in cells[i]) { c.G.DrawSafe(l, FontOf(i, texts[i]), new XSolidBrush(Ink), new XRect(x + 4, yy, widths[i] - 8, lh), AlignOf(i, texts[i])); yy += lh; }
                x += widths[i];
            }
            Grid(c.Y, h);
            c.Y += h;
        }
        if (t.Note is { } note) { c.Y += 3; Text(c, note, F(RS.Note), Muted); }
        c.Y += 8;
    }

    /// <summary>Biểu đồ: trục Y ghi tên + đơn vị, trục X "Thời gian", lưới ô nhỏ mờ (chính + phụ) – như biểu đồ trên web (27/11/2026).</summary>
    private static void Chart(Ctx c, ChartBlock ch, string tz)
    {
        const double h = 210;
        c.Need(h + 48);
        Text(c, ch.Title, F(RS.Heading, true), Ink);
        var top = c.Y + 6; var left = ML + 62; var right = ML + c.W - 8; var bottom = top + h - 40;
        var allPts = ch.Points.Concat(ch.Extra.SelectMany(e => e.Points)).ToList();
        var pts = allPts.Where(p => p.V is not null).ToList();
        if (pts.Count == 0) { Text(c, c.En ? "No valid readings." : "Không có số đo hợp lệ.", F(RS.Note), Red); return; }
        double min = pts.Min(p => p.V!.Value), max = pts.Max(p => p.V!.Value);
        if (max - min < 1e-12) { min -= 1; max += 1; }
        var pad = (max - min) * 0.06; min -= pad; max += pad;
        var t0 = allPts.Min(p => p.T).ToUnixTimeMilliseconds(); var t1 = Math.Max(t0 + 1, allPts.Max(p => p.T).ToUnixTimeMilliseconds());
        double X(DateTimeOffset t) => left + (t.ToUnixTimeMilliseconds() - t0) / (double)(t1 - t0) * (right - left);
        double Y(double v) => bottom - (v - min) / (max - min) * (bottom - top);
        var minor = new XPen(ChartMinor, 0.3); var major = new XPen(ChartGrid, 0.5); var axisF = M(RS.Chart - 1.5);
        const int NY = 5, NX = 6, SUB = 4;
        for (var i = 0; i < NY * SUB; i++) { var y = top + (bottom - top) * i / (NY * SUB); c.G.DrawLine(i % SUB == 0 ? major : minor, left, y, right, y); }
        for (var i = 0; i <= NX * SUB; i++) { var x = left + (right - left) * i / (NX * SUB); c.G.DrawLine(i % SUB == 0 ? major : minor, x, top, x, bottom); }
        // số chữ số thập phân nhãn trục theo khoảng giá trị (313 thay vì 313,216)
        var step = (max - min) / NY;
        var dp = step >= 10 ? 0 : step >= 1 ? 1 : step >= 0.1 ? 2 : 3;
        var vi = ReportBuilder.Num;
        for (var i = 0; i <= NY; i++)
        {
            var v = min + (max - min) * i / NY; var y = Y(v);
            c.G.DrawSafe(v.ToString("N" + dp, vi), axisF, new XSolidBrush(Axis), new XRect(ML + 10, y - 5, 48, 10), XStringFormats.TopRight);
        }
        var zone = TimeZoneInfo.FindSystemTimeZoneById(tz);
        for (var i = 0; i <= NX; i++)
        {
            var t = DateTimeOffset.FromUnixTimeMilliseconds(t0 + (t1 - t0) * i / NX);
            var x = X(t);
            var lbl = ch.NumericX ? (t.ToUnixTimeMilliseconds() / 1000.0).ToString((t1 - t0) / NX >= 10_000 ? "N0" : "N1", vi)
                : TimeZoneInfo.ConvertTime(t, zone).ToString(t1 - t0 > 60L * 86_400_000 ? "dd/MM/yy" : "dd/MM HH:mm");
            c.G.DrawSafe(lbl, axisF, new XSolidBrush(Axis), new XRect(x - 34, bottom + 4, 68, 10), XStringFormats.TopCenter);
        }
        c.G.DrawRectangle(new XPen(Axis, 0.6), left, top, right - left, bottom - top);
        // tên trục
        c.G.DrawSafe(ch.XName ?? (c.En ? "Time" : "Thời gian"), F(RS.Chart, true), new XSolidBrush(Axis), new XRect(left, bottom + 17, right - left, 12), XStringFormats.TopCenter);
        var yName = $"{ch.YName ?? ch.SeriesLabel} ({ch.Unit})";
        var st = c.G.Save();
        c.G.RotateAtTransform(-90, new XPoint(ML + 4, (top + bottom) / 2));
        c.G.DrawSafe(yName, F(RS.Chart, true), new XSolidBrush(Axis), new XRect(ML + 4 - (bottom - top) / 2, (top + bottom) / 2 - 6, bottom - top, 12), XStringFormats.TopCenter);
        c.G.Restore(st);
        void Line(List<ChartPoint> list, XColor col, bool dashed)
        {
            var pen = new XPen(col, 1.3) { DashStyle = dashed ? XDashStyle.Dash : XDashStyle.Solid };
            var run = new List<XPoint>();
            void Flush() { if (run.Count > 1) c.G.DrawLines(pen, run.ToArray()); else if (run.Count == 1) c.G.DrawEllipse(new XSolidBrush(col), run[0].X - 1.5, run[0].Y - 1.5, 3, 3); run.Clear(); }
            foreach (var p in list) { if (p.V is { } v) run.Add(new XPoint(X(p.T), Y(v))); else Flush(); }
            Flush();
        }
        for (var i = 0; i < ch.Extra.Count; i++) Line(ch.Extra[i].Points, C(RS.ChartExtra[i % RS.ChartExtra.Length]), ch.Extra[i].Dashed);
        if (ch.Markers) { foreach (var p in ch.Points) if (p.V is { } v) c.G.DrawEllipse(new XSolidBrush(Series), X(p.T) - 2.2, Y(v) - 2.2, 4.4, 4.4); }
        else Line(ch.Points, Series, false);
        c.Y = bottom + 34;
        if (ch.Extra.Count > 0)
        {
            // chú giải
            var lx = left; var lf = F(RS.Chart - 1);
            void Key(string label, XColor col, bool dashed, bool dot = false)
            {
                var w = c.G.MeasureString(label, lf).Width;
                if (lx + 26 + w > right) { lx = left; c.Y += 12; }
                if (dot) c.G.DrawEllipse(new XSolidBrush(col), lx + 6.8, c.Y + 2.8, 4.4, 4.4);
                else c.G.DrawLine(new XPen(col, 1.6) { DashStyle = dashed ? XDashStyle.Dash : XDashStyle.Solid }, lx, c.Y + 5, lx + 18, c.Y + 5);
                c.G.DrawSafe(label, lf, new XSolidBrush(Ink), new XPoint(lx + 22, c.Y + 8));
                lx += 30 + w;
            }
            Key(ch.SeriesLabel, Series, false, ch.Markers);
            for (var i = 0; i < ch.Extra.Count; i++) Key(ch.Extra[i].Label, C(RS.ChartExtra[i % RS.ChartExtra.Length]), ch.Extra[i].Dashed);
            c.Y += 16;
        }
        if (ch.Note is { } n) Text(c, n, F(RS.Note), Muted);
        c.Y += 8;
    }

    /// <summary>Đồ thị cực kiểu Leica Cyclone 3DR: vòng tham chiếu (độ lệch 0), hai vòng dung sai ±tol, tia 30°, độ lệch phóng đại theo bán kính.</summary>
    private static void Polar(Ctx c, PolarBlock p)
    {
        const double size = 300;
        var r0 = size * 0.33; var ext = r0 * 1.5 + 22;               // bán kính ngoài cùng (vòng ±max·1,1 + nhãn góc)
        c.Need(2 * ext + 60);
        Text(c, p.Title, F(RS.Heading, true), Ink);
        var cx = ML + c.W / 2; var cy = c.Y + ext;
        var mx = Math.Max(p.Series.SelectMany(s => s.Points.Select(q => Math.Abs(q[1]))).DefaultIfEmpty(0).Max(), p.TolMm ?? 0);
        if (mx < 1e-9) mx = 1;
        var k = r0 * 0.45 / mx;                                     // pt trên 1 mm độ lệch
        XPoint P(double a, double d) { var t = a * Math.PI / 180; var r = r0 + d * k; return new XPoint(cx + r * Math.Sin(t), cy - r * Math.Cos(t)); }
        var axisF = M(RS.Chart - 1.5);
        var spoke = new XPen(ChartGrid, 0.5);
        for (var a = 0; a < 360; a += 30)
        {
            c.G.DrawLine(spoke, P(a, -mx * 1.1), P(a, mx * 1.1));
            var lp = P(a, mx * 1.1 + 14 / k);
            c.G.DrawSafe($"{a}°", axisF, new XSolidBrush(Axis), new XRect(lp.X - 16, lp.Y - 5, 32, 10), XStringFormats.Center);
        }
        void Ring(double d, XPen pen) => c.G.DrawEllipse(pen, cx - (r0 + d * k), cy - (r0 + d * k), 2 * (r0 + d * k), 2 * (r0 + d * k));
        Ring(-mx, new XPen(ChartMinor, 0.4)); Ring(mx, new XPen(ChartMinor, 0.4));
        Ring(0, new XPen(Axis, 0.9));
        if (p.TolMm is { } tol && tol > 0) { var tp = new XPen(Red, 0.9) { DashStyle = XDashStyle.Dash }; Ring(tol, tp); Ring(-tol, tp); }
        for (var i = 0; i < p.Series.Count; i++)
        {
            var col = C(RS.ChartExtra[i % RS.ChartExtra.Length]);
            var pts = p.Series[i].Points.OrderBy(q => q[0]).Select(q => P(q[0], q[1])).ToList();
            if (pts.Count > 1) c.G.DrawPolygon(new XPen(col, 1.3), pts.ToArray());
            foreach (var q in pts) c.G.DrawEllipse(new XSolidBrush(col), q.X - 1.8, q.Y - 1.8, 3.6, 3.6);
        }
        // nhãn thang: 0 và ±tol / ±max trên tia 0°
        var sf = M(RS.Chart - 2);
        void Lbl(double d, string s) { var q = P(0, d); c.G.DrawSafe(s, sf, new XSolidBrush(Muted), new XPoint(q.X + 3, q.Y - 1)); }
        Lbl(0, "0"); if (p.TolMm is { } t2 && t2 > 0) Lbl(t2, $"+{ReportBuilder.N(t2)}"); Lbl(mx, $"+{ReportBuilder.N(mx)} {p.Unit}");
        c.Y = cy + ext + 4;
        var lx = ML; var lf = F(RS.Chart - 1);
        for (var i = 0; i < p.Series.Count; i++)
        {
            var label = p.Series[i].Label; var w = c.G.MeasureString(label, lf).Width;
            if (lx + 26 + w > ML + c.W) { lx = ML; c.Y += 12; }
            c.G.DrawLine(new XPen(C(RS.ChartExtra[i % RS.ChartExtra.Length]), 1.6), lx, c.Y + 5, lx + 18, c.Y + 5);
            c.G.DrawSafe(label, lf, new XSolidBrush(Ink), new XPoint(lx + 22, c.Y + 8)); lx += 30 + w;
        }
        if (p.TolMm is { } t3 && t3 > 0)
        {
            var label = $"± {ReportBuilder.N(t3)} {p.Unit}"; var w = c.G.MeasureString(label, lf).Width;
            if (lx + 26 + w > ML + c.W) { lx = ML; c.Y += 12; }
            c.G.DrawLine(new XPen(Red, 1.2) { DashStyle = XDashStyle.Dash }, lx, c.Y + 5, lx + 18, c.Y + 5);
            c.G.DrawSafe(label, lf, new XSolidBrush(Ink), new XPoint(lx + 22, c.Y + 8));
        }
        c.Y += 16;
        if (p.Note is { } n) Text(c, n, F(RS.Note), Muted);
        c.Y += 8;
    }

    private static string Local(DateTimeOffset t, string tz) => ReportBuilder.Fmt(t, TimeZoneInfo.FindSystemTimeZoneById(tz));
}

/// <summary>Phông Roboto nhúng thiếu một số ký hiệu (→ ⇒ ▲ …) – thay bằng ký tự có sẵn để PDF không hiện ô vuông (28/11/2026).</summary>
internal static class PdfGlyphs
{
    public static string Safe(string s) => s.Replace("→", "»").Replace("⇒", "»").Replace("▲", "※").Replace("∈", "in");
    public static void DrawSafe(this XGraphics g, string s, XFont f, XBrush b, XRect r, XStringFormat fmt) => g.DrawString(Safe(s), f, b, r, fmt);
    public static void DrawSafe(this XGraphics g, string s, XFont f, XBrush b, XPoint p) => g.DrawString(Safe(s), f, b, p);
}
