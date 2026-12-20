using AitoGSM.Domain.Drawing;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace AitoGSM.Infrastructure.BaoCao;

/// <summary>GD-v3 7.5: một dòng «Bảng cảm biến cuối trang» – mã, giá trị đã định dạng kèm đơn vị, mức.</summary>
public sealed record DrawingPrintSensor(string Code, string? Value, string? Level);

/// <summary>
/// Một tờ in: ảnh bản vẽ (PNG/JPG do màn hình Đồ họa vẽ đúng như trên màn hình, nền trắng nét đen) + khung tên.
/// GD-v3 7.5: <paramref name="MeasuredAt"/> = giờ số đo trên tờ (khung tên ghi «số đo hh:mm»); <paramref name="Sensors"/> ≠ null → bảng cảm biến cuối trang.
/// </summary>
public sealed record DrawingPrintPage(string Name, string? Code, string Kind, string? Scale, byte[] Image, DateTimeOffset? MeasuredAt = null,
    IReadOnlyList<DrawingPrintSensor>? Sensors = null);

/// <summary>DH-3 (7.5): ghép cả bộ bản vẽ thành MỘT tệp PDF – mỗi tờ một trang khổ ngang, khung bản vẽ + khung tên (<see cref="DrawingPrint"/>).</summary>
public static class DrawingSetPdf
{
    private static readonly XPdfFontOptions FontOptions = new(PdfFontEncoding.Unicode, PdfFontEmbedding.EmbedCompleteFontFile);
    private static double Pt(double mm) => mm * 72 / 25.4;

    public static byte[] Render(IReadOnlyList<DrawingPrintPage> pages, string paper, string project, DateTimeOffset at, bool titleBlock = true)
    {
        EmbeddedFontResolver.Ensure();
        var l = DrawingPrint.Layout(paper);
        using var doc = new PdfDocument();
        doc.Info.Title = $"{project} – bộ bản vẽ";
        doc.Info.Creator = "AitoGSM";
        var fBold = new XFont(ReportStyle.FamilyText, 11, XFontStyleEx.Bold, FontOptions);
        var f = new XFont(ReportStyle.FamilyText, 9, XFontStyleEx.Regular, FontOptions);
        var fSmall = new XFont(ReportStyle.FamilyText, 7.5, XFontStyleEx.Regular, FontOptions);
        var fSmallB = new XFont(ReportStyle.FamilyText, 7.5, XFontStyleEx.Bold, FontOptions);
        var pen = new XPen(XColors.Black, 0.6);
        var thin = new XPen(XColors.Gray, 0.3);
        for (var i = 0; i < pages.Count; i++)
        {
            var p = pages[i];
            var page = doc.AddPage();
            page.Width = XUnit.FromMillimeter(l.PageW); page.Height = XUnit.FromMillimeter(l.PageH);
            using var g = XGraphics.FromPdfPage(page);
            // GD-v3 7.5: bảng cảm biến cuối trang – khung bản vẽ thu lại phía trên
            var t = DrawingPrint.SensorTable(l.Frame, p.Sensors?.Count ?? 0);
            using (var ms = new MemoryStream(p.Image))
            using (var img = XImage.FromStream(ms))
            {
                var r = DrawingPrint.FitImage(t.Drawing, img.PixelWidth, img.PixelHeight);
                g.DrawImage(img, Pt(r.X), Pt(r.Y), Pt(r.W), Pt(r.H));
            }
            g.DrawRectangle(pen, Pt(l.Frame.X), Pt(l.Frame.Y), Pt(l.Frame.W), Pt(l.Frame.H));
            if (p.Sensors is { Count: > 0 } rows)
            {
                var tb0 = t.Table;
                g.DrawLine(pen, Pt(tb0.X), Pt(tb0.Y), Pt(tb0.X + tb0.W), Pt(tb0.Y));
                g.DrawString($"Bảng cảm biến · {rows.Count}", fSmallB, XBrushes.Black, Pt(tb0.X + 2), Pt(tb0.Y + 4.2));
                var colW = tb0.W / t.Cols;
                for (var k = 0; k < t.Shown; k++)
                {
                    int c = k / t.RowsPerCol, rr = k % t.RowsPerCol;
                    double x = tb0.X + c * colW + 2, y = tb0.Y + DrawingPrint.TableHeadMm + rr * DrawingPrint.TableRowMm + 3.2;
                    var s = rows[k];
                    g.DrawString(s.Code, fSmallB, XBrushes.Black, Pt(x), Pt(y));
                    g.DrawString(s.Value ?? "—", fSmall, XBrushes.Black, new XPoint(Pt(x + colW * 0.62), Pt(y)), new XStringFormat { Alignment = XStringAlignment.Far });
                    if (!string.IsNullOrWhiteSpace(s.Level)) g.DrawString(s.Level, fSmall, XBrushes.Black, Pt(x + colW * 0.66), Pt(y));
                }
                if (t.Shown < rows.Count)
                {
                    int c = t.Shown / t.RowsPerCol, rr = t.Shown % t.RowsPerCol;
                    g.DrawString($"… và {rows.Count - t.Shown} cảm biến khác", fSmall, XBrushes.Gray,
                        Pt(tb0.X + c * colW + 2), Pt(tb0.Y + DrawingPrint.TableHeadMm + rr * DrawingPrint.TableRowMm + 3.2));
                }
                for (var c = 1; c < t.Cols; c++) g.DrawLine(thin, Pt(tb0.X + c * colW), Pt(tb0.Y + DrawingPrint.TableHeadMm - 1), Pt(tb0.X + c * colW), Pt(tb0.Y + tb0.H - 1));
            }
            if (!titleBlock) continue;
            var tb = l.TitleBlock;
            g.DrawRectangle(pen, Pt(tb.X), Pt(tb.Y), Pt(tb.W), Pt(tb.H));
            var tl = DrawingPrint.TitleLines(p.Name, p.Code, project, p.Scale, p.Kind, at, i + 1, pages.Count, p.MeasuredAt);
            g.DrawString(tl.Left[0], fBold, XBrushes.Black, Pt(tb.X + 3), Pt(tb.Y + 7));
            g.DrawString(tl.Left[1], f, XBrushes.Black, Pt(tb.X + 3), Pt(tb.Y + 13));
            var right = new XStringFormat { Alignment = XStringAlignment.Far };
            g.DrawString(tl.Right[0], f, XBrushes.Black, new XPoint(Pt(tb.X + tb.W - 3), Pt(tb.Y + 7)), right);
            g.DrawString(tl.Right[1], f, XBrushes.Black, new XPoint(Pt(tb.X + tb.W - 3), Pt(tb.Y + 13)), right);
            g.DrawString("AitoGSM", f, XBrushes.Gray, new XPoint(Pt(tb.X + tb.W / 2), Pt(tb.Y + 13)), new XStringFormat { Alignment = XStringAlignment.Center });
        }
        using var outMs = new MemoryStream();
        doc.Save(outMs, false);
        return outMs.ToArray();
    }
}
