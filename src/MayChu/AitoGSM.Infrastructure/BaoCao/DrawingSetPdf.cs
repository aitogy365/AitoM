using AitoGSM.Domain.Drawing;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace AitoGSM.Infrastructure.BaoCao;

/// <summary>Một tờ in: ảnh bản vẽ (PNG/JPG do màn hình Đồ họa vẽ đúng như trên màn hình, nền trắng nét đen) + khung tên.</summary>
public sealed record DrawingPrintPage(string Name, string? Code, string Kind, string? Scale, byte[] Image);

/// <summary>DH-3 (7.5): ghép cả bộ bản vẽ thành MỘT tệp PDF – mỗi tờ một trang khổ ngang, khung bản vẽ + khung tên (<see cref="DrawingPrint"/>).</summary>
public static class DrawingSetPdf
{
    private static readonly XPdfFontOptions FontOptions = new(PdfFontEncoding.Unicode, PdfFontEmbedding.EmbedCompleteFontFile);
    private static double Pt(double mm) => mm * 72 / 25.4;

    public static byte[] Render(IReadOnlyList<DrawingPrintPage> pages, string paper, string project, DateTimeOffset at)
    {
        EmbeddedFontResolver.Ensure();
        var l = DrawingPrint.Layout(paper);
        using var doc = new PdfDocument();
        doc.Info.Title = $"{project} – bộ bản vẽ";
        doc.Info.Creator = "AitoGSM";
        var fBold = new XFont(ReportStyle.FamilyText, 11, XFontStyleEx.Bold, FontOptions);
        var f = new XFont(ReportStyle.FamilyText, 9, XFontStyleEx.Regular, FontOptions);
        var pen = new XPen(XColors.Black, 0.6);
        for (var i = 0; i < pages.Count; i++)
        {
            var p = pages[i];
            var page = doc.AddPage();
            page.Width = XUnit.FromMillimeter(l.PageW); page.Height = XUnit.FromMillimeter(l.PageH);
            using var g = XGraphics.FromPdfPage(page);
            using (var ms = new MemoryStream(p.Image))
            using (var img = XImage.FromStream(ms))
            {
                var r = DrawingPrint.FitImage(l.Frame, img.PixelWidth, img.PixelHeight);
                g.DrawImage(img, Pt(r.X), Pt(r.Y), Pt(r.W), Pt(r.H));
            }
            g.DrawRectangle(pen, Pt(l.Frame.X), Pt(l.Frame.Y), Pt(l.Frame.W), Pt(l.Frame.H));
            var tb = l.TitleBlock;
            g.DrawRectangle(pen, Pt(tb.X), Pt(tb.Y), Pt(tb.W), Pt(tb.H));
            var t = DrawingPrint.TitleLines(p.Name, p.Code, project, p.Scale, p.Kind, at, i + 1, pages.Count);
            g.DrawString(t.Left[0], fBold, XBrushes.Black, Pt(tb.X + 3), Pt(tb.Y + 7));
            g.DrawString(t.Left[1], f, XBrushes.Black, Pt(tb.X + 3), Pt(tb.Y + 13));
            var right = new XStringFormat { Alignment = XStringAlignment.Far };
            g.DrawString(t.Right[0], f, XBrushes.Black, new XPoint(Pt(tb.X + tb.W - 3), Pt(tb.Y + 7)), right);
            g.DrawString(t.Right[1], f, XBrushes.Black, new XPoint(Pt(tb.X + tb.W - 3), Pt(tb.Y + 13)), right);
            g.DrawString("AitoGSM", f, XBrushes.Gray, new XPoint(Pt(tb.X + tb.W / 2), Pt(tb.Y + 13)), new XStringFormat { Alignment = XStringAlignment.Center });
        }
        using var outMs = new MemoryStream();
        doc.Save(outMs, false);
        return outMs.ToArray();
    }
}
