using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using System.Text.Json.Serialization;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Reporting;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.BaoCao;
using DocumentFormat.OpenXml.Packaging;

namespace AitoGSM.Api.BaoCao;

/// <summary>Draft (GD-4, hồ sơ v3 – 3.3, 37): bản nháp – dấu «BẢN NHÁP» ở tiêu đề, bìa và mọi chân trang; tên tệp thêm _BAN-NHAP; nhật ký report.draft.</summary>
public sealed record ExportRequest(ReportRequest Request, string Format, string? FileName, bool? A3, bool? Toc, bool? PageNumbers, bool? Draft = null);

/// <summary>
/// Báo cáo (Reporting R01, quy trình 5 bước): mẫu → kỳ → nội dung → xem trước → xuất. Chỉ đọc, theo quyền xem dự án hiện hành (REP-GEN-003).
/// Không có Revision/Manifest/cổng phê duyệt riêng (REP-GEN-007); nhật ký thao tác theo hệ thống chung (REP-B5-009).
/// </summary>
public static class ReportEndpoints
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };

    public static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        // Chỉ liệt kê mẫu đã có bộ sinh tệp (REP-B1-002)
        g.MapGet("/reports/templates", () => Results.Ok(new[]
        {
            new
            {
                code = ReportBuilder.TemplateCode, title = ReportBuilder.TemplateTitle, formats = new[] { "PDF", "DOCX", "XLSX" },
                sections = ReportSections.Default.Select(s => new { id = s, title = ReportSections.Titles[s], required = s == ReportSections.General, @default = true })
                    .Concat(ReportSections.Optional.Select(s => new { id = s, title = ReportSections.Titles[s], required = false, @default = false })),
            },
        }));

        g.MapPost("/projects/{projectId:guid}/reports/preview", async (HttpContext http, Guid projectId, ReportRequest r, ReportBuilder builder, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            if (r is null) return ApiProblem.Of(http, 422, "RP-VALIDATION", "Thiếu nội dung báo cáo (mẫu, kỳ, phạm vi).");
            try { return Results.Json(await builder.BuildAsync(projectId, r with { Cutoff = null }, ct), Json); }
            catch (PeriodException e) { return ApiProblem.Of(http, 422, "RP-VALIDATION", e.Message); }
        });

        g.MapPost("/projects/{projectId:guid}/reports/export", async (HttpContext http, Guid projectId, ExportRequest x, ReportBuilder builder, AccessService audit,
            AitoGSM.Infrastructure.Persistence.AitoDbContext db, ILoggerFactory lf, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            if (x.Request is null) return ApiProblem.Of(http, 422, "RP-VALIDATION", "Thiếu nội dung báo cáo (mẫu, kỳ, phạm vi).");
            var fmt = (x.Format ?? "PDF").ToUpperInvariant();
            if (fmt is not ("PDF" or "DOCX" or "XLSX")) return ApiProblem.Of(http, 422, "RP-VALIDATION", "Định dạng phải là PDF, DOCX hoặc XLSX.");
            ReportDocument d;
            try { d = await builder.BuildAsync(projectId, x.Request, ct); } // cùng mốc chốt với bản xem trước (Request.Cutoff)
            catch (PeriodException e) { return ApiProblem.Of(http, 422, "RP-VALIDATION", e.Message); }
            var ext = fmt.ToLowerInvariant();
            var fallback = $"AitoGSM_{d.ProjectCode}_BaoCaoTongHop_{d.Period.StartLocal:yyyy-MM}";
            var name = ReportPeriod.SafeFileName(x.FileName, fallback, ext);
            if (x.Draft == true)
            {
                // GD-4 (3.3 – 37): bản nháp, trạng thái «Lập» – chưa phải bản phát hành; chỉ người có quyền mới phê duyệt (luồng phê duyệt: đợt sau)
                var by = await db.Accounts.AsNoTracking().Where(a => a.AccountId == scope.AccountId).Select(a => a.DisplayName).FirstOrDefaultAsync(ct) ?? scope.AccountId.ToString();
                d = d with { TemplateTitle = "BẢN NHÁP – " + d.TemplateTitle, Warnings = ["BẢN NHÁP – chưa phê duyệt, không dùng làm văn bản chính thức.", .. d.Warnings],
                    Promo = $"BẢN NHÁP · Lập: {by} · {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm} UTC" };
                name = Path.GetFileNameWithoutExtension(name) + "_BAN-NHAP." + ext;
            }
            byte[] bytes;
            try
            {
                bytes = fmt switch
                {
                    "PDF" => PdfReportRenderer.Render(d, x.A3 == true, x.Toc != false, x.PageNumbers != false),
                    "DOCX" => OfficeReportRenderer.Docx(d, x.A3 == true, x.Toc != false),
                    _ => OfficeReportRenderer.Xlsx(d),
                };
                Validate(fmt, bytes); // chỉ báo thành công khi tệp thật mở được (REP-B5-007)
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                lf.CreateLogger("BaoCao").LogError(e, "Tạo tệp báo cáo {Format} lỗi", fmt);
                return ApiProblem.Of(http, 500, "RP-GENERATION", "Tạo tệp báo cáo không thành công – thử lại.");
            }
            audit.Audit(scope.AccountId.ToString(), x.Draft == true ? "report.draft" : "report.export", "project", projectId, projectId,
                new { fmt, name, size = bytes.Length, period = d.Period.Label, cutoff = d.Period.CutoffUtc, sections = d.Sections.Select(s => s.Id) }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.File(bytes, fmt switch
            {
                "PDF" => "application/pdf",
                "DOCX" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                _ => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            }, name);
        });
        return app;
    }

    private static void Validate(string fmt, byte[] b)
    {
        if (b.Length < 100) throw new InvalidDataException("Tệp rỗng");
        using var ms = new MemoryStream(b);
        switch (fmt)
        {
            case "PDF":
                if (b[0] != '%' || b[1] != 'P' || b[2] != 'D' || b[3] != 'F') throw new InvalidDataException("Không phải PDF");
                break;
            case "DOCX": using (var d = WordprocessingDocument.Open(ms, false)) { _ = d.MainDocumentPart?.Document.Body ?? throw new InvalidDataException("DOCX thiếu nội dung"); } break;
            default: using (var x = SpreadsheetDocument.Open(ms, false)) { if (x.WorkbookPart?.Workbook.Sheets?.Any() != true) throw new InvalidDataException("XLSX không có trang"); } break;
        }
    }
}
