using AitoGSM.Domain.Access;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AitoGSM.Api.Access;

public sealed record CreateDataloggerRequest(string Manufacturer, string ModelCode, string SerialNumber, string? FirmwareVersion);
public sealed record CreateChannelRequest(string ChannelCode, string? SignalKind);
public sealed record AssignDeviceRequest(string DeviceKind, Guid DeviceId, DateTimeOffset EffectiveFrom, string Reason);
public sealed record CreateSensorRequest(string Manufacturer, string ModelCode, string SerialNumber);
public sealed record CreateElementRequest(string ElementCode);
public sealed record InstallRequest(Guid PointId, Guid? ElementId, DateTimeOffset EffectiveFrom, string Reason);
public sealed record CreateMeasurementRequest(string Code, string QuantityCode, Guid? PointId);
public sealed record CreateSignalSourceRequest(string Kind, Guid SourceIdentityId);
public sealed record CreateMappingRequest(Guid MeasurementId, Guid? ChannelId, Guid? SensorId, DateTimeOffset EffectiveFrom, string Reason);
public sealed record IdDto(Guid Id);
public sealed record InstallationDto(Guid InstallationVersionId, Guid PointId, Guid SensorId, Guid? ElementId, DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo);
public sealed record MappingDto(Guid MappingVersionId, Guid SignalSourceId, Guid MeasurementId, Guid? ChannelId, Guid? SensorId, DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, int Revision);

/// <summary>
/// API cấu hình thiết bị – ICD-01 §6 (installations, mappings), SRS Ch.04–05. Ghi CHỈ tài khoản AITOGY (quyết định HN-08).
/// Thay thế theo thời gian: bản đang hiệu lực được đóng tại effectiveFrom của bản mới (TC-06/TC-07). Sửa hồi tố bằng
/// supersession (QA-06) chưa thuộc G1. Lỗi ràng buộc CSDL → 409 (chồng lấn/trùng) hoặc 422 (vi phạm quy tắc).
/// </summary>
public static class ConfigEndpoints
{
    public static IEndpointRouteBuilder MapConfigEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        g.MapPost("/dataloggers", (HttpContext http, CreateDataloggerRequest r, AitoDbContext db, AccessService svc, CancellationToken ct) =>
            AitogyWrite(http, db, svc, ct, "datalogger.create", null, () =>
            {
                if (Blank(r.Manufacturer, r.ModelCode, r.SerialNumber)) return (null, "Thiếu hãng, model hoặc serial.");
                var d = new Datalogger { DataloggerId = Guid.CreateVersion7(), Manufacturer = r.Manufacturer.Trim(), ModelCode = r.ModelCode.Trim(), SerialNumber = r.SerialNumber.Trim(), FirmwareVersion = r.FirmwareVersion };
                db.Dataloggers.Add(d);
                return (d.DataloggerId, null);
            }));

        g.MapPost("/dataloggers/{id:guid}/channels", (HttpContext http, Guid id, CreateChannelRequest r, AitoDbContext db, AccessService svc, CancellationToken ct) =>
            AitogyWrite(http, db, svc, ct, "channel.create", null, () =>
            {
                if (Blank(r.ChannelCode)) return (null, "Thiếu mã kênh.");
                var c = new PhysicalChannel { ChannelId = Guid.CreateVersion7(), DataloggerId = id, ChannelCode = r.ChannelCode.Trim(), SignalKind = r.SignalKind };
                db.PhysicalChannels.Add(c);
                return (c.ChannelId, null);
            }));

        g.MapPost("/stations/{stationId:guid}/device-assignments", async (HttpContext http, Guid stationId, AssignDeviceRequest r, AitoDbContext db, AccessService svc, CancellationToken ct) =>
        {
            var station = await db.Stations.AsNoTracking().SingleOrDefaultAsync(s => s.StationId == stationId, ct);
            return await AitogyWrite(http, db, svc, ct, "device.assign", station?.ProjectId, async () =>
            {
                if (station is null) return (null, "Trạm không tồn tại.");
                if (r.DeviceKind is not ("DATALOGGER" or "COLLECTOR")) return (null, "deviceKind phải là DATALOGGER hoặc COLLECTOR.");
                var from = r.EffectiveFrom.ToUniversalTime();
                foreach (var open in await db.StationDeviceAssignments.Where(a => a.DeviceKind == r.DeviceKind && a.DeviceId == r.DeviceId && a.SupersededAt == null && a.EffectiveTo == null && a.EffectiveFrom < from).ToListAsync(ct))
                    open.EffectiveTo = from; // chuyển trạm: đóng bản cũ tại thời điểm chuyển (ICD01-T02)
                var a = new StationDeviceAssignment { AssignmentId = Guid.CreateVersion7(), StationId = stationId, DeviceKind = r.DeviceKind, DeviceId = r.DeviceId, EffectiveFrom = from, RecordedAt = DateTimeOffset.UtcNow, ChangeReason = Reasons.Or(r.Reason), ChangedBy = http.User.AccountId().ToString() };
                db.StationDeviceAssignments.Add(a);
                return (a.AssignmentId, null);
            });
        });

        g.MapPost("/sensors", (HttpContext http, CreateSensorRequest r, AitoDbContext db, AccessService svc, CancellationToken ct) =>
            AitogyWrite(http, db, svc, ct, "sensor.create", null, () =>
            {
                if (Blank(r.Manufacturer, r.ModelCode, r.SerialNumber)) return (null, "Thiếu hãng, model hoặc serial.");
                var s = new PhysicalSensor { SensorId = Guid.CreateVersion7(), Manufacturer = r.Manufacturer.Trim(), ModelCode = r.ModelCode.Trim(), SerialNumber = r.SerialNumber.Trim() };
                db.PhysicalSensors.Add(s);
                return (s.SensorId, null);
            }));

        g.MapPost("/sensors/{sensorId:guid}/elements", (HttpContext http, Guid sensorId, CreateElementRequest r, AitoDbContext db, AccessService svc, CancellationToken ct) =>
            AitogyWrite(http, db, svc, ct, "element.create", null, () =>
            {
                if (Blank(r.ElementCode)) return (null, "Thiếu mã phần tử.");
                var e = new MeasurementElement { ElementId = Guid.CreateVersion7(), SensorId = sensorId, ElementCode = r.ElementCode.Trim() };
                db.MeasurementElements.Add(e);
                return (e.ElementId, null);
            }));

        g.MapGet("/sensors/{sensorId:guid}/installations", async (HttpContext http, Guid sensorId, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            var rows = await (from i in db.InstallationVersions.AsNoTracking()
                              join p in db.MonitoringPoints.AsNoTracking() on i.PointId equals p.PointId
                              where i.SensorId == sensorId && i.SupersededAt == null
                              orderby i.EffectiveFrom
                              select new { i, p.ProjectId }).ToListAsync(ct);
            var visible = rows.Where(x => scope.CanRead(x.ProjectId)).ToList();
            if (visible.Count == 0 && !scope.IsAitogy) return ApiProblem.NotFound(http);
            return Results.Ok(visible.Select(x => new InstallationDto(x.i.InstallationVersionId, x.i.PointId, x.i.SensorId, x.i.ElementId, x.i.EffectiveFrom, x.i.EffectiveTo)));
        });

        g.MapPost("/sensors/{sensorId:guid}/installations", async (HttpContext http, Guid sensorId, InstallRequest r, AitoDbContext db, AccessService svc, CancellationToken ct) =>
        {
            var point = await db.MonitoringPoints.AsNoTracking().SingleOrDefaultAsync(p => p.PointId == r.PointId, ct);
            return await AitogyWrite(http, db, svc, ct, "installation.create", point?.ProjectId, async () =>
            {
                if (point is null) return (null, "Điểm quan trắc không tồn tại.");
                var from = r.EffectiveFrom.ToUniversalTime();
                foreach (var open in await db.InstallationVersions.Where(i => i.SensorId == sensorId && i.ElementId == r.ElementId && i.SupersededAt == null && i.EffectiveTo == null && i.EffectiveFrom < from).ToListAsync(ct))
                    open.EffectiveTo = from; // tháo khỏi vị trí cũ tại thời điểm lắp mới (TC-06)
                var i = new InstallationVersion { InstallationVersionId = Guid.CreateVersion7(), PointId = r.PointId, SensorId = sensorId, ElementId = r.ElementId, EffectiveFrom = from, RecordedAt = DateTimeOffset.UtcNow, ChangeReason = Reasons.Or(r.Reason), ChangedBy = http.User.AccountId().ToString() };
                db.InstallationVersions.Add(i);
                return (i.InstallationVersionId, null);
            });
        });

        g.MapPost("/projects/{projectId:guid}/measurements", async (HttpContext http, Guid projectId, CreateMeasurementRequest r, AitoDbContext db, AccessService svc, CancellationToken ct) =>
        {
            var q = await db.QuantityDefinitions.AsNoTracking().SingleOrDefaultAsync(x => x.Code == r.QuantityCode, ct);
            return await AitogyWrite(http, db, svc, ct, "measurement.create", projectId, () =>
            {
                if (Blank(r.Code)) return (null, "Thiếu mã đại lượng.");
                if (q is null) return (null, $"Định nghĩa đại lượng '{r.QuantityCode}' không tồn tại.");
                var m = new Measurement { MeasurementId = Guid.CreateVersion7(), ProjectId = projectId, PointId = r.PointId, QuantityId = q.QuantityId, Code = r.Code.Trim() };
                db.Measurements.Add(m);
                return (m.MeasurementId, null);
            });
        });

        g.MapPost("/projects/{projectId:guid}/signal-sources", async (HttpContext http, Guid projectId, CreateSignalSourceRequest r, AitoDbContext db, AccessService svc, CancellationToken ct) =>
        {
            var identity = await db.SourceIdentities.AsNoTracking().SingleOrDefaultAsync(x => x.SourceIdentityId == r.SourceIdentityId, ct);
            return await AitogyWrite(http, db, svc, ct, "signal_source.create", projectId, () =>
            {
                if (r.Kind is not ("VIA_CHANNEL" or "DIRECT")) return (null, "kind phải là VIA_CHANNEL hoặc DIRECT.");
                if (identity is null || identity.ProjectId != projectId) return (null, "Danh tính máy không thuộc dự án này.");
                var s = new SignalSource { SignalSourceId = Guid.CreateVersion7(), ProjectId = projectId, SourceIdentityId = r.SourceIdentityId, Kind = r.Kind };
                db.SignalSources.Add(s);
                return (s.SignalSourceId, null);
            });
        });

        g.MapGet("/signal-sources/{id:guid}/mappings", async (HttpContext http, Guid id, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var src = await db.SignalSources.AsNoTracking().SingleOrDefaultAsync(s => s.SignalSourceId == id, ct);
            if (scope is null || src is null || !scope.CanRead(src.ProjectId)) return ApiProblem.NotFound(http);
            return Results.Ok(await db.SourceMappingVersions.AsNoTracking().Where(m => m.SignalSourceId == id && m.SupersededAt == null)
                .OrderBy(m => m.EffectiveFrom)
                .Select(m => new MappingDto(m.MappingVersionId, m.SignalSourceId, m.MeasurementId, m.ChannelId, m.SensorId, m.EffectiveFrom, m.EffectiveTo, m.Revision))
                .ToListAsync(ct));
        });

        g.MapPost("/signal-sources/{id:guid}/mappings", async (HttpContext http, Guid id, CreateMappingRequest r, AitoDbContext db, AccessService svc, CancellationToken ct) =>
        {
            var src = await db.SignalSources.AsNoTracking().SingleOrDefaultAsync(s => s.SignalSourceId == id, ct);
            // RS-07: kiểm trùng (trả mã phép đo / kênh đang dùng) chỉ sau khi đã có quyền ghi dự án và phép đo thuộc đúng dự án –
            // trước đây chạy trước kiểm quyền → ai đăng nhập cũng dò được thông tin phép đo của dự án khác.
            if (src is not null && await http.ScopeAsync() is { IsAitogy: true } sc && sc.CanRead(src.ProjectId)
                && await db.Measurements.AnyAsync(x => x.MeasurementId == r.MeasurementId && x.ProjectId == src.ProjectId, ct)
                && await StationEndpoints.MeasurementInUseAsync(db, r.MeasurementId, r.EffectiveFrom, id, ct) is { } used)
                return ApiProblem.Of(http, 409, "MEASUREMENT_IN_USE", used);
            return await AitogyWrite(http, db, svc, ct, "mapping.create", src?.ProjectId, async () =>
            {
                if (src is null) return (null, "Nguồn tín hiệu không tồn tại.");
                if (string.IsNullOrWhiteSpace(r.Reason)) return (null, "Đổi phép đo làm thay đổi số liệu – cần lý do.");
                if (!await db.Measurements.AnyAsync(x => x.MeasurementId == r.MeasurementId && x.ProjectId == src.ProjectId, ct)) return (null, "Phép đo không thuộc dự án của nguồn tín hiệu.");
                var from = r.EffectiveFrom.ToUniversalTime();
                var open = await db.SourceMappingVersions.Where(m => m.SignalSourceId == id && m.SupersededAt == null && m.EffectiveTo == null && m.EffectiveFrom < from).ToListAsync(ct);
                foreach (var o in open) o.EffectiveTo = from; // đổi ánh xạ: đóng bản cũ tại thời điểm đổi (TC-07)
                var rev = (await db.SourceMappingVersions.Where(m => m.SignalSourceId == id).MaxAsync(m => (int?)m.Revision, ct) ?? 0) + 1;
                var m = new SourceMappingVersion { MappingVersionId = Guid.CreateVersion7(), SignalSourceId = id, MeasurementId = r.MeasurementId, ChannelId = r.ChannelId, SensorId = r.SensorId, EffectiveFrom = from, RecordedAt = DateTimeOffset.UtcNow, Revision = rev, ChangeReason = r.Reason, ChangedBy = http.User.AccountId().ToString() };
                db.SourceMappingVersions.Add(m);
                return (m.MappingVersionId, null);
            });
        });

        return app;
    }

    private static bool Blank(params string?[] v) => v.Any(string.IsNullOrWhiteSpace);

    private static IResult? MapDbError(HttpContext http, DbUpdateException ex) => ex.InnerException is not PostgresException pg ? null : pg.SqlState switch
    {
        PostgresErrorCodes.ExclusionViolation => ApiProblem.Of(http, 409, "TEMPORAL_OVERLAP", "Khoảng hiệu lực chồng lấn với bản đang ghi nhận."),
        PostgresErrorCodes.UniqueViolation => ApiProblem.Of(http, 409, "VERSION_CONFLICT", "Đã tồn tại bản ghi trùng định danh."),
        PostgresErrorCodes.CheckViolation => ApiProblem.Of(http, 422, "VALIDATION_ERROR", pg.MessageText),
        PostgresErrorCodes.ForeignKeyViolation => ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Tham chiếu tới đối tượng không tồn tại."),
        _ => null,
    };

    private static Task<IResult> AitogyWrite(HttpContext http, AitoDbContext db, AccessService svc, CancellationToken ct, string action, Guid? projectId,
        Func<(Guid? Id, string? Error)> build) => AitogyWrite(http, db, svc, ct, action, projectId, () => Task.FromResult(build()));

    /// <summary>Chỉ AITOGY; ghi trong giao dịch kèm audit; ánh xạ lỗi ràng buộc CSDL thành mã API.</summary>
    private static async Task<IResult> AitogyWrite(HttpContext http, AitoDbContext db, AccessService svc, CancellationToken ct, string action, Guid? projectId,
        Func<Task<(Guid? Id, string? Error)>> build)
    {
        var scope = await http.ScopeAsync();
        if (scope is null) return Results.Unauthorized();
        if (!scope.IsAitogy) return projectId is { } p && scope.CanRead(p) ? ApiProblem.Forbidden(http) : ApiProblem.NotFound(http);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var (id, error) = await build();
        if (error is not null) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", error);
        svc.Audit(scope.AccountId.ToString(), action, action.Split('.')[0], id, projectId, null, http.TraceIdentifier);
        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (MapDbError(http, ex) is { } mapped)
        {
            return mapped; // lỗi CSDL không thuộc danh sách dưới đây KHÔNG bị bắt – đi tiếp nguyên vẹn
        }
        return Results.Created((string?)null, new IdDto(id!.Value));
    }
}
