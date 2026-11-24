using System.Reflection;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Drawing.Layout;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace AitoMonitoring.Infrastructure.BaoCao;

/// <summary>Phông DejaVu Sans nhúng trong mã (giấy phép tự do, đủ dấu tiếng Việt) – không phụ thuộc phông của máy chủ.</summary>
internal sealed class EmbeddedFontResolver : IFontResolver
{
    public const string Family = "DejaVu Sans";
    private static readonly Lazy<EmbeddedFontResolver> Instance = new(() => new EmbeddedFontResolver());
    private static readonly object Gate = new();
    public static void Ensure()
    {
        lock (Gate) { if (GlobalFontSettings.FontResolver is not EmbeddedFontResolver) GlobalFontSettings.FontResolver = Instance.Value; }
    }
    public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic) =>
        new(bold ? "DejaVuSans-Bold" : "DejaVuSans", false, italic); // nghiêng mô phỏng
    public byte[]? GetFont(string faceName)
    {
        using var s = typeof(EmbeddedFontResolver).Assembly.GetManifestResourceStream($"Phong.{faceName}.ttf") ?? throw new InvalidOperationException($"Thiếu phông nhúng {faceName}");
        using var ms = new MemoryStream(); s.CopyTo(ms); return ms.ToArray();
    }
}

/// <summary>
/// Xuất PDF từ CÙNG ReportDocument với bản xem trước (REP-B4-002): bìa, mục lục, đầu/chân trang, số trang, bảng tự xuống trang (lặp tiêu đề cột),
/// biểu đồ vector có đứt nét ở khoảng thiếu. A4 mặc định, A3 tùy chọn (REP-B5-005).
/// </summary>
public static class PdfReportRenderer
{
    private const double Margin = 48;
    private static readonly XColor Ink = XColor.FromArgb(29, 39, 51), Muted = XColor.FromArgb(102, 117, 133), Line = XColor.FromArgb(220, 225, 230),
        Brand = XColor.FromArgb(11, 92, 120), Series = XColor.FromArgb(42, 120, 214), Note = XColor.FromArgb(138, 109, 0);

    private sealed class Ctx(PdfDocument doc, PageSize size, string header)
    {
        public PdfDocument Doc { get; } = doc;
        public PdfPage Page = null!;
        public XGraphics G = null!;
        public double Y;
        public double W => Page.Width.Point - 2 * Margin;
        public double Bottom => Page.Height.Point - Margin - 18;
        public readonly List<(string Title, int Page)> Toc = [];
        public void NewPage()
        {
            G?.Dispose();
            Page = Doc.AddPage(); Page.Size = size;
            G = XGraphics.FromPdfPage(Page);
            G.DrawString(header, F(7.5), new XSolidBrush(Muted), new XRect(Margin, Margin - 26, W, 10), XStringFormats.TopLeft);
            G.DrawLine(new XPen(Line, 0.5), Margin, Margin - 12, Margin + W, Margin - 12);
            Y = Margin;
        }
        public void Need(double h) { if (Y + h > Bottom) NewPage(); }
    }

    /// <summary>Nhúng NGUYÊN phông: bản cắt gọn làm mất glyph ghép hai dấu (ắ, ế, ầ, ấ…) – phát hiện khi soát tệp thử 24/11/2026.</summary>
    private static readonly XPdfFontOptions FontOptions = new(PdfFontEncoding.Unicode, PdfFontEmbedding.EmbedCompleteFontFile);
    private static XFont F(double size, bool bold = false) => new(EmbeddedFontResolver.Family, size, bold ? XFontStyleEx.Bold : XFontStyleEx.Regular, FontOptions);

    public static byte[] Render(ReportDocument d, bool a3, bool toc, bool pageNumbers)
    {
        EmbeddedFontResolver.Ensure();
        var doc = new PdfDocument();
        doc.Info.Title = $"{d.TemplateTitle} – {d.ProjectCode} – {d.Period.Label}";
        doc.Info.Author = "AitoMonitoring";
        var size = a3 ? PageSize.A3 : PageSize.A4;
        var c = new Ctx(doc, size, $"{d.TemplateTitle} · {d.ProjectCode} · {d.Period.Label}");

        // Bìa – lấy từ dự án hiện hành, không điền thông tin giả (REP-B4-003)
        c.NewPage();
        c.Y = c.Page.Height.Point * 0.28;
        Text(c, d.TemplateTitle.ToUpperInvariant(), F(20, true), Brand);
        c.Y += 6;
        Text(c, $"{d.ProjectCode} – {d.ProjectName}", F(14, true), Ink);
        if (d.CustomerName is { } cn) Text(c, cn, F(11), Muted);
        c.Y += 18;
        Text(c, d.Period.Label, F(13, true), Ink);
        Text(c, $"Dữ liệu chốt đến {Local(d.Period.CutoffUtc, d.Period.TimeZone)} ({d.Period.TimeZone})", F(10), Muted);
        if (!d.Period.Complete) Text(c, "Kỳ chưa kết thúc – số liệu tính đến thời điểm chốt.", F(10, true), Note);
        foreach (var w in d.Warnings.Where(w => !w.StartsWith("Kỳ chưa kết thúc", StringComparison.Ordinal))) Text(c, w, F(9), Note);

        var tocIndex = doc.PageCount;
        var n = 0;
        foreach (var s in d.Sections)
        {
            n++;
            c.NewPage();
            c.Toc.Add(($"{n}. {s.Title}", doc.PageCount));
            Text(c, $"{n}. {s.Title}", F(14, true), Brand);
            c.Y += 4;
            if (s.Status is SectionStatus.NoData or SectionStatus.Unavailable or SectionStatus.Partial)
                Text(c, s.Status switch { SectionStatus.NoData => "Không có dữ liệu (đã kiểm tra).", SectionStatus.Unavailable => "Không truy cập được nguồn dữ liệu.", _ => "Dữ liệu không đầy đủ." },
                    F(9, true), Note);
            foreach (var b in s.Blocks) Draw(c, b, d.Period.TimeZone);
        }
        c.G.Dispose();

        if (toc)
        {
            var page = doc.InsertPage(tocIndex);
            page.Size = size;
            using var g = XGraphics.FromPdfPage(page);
            var y = Margin;
            g.DrawString("MỤC LỤC", F(14, true), new XSolidBrush(Brand), new XPoint(Margin, y + 14)); y += 34;
            foreach (var (t, p) in c.Toc)
            {
                g.DrawString(t, F(11), new XSolidBrush(Ink), new XPoint(Margin, y));
                g.DrawString((p + 1).ToString(), F(11), new XSolidBrush(Ink), new XRect(Margin, y - 11, page.Width.Point - 2 * Margin, 14), XStringFormats.TopRight);
                y += 20;
            }
        }
        if (pageNumbers)
            for (var i = 0; i < doc.PageCount; i++)
            {
                var p = doc.Pages[i];
                using var g = XGraphics.FromPdfPage(p, XGraphicsPdfPageOptions.Append);
                g.DrawString($"Trang {i + 1}/{doc.PageCount}", F(8), new XSolidBrush(Muted), new XRect(Margin, p.Height.Point - Margin + 4, p.Width.Point - 2 * Margin, 10), XStringFormats.TopRight);
                g.DrawString("AitoMonitoring", F(8), new XSolidBrush(Muted), new XRect(Margin, p.Height.Point - Margin + 4, 200, 10), XStringFormats.TopLeft);
            }
        using var ms = new MemoryStream();
        doc.Save(ms, false);
        return ms.ToArray();
    }

    private static void Text(Ctx c, string text, XFont f, XColor color, double indent = 0)
    {
        var lines = Wrap(c.G, text, f, c.W - indent);
        var lh = f.Size * 1.35;
        foreach (var l in lines)
        {
            c.Need(lh);
            c.G.DrawString(l, f, new XSolidBrush(color), new XRect(Margin + indent, c.Y, c.W - indent, lh), XStringFormats.TopLeft);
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
                Text(c, p.Kind == "expert" ? "▲ " + p.Text : p.Text, F(9.5, p.Kind == "expert"), p.Kind == "normal" ? Ink : Note);
                c.Y += 3;
                break;
            case KeyValueBlock kv:
                foreach (var (k, v) in kv.Rows)
                {
                    var lines = Wrap(c.G, v, F(9.5), c.W * 0.68);
                    c.Need(lines.Count * 13 + 4);
                    c.G.DrawString(k, F(9.5, true), new XSolidBrush(Muted), new XRect(Margin, c.Y, c.W * 0.3, 13), XStringFormats.TopLeft);
                    foreach (var l in lines) { c.G.DrawString(l, F(9.5), new XSolidBrush(Ink), new XRect(Margin + c.W * 0.32, c.Y, c.W * 0.68, 13), XStringFormats.TopLeft); c.Y += 13; }
                    c.Y += 4;
                }
                break;
            case TableBlock t: Table(c, t); break;
            case ChartBlock ch: Chart(c, ch, tz); break;
        }
    }

    private static string Cell(object? v) => v switch { null => "", double d => ReportBuilder.N(d), float f => ReportBuilder.N(f), long l => l.ToString("#,##0"), int i => i.ToString("#,##0"), _ => v.ToString() ?? "" };

    private static void Table(Ctx c, TableBlock t)
    {
        var fh = F(8, true); var fb = F(8);
        if (t.Title is { } title) { c.Y += 4; c.Need(40); Text(c, title, F(10, true), Ink); }
        // Độ rộng cột theo nội dung (giới hạn), tổng = chiều rộng trang
        var widths = t.Columns.Select((h, i) => Math.Max(c.G.MeasureString(h, fh).Width, t.Rows.Take(200).Select(r => c.G.MeasureString(Cell(r[i]), fb).Width).DefaultIfEmpty(0).Max()) + 8).ToArray();
        var scale = c.W / widths.Sum();
        for (var i = 0; i < widths.Length; i++) widths[i] *= scale;
        void Header()
        {
            var lines = t.Columns.Select((h, i) => Wrap(c.G, h, fh, widths[i] - 6)).ToList();
            var h = lines.Max(l => l.Count) * 10.5 + 6;
            c.Need(h + 14);
            c.G.DrawRectangle(new XSolidBrush(XColor.FromArgb(238, 243, 247)), Margin, c.Y, c.W, h);
            var x = Margin;
            for (var i = 0; i < widths.Length; i++)
            {
                var yy = c.Y + 3;
                foreach (var l in lines[i]) { c.G.DrawString(l, fh, new XSolidBrush(Ink), new XRect(x + 3, yy, widths[i] - 6, 10), t.Numeric.Contains(i) ? XStringFormats.TopRight : XStringFormats.TopLeft); yy += 10.5; }
                x += widths[i];
            }
            c.Y += h;
        }
        Header();
        foreach (var r in t.Rows)
        {
            var cells = r.Select((v, i) => Wrap(c.G, Cell(v), fb, widths[i] - 6)).ToList();
            var h = cells.Max(l => l.Count) * 10.5 + 4;
            if (c.Y + h > c.Bottom) { c.NewPage(); Header(); }
            var x = Margin;
            for (var i = 0; i < widths.Length; i++)
            {
                var yy = c.Y + 2;
                foreach (var l in cells[i]) { c.G.DrawString(l, fb, new XSolidBrush(Ink), new XRect(x + 3, yy, widths[i] - 6, 10), t.Numeric.Contains(i) ? XStringFormats.TopRight : XStringFormats.TopLeft); yy += 10.5; }
                x += widths[i];
            }
            c.Y += h;
            c.G.DrawLine(new XPen(Line, 0.4), Margin, c.Y, Margin + c.W, c.Y);
        }
        if (t.Note is { } note) { c.Y += 2; Text(c, note, F(7.5), Muted); }
        c.Y += 6;
    }

    private static void Chart(Ctx c, ChartBlock ch, string tz)
    {
        const double h = 190;
        c.Need(h + 40);
        Text(c, $"{ch.Title} ({ch.Unit})", F(10, true), Ink);
        var top = c.Y + 4; var left = Margin + 52; var right = Margin + c.W - 8; var bottom = top + h - 26;
        var pts = ch.Points.Where(p => p.V is not null).ToList();
        if (pts.Count == 0) { Text(c, "Không có số đo hợp lệ.", F(9), Note); return; }
        double min = pts.Min(p => p.V!.Value), max = pts.Max(p => p.V!.Value);
        if (max - min < 1e-12) { min -= 1; max += 1; }
        var pad = (max - min) * 0.06; min -= pad; max += pad;
        var t0 = ch.Points.Min(p => p.T).ToUnixTimeMilliseconds(); var t1 = Math.Max(t0 + 1, ch.Points.Max(p => p.T).ToUnixTimeMilliseconds());
        double X(DateTimeOffset t) => left + (t.ToUnixTimeMilliseconds() - t0) / (double)(t1 - t0) * (right - left);
        double Y(double v) => bottom - (v - min) / (max - min) * (bottom - top);
        var grid = new XPen(Line, 0.4); var axisF = F(7);
        for (var i = 0; i <= 4; i++)
        {
            var v = min + (max - min) * i / 4; var y = Y(v);
            c.G.DrawLine(grid, left, y, right, y);
            c.G.DrawString(ReportBuilder.N(Math.Round(v, 4)), axisF, new XSolidBrush(Muted), new XRect(Margin, y - 5, 48, 10), XStringFormats.TopRight);
        }
        var zone = TimeZoneInfo.FindSystemTimeZoneById(tz);
        for (var i = 0; i <= 4; i++)
        {
            var t = DateTimeOffset.FromUnixTimeMilliseconds(t0 + (t1 - t0) * i / 4);
            var x = X(t);
            c.G.DrawString(TimeZoneInfo.ConvertTime(t, zone).ToString("dd/MM HH:mm"), axisF, new XSolidBrush(Muted), new XRect(x - 30, bottom + 4, 60, 10), XStringFormats.TopCenter);
        }
        c.G.DrawLine(new XPen(Muted, 0.6), left, bottom, right, bottom);
        var pen = new XPen(Series, 1.3);
        var run = new List<XPoint>();
        void Flush() { if (run.Count > 1) c.G.DrawLines(pen, run.ToArray()); else if (run.Count == 1) c.G.DrawEllipse(new XSolidBrush(Series), run[0].X - 1.5, run[0].Y - 1.5, 3, 3); run.Clear(); }
        foreach (var p in ch.Points) { if (p.V is { } v) run.Add(new XPoint(X(p.T), Y(v))); else Flush(); }
        Flush();
        c.Y = bottom + 16;
        if (ch.Note is { } n) Text(c, n, F(7.5), Muted);
        c.Y += 8;
    }

    private static string Local(DateTimeOffset t, string tz) => ReportBuilder.Fmt(t, TimeZoneInfo.FindSystemTimeZoneById(tz));
}
