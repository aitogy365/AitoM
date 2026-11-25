using System.Globalization;
using System.Security;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AitoMonitoring.Infrastructure.BaoCao;

/// <summary>
/// Xuất Word (.docx) và Excel (.xlsx) từ CÙNG ReportDocument (REP-B5-003/004).
/// Word: tiêu đề cấp, bảng thật, biểu đồ Office gốc (sửa được) – không chụp ảnh trang. Excel: trang Thông tin/Tổng hợp/Cảnh báo/Dữ liệu,
/// số là kiểu số, thời gian là kiểu ngày, ô thiếu để trống (khác 0), chuỗi nguồn không bao giờ thành công thức (REP-NF-002).
/// </summary>
public static class OfficeReportRenderer
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private const string TimeFmt = "dd/MM/yyyy HH:mm";

    // ================================================================== WORD
    public static byte[] Docx(ReportDocument d, bool a3, bool toc)
    {
        using var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document))
        {
            var main = doc.AddMainDocumentPart();
            main.Document = new W.Document(new W.Body());
            var body = main.Document.Body!;
            AddStyles(main);
            body.Append(Para(d.TemplateTitle.ToUpperInvariant(), "Title"));
            body.Append(Para($"{d.ProjectCode} – {d.ProjectName}", "Subtitle"));
            if (d.CustomerName is { } cn) body.Append(Para(cn));
            body.Append(Para($"{d.Period.Label} · Dữ liệu chốt đến {ReportBuilder.Fmt(d.Period.CutoffUtc, Zone(d))} ({d.Period.TimeZone})"));
            foreach (var w in d.Warnings) body.Append(Para(w, null, italic: true));
            if (toc) body.Append(TocField());
            var n = 0; var chartNo = 0;
            foreach (var s in d.Sections)
            {
                n++;
                body.Append(Para($"{n}. {s.Title}", "Heading1"));
                if (s.Status is SectionStatus.NoData or SectionStatus.Unavailable or SectionStatus.Partial)
                    body.Append(Para(s.Status switch { SectionStatus.NoData => "Không có dữ liệu (đã kiểm tra).", SectionStatus.Unavailable => "Không truy cập được nguồn dữ liệu.", _ => "Dữ liệu không đầy đủ." }, null, italic: true));
                foreach (var b in s.Blocks)
                    switch (b)
                    {
                        case ParagraphBlock p: body.Append(Para(p.Kind == "expert" ? "▲ " + p.Text : p.Text, null, bold: p.Kind == "expert", italic: p.Kind == "note")); break;
                        case KeyValueBlock kv: body.Append(Table(["Mục", "Nội dung"], kv.Rows.Select(r => new object?[] { r.Key, r.Value }).ToList(), [])); break;
                        case TableBlock t:
                            if (t.Title is { } tt) body.Append(Para(tt, "Heading2"));
                            body.Append(Table(t.Columns, t.Rows, t.Numeric));
                            if (t.Note is { } nt) body.Append(Para(nt, null, italic: true, size: 16));
                            break;
                        case ChartBlock ch:
                            body.Append(Para($"{ch.Title} ({ch.Unit})", "Heading2"));
                            body.Append(Chart(main, ch, ++chartNo, Zone(d)));
                            if (ch.Note is { } cnote) body.Append(Para(cnote, null, italic: true, size: 16));
                            break;
                    }
            }
            body.Append(new W.SectionProperties(
                new W.PageSize { Width = a3 ? 16838U : 11906U, Height = a3 ? 23811U : 16838U },
                new W.PageMargin { Top = 1134, Bottom = 1134, Left = 1134, Right = 1134, Header = 567, Footer = 567 }));
            var settings = main.AddNewPart<DocumentSettingsPart>();
            settings.Settings = new W.Settings(new W.UpdateFieldsOnOpen { Val = toc });
            main.Document.Save();
        }
        return ms.ToArray();
    }

    private static OpenXmlElement[] NonNull(params OpenXmlElement?[] xs) => xs.OfType<OpenXmlElement>().ToArray();

    private static TimeZoneInfo Zone(ReportDocument d) => TimeZoneInfo.FindSystemTimeZoneById(d.Period.TimeZone);

    private static void AddStyles(MainDocumentPart main)
    {
        var sp = main.AddNewPart<StyleDefinitionsPart>();
        W.Style S(string id, string name, int size, bool bold, string color, int before) => new(
            new W.StyleName { Val = name }, new W.BasedOn { Val = "Normal" }, new W.NextParagraphStyle { Val = "Normal" },
            new W.StyleParagraphProperties(new W.KeepNext(), new W.SpacingBetweenLines { Before = before.ToString(Inv), After = "120" }),
            new W.StyleRunProperties(NonNull(bold ? new W.Bold() : null, new W.Color { Val = color }, new W.FontSize { Val = (size * 2).ToString(Inv) })))
            { Type = W.StyleValues.Paragraph, StyleId = id };
        var normal = new W.Style(new W.StyleName { Val = "Normal" }, new W.StyleParagraphProperties(new W.SpacingBetweenLines { After = "80" }),
            new W.StyleRunProperties(new W.RunFonts { Ascii = "Arial", HighAnsi = "Arial", ComplexScript = "Arial" }, new W.FontSize { Val = "21" })) { Type = W.StyleValues.Paragraph, StyleId = "Normal", Default = true };
        var h1 = S("Heading1", "heading 1", 15, true, "0B5C78", 360); h1.StyleParagraphProperties!.Append(new W.OutlineLevel { Val = 0 });
        var h2 = S("Heading2", "heading 2", 12, true, "1D2733", 200); h2.StyleParagraphProperties!.Append(new W.OutlineLevel { Val = 1 });
        sp.Styles = new W.Styles(normal, S("Title", "Title", 20, true, "0B5C78", 1800), S("Subtitle", "Subtitle", 14, true, "1D2733", 120), h1, h2);
    }

    private static W.Paragraph Para(string text, string? style = null, bool bold = false, bool italic = false, int? size = null)
    {
        var rp = new W.RunProperties();
        if (bold) rp.Append(new W.Bold());
        if (italic) rp.Append(new W.Italic());
        if (size is { } sz) rp.Append(new W.FontSize { Val = sz.ToString(Inv) });
        var p = new W.Paragraph(new W.Run(rp, new W.Text(text) { Space = SpaceProcessingModeValues.Preserve }));
        if (style is not null) p.PrependChild(new W.ParagraphProperties(new W.ParagraphStyleId { Val = style }));
        return p;
    }

    private static W.Paragraph TocField() => new(
        new W.Run(new W.FieldChar { FieldCharType = W.FieldCharValues.Begin }),
        new W.Run(new W.FieldCode(" TOC \\o \"1-2\" \\h \\z \\u ") { Space = SpaceProcessingModeValues.Preserve }),
        new W.Run(new W.FieldChar { FieldCharType = W.FieldCharValues.Separate }),
        new W.Run(new W.Text("Mục lục – chọn Cập nhật trường (F9) nếu chưa hiển thị.")),
        new W.Run(new W.FieldChar { FieldCharType = W.FieldCharValues.End }));

    private static string Cell(object? v) => v switch { null => "", double x => ReportBuilder.N(x), long l => l.ToString("#,##0", CultureInfo.GetCultureInfo("vi-VN")), int i => i.ToString(Inv), _ => v.ToString() ?? "" };

    private static W.Table Table(List<string> cols, List<object?[]> rows, List<int> numeric)
    {
        var border = new W.TableBorders(
            new W.TopBorder { Val = W.BorderValues.Single, Size = 4, Color = "C8D0D8" }, new W.LeftBorder { Val = W.BorderValues.Nil },
            new W.BottomBorder { Val = W.BorderValues.Single, Size = 4, Color = "C8D0D8" }, new W.RightBorder { Val = W.BorderValues.Nil },
            new W.InsideHorizontalBorder { Val = W.BorderValues.Single, Size = 4, Color = "C8D0D8" });
        var t = new W.Table(new W.TableProperties(new W.TableWidth { Type = W.TableWidthUnitValues.Pct, Width = "5000" }, border));
        W.TableCell C(string s, bool head, bool right) => new(
            new W.TableCellProperties(NonNull(head ? new W.Shading { Val = W.ShadingPatternValues.Clear, Fill = "EEF3F7" } : null)),
            new W.Paragraph(new W.ParagraphProperties(new W.SpacingBetweenLines { After = "0" }, new W.Justification { Val = right ? W.JustificationValues.Right : W.JustificationValues.Left }),
                new W.Run(new W.RunProperties(NonNull(head ? new W.Bold() : null, new W.FontSize { Val = "17" })), new W.Text(s) { Space = SpaceProcessingModeValues.Preserve })));
        t.Append(new W.TableGrid(cols.Select(_ => new W.GridColumn { Width = (9638 / Math.Max(1, cols.Count)).ToString(Inv) })));
        var head = new W.TableRow(new W.TableRowProperties(new W.TableHeader()));
        head.Append(cols.Select((c, i) => C(c, true, numeric.Contains(i))));
        t.Append(head);
        foreach (var r in rows) t.Append(new W.TableRow(r.Select((v, i) => C(Cell(v), false, numeric.Contains(i)))));
        return t;
    }

    /// <summary>Biểu đồ Office gốc (scatter có đường, trục thời gian) – dữ liệu literal, khoảng thiếu để trống (dispBlanksAs=gap).</summary>
    private static W.Paragraph Chart(MainDocumentPart main, ChartBlock ch, int no, TimeZoneInfo tz)
    {
        var part = main.AddNewPart<ChartPart>($"rIdChart{no}");
        var xs = new StringBuilder(); var ys = new StringBuilder();
        for (var i = 0; i < ch.Points.Count; i++)
        {
            var p = ch.Points[i];
            xs.Append(CultureInfo.InvariantCulture, $"<c:pt idx=\"{i}\"><c:v>{Serial(p.T, tz).ToString("R", Inv)}</c:v></c:pt>");
            if (p.V is { } v) ys.Append(CultureInfo.InvariantCulture, $"<c:pt idx=\"{i}\"><c:v>{v.ToString("R", Inv)}</c:v></c:pt>");
        }
        var xml = $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <c:chartSpace xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
            <c:chart><c:autoTitleDeleted val="1"/><c:plotArea><c:layout/>
            <c:scatterChart><c:scatterStyle val="lineMarker"/><c:varyColors val="0"/>
            <c:ser><c:idx val="0"/><c:order val="0"/><c:tx><c:v>{SecurityElement.Escape(ch.SeriesLabel)}</c:v></c:tx>
            <c:spPr><a:ln w="19050"><a:solidFill><a:srgbClr val="2A78D6"/></a:solidFill></a:ln></c:spPr><c:marker><c:symbol val="none"/></c:marker>
            <c:xVal><c:numLit><c:formatCode>dd/mm hh:mm</c:formatCode><c:ptCount val="{ch.Points.Count}"/>{xs}</c:numLit></c:xVal>
            <c:yVal><c:numLit><c:formatCode>General</c:formatCode><c:ptCount val="{ch.Points.Count}"/>{ys}</c:numLit></c:yVal><c:smooth val="0"/></c:ser>
            <c:axId val="1001"/><c:axId val="1002"/></c:scatterChart>
            <c:valAx><c:axId val="1001"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="b"/><c:numFmt formatCode="dd/mm hh:mm" sourceLinked="0"/><c:majorTickMark val="out"/><c:minorTickMark val="none"/><c:tickLblPos val="low"/><c:crossAx val="1002"/><c:crosses val="autoZero"/><c:crossBetween val="midCat"/></c:valAx>
            <c:valAx><c:axId val="1002"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="l"/><c:majorGridlines><c:spPr><a:ln w="3175"><a:solidFill><a:srgbClr val="E8EBEE"/></a:solidFill></a:ln></c:spPr></c:majorGridlines>
            <c:title><c:tx><c:rich><a:bodyPr/><a:p><a:r><a:t>{SecurityElement.Escape(ch.Unit)}</a:t></a:r></a:p></c:rich></c:tx><c:overlay val="0"/></c:title>
            <c:numFmt formatCode="General" sourceLinked="0"/><c:majorTickMark val="out"/><c:minorTickMark val="none"/><c:tickLblPos val="nextTo"/><c:crossAx val="1001"/><c:crosses val="autoZero"/><c:crossBetween val="midCat"/></c:valAx>
            </c:plotArea><c:plotVisOnly val="1"/><c:dispBlanksAs val="gap"/></c:chart></c:chartSpace>
            """;
        using (var s = new MemoryStream(Encoding.UTF8.GetBytes(xml))) part.FeedData(s);
        const long cx = 5940000, cy = 2700000; // ~16,5 × 7,5 cm
        var drawing = new W.Drawing($"""
            <w:drawing xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main" xmlns:wp="http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
            <wp:inline distT="0" distB="0" distL="0" distR="0"><wp:extent cx="{cx}" cy="{cy}"/><wp:docPr id="{100 + no}" name="Bieu do {no}"/>
            <a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/chart"><c:chart r:id="rIdChart{no}"/></a:graphicData></a:graphic></wp:inline></w:drawing>
            """);
        return new W.Paragraph(new W.Run(drawing));
    }

    /// <summary>Số ngày kiểu Excel theo giờ địa phương của dự án.</summary>
    private static double Serial(DateTimeOffset t, TimeZoneInfo tz) => (TimeZoneInfo.ConvertTime(t, tz).DateTime - new DateTime(1899, 12, 30)).TotalDays;

    // ================================================================== EXCEL
    public static byte[] Xlsx(ReportDocument d)
    {
        var tz = Zone(d);
        using var ms = new MemoryStream();
        using (var doc = SpreadsheetDocument.Create(ms, SpreadsheetDocumentType.Workbook))
        {
            var wb = doc.AddWorkbookPart();
            wb.Workbook = new Workbook(new Sheets());
            var styles = wb.AddNewPart<WorkbookStylesPart>();
            styles.Stylesheet = new Stylesheet(
                new NumberingFormats(new NumberingFormat { NumberFormatId = 164, FormatCode = "dd/mm/yyyy hh:mm" }, new NumberingFormat { NumberFormatId = 165, FormatCode = "#,##0.000" }) { Count = 2 },
                new Fonts(new Font(), new Font(new Bold())) { Count = 2 },
                new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }), new Fill(new PatternFill { PatternType = PatternValues.Gray125 })) { Count = 2 },
                new Borders(new Border()) { Count = 1 },
                new CellFormats(new CellFormat(), new CellFormat { FontId = 1, ApplyFont = true },
                    new CellFormat { NumberFormatId = 164, ApplyNumberFormat = true }, new CellFormat { NumberFormatId = 165, ApplyNumberFormat = true }) { Count = 4 }); // số đo: 3 chữ số thập phân (25/11)
            uint sheetId = 0;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            SheetData Sheet(string name)
            {
                var clean = new string(name.Select(c => "[]:*?/\\".Contains(c) ? ' ' : c).ToArray()).Trim();
                if (clean.Length > 28) clean = clean[..28];
                var n = clean; var k = 2; while (!names.Add(n)) n = $"{clean[..Math.Min(clean.Length, 25)]} {k++}";
                var ws = wb.AddNewPart<WorksheetPart>();
                var data = new SheetData();
                ws.Worksheet = new Worksheet(data);
                wb.Workbook.Sheets!.Append(new Sheet { Id = wb.GetIdOfPart(ws), SheetId = ++sheetId, Name = n });
                return data;
            }
            // Thông tin + siêu dữ liệu nguồn
            var info = Sheet("Thông tin");
            Row(info, [Str("Mục", 1), Str("Nội dung", 1)]);
            foreach (var kv in d.Sections.Where(s => s.Id == ReportSections.General).SelectMany(s => s.Blocks).OfType<KeyValueBlock>().SelectMany(b => b.Rows)) Row(info, [Str(kv.Key), Str(kv.Value)]);
            Row(info, [Str("Thời điểm chốt (UTC)"), Date(d.Period.CutoffUtc.UtcDateTime)]);
            Row(info, [Str("Múi giờ hiển thị"), Str(d.Period.TimeZone)]);
            foreach (var w in d.Warnings) Row(info, [Str("Lưu ý"), Str(w)]);
            foreach (var s in d.Sections.Where(s => s.Id != ReportSections.General))
            {
                var tables = s.Blocks.OfType<TableBlock>().ToList();
                var paras = s.Blocks.OfType<ParagraphBlock>().ToList();
                var charts = s.Blocks.OfType<ChartBlock>().ToList();
                if (tables.Count == 0 && paras.Count == 0 && charts.Count == 0) continue;
                var sh = Sheet(s.Title);
                if (s.Status != SectionStatus.HasData) Row(sh, [Str(s.Status switch { SectionStatus.NoData => "Không có dữ liệu (đã kiểm tra)", SectionStatus.Unavailable => "Không truy cập được nguồn dữ liệu", _ => "Dữ liệu không đầy đủ" }, 1)]);
                foreach (var p in paras) Row(sh, [Str(p.Text)]);
                foreach (var t in tables)
                {
                    if (t.Title is { } tt) Row(sh, [Str(tt, 1)]);
                    Row(sh, t.Columns.Select(c => Str(c, 1)).ToArray());
                    foreach (var r in t.Rows) Row(sh, r.Select((v, i) => Val(v)).ToArray());
                    if (t.Note is { } nt) Row(sh, [Str(nt)]);
                    Row(sh, []);
                }
                if (charts.Count > 0) // dữ liệu vẽ biểu đồ dạng bảng dài – thời gian kiểu ngày, ngắt = ô trống
                {
                    Row(sh, [Str("Cảm biến", 1), Str("Thời điểm (giờ dự án)", 1), Str("Giá trị", 1), Str("Đơn vị", 1)]);
                    foreach (var ch in charts)
                        foreach (var p in ch.Points) Row(sh, [Str(ch.SeriesLabel), Date(TimeZoneInfo.ConvertTime(p.T, tz).DateTime), p.V is { } v ? Num(v) : Empty(), Str(ch.Unit)]);
                }
            }
            wb.Workbook.Save();
        }
        return ms.ToArray();
    }

    private static void Row(SheetData sh, Cell[] cells) => sh.Append(new Row(cells));
    /// <summary>Chuỗi luôn là inline string → Excel không bao giờ diễn giải thành công thức (=, +, -, @).</summary>
    private static Cell Str(string s, uint style = 0) => new(new InlineString(new Text(s) { Space = SpaceProcessingModeValues.Preserve })) { DataType = CellValues.InlineString, StyleIndex = style };
    private static Cell Num(double v) => new(new CellValue(v.ToString("R", Inv))) { DataType = CellValues.Number, StyleIndex = 3 };
    private static Cell Date(DateTime t) => new(new CellValue((t - new DateTime(1899, 12, 30)).TotalDays.ToString("R", Inv))) { DataType = CellValues.Number, StyleIndex = 2 };
    private static Cell Empty() => new();
    private static Cell Val(object? v) => v switch
    {
        null => Empty(),
        double x when double.IsFinite(x) => Num(x),
        long l => Num(l),
        int i => Num(i),
        string s when DateTime.TryParseExact(s, TimeFmt, Inv, DateTimeStyles.None, out var t) => Date(t),
        _ => Str(v.ToString() ?? ""),
    };
}
