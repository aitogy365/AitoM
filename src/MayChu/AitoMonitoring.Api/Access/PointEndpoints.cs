using AitoMonitoring.Infrastructure.Access;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.Access;

public sealed record PointSummaryDto(Guid PointId, string Code, string Name, string PointType, string? StructureElement, string Status,
    int CurrentSensors, int Measurements, DateTimeOffset? LastMeasuredAt);
public sealed record InstallationRowDto(Guid InstallationVersionId, Guid SensorId, string SensorSerial, string SensorModel, string? SensorProfileCode,
    Guid? ElementId, string? ElementCode, DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, string ChangeReason, bool Current, string? CertificateNo);
public sealed record PointMeasurementDto(Guid MeasurementId, string Code, string QuantityCode, string Dimension, string Unit, long AcceptedSamples,
    DateTimeOffset? LastMeasuredAt, bool HasApprovedFormula);
public sealed record PointDetailDto(PointSummaryDto Point, IReadOnlyList<InstallationRowDto> Installations, IReadOnlyList<PointMeasurementDto> Measurements);
public sealed record UpdatePointRequest(string Name, string PointType, string? StructureElement, string Status, string Reason);
public sealed record EndInstallationRequest(DateTimeOffset EffectiveTo, string Reason);
public sealed record SetMeasurementPointRequest(Guid? PointId, string Reason);

/// <summary>
/// Menu 03 – Điểm quan trắc (SRS Ch.05). Đọc: mọi người dùng có quyền dự án (Viewer chỉ xem). Sửa: chỉ AITOGY, có lý do + audit.
/// ID điểm bền vững qua thay cảm biến (REQ-PNT-001); lịch sử lắp đặt theo thời gian, không sửa serial lịch sử (REQ-PNT-003/006);
/// tab Dữ liệu dùng API Menu 07 – không lưu chuỗi riêng tại điểm (REQ-PNT-007).
/// </summary>
public static class PointEndpoints
{
    private static readonly string[] Statuses = ["active", "inactive", "retired"];

    public static IEndpointRouteBuilder MapPointEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        g.MapGet("/projects/{projectId:guid}/points/summary", async (HttpContext http, Guid projectId, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            var now = clock.GetUtcNow();
            var points = await db.MonitoringPoints.AsNoTracking().Where(p => p.ProjectId == projectId).OrderBy(p => p.Code).ToListAsync(ct);
            var ids = points.Select(p => p.PointId).ToList();
            var sensors = await db.InstallationVersions.AsNoTracking()
                .Where(i => ids.Contains(i.PointId) && i.SupersededAt == null && i.EffectiveFrom <= now && (i.EffectiveTo == null || i.EffectiveTo > now))
                .GroupBy(i => i.PointId).Select(x => new { x.Key, N = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
            var meas = await db.Measurements.AsNoTracking().Where(m => m.PointId != null && ids.Contains(m.PointId.Value))
                .Select(m => new { m.PointId, m.MeasurementId }).ToListAsync(ct);
            var mids = meas.Select(m => m.MeasurementId).ToList();
            var last = await db.IngestSamples.AsNoTracking().Where(s => mids.Contains(s.MeasurementId) && s.Status == "ACCEPTED")
                .GroupBy(s => s.MeasurementId).Select(x => new { x.Key, Last = x.Max(s => s.MeasuredAt) }).ToDictionaryAsync(x => x.Key, x => x.Last, ct);
            return Results.Ok(points.Select(p =>
            {
                var pm = meas.Where(m => m.PointId == p.PointId).Select(m => m.MeasurementId).ToList();
                DateTimeOffset? lm = pm.Select(id => last.TryGetValue(id, out var t) ? (DateTimeOffset?)t : null).Max();
                return new PointSummaryDto(p.PointId, p.Code, p.Name, p.PointType, p.StructureElement, p.Status, sensors.GetValueOrDefault(p.PointId), pm.Count, lm);
            }));
        });

        g.MapGet("/points/{id:guid}", async (HttpContext http, Guid id, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var p = await db.MonitoringPoints.AsNoTracking().SingleOrDefaultAsync(x => x.PointId == id, ct);
            if (scope is null || p is null || !scope.CanRead(p.ProjectId)) return ApiProblem.NotFound(http);
            var now = clock.GetUtcNow();
            var inst = await (from i in db.InstallationVersions.AsNoTracking()
                              join s in db.PhysicalSensors.AsNoTracking() on i.SensorId equals s.SensorId
                              join e in db.MeasurementElements.AsNoTracking() on i.ElementId equals e.ElementId into ej
                              from e in ej.DefaultIfEmpty()
                              where i.PointId == id && i.SupersededAt == null
                              orderby i.EffectiveFrom descending
                              select new { i, s, ElementCode = e == null ? null : e.ElementCode }).ToListAsync(ct);
            // Hồ sơ tại điểm: chỉ LIÊN KẾT tới chứng chỉ Menu 06 (REQ-PNT-008) – số chứng chỉ đang hiệu lực, chỉ AITOGY thấy.
            var sensorIds = inst.Select(x => x.s.SensorId).Distinct().ToList();
            var certs = scope.IsAitogy
                ? await db.CalibrationVersions.AsNoTracking().Where(c => sensorIds.Contains(c.SensorId) && c.Status == ApprovalStatuses.Approved && c.SupersededAt == null
                        && c.EffectiveFrom <= now && (c.EffectiveTo == null || c.EffectiveTo > now))
                    .ToDictionaryAsync(c => c.SensorId, c => c.CertificateNo, ct)
                : [];
            var meas = await (from m in db.Measurements.AsNoTracking()
                              join q in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals q.QuantityId
                              where m.PointId == id
                              orderby m.Code
                              select new { m.MeasurementId, m.Code, QCode = q.Code, q.Dimension, q.CanonicalUnit }).ToListAsync(ct);
            var mids = meas.Select(m => m.MeasurementId).ToList();
            var stats = await db.IngestSamples.AsNoTracking().Where(s => mids.Contains(s.MeasurementId) && s.Status == "ACCEPTED")
                .GroupBy(s => s.MeasurementId).Select(x => new { x.Key, N = x.LongCount(), Last = x.Max(s => s.MeasuredAt) }).ToDictionaryAsync(x => x.Key, ct);
            var withFormula = await db.Formulas.AsNoTracking().Where(f => mids.Contains(f.OutputMeasurementId) && f.Status == ApprovalStatuses.Approved && f.SupersededAt == null)
                .Select(f => f.OutputMeasurementId).Distinct().ToListAsync(ct);

            var currentCount = inst.Count(x => x.i.EffectiveFrom <= now && (x.i.EffectiveTo == null || x.i.EffectiveTo > now));
            DateTimeOffset? lastAny = stats.Values.Select(s => (DateTimeOffset?)s.Last).Max();
            return Results.Ok(new PointDetailDto(
                new PointSummaryDto(p.PointId, p.Code, p.Name, p.PointType, p.StructureElement, p.Status, currentCount, meas.Count, lastAny),
                inst.Select(x => new InstallationRowDto(x.i.InstallationVersionId, x.s.SensorId, x.s.SerialNumber, $"{x.s.Manufacturer} {x.s.ModelCode}", x.s.SensorProfileCode,
                    x.i.ElementId, x.ElementCode, x.i.EffectiveFrom, x.i.EffectiveTo, x.i.ChangeReason,
                    x.i.EffectiveFrom <= now && (x.i.EffectiveTo == null || x.i.EffectiveTo > now), certs.GetValueOrDefault(x.s.SensorId))).ToList(),
                meas.Select(m => new PointMeasurementDto(m.MeasurementId, m.Code, m.QCode, m.Dimension, m.CanonicalUnit,
                    stats.TryGetValue(m.MeasurementId, out var s) ? s.N : 0, stats.TryGetValue(m.MeasurementId, out var s2) ? s2.Last : null,
                    withFormula.Contains(m.MeasurementId))).ToList()));
        });

        // Sửa thông tin điểm: mã KHÔNG đổi (định danh nghiệp vụ); ID không đổi (REQ-PNT-001).
        g.MapPut("/points/{id:guid}", async (HttpContext http, Guid id, UpdatePointRequest r, AitoDbContext db, AccessService svc, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var p = await db.MonitoringPoints.SingleOrDefaultAsync(x => x.PointId == id, ct);
            if (p is null) return ApiProblem.NotFound(http);
            if (string.IsNullOrWhiteSpace(r.Name) || string.IsNullOrWhiteSpace(r.PointType) || !Statuses.Contains(r.Status) || string.IsNullOrWhiteSpace(r.Reason))
                return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Cần tên, loại điểm, trạng thái (active/inactive/retired) và lý do.");
            var before = new { p.Name, p.PointType, p.StructureElement, p.Status };
            p.Name = r.Name.Trim(); p.PointType = r.PointType.Trim(); p.StructureElement = string.IsNullOrWhiteSpace(r.StructureElement) ? null : r.StructureElement.Trim(); p.Status = r.Status;
            svc.Audit(Actor(http), "point.update", "monitoring_point", id, p.ProjectId, new { before, after = new { p.Name, p.PointType, p.StructureElement, p.Status }, reason = r.Reason.Trim() }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Tháo cảm biến khỏi điểm: đóng bản lắp đặt tại thời điểm tháo (không xóa lịch sử – REQ-PNT-006).
        g.MapPost("/installations/{id:guid}/end", async (HttpContext http, Guid id, EndInstallationRequest r, AitoDbContext db, AccessService svc, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var i = await db.InstallationVersions.SingleOrDefaultAsync(x => x.InstallationVersionId == id && x.SupersededAt == null, ct);
            if (i is null) return ApiProblem.NotFound(http);
            var to = r.EffectiveTo.ToUniversalTime();
            if (string.IsNullOrWhiteSpace(r.Reason)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Cần lý do tháo.");
            if (i.EffectiveTo is not null) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Bản lắp đặt này đã kết thúc.");
            if (to <= i.EffectiveFrom) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Thời điểm tháo phải sau thời điểm lắp.");
            i.EffectiveTo = to;
            var projectId = await db.MonitoringPoints.Where(p => p.PointId == i.PointId).Select(p => p.ProjectId).SingleAsync(ct);
            svc.Audit(Actor(http), "installation.end", "installation_version", id, projectId, new { effectiveTo = to, reason = r.Reason.Trim() }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Gắn phép đo vào điểm (một điểm nhiều phép đo – REQ-PNT-005). Điểm phải cùng dự án.
        g.MapPut("/measurements/{id:guid}/point", async (HttpContext http, Guid id, SetMeasurementPointRequest r, AitoDbContext db, AccessService svc, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var m = await db.Measurements.SingleOrDefaultAsync(x => x.MeasurementId == id, ct);
            if (m is null) return ApiProblem.NotFound(http);
            if (string.IsNullOrWhiteSpace(r.Reason)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Cần lý do.");
            if (r.PointId is { } pid && !await db.MonitoringPoints.AnyAsync(p => p.PointId == pid && p.ProjectId == m.ProjectId, ct))
                return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Điểm quan trắc không thuộc dự án của phép đo.");
            var before = m.PointId;
            m.PointId = r.PointId;
            svc.Audit(Actor(http), "measurement.point", "measurement", id, m.ProjectId, new { before, after = r.PointId, reason = r.Reason.Trim() }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        return app;
    }

    private static async Task<IResult?> Admin(HttpContext http)
    {
        var scope = await http.ScopeAsync();
        if (scope is null) return Results.Unauthorized();
        return scope.IsAitogy ? null : ApiProblem.Forbidden(http);
    }

    private static string Actor(HttpContext http) => http.User.AccountId().ToString();
}
