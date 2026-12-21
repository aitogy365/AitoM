using System.Globalization;
using System.Security;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using W = DocumentFormat.OpenXml.Wordprocessing;
using RS = AitoGSM.Infrastructure.BaoCao.ReportStyle;

namespace AitoGSM.Infrastructure.BaoCao;

/// <summary>
/// Xuất Word (.docx) và Excel (.xlsx) từ CÙNG ReportDocument (REP-B5-003/004).
/// Word: tiêu đề cấp, bảng thật, biểu đồ Office gốc (sửa được) – không chụp ảnh trang. Excel: trang Thông tin/Tổng hợp/Cảnh báo/Dữ liệu,
/// số là kiểu số, thời gian là kiểu ngày, ô thiếu để trống (khác 0), chuỗi nguồn không bao giờ thành công thức (REP-NF-002).
/// Trình bày theo ReportStyle (chuẩn báo cáo AitoGrout – QĐ 27/11/2026): Roboto Condensed / Roboto Mono NHÚNG trong .docx, cỡ 18/12/11/9 pt,
/// đầu bảng navy chữ trắng + dòng xen kẽ, lề A4 1,8/2,0/1,8 cm, đầu/chân trang có số trang, khối ký cuối.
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
            body.Append(Para(d.TemplateTitle, "Title"));
            body.Append(Para($"{d.ProjectCode} – {d.ProjectName}", "Subtitle"));
            if (d.CustomerName is { } cn) body.Append(Para(cn));
            body.Append(Para(d.Tool ? $"{d.L("Kết quả tính toán · lập lúc", "Calculation results · generated")} {ReportBuilder.Fmt(d.GeneratedAt, Zone(d))} ({d.Period.TimeZone}) · AitoGSM Tools"
                : $"{d.Period.Label} · {d.L("Dữ liệu chốt đến", "Data frozen at")} {ReportBuilder.Fmt(d.Period.CutoffUtc, Zone(d))} ({d.Period.TimeZone})"));
            if (d.Promo is { } promo) body.Append(Para(promo, null, bold: true));
            foreach (var w in d.Warnings) body.Append(Para(w, null, italic: true));
            if (toc) body.Append(TocField(d.En));
            var n = 0; var chartNo = 0;
            foreach (var s in d.Sections)
            {
                n++;
                body.Append(Para($"{n}. {s.Title}", "Heading1"));
                if (s.Status is SectionStatus.NoData or SectionStatus.Unavailable or SectionStatus.Partial)
                    body.Append(Para(s.Status switch { SectionStatus.NoData => d.L("Không có dữ liệu (đã kiểm tra).", "No data (checked)."), SectionStatus.Unavailable => d.L("Không truy cập được nguồn dữ liệu.", "Data source not accessible."), _ => d.L("Dữ liệu không đầy đủ.", "Incomplete data.") }, null, italic: true));
                foreach (var b in s.Blocks)
                    switch (b)
                    {
                        case ParagraphBlock p: body.Append(Para(p.Kind == "expert" ? "▲ " + p.Text : p.Text, null, bold: p.Kind == "expert", italic: p.Kind == "note")); break;
                        case KeyValueBlock kv: body.Append(Table([d.L("Mục", "Item"), d.L("Nội dung", "Value")], kv.Rows.Select(r => new object?[] { r.Key, r.Value }).ToList(), [])); break;
                        case TableBlock t:
                            if (t.Title is { } tt) body.Append(Para(tt, "Heading2"));
                            body.Append(Table(t.Columns, t.Rows, t.Numeric, t.Fill));
                            if (t.Note is { } nt) body.Append(Para(nt, null, italic: true, size: 16));
                            break;
                        case PolarBlock pb:
                            body.Append(Para(pb.Title, "Heading2"));
                            body.Append(Para(d.L("Đồ thị cực có trong bản PDF; số liệu xem bảng kèm theo.", "The polar chart is in the PDF version; see the accompanying table for the data."), null, italic: true, size: 16));
                            break;
                        case ChartBlock ch:
                            body.Append(Para($"{ch.Title} ({ch.Unit})", "Heading2"));
                            body.Append(Chart(main, ch, ++chartNo, Zone(d)));
                            if (ch.Note is { } cnote) body.Append(Para(cnote, null, italic: true, size: 16));
                            break;
                    }
            }
            body.Append(SignTable(a3, RS.RolesFor(d), d.En));
            var (hid, fid) = HeaderFooter(main, d);
            body.Append(new W.SectionProperties(
                new W.HeaderReference { Type = W.HeaderFooterValues.Default, Id = hid },
                new W.FooterReference { Type = W.HeaderFooterValues.Default, Id = fid },
                new W.PageSize { Width = a3 ? 16838U : 11906U, Height = a3 ? 23811U : 16838U },
                new W.PageMargin { Top = RS.Twip(RS.MarginTopCm), Bottom = RS.Twip(RS.MarginBottomCm), Left = (uint)RS.Twip(RS.MarginLrCm), Right = (uint)RS.Twip(RS.MarginLrCm),
                    Header = (uint)RS.Twip(1.0), Footer = (uint)RS.Twip(0.8) }));
            var settings = main.AddNewPart<DocumentSettingsPart>();
            settings.Settings = new W.Settings(new W.EmbedTrueTypeFonts(), new W.UpdateFieldsOnOpen { Val = toc });
            EmbedFonts(main);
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
            new W.StyleRunProperties(new W.RunFonts { Ascii = RS.FamilyText, HighAnsi = RS.FamilyText, ComplexScript = RS.FamilyText, EastAsia = RS.FamilyText },
                new W.Color { Val = RS.Ink }, new W.FontSize { Val = ((int)(RS.Body * 2)).ToString(Inv) })) { Type = W.StyleValues.Paragraph, StyleId = "Normal", Default = true };
        var h1 = S("Heading1", "heading 1", (int)RS.Title, true, RS.Ink, 360); h1.StyleParagraphProperties!.Append(new W.OutlineLevel { Val = 0 });
        var h2 = S("Heading2", "heading 2", (int)RS.Heading, true, RS.Ink, 200); h2.StyleParagraphProperties!.Append(new W.OutlineLevel { Val = 1 });
        sp.Styles = new W.Styles(normal, S("Title", "Title", (int)RS.Title + 4, true, RS.Navy, 1800), S("Subtitle", "Subtitle", (int)RS.Title - 2, true, RS.Ink, 120), h1, h2);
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

    private static W.Paragraph TocField(bool en) => new(
        new W.Run(new W.FieldChar { FieldCharType = W.FieldCharValues.Begin }),
        new W.Run(new W.FieldCode(" TOC \\o \"1-2\" \\h \\z \\u ") { Space = SpaceProcessingModeValues.Preserve }),
        new W.Run(new W.FieldChar { FieldCharType = W.FieldCharValues.Separate }),
        new W.Run(new W.Text(en ? "Table of contents – choose Update Field (F9) if it is not shown." : "Mục lục – chọn Cập nhật trường (F9) nếu chưa hiển thị.")),
        new W.Run(new W.FieldChar { FieldCharType = W.FieldCharValues.End }));

    private static string Cell(object? v) => v switch { null => "", double x => ReportBuilder.N(x), long l => l.ToString("#,##0", ReportBuilder.Num), int i => i.ToString(Inv), _ => v.ToString() ?? "" };

    private static W.RunFonts Fonts(bool mono) => mono
        ? new W.RunFonts { Ascii = RS.FamilyMono, HighAnsi = RS.FamilyMono, ComplexScript = RS.FamilyMono, EastAsia = RS.FamilyMono }
        : new W.RunFonts { Ascii = RS.FamilyText, HighAnsi = RS.FamilyText, ComplexScript = RS.FamilyText, EastAsia = RS.FamilyText };

    /// <summary>Bảng kiểu AitoGrout: đầu navy chữ trắng đậm (lặp mỗi trang), dòng xen kẽ, lưới mảnh; ô số Roboto Mono phải, mã/thời gian Roboto Mono giữa, chữ trái.</summary>
    private static W.Table Table(List<string> cols, List<object?[]> rows, List<int> numeric, List<string?[]>? fill = null)
    {
        var border = new W.TableBorders(
            new W.TopBorder { Val = W.BorderValues.Single, Size = 4, Color = RS.Grid }, new W.LeftBorder { Val = W.BorderValues.Single, Size = 4, Color = RS.Grid },
            new W.BottomBorder { Val = W.BorderValues.Single, Size = 4, Color = RS.Grid }, new W.RightBorder { Val = W.BorderValues.Single, Size = 4, Color = RS.Grid },
            new W.InsideHorizontalBorder { Val = W.BorderValues.Single, Size = 4, Color = RS.Grid }, new W.InsideVerticalBorder { Val = W.BorderValues.Single, Size = 4, Color = RS.Grid });
        var t = new W.Table(new W.TableProperties(new W.TableWidth { Type = W.TableWidthUnitValues.Pct, Width = "5000" }, border));
        var size = ((int)(RS.Table * 2)).ToString(Inv);
        W.TableCell C(string s, bool head, bool num, bool alt, string? bg = null)
        {
            var mono = !head && (num || RS.IsIdLike(s));
            var just = head ? W.JustificationValues.Center : num ? W.JustificationValues.Right : mono ? W.JustificationValues.Center : W.JustificationValues.Left;
            return new W.TableCell(
                new W.TableCellProperties(NonNull(head ? new W.Shading { Val = W.ShadingPatternValues.Clear, Fill = RS.Navy } : bg is { Length: 6 } ? new W.Shading { Val = W.ShadingPatternValues.Clear, Fill = bg } : alt ? new W.Shading { Val = W.ShadingPatternValues.Clear, Fill = RS.Alt } : null,
                    new W.TableCellVerticalAlignment { Val = W.TableVerticalAlignmentValues.Center })),
                new W.Paragraph(new W.ParagraphProperties(new W.SpacingBetweenLines { Before = "20", After = "20" }, new W.Justification { Val = just }),
                    new W.Run(new W.RunProperties(NonNull(Fonts(mono), head ? new W.Bold() : null, new W.Color { Val = head ? RS.HeadText : RS.Ink }, new W.FontSize { Val = size })),
                        new W.Text(s) { Space = SpaceProcessingModeValues.Preserve })));
        }
        t.Append(new W.TableGrid(cols.Select(_ => new W.GridColumn { Width = (9638 / Math.Max(1, cols.Count)).ToString(Inv) })));
        var head = new W.TableRow(new W.TableRowProperties(new W.TableHeader(), new W.CantSplit()));
        head.Append(cols.Select((c, i) => C(c, true, numeric.Contains(i), false)));
        t.Append(head);
        var ri = 0;
        foreach (var r in rows)
        {
            var alt = ri++ % 2 == 1;
            var tr = new W.TableRow(new W.TableRowProperties(new W.CantSplit()));
            var fr = fill is not null && ri - 1 < fill.Count ? fill[ri - 1] : null;
            tr.Append(r.Select((v, i) => C(Cell(v), false, numeric.Contains(i), alt, fr is not null && i < fr.Length ? fr[i] : null)));
            t.Append(tr);
        }
        return t;
    }

    /// <summary>Khối ký: mỗi bên vai trò (đậm) / "Họ tên và chữ ký" / chừa 1,5 cm; không viền, không tách trang.</summary>
    private static W.Table SignTable(bool a3, string[] roles, bool en = false)
    {
        var none = new W.TableBorders(new W.TopBorder { Val = W.BorderValues.Nil }, new W.LeftBorder { Val = W.BorderValues.Nil }, new W.BottomBorder { Val = W.BorderValues.Nil },
            new W.RightBorder { Val = W.BorderValues.Nil }, new W.InsideHorizontalBorder { Val = W.BorderValues.Nil }, new W.InsideVerticalBorder { Val = W.BorderValues.Nil });
        var t = new W.Table(new W.TableProperties(new W.TableWidth { Type = W.TableWidthUnitValues.Pct, Width = "5000" }, none));
        var colW = (a3 ? 14000 : 9638) / roles.Length;
        t.Append(new W.TableGrid(roles.Select(_ => new W.GridColumn { Width = colW.ToString(Inv) })));
        W.TableRow Row(Func<string, string> text, bool bold, int? heightTwip = null)
        {
            var tr = new W.TableRow(new W.TableRowProperties(NonNull(new W.CantSplit(), heightTwip is { } h ? new W.TableRowHeight { Val = (uint)h, HeightType = W.HeightRuleValues.AtLeast } : null)));
            foreach (var role in roles)
                tr.Append(new W.TableCell(new W.Paragraph(
                    new W.ParagraphProperties(new W.KeepNext(), new W.SpacingBetweenLines { Before = "0", After = "0" }, new W.Justification { Val = W.JustificationValues.Center }),
                    new W.Run(new W.RunProperties(NonNull(bold ? new W.Bold() : null)), new W.Text(text(role)) { Space = SpaceProcessingModeValues.Preserve }))));
            return tr;
        }
        t.Append(Row(r => r, true), Row(_ => RS.SignLineFor(en), false), Row(_ => "", false, RS.Twip(RS.SignSpaceCm)));
        return t;
    }

    /// <summary>Đầu trang: dự án (trái, đậm) · mã báo cáo + kỳ (phải, Roboto Mono). Chân trang: AitoGSM • lúc lập | Trang i / n.</summary>
    private static (string Header, string Footer) HeaderFooter(MainDocumentPart main, ReportDocument d)
    {
        var right = RS.Twip(21.0 - 2 * RS.MarginLrCm);
        W.Paragraph Line() => new(new W.ParagraphProperties(new W.Tabs(new W.TabStop { Val = W.TabStopValues.Right, Position = right }), new W.SpacingBetweenLines { After = "0" }));
        W.Run R(string text, bool mono = false, bool bold = false, string? color = null, double size = RS.Header) => new(
            new W.RunProperties(NonNull(Fonts(mono), bold ? new W.Bold() : null, new W.Color { Val = color ?? RS.Muted }, new W.FontSize { Val = ((int)(size * 2)).ToString(Inv) })),
            new W.Text(text) { Space = SpaceProcessingModeValues.Preserve });
        W.Run Tab() => new(new W.TabChar());
        var hp = main.AddNewPart<HeaderPart>();
        var hl = Line();
        hl.Append(R(d.Tool ? $"AitoGSM Tools  /  {d.ProjectName}" : $"AitoGSM  /  {d.ProjectCode} — {d.ProjectName}", bold: true, color: RS.Ink), Tab(),
            R(d.Tool ? d.Template : $"{d.Template} · {d.Period.Label}", mono: true));
        hp.Header = new W.Header(hl);
        var fp = main.AddNewPart<FooterPart>();
        var fl = Line();
        var footText = d.Tool ? $"AitoGSM Tools • {d.L("lập", "generated")} {ReportBuilder.Fmt(d.GeneratedAt, Zone(d))}  |  {d.Promo ?? d.L("Kết quả phụ thuộc số liệu người dùng nhập", "Results depend on user-supplied data")}"
            : $"AitoGSM • {d.L("lập", "generated")} {ReportBuilder.Fmt(d.GeneratedAt, Zone(d))}  |  {d.L("Dữ liệu vận hành", "Operational data")}";
        fl.Append(R(footText, size: RS.Footer), Tab(), R(d.L("Trang ", "Page "), size: RS.Footer),
            new W.SimpleField(R("1", size: RS.Footer)) { Instruction = " PAGE " }, R(" / ", size: RS.Footer), new W.SimpleField(R("1", size: RS.Footer)) { Instruction = " NUMPAGES " });
        fp.Footer = new W.Footer(fl);
        return (main.GetIdOfPart(hp), main.GetIdOfPart(fp));
    }

    /// <summary>
    /// Nhúng 4 phông TrueType vào .docx (ECMA-376 phông mã hóa – như AitoGrout _embed_docx_fonts): Word hiển thị đúng Roboto trên máy chưa cài.
    /// Mã hóa: 32 byte đầu tệp XOR với khóa = 16 byte của GUID đọc ngược.
    /// </summary>
    private static void EmbedFonts(MainDocumentPart main)
    {
        var ft = main.AddNewPart<FontTablePart>();
        var fonts = new W.Fonts();
        foreach (var (fam, reg, bold) in new[] { (RS.FamilyText, "RobotoCondensed-Regular", "RobotoCondensed-Bold"), (RS.FamilyMono, "RobotoMono-Regular", "RobotoMono-Bold") })
        {
            var f = new W.Font(new W.FontCharSet { Val = "00" }, new W.FontFamily { Val = W.FontFamilyValues.Swiss }, new W.Pitch { Val = W.FontPitchValues.Variable }) { Name = fam };
            foreach (var (face, isBold) in new[] { (reg, false), (bold, true) })
            {
                var guid = Guid.NewGuid();
                var key = Convert.FromHexString(guid.ToString("N")).Reverse().ToArray();
                var data = EmbeddedFontResolver.Bytes(face);
                for (var i = 0; i < 32; i++) data[i] ^= key[i % 16];
                var part = ft.AddFontPart(FontPartType.FontOdttf);
                using (var ms = new MemoryStream(data)) part.FeedData(ms);
                var id = ft.GetIdOfPart(part);
                var k = "{" + guid.ToString("D").ToUpperInvariant() + "}";
                f.Append(isBold ? new W.EmbedBoldFont { Id = id, FontKey = k } : new W.EmbedRegularFont { Id = id, FontKey = k });
            }
            fonts.Append(f);
        }
        ft.Fonts = fonts;
    }

    /// <summary>Biểu đồ Office gốc (scatter có đường, trục thời gian) – dữ liệu literal, khoảng thiếu để trống (dispBlanksAs=gap).</summary>
    private static W.Paragraph Chart(MainDocumentPart main, ChartBlock ch, int no, TimeZoneInfo tz)
    {
        var part = main.AddNewPart<ChartPart>($"rIdChart{no}");
        // mọi chuỗi (chính + thêm) – mỗi chuỗi một <c:ser> với màu bảng AitoGrout; chuỗi dự báo nét đứt
        var series = new List<(string Label, List<ChartPoint> Pts, string Color, bool Dashed)> { (ch.SeriesLabel, ch.Points, RS.ChartSeries, false) };
        for (var k = 0; k < ch.Extra.Count; k++) series.Add((ch.Extra[k].Label, ch.Extra[k].Points, RS.ChartExtra[k % RS.ChartExtra.Length], ch.Extra[k].Dashed));
        var sers = new StringBuilder();
        for (var k = 0; k < series.Count; k++)
        {
            var (label, pts, color, dashed) = series[k];
            var xs = new StringBuilder(); var ys = new StringBuilder();
            for (var i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                xs.Append(CultureInfo.InvariantCulture, $"<c:pt idx=\"{i}\"><c:v>{(ch.NumericX ? p.X : Serial(p.T, tz)).ToString("R", Inv)}</c:v></c:pt>");
                if (p.V is { } v) ys.Append(CultureInfo.InvariantCulture, $"<c:pt idx=\"{i}\"><c:v>{v.ToString("R", Inv)}</c:v></c:pt>");
            }
            var look = k == 0 && ch.Markers
                ? $"<c:spPr><a:ln w=\"19050\"><a:noFill/></a:ln></c:spPr><c:marker><c:symbol val=\"circle\"/><c:size val=\"4\"/><c:spPr><a:solidFill><a:srgbClr val=\"{color}\"/></a:solidFill></c:spPr></c:marker>"
                : $"<c:spPr><a:ln w=\"19050\"><a:solidFill><a:srgbClr val=\"{color}\"/></a:solidFill>{(dashed ? "<a:prstDash val=\"dash\"/>" : "")}</a:ln></c:spPr><c:marker><c:symbol val=\"none\"/></c:marker>";
            var xfmt = ch.NumericX ? "General" : "dd/mm/yy";
            sers.Append(CultureInfo.InvariantCulture, $"<c:ser><c:idx val=\"{k}\"/><c:order val=\"{k}\"/><c:tx><c:v>{SecurityElement.Escape(label)}</c:v></c:tx>{look}"
                + $"<c:xVal><c:numLit><c:formatCode>{xfmt}</c:formatCode><c:ptCount val=\"{pts.Count}\"/>{xs}</c:numLit></c:xVal>"
                + $"<c:yVal><c:numLit><c:formatCode>General</c:formatCode><c:ptCount val=\"{pts.Count}\"/>{ys}</c:numLit></c:yVal><c:smooth val=\"0\"/></c:ser>");
        }
        var xml = $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <c:chartSpace xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
            <c:chart><c:autoTitleDeleted val="1"/><c:plotArea><c:layout/>
            <c:scatterChart><c:scatterStyle val="lineMarker"/><c:varyColors val="0"/>
            {sers}
            <c:axId val="1001"/><c:axId val="1002"/></c:scatterChart>
            <c:valAx><c:axId val="1001"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="b"/><c:numFmt formatCode="{(ch.NumericX ? "General" : "dd/mm hh:mm")}" sourceLinked="0"/><c:majorTickMark val="out"/><c:minorTickMark val="none"/><c:tickLblPos val="low"/><c:crossAx val="1002"/><c:crosses val="autoZero"/><c:crossBetween val="midCat"/></c:valAx>
            <c:valAx><c:axId val="1002"/><c:scaling><c:orientation val="minMax"/></c:scaling><c:delete val="0"/><c:axPos val="l"/><c:majorGridlines><c:spPr><a:ln w="3175"><a:solidFill><a:srgbClr val="{RS.ChartGrid}"/></a:solidFill></a:ln></c:spPr></c:majorGridlines><c:minorGridlines><c:spPr><a:ln w="3175"><a:solidFill><a:srgbClr val="{RS.ChartMinor}"/></a:solidFill></a:ln></c:spPr></c:minorGridlines>
            <c:title><c:tx><c:rich><a:bodyPr rot="-5400000" vert="horz"/><a:p><a:r><a:rPr b="1"><a:latin typeface="{RS.FamilyText}"/></a:rPr><a:t>{SecurityElement.Escape($"{ch.YName ?? ch.SeriesLabel} ({ch.Unit})")}</a:t></a:r></a:p></c:rich></c:tx><c:overlay val="0"/></c:title>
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
                // Phông/màu theo ReportStyle (chuẩn AitoGrout 27/11/2026): chữ Roboto Condensed 11, tiêu đề navy chữ trắng đậm, số + thời gian Roboto Mono
                new Fonts(new Font(new FontSize { Val = RS.Body }, new FontName { Val = RS.FamilyText }),
                    new Font(new Bold(), new FontSize { Val = RS.Body }, new Color { Rgb = "FF" + RS.HeadText }, new FontName { Val = RS.FamilyText }),
                    new Font(new FontSize { Val = RS.Body - 1 }, new FontName { Val = RS.FamilyMono })) { Count = 3 },
                new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }), new Fill(new PatternFill { PatternType = PatternValues.Gray125 }),
                    new Fill(new PatternFill(new ForegroundColor { Rgb = "FF" + RS.Navy }) { PatternType = PatternValues.Solid })) { Count = 3 },
                new Borders(new Border()) { Count = 1 },
                new CellFormats(new CellFormat(), new CellFormat { FontId = 1, FillId = 2, ApplyFont = true, ApplyFill = true },
                    new CellFormat { NumberFormatId = 164, FontId = 2, ApplyNumberFormat = true, ApplyFont = true },
                    new CellFormat { NumberFormatId = 165, FontId = 2, ApplyNumberFormat = true, ApplyFont = true }) { Count = 4 }); // số đo: 3 chữ số thập phân (25/11)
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
            var info = Sheet(d.L("Thông tin", "Info"));
            Row(info, [Str(d.L("Mục", "Item"), 1), Str(d.L("Nội dung", "Value"), 1)]);
            foreach (var kv in d.Sections.Where(s => s.Id == ReportSections.General).SelectMany(s => s.Blocks).OfType<KeyValueBlock>().SelectMany(b => b.Rows)) Row(info, [Str(kv.Key), Str(kv.Value)]);
            Row(info, [Str(d.L("Thời điểm chốt (UTC)", "Cut-off (UTC)")), Date(d.Period.CutoffUtc.UtcDateTime)]);
            Row(info, [Str(d.L("Múi giờ hiển thị", "Display time zone")), Str(d.Period.TimeZone)]);
            foreach (var w in d.Warnings) Row(info, [Str(d.L("Lưu ý", "Note")), Str(w)]);
            foreach (var s in d.Sections.Where(s => s.Id != ReportSections.General))
            {
                var tables = s.Blocks.OfType<TableBlock>().ToList();
                var paras = s.Blocks.OfType<ParagraphBlock>().ToList();
                var charts = s.Blocks.OfType<ChartBlock>().ToList();
                if (tables.Count == 0 && paras.Count == 0 && charts.Count == 0) continue;
                var sh = Sheet(s.Title);
                if (s.Status != SectionStatus.HasData) Row(sh, [Str(s.Status switch { SectionStatus.NoData => d.L("Không có dữ liệu (đã kiểm tra)", "No data (checked)"), SectionStatus.Unavailable => d.L("Không truy cập được nguồn dữ liệu", "Data source not accessible"), _ => d.L("Dữ liệu không đầy đủ", "Incomplete data") }, 1)]);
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
                    Row(sh, [Str(d.L("Cảm biến", "Sensor"), 1), Str(d.L("Thời điểm (giờ dự án)", "Time (project zone)"), 1), Str(d.L("Giá trị", "Value"), 1), Str(d.L("Đơn vị", "Unit"), 1)]);
                    foreach (var ch in charts)
                    {
                        Cell Xc(ChartPoint p) => ch.NumericX ? Num(p.X) : Date(TimeZoneInfo.ConvertTime(p.T, tz).DateTime);
                        foreach (var p in ch.Points) Row(sh, [Str(ch.SeriesLabel), Xc(p), p.V is { } v ? Num(v) : Empty(), Str(ch.Unit)]);
                        foreach (var e in ch.Extra)
                            foreach (var p in e.Points) Row(sh, [Str(e.Label), Xc(p), p.V is { } v ? Num(v) : Empty(), Str(ch.Unit)]);
                    }
                }
            }
            wb.Workbook.Save();
        }
        return ms.ToArray();
    }

    /// <summary>
    /// GD-5 (hồ sơ giao diện v3 – 3.2, 38): sổ Excel số liệu – MỖI CẢM BIẾN MỘT TRANG. Dòng đầu là thông tin (phạm vi, múi giờ, hệ số…),
    /// rồi tiêu đề cột và các dòng. Giá trị: double → số, DateTime (đã đổi sang giờ của tệp) → ngày giờ, còn lại → chuỗi.
    /// </summary>
    public static byte[] DataWorkbook(IReadOnlyList<(string Name, IReadOnlyList<string> Info, IReadOnlyList<string> Header, IEnumerable<object?[]> Rows)> sheets)
    {
        using var ms = new MemoryStream();
        using (var doc = SpreadsheetDocument.Create(ms, SpreadsheetDocumentType.Workbook))
        {
            var wb = doc.AddWorkbookPart();
            wb.Workbook = new Workbook(new Sheets());
            var styles = wb.AddNewPart<WorkbookStylesPart>();
            styles.Stylesheet = DataStylesheet();
            uint sheetId = 0;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, info, header, rows) in sheets)
            {
                var n = DataSheetName(name, names);
                var ws = wb.AddNewPart<WorksheetPart>();
                var data = new SheetData();
                ws.Worksheet = new Worksheet(data);
                wb.Workbook.Sheets!.Append(new Sheet { Id = wb.GetIdOfPart(ws), SheetId = ++sheetId, Name = n });
                foreach (var line in info) Row(data, [Str(line)]);
                Row(data, header.Select(h => Str(h, 1)).ToArray());
                foreach (var r in rows) Row(data, r.Select(DataCell).ToArray());
            }
            wb.Workbook.Save();
        }
        return ms.ToArray();
    }

    /// <summary>Kiểu ô sổ Xuất dữ liệu – dùng chung cho bản dựng trong bộ nhớ và bản ghi luồng (<see cref="DataWorkbookWriter"/>, QM-12).</summary>
    internal static Stylesheet DataStylesheet() => new(
        new NumberingFormats(new NumberingFormat { NumberFormatId = 164, FormatCode = "dd/mm/yyyy hh:mm:ss" }, new NumberingFormat { NumberFormatId = 165, FormatCode = "General" }) { Count = 2 },
        new Fonts(new Font(new FontSize { Val = RS.Body }, new FontName { Val = RS.FamilyText }),
            new Font(new Bold(), new FontSize { Val = RS.Body }, new Color { Rgb = "FF" + RS.HeadText }, new FontName { Val = RS.FamilyText }),
            new Font(new FontSize { Val = RS.Body - 1 }, new FontName { Val = RS.FamilyMono })) { Count = 3 },
        new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }), new Fill(new PatternFill { PatternType = PatternValues.Gray125 }),
            new Fill(new PatternFill(new ForegroundColor { Rgb = "FF" + RS.Navy }) { PatternType = PatternValues.Solid })) { Count = 3 },
        new Borders(new Border()) { Count = 1 },
        new CellFormats(new CellFormat(), new CellFormat { FontId = 1, FillId = 2, ApplyFont = true, ApplyFill = true },
            new CellFormat { NumberFormatId = 164, FontId = 2, ApplyNumberFormat = true, ApplyFont = true },
            new CellFormat { NumberFormatId = 165, FontId = 2, ApplyNumberFormat = true, ApplyFont = true }) { Count = 4 }); // số đo giữ nguyên giá trị gốc (không làm tròn)

    /// <summary>Tên trang hợp lệ (bỏ ký tự cấm, ≤ 28 ký tự, không trùng – trùng thì thêm « 2», « 3»…).</summary>
    internal static string DataSheetName(string name, HashSet<string> names)
    {
        var clean = new string(name.Select(c => "[]:*?/\\".Contains(c) ? ' ' : c).ToArray()).Trim();
        if (clean.Length > 28) clean = clean[..28];
        if (clean.Length == 0) clean = "Sheet";
        var n = clean; var k = 2; while (!names.Add(n)) n = $"{clean[..Math.Min(clean.Length, 25)]} {k++}";
        return n;
    }

    internal static Cell DataStr(string s, uint style = 0) => Str(s, style);
    internal static Cell DataCell(object? v) => v switch { double d => Num(d), DateTime t => Date(t), null => Empty(), _ => Str(v.ToString() ?? "") };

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
