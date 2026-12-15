using AitoGSM.Api.Access;
using AitoGSM.Infrastructure.Import;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.NhapTep;

/// <summary>Kho tệp gốc (Kiến trúc R01 tầng ①): danh sách + tải lại nguyên bản tệp đã đưa vào (CSV, bản vẽ, ảnh) – chỉ AITOGY.</summary>
public static class SourceFileEndpoints
{
    public static IEndpointRouteBuilder MapSourceFileEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/projects/{projectId:guid}/source-files").RequireAuthorization();
        g.MapGet("", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.IsAitogy) return ApiProblem.Forbidden(http);
            return Results.Ok(await db.SourceFiles.AsNoTracking().Where(x => x.ProjectId == projectId).OrderByDescending(x => x.CreatedAt)
                .Select(x => new { x.Sha256, x.Kind, x.FileName, x.Mime, x.SizeBytes, x.CreatedAt }).ToListAsync(ct));
        });
        g.MapGet("/{sha:length(64)}", async (HttpContext http, Guid projectId, string sha, SourceFileStore store, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.IsAitogy) return ApiProblem.Forbidden(http);
            if (await store.GetAsync(projectId, sha.ToLowerInvariant(), ct) is not { } f) return ApiProblem.NotFound(http);
            return Results.File(f.Bytes, f.Meta.Mime ?? "application/octet-stream", f.Meta.FileName);
        });
        return app;
    }
}
