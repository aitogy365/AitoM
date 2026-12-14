using AitoMonitoring.Api.Access;
using AitoMonitoring.Domain.Forecast;
using AitoMonitoring.Infrastructure.Access;
using AitoMonitoring.Infrastructure.Forecast;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.DuBao;

public sealed record SnapshotRequest(string? GroupCode, DateTimeOffset? At, double RateDays = 30);
public sealed record GradientRequest(Guid A, Guid B, DateTimeOffset From, DateTimeOffset To);
public sealed record LagRequest(Guid Target, Guid Driver, DateTimeOffset From, DateTimeOffset To, int MaxLagDays = 30);
public sealed record PointAttrRequest(Guid PointId, double? X, double? Y, double? Z, string? CrsCode, string? SectionCode, double? OffsetM, string? Chainage, string? Zone, string? Reason);

/// <summary>
/// 5 bài toán dùng chung một dịch vụ (G0-TONG/02 §3): danh mục, lập mô hình (Lún: tiệm cận/ARX/Kalman; Đập: HST/HTT/HST động/ARX/Kalman; Thấm: ARX/Kalman/HST),
/// phân tích không gian (ST01–ST03, EX04, EX05), gradient thấm (SP04), tương quan trễ (A02, SP02, ST05), thuộc tính điểm (FC_002).
/// </summary>
public static class ProblemEndpoints
{
    public static IEndpointRouteBuilder MapProblemEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        g.MapGet("/forecast/catalog", () => Results.Ok(ProblemService.Catalog()));
        g.MapPost("/projects/{projectId:guid}/forecast/models", async (HttpContext http, Guid projectId, ModelRequest r, ProblemService svc, AccessService audit, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            if (!await db.Measurements.AnyAsync(m => m.MeasurementId == r.TargetMeasurementId && m.ProjectId == projectId, ct)) return ApiProblem.NotFound(http);
            return await Guard(http, async () =>
            {
                var m = await svc.CreateAsync(projectId, r, Actor(http), ct);
                audit.Audit(Actor(http), "forecast.model.create", "model_version", m.ModelId, projectId, new { r.Problem, r.Algorithm, r.TargetMeasurementId, m.ValidStatus }, http.TraceIdentifier);
                await db.SaveChangesAsync(ct);
                return Results.Created($"/api/v1/forecast/models/{m.ModelId}", new { m.ModelId, m.ValidStatus, validLabel = ForecastStatus.Label(m.ValidStatus) });
            });
        });
        // phân tích chỉ đọc → GET (khách hàng xem được, không phải thao tác ghi)
        g.MapGet("/projects/{projectId:guid}/analysis/snapshot", async (HttpContext http, Guid projectId, string? groupCode, DateTimeOffset? at, double? rateDays, ProblemService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            return await Guard(http, async () => Results.Ok(await svc.SnapshotAsync(projectId, string.IsNullOrWhiteSpace(groupCode) ? null : groupCode, at ?? clock.GetUtcNow(), Math.Clamp(rateDays ?? 30, 1, 365), ct)));
        });
        g.MapGet("/projects/{projectId:guid}/analysis/gradient", async (HttpContext http, Guid projectId, Guid a, Guid b, DateTimeOffset from, DateTimeOffset to, ProblemService svc, AitoDbContext db, CancellationToken ct) =>
        {
            var r = new GradientRequest(a, b, from, to);
            if (await Read(http, projectId) is { } d) return d;
            if (await db.Measurements.CountAsync(m => (m.MeasurementId == r.A || m.MeasurementId == r.B) && m.ProjectId == projectId, ct) != 2) return ApiProblem.NotFound(http);
            return await Guard(http, async () => Results.Ok(await svc.GradientAsync(projectId, r.A, r.B, r.From, r.To, ct)));
        });
        g.MapGet("/projects/{projectId:guid}/analysis/lag", async (HttpContext http, Guid projectId, Guid target, Guid driver, DateTimeOffset from, DateTimeOffset to, int? maxLagDays, ProblemService svc, AitoDbContext db, CancellationToken ct) =>
        {
            var r = new LagRequest(target, driver, from, to, maxLagDays ?? 30);
            if (await Read(http, projectId) is { } d) return d;
            if (await db.Measurements.CountAsync(m => (m.MeasurementId == r.Target || m.MeasurementId == r.Driver) && m.ProjectId == projectId, ct) != 2) return ApiProblem.NotFound(http);
            return await Guard(http, async () => Results.Ok(await svc.LagAsync(projectId, r.Target, r.Driver, r.From, r.To, r.MaxLagDays, ct)));
        });

        // ---------------------------------------------------------------- thuộc tính điểm (FC_002)
        g.MapGet("/projects/{projectId:guid}/point-attrs", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var rows = await (from p in db.MonitoringPoints.AsNoTracking()
                              join a in db.PointAttrs.AsNoTracking().Where(x => x.SupersededAt == null) on p.PointId equals a.PointId into aj
                              from a in aj.DefaultIfEmpty()
                              where p.ProjectId == projectId
                              orderby p.Code
                              select new { p.PointId, p.Code, p.Name, X = (double?)a.X, Y = (double?)a.Y, Z = (double?)a.Z, CrsCode = a.CrsCode, SectionCode = a.SectionCode, OffsetM = (double?)a.OffsetM, Chainage = a.Chainage, Zone = a.Zone }).ToListAsync(ct);
            return Results.Ok(rows);
        });
        g.MapPost("/projects/{projectId:guid}/point-attrs", async (HttpContext http, Guid projectId, PointAttrRequest r, AitoDbContext db, AccessService audit, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            if (!await db.MonitoringPoints.AnyAsync(p => p.PointId == r.PointId && p.ProjectId == projectId, ct)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Điểm không thuộc dự án.");
            if (new[] { r.X, r.Y, r.Z, r.OffsetM }.Any(v => v is { } x && !double.IsFinite(x))) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Giá trị không hợp lệ.");
            if ((r.X is null) != (r.Y is null)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Nhập đủ cả x và y (cùng hệ tọa độ, mét).");
            var now = clock.GetUtcNow();
            var cur = await db.PointAttrs.Where(a => a.PointId == r.PointId && a.SupersededAt == null).ToListAsync(ct);
            foreach (var c in cur) c.SupersededAt = now;
            if (cur.Count > 0) await db.SaveChangesAsync(ct);
            static string? S(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
            var a = new PointAttr { AttrId = Guid.CreateVersion7(), ProjectId = projectId, PointId = r.PointId, X = r.X, Y = r.Y, Z = r.Z, CrsCode = S(r.CrsCode), SectionCode = S(r.SectionCode), OffsetM = r.OffsetM,
                Chainage = S(r.Chainage), Zone = S(r.Zone), RecordedAt = now, CreatedBy = Actor(http), ChangeReason = Reasons.Or(r.Reason) };
            db.PointAttrs.Add(a);
            audit.Audit(Actor(http), "point_attr.set", "point_attr", a.AttrId, projectId, new { r.PointId, r.X, r.Y, r.Z, r.SectionCode, r.OffsetM }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { a.AttrId });
        });
        return app;
    }

    internal static async Task<IResult> Guard(HttpContext http, Func<Task<IResult>> f)
    {
        try { return await f(); }
        catch (ForecastException e) when (e.Code == "NOT_FOUND") { return ApiProblem.NotFound(http); }
        catch (ForecastException e) { return ApiProblem.Of(http, 422, e.Code, e.Message); }
        catch (AitoMonitoring.Domain.Tools.ToolException e) { return ApiProblem.Of(http, 422, "MODEL_NOT_APPLICABLE", e.Message); }
    }

    private static async Task<IResult?> Read(HttpContext http, Guid projectId)
    {
        var scope = await http.ScopeAsync();
        return scope is null || !scope.CanRead(projectId) ? ApiProblem.NotFound(http) : null;
    }

    private static async Task<IResult?> Admin(HttpContext http)
    {
        var scope = await http.ScopeAsync();
        if (scope is null) return Results.Unauthorized();
        return scope.IsAitogy ? null : ApiProblem.Forbidden(http);
    }

    private static string Actor(HttpContext http) => http.User.AccountId().ToString();
}
