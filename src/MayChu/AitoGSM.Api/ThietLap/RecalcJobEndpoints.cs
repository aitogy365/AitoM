using AitoGSM.Api.Access;
using AitoGSM.Domain.Engineering;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.ThietLap;

/// <summary>
/// QM-13: trạng thái tác vụ tính lại nền (eng.recalc_job) theo quyền dự án – sửa hệ số / zero trả 202 + mã tác vụ, giao diện hỏi tiến độ ở đây.
/// Không có quyền đọc dự án → 404 (không lộ tồn tại).
/// </summary>
public static class RecalcJobEndpoints
{
    public static IEndpointRouteBuilder MapRecalcJobEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization();

        g.MapGet("/projects/{projectId:guid}/recalc-jobs/{jobId:guid}", async (HttpContext http, Guid projectId, Guid jobId, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            var j = await db.RecalcJobs.AsNoTracking().SingleOrDefaultAsync(x => x.JobId == jobId && x.ProjectId == projectId, ct);
            return j is null ? ApiProblem.NotFound(http) : Results.Ok(View(j));
        });

        g.MapGet("/projects/{projectId:guid}/recalc-jobs", async (HttpContext http, Guid projectId, bool? active, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            var q = db.RecalcJobs.AsNoTracking().Where(x => x.ProjectId == projectId);
            if (active == true) q = q.Where(x => x.Status == RecalcPlan.Queued || x.Status == RecalcPlan.Running);
            return Results.Ok((await q.OrderByDescending(x => x.CreatedAt).Take(100).ToListAsync(ct)).Select(View));
        });
        return app;
    }

    public static object View(RecalcJob j) => new
    {
        j.JobId, j.FormulaId, j.Status, j.ChunkDone, j.ChunkCount, percent = RecalcPlan.Percent(j.ChunkDone, j.ChunkCount),
        from = j.FromTime, to = j.ToTime, j.SkippedChunks, j.Failures, j.Error, j.CreatedAt, j.StartedAt, j.FinishedAt, j.RequestedBy,
    };
}
