using System.Globalization;
using System.Text;
using AitoMonitoring.Domain.Tools;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace AitoMonitoring.Infrastructure.BaoCao;

/// <summary>Đo chữ bằng phông nhúng thật (Roboto Condensed) – cùng phông với PDF xuất, kể cả dấu tiếng Việt.</summary>
public sealed class PdfTextMeasure : ITextMeasure
{
    private const double PtMm = 25.4 / 72;
    private readonly XGraphics _g;
    private readonly Dictionary<(double, bool), XFont> _fonts = [];
    private readonly Dictionary<(string, double, bool), (double, double, double)> _cache = [];
    public PdfTextMeasure()
    {
        EmbeddedFontResolver.Ensure();
        _g = XGraphics.CreateMeasureContext(new XSize(2000, 2000), XGraphicsUnit.Point, XPageDirection.Downwards);
    }
    internal static XFont Font(double pt, bool bold) => new(ReportStyle.FamilyText, pt, bold ? XFontStyleEx.Bold : XFontStyleEx.Regular);
    public (double W, double H, double Ascent) Measure(string text, double pt, bool bold = false)
    {
        if (_cache.TryGetValue((text, pt, bold), out var c)) return c;
        if (!_fonts.TryGetValue((pt, bold), out var f)) _fonts[(pt, bold)] = f = Font(pt, bold);
        var w = _g.MeasureString(PdfGlyphs.Safe(text), f).Width * PtMm;
        var h = f.GetHeight() * PtMm;
        var asc = f.Metrics.Ascent * pt / f.Metrics.UnitsPerEm * PtMm;
        return _cache[(text, pt, bold)] = (w, h, asc);
    }
}

/// <summary>Xuất sơ đồ lưới: PDF véc-tơ MỘT trang đúng khổ (mm), phông tiếng Việt nhúng; SVG cùng mô hình hình học.</summary>
public static class LevelDiagramRenderer
{
    private const double PtMm = 25.4 / 72;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static byte[] Pdf(LdResult r, DateTimeOffset now, string? footerExtra = null)
    {
        EmbeddedFontResolver.Ensure();
        var doc = new PdfDocument();
        doc.Info.Title = r.Title; doc.Info.Creator = "AitoMonitoring – " + LevelDiagram.Algorithm;
        var page = doc.AddPage();
        page.Width = XUnit.FromMillimeter(r.PageW); page.Height = XUnit.FromMillimeter(r.PageH);
        using (var g = XGraphics.FromPdfPage(page))
        {
            g.ScaleTransform(72 / 25.4);                                     // vẽ theo mm
            XFont F(double pt, bool bold = false) => PdfTextMeasure.Font(pt * PtMm, bold); // đã ScaleTransform sang mm → cỡ chữ quy ra mm
            var ink = XBrushes.Black; var muted = new XSolidBrush(XColor.FromArgb(0x55, 0x60, 0x6e));
            var line = new XPen(XColors.Black, r.StrokeMm) { LineCap = XLineCap.Round, LineJoin = XLineJoin.Round };
            var halo = new XPen(XColors.White, r.StrokeMm + 1.4) { LineCap = XLineCap.Flat };
            // đầu trang
            g.DrawString(PdfGlyphs.Safe(r.Title), F(12, true), ink, new XRect(r.Header.X, r.Header.Y, r.Header.W, 6), XStringFormats.TopLeft);
            g.DrawString(PdfGlyphs.Safe(r.Subtitle), F(8.5), muted, new XRect(r.Header.X, r.Header.Y + 6.5, r.Header.W, 4), XStringFormats.TopLeft);
            g.DrawString(PdfGlyphs.Safe($"{r.Paper} {L("dọc", "portrait")}"), F(8.5), muted, new XRect(r.Header.X, r.Header.Y + 6.5, r.Header.W, 4), XStringFormats.TopRight);
            g.DrawLine(new XPen(XColor.FromArgb(0xc9, 0xd3, 0xde), 0.25), r.Header.X, r.Header.Y + r.Header.H - 1.5, r.Header.X + r.Header.W, r.Header.Y + r.Header.H - 1.5);
            // cung: viền trắng rồi nét đen – nét vẽ sau "vượt" nét trước rõ ràng ở chỗ giao
            foreach (var e in r.Edges)
            {
                var p = e.P;
                g.DrawBezier(halo, p[0], p[1], p[2], p[3], p[4], p[5], p[6], p[7]);
                g.DrawBezier(line, p[0], p[1], p[2], p[3], p[4], p[5], p[6], p[7]);
            }
            // mũi tên (chữ V mở theo tiếp tuyến)
            var ap = new XPen(XColors.Black, r.StrokeMm * 1.3) { LineCap = XLineCap.Round, LineJoin = XLineJoin.Round };
            foreach (var e in r.Edges) foreach (var a in e.Arrows) { var (p1, tip, p2) = Chevron(a, r.ArrowLenMm, r.ArrowWidthMm); g.DrawLines(ap, [new XPoint(p1.X, p1.Y), new XPoint(tip.X, tip.Y), new XPoint(p2.X, p2.Y)]); }
            // mốc
            var np = new XPen(XColors.Black, r.StrokeMm * 1.2);
            foreach (var n in r.Nodes)
            {
                g.DrawEllipse(np, XBrushes.White, n.X - n.R, n.Y - n.R, 2 * n.R, 2 * n.R);
                if (n.Fixed) { var k = n.R * 0.7071; g.DrawLine(np, n.X - k, n.Y - k, n.X + k, n.Y + k); g.DrawLine(np, n.X - k, n.Y + k, n.X + k, n.Y - k); }
            }
            // chữ
            foreach (var n in r.Nodes)
            {
                Text(g, n.Name, F(n.Name.Pt, true), ink);
                if (n.Height is { } h) Text(g, h, F(h.Pt), muted);
            }
            foreach (var e in r.Edges) Text(g, e.Label, F(e.Label.Pt), ink);
            // chân trang: ghi chú + chú giải + hướng dẫn in
            var fy = r.Footer.Y + 1.5;
            g.DrawLine(new XPen(XColor.FromArgb(0xc9, 0xd3, 0xde), 0.25), r.Footer.X, r.Footer.Y, r.Footer.X + r.Footer.W, r.Footer.Y);
            g.DrawString(PdfGlyphs.Safe(r.Note), F(8.5), ink, new XRect(r.Footer.X, fy, r.Footer.W, 4), XStringFormats.TopLeft);
            // chú giải ký hiệu
            double lx = r.Footer.X, ly = fy + 6.2;
            g.DrawEllipse(np, XBrushes.White, lx, ly - 1.75, 3.5, 3.5); var kk = 1.75 * 0.7071; g.DrawLine(np, lx + 1.75 - kk, ly - kk, lx + 1.75 + kk, ly + kk); g.DrawLine(np, lx + 1.75 - kk, ly + kk, lx + 1.75 + kk, ly - kk);
            g.DrawString(L("Mốc gốc", "Fixed point"), F(8), muted, lx + 5, ly + 1.2);
            lx += 26; g.DrawEllipse(np, XBrushes.White, lx, ly - 1.75, 3.5, 3.5); g.DrawString(L("Mốc cần xác định", "New point"), F(8), muted, lx + 5, ly + 1.2);
            lx += 34; g.DrawLine(line, lx, ly, lx + 10, ly); var (q1, qt, q2) = Chevron(new LdArrow(lx + 6, ly, 0), r.ArrowLenMm, r.ArrowWidthMm); g.DrawLines(ap, [new XPoint(q1.X, q1.Y), new XPoint(qt.X, qt.Y), new XPoint(q2.X, q2.Y)]);
            g.DrawString(L("Chiều đo (đầu → cuối)", "Direction (from → to)").Replace("→", "»"), F(8), muted, lx + 12, ly + 1.2);
            var info = $"AitoMonitoring · {now:dd/MM/yyyy HH:mm} · {L("in tỷ lệ 100 %", "print at 100 %")}" + (footerExtra is null ? "" : " · " + footerExtra);
            g.DrawString(PdfGlyphs.Safe(info), F(7.5), muted, new XRect(r.Footer.X, ly - 1.8, r.Footer.W, 4), XStringFormats.TopRight);
        }
        using var ms = new MemoryStream(); doc.Save(ms); return ms.ToArray();
    }

    private static string L(string vi, string en) => Lx.T(vi, en);

    private static void Text(XGraphics g, LdText t, XFont f, XBrush b) =>
        g.DrawString(PdfGlyphs.Safe(t.Text), f, b, new XPoint(t.X, t.Y + t.Ascent));

    private static ((double X, double Y), (double X, double Y), (double X, double Y)) Chevron(LdArrow a, double len, double wid)
    {
        var th = a.AngleDeg * Math.PI / 180; double ux = Math.Cos(th), uy = Math.Sin(th), nx = -uy, ny = ux;
        var tip = (a.X + ux * len / 2, a.Y + uy * len / 2);
        var bx = a.X - ux * len / 2; var by = a.Y - uy * len / 2;
        return ((bx + nx * wid / 2, by + ny * wid / 2), tip, (bx - nx * wid / 2, by - ny * wid / 2));
    }

    public static byte[] Svg(LdResult r)
    {
        string N(double v) => v.ToString("0.###", Inv);
        string E(string s) => System.Security.SecurityElement.Escape(s) ?? "";
        var sb = new StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{N(r.PageW)}mm\" height=\"{N(r.PageH)}mm\" viewBox=\"0 0 {N(r.PageW)} {N(r.PageH)}\" font-family=\"'Roboto Condensed', Arial, sans-serif\">");
        sb.Append($"<rect width=\"{N(r.PageW)}\" height=\"{N(r.PageH)}\" fill=\"#fff\"/>");
        sb.Append($"<text x=\"{N(r.Header.X)}\" y=\"{N(r.Header.Y + 4.4)}\" font-size=\"{N(12 * PtMm)}\" font-weight=\"700\">{E(r.Title)}</text>");
        sb.Append($"<text x=\"{N(r.Header.X)}\" y=\"{N(r.Header.Y + 9.6)}\" font-size=\"{N(8.5 * PtMm)}\" fill=\"#55606e\">{E(r.Subtitle)}</text>");
        foreach (var e in r.Edges)
        {
            var p = e.P; var d = $"M{N(p[0])} {N(p[1])}C{N(p[2])} {N(p[3])} {N(p[4])} {N(p[5])} {N(p[6])} {N(p[7])}";
            sb.Append($"<path d=\"{d}\" fill=\"none\" stroke=\"#fff\" stroke-width=\"{N(r.StrokeMm + 1.4)}\"/><path d=\"{d}\" fill=\"none\" stroke=\"#000\" stroke-width=\"{N(r.StrokeMm)}\" stroke-linecap=\"round\"/>");
        }
        foreach (var e in r.Edges) foreach (var a in e.Arrows)
        {
            var (p1, t, p2) = Chevron(a, r.ArrowLenMm, r.ArrowWidthMm);
            sb.Append($"<polyline points=\"{N(p1.X)},{N(p1.Y)} {N(t.X)},{N(t.Y)} {N(p2.X)},{N(p2.Y)}\" fill=\"none\" stroke=\"#000\" stroke-width=\"{N(r.StrokeMm * 1.3)}\" stroke-linecap=\"round\" stroke-linejoin=\"round\"/>");
        }
        foreach (var n in r.Nodes)
        {
            sb.Append($"<circle cx=\"{N(n.X)}\" cy=\"{N(n.Y)}\" r=\"{N(n.R)}\" fill=\"#fff\" stroke=\"#000\" stroke-width=\"{N(r.StrokeMm * 1.2)}\"/>");
            if (n.Fixed) { var k = n.R * 0.7071; sb.Append($"<path d=\"M{N(n.X - k)} {N(n.Y - k)}L{N(n.X + k)} {N(n.Y + k)}M{N(n.X - k)} {N(n.Y + k)}L{N(n.X + k)} {N(n.Y - k)}\" stroke=\"#000\" stroke-width=\"{N(r.StrokeMm * 1.2)}\"/>"); }
        }
        void T(LdText t, bool bold, string fill) => sb.Append($"<text x=\"{N(t.X)}\" y=\"{N(t.Y + t.Ascent)}\" font-size=\"{N(t.Pt * PtMm)}\"{(bold ? " font-weight=\"700\"" : "")} fill=\"{fill}\">{E(t.Text)}</text>");
        foreach (var n in r.Nodes) { T(n.Name, true, "#000"); if (n.Height is { } h) T(h, false, "#55606e"); }
        foreach (var e in r.Edges) T(e.Label, false, "#000");
        sb.Append($"<text x=\"{N(r.Footer.X)}\" y=\"{N(r.Footer.Y + 4.6)}\" font-size=\"{N(8.5 * PtMm)}\">{E(r.Note)}</text>");
        sb.Append("</svg>");
        return Encoding.UTF8.GetBytes(sb.ToString());
    }
}
