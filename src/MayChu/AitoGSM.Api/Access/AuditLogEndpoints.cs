using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.Access;

/// <summary>
/// C1 (R04, phần 1 – màn hình nhật ký) và A1 (R04, mục 3 – mã commit đang chạy), 16/12/2026.
/// Nhật ký thao tác đã được ghi từ trước (AccessService.Audit → bảng audit_event) nhưng chưa có chỗ xem.
/// Chỉ quản trị AITOGY xem được; chỉ đọc – không có thao tác sửa/xóa nhật ký.
/// </summary>
public static class AuditLogEndpoints
{
    public const int PageSize = 100;

    /// <summary>Mã commit của bản đang chạy: biến môi trường AITO_COMMIT do bước build image gắn vào (trống → "unknown").</summary>
    public static string Commit() => Environment.GetEnvironmentVariable("AITO_COMMIT") is { Length: > 0 } c ? c : "unknown";

    public static IEndpointRouteBuilder MapAuditLogEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/system").RequireAuthorization().RequireCsrfHeaderOnWrites();

        g.MapGet("/version", async (HttpContext http) =>
        {
            if ((await http.ScopeAsync())?.IsAitogy != true) return ApiProblem.Forbidden(http);
            return Results.Ok(new { commit = Commit(), serverTimeUtc = DateTimeOffset.UtcNow });
        });

        // Lọc theo dự án, người thao tác, loại thao tác, khoảng thời gian; mới nhất trước; 100 dòng/trang.
        g.MapGet("/audit", async (HttpContext http, Guid? projectId, string? actor, string? action, DateTimeOffset? from, DateTimeOffset? to, int? page,
            AitoDbContext db, CancellationToken ct) =>
        {
            if ((await http.ScopeAsync())?.IsAitogy != true) return ApiProblem.Forbidden(http);
            if (from is { } f && to is { } t && t < f) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "«Đến» phải sau «Từ»");
            var q = db.AuditEvents.AsNoTracking().AsQueryable();
            if (projectId is { } p) q = q.Where(a => a.ProjectId == p);
            if (!string.IsNullOrWhiteSpace(actor)) q = q.Where(a => a.Actor == actor.Trim());
            if (!string.IsNullOrWhiteSpace(action)) q = q.Where(a => a.Action.StartsWith(action.Trim()));
            if (from is { } f2) q = q.Where(a => a.At >= f2);
            if (to is { } t2) q = q.Where(a => a.At <= t2);
            var pg = Math.Max(1, page ?? 1);
            var total = await q.CountAsync(ct);
            var rows = await q.OrderByDescending(a => a.At).Skip((pg - 1) * PageSize).Take(PageSize)
                .Select(a => new { a.AuditId, a.At, a.Actor, a.Action, a.TargetKind, a.TargetId, a.ProjectId, a.CorrelationId, detail = a.Detail != null ? a.Detail.RootElement : (System.Text.Json.JsonElement?)null })
                .ToListAsync(ct);
            // Tên người thao tác (Actor lưu mã tài khoản dạng chuỗi) và mã dự án – để người đọc không phải tra mã
            var accIds = rows.Select(r => Guid.TryParse(r.Actor, out var id) ? id : Guid.Empty).Where(id => id != Guid.Empty).Distinct().ToList();
            var names = await db.Accounts.AsNoTracking().Where(a => accIds.Contains(a.AccountId)).ToDictionaryAsync(a => a.AccountId.ToString(), a => a.DisplayName, ct);
            var projIds = rows.Where(r => r.ProjectId != null).Select(r => r.ProjectId!.Value).Distinct().ToList();
            var codes = await db.Projects.AsNoTracking().Where(x => projIds.Contains(x.ProjectId)).ToDictionaryAsync(x => x.ProjectId, x => x.Code, ct);
            return Results.Ok(new
            {
                total, page = pg, pageSize = PageSize,
                rows = rows.Select(r => new
                {
                    r.AuditId, r.At, r.Actor, actorName = names.GetValueOrDefault(r.Actor), r.Action, r.TargetKind, r.TargetId, r.ProjectId,
                    projectCode = r.ProjectId is { } id ? codes.GetValueOrDefault(id) : null, r.CorrelationId, r.detail,
                }),
            });
        });
        return app;
    }
}
