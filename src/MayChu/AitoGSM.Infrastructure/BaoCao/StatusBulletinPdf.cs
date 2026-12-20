using AitoGSM.Domain.Reporting;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using RS = AitoGSM.Infrastructure.BaoCao.ReportStyle;

namespace AitoGSM.Infrastructure.BaoCao;

/// <summary>
/// GD-v3 2.1 (17): bản tin trạng thái quan trắc – MỘT trang A4 dọc, tải xuống trực tiếp (không qua hộp in của trình duyệt).
/// Tiêu đề + phạm vi, giờ lập / người lập, 5 ô chỉ số, bảng «Cần xử lý ngay», bảng «Dự án». Bảng dài cắt bớt và ghi «… và n dòng khác» để giữ 1 trang.
/// Phông Roboto nhúng như mọi báo cáo (ReportStyle).
/// </summary>
public static class StatusBulletinPdf
{
    private static readonly XPdfFontOptions FontOptions = new(PdfFontEncoding.Unicode, PdfFontEmbedding.EmbedCompleteFontFile);
    private static XFont F(double size, bool bold = false) => new(RS.FamilyText, size, bold ? XFontStyleEx.Bold : XFontStyleEx.Regular, FontOptions);
    private static XColor C(string hex) => XColor.FromArgb(Convert.ToInt32(hex[..2], 16), Convert.ToInt32(hex[2..4], 16), Convert.ToInt32(hex[4..], 16));
    private static readonly XColor Ink = C("0C1E33"), Muted = C("64748B"), Line = C("DCE3EC"), Head = C("F3F5F8"), Red = C("C64040"), RedSoft = C("FBE9E9");

    /// <summary>Số dòng tối đa mỗi bảng để bản tin luôn một trang.</summary>
    public const int MaxAlarmRows = 14, MaxProjectRows = 18;

    public static byte[] Render(StatusBulletin b)
    {
        EmbeddedFontResolver.Ensure();
        using var doc = new PdfDocument();
        doc.Info.Title = b.Title;
        doc.Info.Creator = "AitoGSM";
        var page = doc.AddPage();
        page.Size = PageSize.A4;
        using var g = XGraphics.FromPdfPage(page);
        double ml = RS.Pt(1.5), w = page.Width.Point - 2 * ml, y = RS.Pt(1.5);

        g.DrawString(PdfGlyphs.Safe(b.Title), F(16, true), new XSolidBrush(Ink), new XPoint(ml, y + 14));
        y += 22;
        g.DrawString(PdfGlyphs.Safe(b.Scope), F(10.5, true), new XSolidBrush(Ink), new XPoint(ml, y + 10));
        y += 15;
        g.DrawString(PdfGlyphs.Safe(b.MadeLine), F(9), new XSolidBrush(Muted), new XPoint(ml, y + 9));
        y += 18;

        // 5 ô chỉ số
        var n = Math.Max(1, b.Kpis.Count);
        var gap = 6.0;
        var kw = (w - gap * (n - 1)) / n;
        for (var i = 0; i < b.Kpis.Count; i++)
        {
            var k = b.Kpis[i];
            var x = ml + i * (kw + gap);
            var rect = new XRect(x, y, kw, 46);
            g.DrawRoundedRectangle(new XPen(k.Alert ? Red : Line, 0.8), new XSolidBrush(k.Alert ? RedSoft : XColors.White), rect, new XSize(6, 6));
            g.DrawString(PdfGlyphs.Safe(k.Label), F(8, k.Alert), new XSolidBrush(k.Alert ? Red : Muted), new XRect(x + 7, y + 5, kw - 14, 12), XStringFormats.TopLeft);
            g.DrawString(PdfGlyphs.Safe(k.Value), F(18, true), new XSolidBrush(k.Alert ? Red : Ink), new XRect(x + 7, y + 19, kw - 14, 24), XStringFormats.TopLeft);
        }
        y += 60;

        // Cần xử lý ngay
        y = Section(g, b.AlarmsTitle, ml, y);
        if (b.Alarms.Count == 0)
        {
            g.DrawString(PdfGlyphs.Safe(b.NoAlarms), F(9), new XSolidBrush(Muted), new XPoint(ml, y + 9));
            y += 18;
        }
        else
        {
            double[] cols = [0.10, 0.16, 0.24, 0.22, 0.28];
            var rows = b.Alarms.Take(MaxAlarmRows).Select(a => (Cells: new[] { a.Level, a.Sensor, a.Project, a.ValueLimit, a.Unacked }, Red: a.Overdue)).ToList();
            y = Table(g, b.AlarmColumns, rows, cols, ml, w, y);
            if (b.Alarms.Count > MaxAlarmRows) { g.DrawString($"… +{b.Alarms.Count - MaxAlarmRows}", F(8.5), new XSolidBrush(Muted), new XPoint(ml, y + 9)); y += 13; }
            y += 8;
        }

        // Dự án
        y = Section(g, b.ProjectsTitle, ml, y);
        double[] pc = [0.26, 0.24, 0.13, 0.15, 0.22];
        var prow = b.Projects.Take(MaxProjectRows).Select(p => (Cells: new[] { $"{p.Name} · {p.Code}", p.Status, p.Fresh, p.Last, p.Devices }, Red: false)).ToList();
        y = Table(g, b.ProjectColumns, prow, pc, ml, w, y);
        if (b.Projects.Count > MaxProjectRows) g.DrawString($"… +{b.Projects.Count - MaxProjectRows}", F(8.5), new XSolidBrush(Muted), new XPoint(ml, y + 9));

        var foot = page.Height.Point - RS.Pt(1.2);
        g.DrawLine(new XPen(Line, 0.6), ml, foot - 12, ml + w, foot - 12);
        g.DrawString(PdfGlyphs.Safe(b.Footer), F(8), new XSolidBrush(Muted), new XPoint(ml, foot));
        using var ms = new MemoryStream();
        doc.Save(ms, false);
        return ms.ToArray();
    }

    private static double Section(XGraphics g, string title, double x, double y)
    {
        g.DrawString(PdfGlyphs.Safe(title), F(11.5, true), new XSolidBrush(Ink), new XPoint(x, y + 11));
        return y + 18;
    }

    private static double Table(XGraphics g, IReadOnlyList<string> head, List<(string[] Cells, bool Red)> rows, double[] frac, double x, double w, double y)
    {
        const double rh = 17;
        var pen = new XPen(Line, 0.6);
        g.DrawRectangle(new XSolidBrush(Head), x, y, w, rh);
        var cx = x;
        for (var i = 0; i < head.Count && i < frac.Length; i++)
        {
            g.DrawString(PdfGlyphs.Safe(head[i]), F(8, true), new XSolidBrush(Muted), new XRect(cx + 5, y, frac[i] * w - 8, rh), XStringFormats.CenterLeft);
            cx += frac[i] * w;
        }
        y += rh;
        g.DrawLine(pen, x, y, x + w, y);
        foreach (var (cells, red) in rows)
        {
            cx = x;
            for (var i = 0; i < cells.Length && i < frac.Length; i++)
            {
                var cw = frac[i] * w - 8;
                var text = Fit(g, cells[i] ?? "", F(8.5, i == 1 && red), cw);
                g.DrawString(PdfGlyphs.Safe(text), F(8.5, red && i == cells.Length - 1), new XSolidBrush(red && i == cells.Length - 1 ? Red : Ink),
                    new XRect(cx + 5, y, cw, rh), XStringFormats.CenterLeft);
                cx += frac[i] * w;
            }
            y += rh;
            g.DrawLine(pen, x, y, x + w, y);
        }
        return y;
    }

    /// <summary>Cắt chữ cho vừa ô (thêm «…»).</summary>
    private static string Fit(XGraphics g, string s, XFont f, double width)
    {
        if (g.MeasureString(s, f).Width <= width) return s;
        while (s.Length > 1 && g.MeasureString(s + "…", f).Width > width) s = s[..^1];
        return s + "…";
    }
}
