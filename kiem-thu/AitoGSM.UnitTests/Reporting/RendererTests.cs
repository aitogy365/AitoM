using AitoMonitoring.Domain.Reporting;
using AitoMonitoring.Infrastructure.BaoCao;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;

namespace AitoMonitoring.UnitTests.Reporting;

/// <summary>Reporting R01 – ba bộ xuất trên CÙNG một ReportDocument (dữ liệu THỬ, không phải số liệu dự án).</summary>
public sealed class RendererTests
{
    private static ReportDocument Doc()
    {
        var now = new DateTimeOffset(2026, 11, 24, 5, 0, 0, TimeSpan.Zero);
        var p = ReportPeriod.Resolve(PeriodTypes.Month, new(2026, 11, 1), null, "Asia/Ho_Chi_Minh", now);
        var t0 = p.StartUtc;
        var pts = Enumerable.Range(0, 200).Select(i => new ChartPoint(t0.AddHours(i), i is >= 80 and < 90 ? null : 4 + Math.Sin(i / 10.0))).ToList();
        return new ReportDocument(ReportBuilder.TemplateCode, ReportBuilder.TemplateTitle, "DEMO", "Dự án thử – Đập Nậm Pàng", "Khách hàng thử", p, now, now, "STANDARD",
        [
            new(ReportSections.General, "Thông tin chung", SectionStatus.HasData, [new KeyValueBlock([new("Dự án", "DEMO – Dự án thử"), new("Kỳ báo cáo", p.Label)])]),
            new(ReportSections.Summary, "Tổng hợp kết quả quan trắc", SectionStatus.Partial, [new TableBlock("DONG_DIEN (mA)", ["Điểm", "Cảm biến", "Số đo hợp lệ", "Đầu kỳ", "Cuối kỳ"],
                [["P1", "z8-1", 190L, 3.98, 4.01], ["(chưa gắn điểm)", "=HYPERLINK(\"x\")", 0L, null, null]], [2, 3, 4], "Ô trống = không có số liệu.")]),
            new(ReportSections.Charts, "Biểu đồ quan trắc", SectionStatus.HasData, [new ChartBlock("z8-1 – P1", "mA", "z8-1", pts, "Đường đứt = khoảng thiếu.")]),
            new(ReportSections.Comments, "Nhận xét và đánh giá", SectionStatus.HasData, [new ParagraphBlock("z8-1: biến đổi từ 3,98 đến 4,01 mA."), new ParagraphBlock("CẦN CHUYÊN GIA ĐÁNH GIÁ.", "expert")]),
            new(ReportSections.Alarms, "Cảnh báo và sự kiện", SectionStatus.NoData, [new ParagraphBlock("Chưa cấu hình ngưỡng.", "note")]),
        ], ["Kỳ chưa kết thúc; dữ liệu chốt đến 24/11/2026 12:00."]);
    }

    private static string Out(string name)
    {
        var dir = Path.Combine(Path.GetTempPath(), "aito-bao-cao-thu");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, name);
    }

    [Fact]
    public void Pdf_HopLe_CoMucLuc_SoTrang()
    {
        var b = PdfReportRenderer.Render(Doc(), a3: false, toc: true, pageNumbers: true);
        File.WriteAllBytes(Out("bao-cao.pdf"), b);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(b, 0, 4));
        using var pdf = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(b), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        Assert.True(pdf.PageCount >= 7); // bìa + mục lục + 5 mục
        Assert.True(PdfReportRenderer.Render(Doc(), a3: true, toc: false, pageNumbers: false).Length > 1000);
    }

    [Fact]
    public void Docx_DungLuocDo_CoBieuDoGoc()
    {
        var b = OfficeReportRenderer.Docx(Doc(), a3: false, toc: true);
        File.WriteAllBytes(Out("bao-cao.docx"), b);
        using var d = WordprocessingDocument.Open(new MemoryStream(b), false);
        var errors = new OpenXmlValidator().Validate(d).Select(e => $"{e.Path?.XPath}: {e.Description}").ToList();
        Assert.True(errors.Count == 0, string.Join("\n", errors.Take(10)));
        Assert.Single(d.MainDocumentPart!.ChartParts);
        Assert.Contains("Tổng hợp kết quả quan trắc", d.MainDocumentPart.Document.Body!.InnerText);
    }

    [Fact]
    public void Xlsx_DungLuocDo_SoLaSo_ThieuLaTrong_KhongCongThuc()
    {
        var b = OfficeReportRenderer.Xlsx(Doc());
        File.WriteAllBytes(Out("bao-cao.xlsx"), b);
        using var x = SpreadsheetDocument.Open(new MemoryStream(b), false);
        var errors = new OpenXmlValidator().Validate(x).Select(e => $"{e.Path?.XPath}: {e.Description}").ToList();
        Assert.True(errors.Count == 0, string.Join("\n", errors.Take(10)));
        var cells = x.WorkbookPart!.WorksheetParts.SelectMany(w => w.Worksheet.Descendants<DocumentFormat.OpenXml.Spreadsheet.Cell>()).ToList();
        Assert.DoesNotContain(cells, c => c.CellFormula is not null); // chuỗi "=HYPERLINK" chỉ là văn bản
        Assert.Contains(cells, c => c.DataType?.Value == DocumentFormat.OpenXml.Spreadsheet.CellValues.Number && c.CellValue?.Text == "3.98");
        Assert.Equal(5, x.WorkbookPart.Workbook.Sheets!.Count()); // Thông tin, Tổng hợp, Biểu đồ, Nhận xét, Cảnh báo
    }
}
