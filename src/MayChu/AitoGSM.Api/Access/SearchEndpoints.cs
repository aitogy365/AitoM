using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.Access;

/// <summary>
/// GD-3 (hồ sơ giao diện v3 – khung 12): Tìm nhanh (Ctrl + K) theo nhóm Cảm biến · Điểm đo · Dự án. Gõ ≥ 2 ký tự; chỉ tìm trong dữ liệu được phép xem
/// (AITOGY: mọi dự án; khách hàng: dự án được cấp). Nhóm «Lệnh» do giao diện tự khớp (danh sách menu, không cần máy chủ).
/// </summary>
public static class SearchEndpoints
{
    public const int PerGroup = 8;

    public static IEndpointRouteBuilder MapSearchEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization();
        g.MapGet("/search", async (HttpContext http, string? q, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            var term = (q ?? "").Trim();
            if (term.Length < 2) return Results.Ok(new { projects = Array.Empty<object>(), points = Array.Empty<object>(), sensors = Array.Empty<object>() });
            var like = "%" + term.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%";
            var all = scope.IsAitogy;
            var mine = scope.ViewerProjects;
            var projects = await db.Projects.AsNoTracking()
                .Where(p => (all || mine.Contains(p.ProjectId)) && (EF.Functions.ILike(p.Code, like) || EF.Functions.ILike(p.Name, like)))
                .OrderBy(p => p.Code).Take(PerGroup).Select(p => new { p.ProjectId, code = p.Code, name = p.Name }).ToListAsync(ct);
            var points = await (from pt in db.MonitoringPoints.AsNoTracking()
                                join p in db.Projects.AsNoTracking() on pt.ProjectId equals p.ProjectId
                                where (all || mine.Contains(pt.ProjectId)) && (EF.Functions.ILike(pt.Code, like) || EF.Functions.ILike(pt.Name, like))
                                orderby pt.Code
                                select new { pt.PointId, pt.ProjectId, code = pt.Code, name = pt.Name, projectCode = p.Code }).Take(PerGroup).ToListAsync(ct);
            var sensors = await (from m in db.Measurements.AsNoTracking()
                                 join p in db.Projects.AsNoTracking() on m.ProjectId equals p.ProjectId
                                 where (all || mine.Contains(m.ProjectId)) && EF.Functions.ILike(m.Code, like)
                                 orderby m.Code
                                 select new { m.MeasurementId, m.ProjectId, m.PointId, code = m.Code, projectCode = p.Code }).Take(PerGroup).ToListAsync(ct);
            return Results.Ok(new { projects, points, sensors });
        });
        return app;
    }
}
