using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Domain.Engineering;
using AitoMonitoring.Infrastructure.Access;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.DuBao;

public sealed record StructureRequest(string Kind, string Name, string? VerticalDatum, string? CrsCode, JsonElement? Params, string? Reason);
public sealed record StructureDto(Guid StructureId, Guid VersionId, Guid ProjectId, string Kind, string Name, string? VerticalDatum, string? CrsCode, JsonElement Params,
    int Revision, DateTimeOffset RecordedAt, string CreatedBy, string ChangeReason, bool Current);
public sealed record SeriesRoleRequest(Guid MeasurementId, string Role, short Sign = 1, Guid? BaselineId = null, string? GroupCode = null, Guid? StructureId = null,
    DateTimeOffset? EffectiveFrom = null, string? Reason = null);
public sealed record SeriesRoleDto(Guid RoleId, Guid MeasurementId, string MeasurementCode, Guid? PointId, string? PointCode, string Unit, string Dimension, string Role, short Sign,
    Guid? BaselineId, double? BaselineValue, string? GroupCode, Guid? StructureId, DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, string CreatedBy, string ChangeReason);
public sealed record LoadEventRequest(string Kind, DateTimeOffset StartAt, DateTimeOffset? EndAt, double? Value, string? Unit, Guid[]? PointIds, Guid? StructureId, string? Note, string? Reason);
public sealed record LoadEventDto(Guid EventId, string Kind, DateTimeOffset StartAt, DateTimeOffset? EndAt, double? Value, string? Unit, Guid[] PointIds, Guid? StructureId,
    string? Note, DateTimeOffset RecordedAt, string CreatedBy, string ChangeReason);
public sealed record RemoveRequest(string? Reason);

/// <summary>
/// Nền phân tích – dự báo dùng chung (FC_001; G1-DOT1/03): F1 hồ sơ công trình, F2 vai trò chuỗi, F5 nhật ký tải – thi công.
/// Đọc: mọi người có quyền dự án. Ghi: chỉ AITOGY, nhật ký ops.audit_event. Phiên bản: dòng cũ có superseded_at, không sửa nội dung.
/// </summary>
public static class StructureEndpoints
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static IEndpointRouteBuilder MapStructureEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        // ---------------------------------------------------------------- F1 hồ sơ công trình
        g.MapGet("/projects/{projectId:guid}/structures", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var rows = await db.StructureProfiles.AsNoTracking().Where(x => x.ProjectId == projectId && x.SupersededAt == null).OrderBy(x => x.Name).ToListAsync(ct);
            return Results.Ok(rows.Select(x => Dto(x, true)));
        });
        g.MapGet("/structures/{structureId:guid}/history", async (HttpContext http, Guid structureId, AitoDbContext db, CancellationToken ct) =>
        {
            var rows = await db.StructureProfiles.AsNoTracking().Where(x => x.StructureId == structureId).OrderByDescending(x => x.Revision).ToListAsync(ct);
            if (rows.Count == 0 || await Read(http, rows[0].ProjectId) is not null) return ApiProblem.NotFound(http);
            return Results.Ok(rows.Select(x => Dto(x, x.SupersededAt == null)));
        });
        g.MapPost("/projects/{projectId:guid}/structures", async (HttpContext http, Guid projectId, StructureRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            if (!await db.Projects.AnyAsync(p => p.ProjectId == projectId, ct)) return ApiProblem.NotFound(http);
            if (Validate(r) is { } err) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", err);
            var v = New(r, projectId, Guid.CreateVersion7(), 1, Actor(http), clock.GetUtcNow());
            db.StructureProfiles.Add(v);
            svc.Audit(Actor(http), "structure.create", "structure_profile", v.StructureId, projectId, new { r.Kind, r.Name, reason = Reasons.Or(r.Reason) }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/structures/{v.StructureId}/history", Dto(v, true));
        });
        g.MapPost("/structures/{structureId:guid}/versions", async (HttpContext http, Guid structureId, StructureRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var cur = await db.StructureProfiles.SingleOrDefaultAsync(x => x.StructureId == structureId && x.SupersededAt == null, ct);
            if (cur is null) return ApiProblem.NotFound(http);
            if (Validate(r) is { } err) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", err);
            var now = clock.GetUtcNow();
            cur.SupersededAt = now;
            await db.SaveChangesAsync(ct); // chỉ mục duy nhất "một bản hiện hành" – đóng bản cũ trước
            var v = New(r, cur.ProjectId, structureId, cur.Revision + 1, Actor(http), now);
            db.StructureProfiles.Add(v);
            svc.Audit(Actor(http), "structure.revise", "structure_profile", structureId, cur.ProjectId, new { from = cur.Revision, to = v.Revision, reason = Reasons.Or(r.Reason) }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Ok(Dto(v, true));
        });

        // ---------------------------------------------------------------- F2 vai trò chuỗi
        g.MapGet("/projects/{projectId:guid}/series-roles", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var rows = await (from r in db.SeriesRoleSet.AsNoTracking()
                              join m in db.Measurements.AsNoTracking() on r.MeasurementId equals m.MeasurementId
                              join q in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals q.QuantityId
                              join p in db.MonitoringPoints.AsNoTracking() on m.PointId equals p.PointId into pj
                              from p in pj.DefaultIfEmpty()
                              join b in db.Baselines.AsNoTracking() on r.BaselineId equals b.BaselineId into bj
                              from b in bj.DefaultIfEmpty()
                              where r.ProjectId == projectId && r.SupersededAt == null
                              orderby r.Role, m.Code
                              select new SeriesRoleDto(r.RoleId, r.MeasurementId, m.Code, m.PointId, p == null ? null : p.Code, q.CanonicalUnit, q.Dimension, r.Role, r.Sign,
                                  r.BaselineId, b == null ? null : b.Value, r.GroupCode, r.StructureId, r.EffectiveFrom, r.EffectiveTo, r.CreatedBy, r.ChangeReason)).ToListAsync(ct);
            return Results.Ok(rows);
        });
        g.MapPost("/projects/{projectId:guid}/series-roles", async (HttpContext http, Guid projectId, SeriesRoleRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var m = await (from x in db.Measurements.AsNoTracking() join q in db.QuantityDefinitions.AsNoTracking() on x.QuantityId equals q.QuantityId
                           where x.MeasurementId == r.MeasurementId && x.ProjectId == projectId select new { x.MeasurementId, q.Dimension }).SingleOrDefaultAsync(ct);
            if (m is null) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Phép đo không thuộc dự án.");
            if (!SeriesRoles.Dimension.TryGetValue(r.Role ?? "", out var dim)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", $"Vai trò không hợp lệ: {r.Role}.");
            if (dim != "*" && dim != m.Dimension)
                return ApiProblem.Of(http, 422, "INVALID_UNIT", $"Vai trò {r.Role} cần phép đo thứ nguyên {dim}; phép đo này là {m.Dimension}.");
            if (r.Sign is not (1 or -1)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Dấu phải là +1 hoặc −1.");
            if (r.BaselineId is { } bid && !await db.Baselines.AnyAsync(b => b.BaselineId == bid && b.MeasurementId == r.MeasurementId && b.Status == ApprovalStatuses.Approved && b.SupersededAt == null, ct))
                return ApiProblem.Of(http, 422, "INVALID_REFERENCE", "Mốc tham chiếu phải là baseline ĐÃ DUYỆT của chính phép đo này.");
            if (r.StructureId is { } sid && !await db.StructureProfiles.AnyAsync(s => s.StructureId == sid && s.ProjectId == projectId, ct))
                return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Công trình không thuộc dự án.");
            var now = clock.GetUtcNow();
            // thay vai trò hiện hành của phép đo (giữ lịch sử)
            var cur = await db.SeriesRoleSet.Where(x => x.MeasurementId == r.MeasurementId && x.SupersededAt == null).ToListAsync(ct);
            foreach (var c in cur) c.SupersededAt = now;
            if (cur.Count > 0) await db.SaveChangesAsync(ct);
            var role = new SeriesRole
            {
                RoleId = Guid.CreateVersion7(), ProjectId = projectId, MeasurementId = r.MeasurementId, StructureId = r.StructureId, Role = r.Role!, Sign = r.Sign,
                BaselineId = r.BaselineId, GroupCode = string.IsNullOrWhiteSpace(r.GroupCode) ? null : r.GroupCode.Trim(),
                EffectiveFrom = (r.EffectiveFrom ?? DateTimeOffset.UnixEpoch).ToUniversalTime(), RecordedAt = now, CreatedBy = Actor(http), ChangeReason = Reasons.Or(r.Reason),
            };
            db.SeriesRoleSet.Add(role);
            svc.Audit(Actor(http), "series_role.set", "series_role", role.RoleId, projectId, new { r.MeasurementId, r.Role, r.Sign, r.BaselineId, replaced = cur.Select(c => c.RoleId), reason = role.ChangeReason }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/projects/{projectId}/series-roles", new { role.RoleId });
        });
        g.MapPost("/series-roles/{roleId:guid}/remove", async (HttpContext http, Guid roleId, RemoveRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var x = await db.SeriesRoleSet.SingleOrDefaultAsync(v => v.RoleId == roleId && v.SupersededAt == null, ct);
            if (x is null) return ApiProblem.NotFound(http);
            x.SupersededAt = clock.GetUtcNow(); // bỏ vai trò = đóng phiên bản, lịch sử còn nguyên
            svc.Audit(Actor(http), "series_role.remove", "series_role", roleId, x.ProjectId, new { reason = Reasons.Or(r.Reason) }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // ---------------------------------------------------------------- F5 nhật ký tải – thi công
        g.MapGet("/projects/{projectId:guid}/load-events", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var rows = await db.LoadEvents.AsNoTracking().Where(x => x.ProjectId == projectId && x.SupersededAt == null).OrderBy(x => x.StartAt).ToListAsync(ct);
            return Results.Ok(rows.Select(Dto));
        });
        g.MapPost("/projects/{projectId:guid}/load-events", async (HttpContext http, Guid projectId, LoadEventRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            if (!await db.Projects.AnyAsync(p => p.ProjectId == projectId, ct)) return ApiProblem.NotFound(http);
            if (await ValidateEvent(r, projectId, db, ct) is { } err) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", err);
            var e = NewEvent(r, projectId, Actor(http), clock.GetUtcNow());
            db.LoadEvents.Add(e);
            svc.Audit(Actor(http), "load_event.create", "load_event", e.EventId, projectId, new { r.Kind, r.StartAt, r.EndAt, r.Value, r.Unit, reason = e.ChangeReason }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/projects/{projectId}/load-events", Dto(e));
        });
        g.MapPost("/load-events/{eventId:guid}/revise", async (HttpContext http, Guid eventId, LoadEventRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var cur = await db.LoadEvents.SingleOrDefaultAsync(x => x.EventId == eventId && x.SupersededAt == null, ct);
            if (cur is null) return ApiProblem.NotFound(http);
            if (await ValidateEvent(r, cur.ProjectId, db, ct) is { } err) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", err);
            var now = clock.GetUtcNow();
            var e = NewEvent(r, cur.ProjectId, Actor(http), now);
            cur.SupersededAt = now; cur.SupersededBy = e.EventId;
            db.LoadEvents.Add(e);
            svc.Audit(Actor(http), "load_event.revise", "load_event", e.EventId, cur.ProjectId, new { replaced = eventId, reason = e.ChangeReason }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Ok(Dto(e));
        });
        g.MapPost("/load-events/{eventId:guid}/remove", async (HttpContext http, Guid eventId, RemoveRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var x = await db.LoadEvents.SingleOrDefaultAsync(v => v.EventId == eventId && v.SupersededAt == null, ct);
            if (x is null) return ApiProblem.NotFound(http);
            x.SupersededAt = clock.GetUtcNow();
            svc.Audit(Actor(http), "load_event.remove", "load_event", eventId, x.ProjectId, new { reason = Reasons.Or(r.Reason) }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        return app;
    }

    private static string? Validate(StructureRequest r)
    {
        if (!StructureKinds.All.Contains(r.Kind)) return $"Loại công trình không hợp lệ: {r.Kind}.";
        if (string.IsNullOrWhiteSpace(r.Name)) return "Cần tên công trình.";
        if (r.Params is { } p && p.ValueKind is not (JsonValueKind.Object or JsonValueKind.Undefined or JsonValueKind.Null)) return "Thông số phải là đối tượng JSON.";
        return null;
    }

    private static StructureProfile New(StructureRequest r, Guid projectId, Guid structureId, int rev, string actor, DateTimeOffset now) => new()
    {
        VersionId = Guid.CreateVersion7(), StructureId = structureId, ProjectId = projectId, Kind = r.Kind, Name = r.Name.Trim(),
        VerticalDatum = string.IsNullOrWhiteSpace(r.VerticalDatum) ? null : r.VerticalDatum.Trim(), CrsCode = string.IsNullOrWhiteSpace(r.CrsCode) ? null : r.CrsCode.Trim(),
        Params = r.Params is { ValueKind: JsonValueKind.Object } p ? JsonDocument.Parse(p.GetRawText()) : JsonDocument.Parse("{}"),
        Revision = rev, RecordedAt = now, CreatedBy = actor, ChangeReason = Reasons.Or(r.Reason),
    };

    private static StructureDto Dto(StructureProfile x, bool current) => new(x.StructureId, x.VersionId, x.ProjectId, x.Kind, x.Name, x.VerticalDatum, x.CrsCode,
        x.Params.RootElement.Clone(), x.Revision, x.RecordedAt, x.CreatedBy, x.ChangeReason, current);

    private static async Task<string?> ValidateEvent(LoadEventRequest r, Guid projectId, AitoDbContext db, CancellationToken ct)
    {
        if (!LoadEventKinds.All.Contains(r.Kind)) return $"Loại sự kiện không hợp lệ: {r.Kind}.";
        if (r.EndAt is { } e && e <= r.StartAt) return "Thời điểm kết thúc phải sau thời điểm bắt đầu.";
        if (r.Value is { } v && !double.IsFinite(v)) return "Giá trị không hợp lệ.";
        if (r.Value is not null && string.IsNullOrWhiteSpace(r.Unit)) return "Có giá trị thì phải có đơn vị (m, kPa, kN…).";
        if (r.PointIds is { Length: > 0 } ids && await db.MonitoringPoints.CountAsync(p => ids.Contains(p.PointId) && p.ProjectId == projectId, ct) != ids.Distinct().Count())
            return "Có điểm không thuộc dự án.";
        if (r.StructureId is { } sid && !await db.StructureProfiles.AnyAsync(s => s.StructureId == sid && s.ProjectId == projectId, ct)) return "Công trình không thuộc dự án.";
        return null;
    }

    private static LoadEvent NewEvent(LoadEventRequest r, Guid projectId, string actor, DateTimeOffset now) => new()
    {
        EventId = Guid.CreateVersion7(), ProjectId = projectId, StructureId = r.StructureId, Kind = r.Kind, PointIds = r.PointIds?.Distinct().ToArray() ?? [],
        StartAt = r.StartAt.ToUniversalTime(), EndAt = r.EndAt?.ToUniversalTime(), Value = r.Value, Unit = string.IsNullOrWhiteSpace(r.Unit) ? null : r.Unit.Trim(),
        Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim(), RecordedAt = now, CreatedBy = actor, ChangeReason = Reasons.Or(r.Reason),
    };

    private static LoadEventDto Dto(LoadEvent x) => new(x.EventId, x.Kind, x.StartAt, x.EndAt, x.Value, x.Unit, x.PointIds, x.StructureId, x.Note, x.RecordedAt, x.CreatedBy, x.ChangeReason);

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
