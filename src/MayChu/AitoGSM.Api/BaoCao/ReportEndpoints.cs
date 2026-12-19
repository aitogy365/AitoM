using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using System.Text.Json.Serialization;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Access;
using AitoGSM.Domain.Reporting;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.BaoCao;
using DocumentFormat.OpenXml.Packaging;

namespace AitoGSM.Api.BaoCao;

/// <summary>Draft (GD-4, hồ sơ v3 – 3.3, 37): bản nháp – dấu «BẢN NHÁP» ở tiêu đề, bìa và mọi chân trang; tên tệp thêm _BAN-NHAP; nhật ký report.draft.</summary>
public sealed record ExportRequest(ReportRequest Request, string Format, string? FileName, bool? A3, bool? Toc, bool? PageNumbers, bool? Draft = null);
/// <summary>GD-4 (3.3): bản nháp chờ duyệt (danh sách).</summary>
public sealed record ReportDraftDto(Guid DraftId, string Title, string PeriodLabel, string Format, string Status, Guid CreatedBy, string? CreatedByName, DateTimeOffset CreatedAt,
    Guid? ApprovedBy, string? ApprovedByName, DateTimeOffset? ApprovedAt, string? RejectReason, bool CanApprove);
public sealed record DraftReason(string? Reason);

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
                // GD-4 (3.3 – 37): bản nháp, trạng thái «Lập» – chưa phải bản phát hành
                var by = await NameOf(db, scope.AccountId, ct);
                (d, name) = MarkDraft(d, name, ext, by, DateTimeOffset.UtcNow);
            }
            byte[] bytes;
            try { bytes = Render(fmt, d, x); }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                lf.CreateLogger("BaoCao").LogError(e, "Tạo tệp báo cáo {Format} lỗi", fmt);
                return ApiProblem.Of(http, 500, "RP-GENERATION", "Tạo tệp báo cáo không thành công – thử lại.");
            }
            audit.Audit(scope.AccountId.ToString(), x.Draft == true ? "report.draft" : "report.export", "project", projectId, projectId,
                new { fmt, name, size = bytes.Length, period = d.Period.Label, cutoff = d.Period.CutoffUtc, sections = d.Sections.Select(s => s.Id) }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.File(bytes, Mime(fmt), name);
        });

        MapDraftApproval(g);
        return app;
    }

    private static string Mime(string fmt) => fmt switch
    {
        "PDF" => "application/pdf",
        "DOCX" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        _ => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
    };

    private static byte[] Render(string fmt, ReportDocument d, ExportRequest x)
    {
        var bytes = fmt switch
        {
            "PDF" => PdfReportRenderer.Render(d, x.A3 == true, x.Toc != false, x.PageNumbers != false),
            "DOCX" => OfficeReportRenderer.Docx(d, x.A3 == true, x.Toc != false),
            _ => OfficeReportRenderer.Xlsx(d),
        };
        Validate(fmt, bytes); // chỉ báo thành công khi tệp thật mở được (REP-B5-007)
        return bytes;
    }

    private static async Task<string> NameOf(AitoDbContext db, Guid id, CancellationToken ct) =>
        await db.Accounts.AsNoTracking().Where(a => a.AccountId == id).Select(a => a.DisplayName).FirstOrDefaultAsync(ct) ?? id.ToString();

    private static (ReportDocument, string) MarkDraft(ReportDocument d, string name, string ext, string by, DateTimeOffset at) =>
        (d with { TemplateTitle = d.L("BẢN NHÁP", "DRAFT") + " – " + d.TemplateTitle,
            Warnings = [d.L("BẢN NHÁP – chưa phê duyệt, không dùng làm văn bản chính thức.", "DRAFT – not approved, not an official document."), .. d.Warnings],
            Promo = $"{d.L("BẢN NHÁP", "DRAFT")} · {d.L("Lập", "Prepared by")}: {by} · {at:yyyy-MM-dd HH:mm} UTC" },
         Path.GetFileNameWithoutExtension(name) + "_BAN-NHAP." + ext);

    /// <summary>
    /// GD-4 (hồ sơ giao diện v3 – 3.3): «Gửi phê duyệt» bản nháp báo cáo. Lưu nguyên yêu cầu và CHỐT mốc số liệu lúc gửi → bản duyệt sinh lại đúng nội dung.
    /// Duyệt / trả lại: AITOGY; người duyệt khác người lập (<see cref="TwoPersonRule"/>). Tệp: chưa duyệt → dấu BẢN NHÁP; đã duyệt → ghi người lập, người duyệt, ngày duyệt.
    /// </summary>
    private static void MapDraftApproval(RouteGroupBuilder g)
    {
        g.MapPost("/projects/{projectId:guid}/reports/drafts", async (HttpContext http, Guid projectId, ExportRequest x, ReportBuilder builder, AccessService audit,
            AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            if (x.Request is null) return ApiProblem.Of(http, 422, "RP-VALIDATION", "Thiếu nội dung báo cáo (mẫu, kỳ, phạm vi).");
            var fmt = (x.Format ?? "PDF").ToUpperInvariant();
            if (fmt is not ("PDF" or "DOCX" or "XLSX")) return ApiProblem.Of(http, 422, "RP-VALIDATION", "Định dạng phải là PDF, DOCX hoặc XLSX.");
            var now = clock.GetUtcNow();
            var frozen = x with { Format = fmt, Draft = null, Request = x.Request with { Cutoff = x.Request.Cutoff ?? now } };
            ReportDocument d;
            try { d = await builder.BuildAsync(projectId, frozen.Request, ct); }
            catch (PeriodException e) { return ApiProblem.Of(http, 422, "RP-VALIDATION", e.Message); }
            var draft = new ReportDraft
            {
                DraftId = Guid.CreateVersion7(), ProjectId = projectId, Title = d.TemplateTitle, PeriodLabel = d.Period.Label, Format = fmt,
                RequestJson = JsonSerializer.Serialize(frozen, Json), Status = ApprovalFlow.Pending, CreatedBy = scope.AccountId, CreatedAt = now,
            };
            db.ReportDrafts.Add(draft);
            audit.Audit(scope.AccountId.ToString(), "report.submit", "report_draft", draft.DraftId, projectId, new { fmt, period = d.Period.Label, cutoff = frozen.Request.Cutoff }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/report-drafts/{draft.DraftId}", new { draft.DraftId });
        });

        g.MapGet("/projects/{projectId:guid}/reports/drafts", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            var admins = await db.Accounts.CountAsync(a => a.Role == Roles.AitogyAdmin && a.Status == "active", ct);
            var rows = await (from r in db.ReportDrafts.AsNoTracking()
                              join c in db.Accounts.AsNoTracking() on r.CreatedBy equals c.AccountId into cj
                              from c in cj.DefaultIfEmpty()
                              join a in db.Accounts.AsNoTracking() on r.ApprovedBy equals a.AccountId into aj
                              from a in aj.DefaultIfEmpty()
                              where r.ProjectId == projectId
                              orderby r.CreatedAt descending
                              select new { r, Creator = c == null ? null : c.DisplayName, Approver = a == null ? null : a.DisplayName }).Take(200).ToListAsync(ct);
            return Results.Ok(rows.Select(x => new ReportDraftDto(x.r.DraftId, x.r.Title, x.r.PeriodLabel, x.r.Format, x.r.Status, x.r.CreatedBy, x.Creator, x.r.CreatedAt,
                x.r.ApprovedBy, x.Approver, x.r.ApprovedAt, x.r.RejectReason,
                scope.IsAitogy && x.r.Status == ApprovalFlow.Pending && !TwoPersonRule.Blocks(x.r.CreatedBy.ToString(), scope.AccountId.ToString(), admins))));
        });

        g.MapPost("/report-drafts/{id:guid}/approve", async (HttpContext http, Guid id, AitoDbContext db, AccessService audit, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var r = await db.ReportDrafts.SingleOrDefaultAsync(x => x.DraftId == id, ct);
            if (scope is null || r is null || !scope.CanRead(r.ProjectId)) return ApiProblem.NotFound(http);
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            if (ApprovalFlow.Next(r.Status, ApprovalFlow.Approve) is not { } next) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chỉ duyệt được bản đang chờ duyệt.");
            var admins = await db.Accounts.CountAsync(a => a.Role == Roles.AitogyAdmin && a.Status == "active", ct);
            if (TwoPersonRule.Blocks(r.CreatedBy.ToString(), scope.AccountId.ToString(), admins))
                return ApiProblem.Of(http, 403, "SEPARATION_OF_DUTIES", "Người duyệt phải khác người lập.");
            r.Status = next; r.ApprovedBy = scope.AccountId; r.ApprovedAt = clock.GetUtcNow(); r.RejectReason = null;
            audit.Audit(scope.AccountId.ToString(), "report.approve", "report_draft", id, r.ProjectId, new { selfApproved = r.CreatedBy == scope.AccountId }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapPost("/report-drafts/{id:guid}/reject", async (HttpContext http, Guid id, DraftReason b, AitoDbContext db, AccessService audit, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var r = await db.ReportDrafts.SingleOrDefaultAsync(x => x.DraftId == id, ct);
            if (scope is null || r is null || !scope.CanRead(r.ProjectId)) return ApiProblem.NotFound(http);
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            if (string.IsNullOrWhiteSpace(b.Reason)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Trả lại cần lý do.");
            if (ApprovalFlow.Next(r.Status, ApprovalFlow.Reject) is not { } next) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chỉ trả lại được bản đang chờ duyệt.");
            r.Status = next; r.RejectReason = b.Reason.Trim()[..Math.Min(1000, b.Reason.Trim().Length)];
            audit.Audit(scope.AccountId.ToString(), "report.reject", "report_draft", id, r.ProjectId, new { reason = r.RejectReason }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapPost("/report-drafts/{id:guid}/resubmit", async (HttpContext http, Guid id, AitoDbContext db, AccessService audit, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var r = await db.ReportDrafts.SingleOrDefaultAsync(x => x.DraftId == id, ct);
            if (scope is null || r is null || !scope.CanRead(r.ProjectId)) return ApiProblem.NotFound(http);
            if (r.CreatedBy != scope.AccountId && !scope.IsAitogy) return ApiProblem.Forbidden(http);
            if (ApprovalFlow.Next(r.Status, ApprovalFlow.Submit) is not { } next) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chỉ gửi lại được bản bị trả lại.");
            r.Status = next;
            audit.Audit(scope.AccountId.ToString(), "report.resubmit", "report_draft", id, r.ProjectId, null, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapGet("/report-drafts/{id:guid}/file", async (HttpContext http, Guid id, AitoDbContext db, ReportBuilder builder, AccessService audit, ILoggerFactory lf, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var r = await db.ReportDrafts.AsNoTracking().SingleOrDefaultAsync(x => x.DraftId == id, ct);
            if (scope is null || r is null || !scope.CanRead(r.ProjectId)) return ApiProblem.NotFound(http);
            var x = JsonSerializer.Deserialize<ExportRequest>(r.RequestJson, Json)!;
            ReportDocument d;
            try { d = await builder.BuildAsync(r.ProjectId, x.Request, ct); }
            catch (PeriodException e) { return ApiProblem.Of(http, 422, "RP-VALIDATION", e.Message); }
            var ext = r.Format.ToLowerInvariant();
            var name = ReportPeriod.SafeFileName(x.FileName, $"AitoGSM_{d.ProjectCode}_BaoCaoTongHop_{d.Period.StartLocal:yyyy-MM}", ext);
            var by = await NameOf(db, r.CreatedBy, ct);
            if (r.Status == ApprovalFlow.Approved)
                d = d with { Promo = $"{d.L("ĐÃ PHÊ DUYỆT", "APPROVED")} · {d.L("Lập", "Prepared by")}: {by} · {d.L("Duyệt", "Approved by")}: {await NameOf(db, r.ApprovedBy!.Value, ct)} · {r.ApprovedAt:yyyy-MM-dd HH:mm} UTC" };
            else (d, name) = MarkDraft(d, name, ext, by, r.CreatedAt);
            byte[] bytes;
            try { bytes = Render(r.Format, d, x); }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                lf.CreateLogger("BaoCao").LogError(e, "Tạo tệp báo cáo {Format} lỗi", r.Format);
                return ApiProblem.Of(http, 500, "RP-GENERATION", "Tạo tệp báo cáo không thành công – thử lại.");
            }
            audit.Audit(scope.AccountId.ToString(), r.Status == ApprovalFlow.Approved ? "report.export" : "report.draft", "report_draft", id, r.ProjectId,
                new { fmt = r.Format, name, status = r.Status }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.File(bytes, Mime(r.Format), name);
        });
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
