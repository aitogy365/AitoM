using System.Text.Json;
using AitoMonitoring.Infrastructure.Access;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.Access;

public sealed record QuantityDto(Guid QuantityId, string Code, string Dimension, string CanonicalUnit);
public sealed record CreateQuantityRequest(string Code, string Dimension, string CanonicalUnit);
public sealed record ChannelDto(Guid ChannelId, string ChannelCode, string? SignalKind);
public sealed record DataloggerDto(Guid DataloggerId, string Manufacturer, string ModelCode, string SerialNumber, string? FirmwareVersion, string Status,
    string? ProfileCode, string? Transport, JsonElement? ConnectionConfig, string? ClockTimezone, Guid? StationId, string? StationCode, Guid? ProjectId,
    IReadOnlyList<ChannelDto> Channels);
public sealed record SourceIdentityDto(Guid SourceIdentityId, string DisplayName, string Status, DateTimeOffset? RevokedAt, DateTimeOffset? LastHeartbeatAt);
public sealed record MeasurementDto(Guid MeasurementId, string Code, string QuantityCode, string Dimension, string CanonicalUnit, Guid? PointId);
public sealed record SignalLinkDto(Guid SignalSourceId, Guid SourceIdentityId, string Kind, Guid? MeasurementId, string? MeasurementCode, Guid? ChannelId,
    string? ChannelCode, string? DataloggerSerial, DateTimeOffset? EffectiveFrom, DateTimeOffset? EffectiveTo, int? Revision);
public sealed record CreateSignalLinkRequest(Guid SourceIdentityId, Guid ChannelId, Guid MeasurementId, DateTimeOffset EffectiveFrom, string Reason);

/// <summary>
/// Menu 05 – Trạm &amp; Thiết bị (SRS Ch.04, REQ-STA): API đọc cho 3 tab và nối kênh → phép đo trong một giao dịch.
/// Chỉ tài khoản AITOGY (Viewer không có Menu 05 – REQ-ARC-002). Danh mục đại lượng nguồn: chỉ nhận đơn vị gốc đã đăng ký đúng thứ nguyên.
/// </summary>
public static class StationEndpoints
{
    public static IEndpointRouteBuilder MapStationEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        g.MapGet("/quantities", async (HttpContext http, AitoDbContext db, CancellationToken ct) =>
            await Admin(http) is { } deny ? deny : Results.Ok(await db.QuantityDefinitions.AsNoTracking().OrderBy(q => q.Code)
                .Select(q => new QuantityDto(q.QuantityId, q.Code, q.Dimension, q.CanonicalUnit)).ToListAsync(ct)));

        g.MapGet("/units", async (HttpContext http, AitoDbContext db, CancellationToken ct) =>
            await Admin(http) is { } deny ? deny : Results.Ok(await db.Units.AsNoTracking().OrderBy(u => u.Dimension).ThenBy(u => u.Code)
                .Select(u => new { u.Code, u.Dimension, u.NameVi, u.NameEn }).ToListAsync(ct)));

        g.MapPost("/quantities", async (HttpContext http, CreateQuantityRequest r, AitoDbContext db, AccessService svc, CancellationToken ct) =>
        {
            if (await Admin(http) is { } deny) return deny;
            var code = r.Code?.Trim() ?? "";
            if (code.Length is 0 or > 64) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Mã đại lượng 1–64 ký tự.");
            var unit = await db.Units.AsNoTracking().SingleOrDefaultAsync(u => u.Code == r.CanonicalUnit, ct);
            if (unit is null) return ApiProblem.Of(http, 422, "UNIT_NOT_REGISTERED", "Đơn vị gốc chưa có trong danh mục đơn vị.");
            if (unit.Dimension != r.Dimension) return ApiProblem.Of(http, 422, "UNIT_DIMENSION_MISMATCH", $"Đơn vị {unit.Code} thuộc thứ nguyên {unit.Dimension}.");
            if (await db.QuantityDefinitions.AnyAsync(q => q.Code == code, ct)) return ApiProblem.Of(http, 409, "VERSION_CONFLICT", "Mã đại lượng đã tồn tại.");
            var q = new QuantityDefinition { QuantityId = Guid.CreateVersion7(), Code = code, Dimension = unit.Dimension, CanonicalUnit = unit.Code };
            db.QuantityDefinitions.Add(q);
            svc.Audit((await http.ScopeAsync())!.AccountId.ToString(), "quantity.create", "quantity_definition", q.QuantityId, null, new { q.Code, q.Dimension, q.CanonicalUnit }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/quantities/{q.QuantityId}", new QuantityDto(q.QuantityId, q.Code, q.Dimension, q.CanonicalUnit));
        });

        // Thiết bị: toàn bộ datalogger (kể cả chưa gán trạm) kèm trạm hiện hành → AITOGY gán vào dự án.
        g.MapGet("/dataloggers", async (HttpContext http, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } deny) return deny;
            var now = clock.GetUtcNow();
            var loggers = await db.Dataloggers.AsNoTracking().OrderBy(d => d.Manufacturer).ThenBy(d => d.SerialNumber).ToListAsync(ct);
            var channels = await db.PhysicalChannels.AsNoTracking().OrderBy(c => c.ChannelCode).ToListAsync(ct);
            var current = await (from a in db.StationDeviceAssignments.AsNoTracking()
                                 join s in db.Stations.AsNoTracking() on a.StationId equals s.StationId
                                 where a.DeviceKind == "DATALOGGER" && a.SupersededAt == null && a.EffectiveFrom <= now && (a.EffectiveTo == null || a.EffectiveTo > now)
                                 select new { a.DeviceId, s.StationId, s.Code, s.ProjectId }).ToListAsync(ct);
            return Results.Ok(loggers.Select(d =>
            {
                var at = current.FirstOrDefault(c => c.DeviceId == d.DataloggerId);
                return new DataloggerDto(d.DataloggerId, d.Manufacturer, d.ModelCode, d.SerialNumber, d.FirmwareVersion, d.Status, d.ProfileCode, d.Transport,
                    d.ConnectionConfig?.RootElement.Clone(), d.ClockTimezone, at?.StationId, at?.Code, at?.ProjectId,
                    channels.Where(c => c.DataloggerId == d.DataloggerId).Select(c => new ChannelDto(c.ChannelId, c.ChannelCode, c.SignalKind)).ToList());
            }));
        });

        g.MapGet("/projects/{projectId:guid}/source-identities", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http) is { } deny) return deny;
            var health = await db.CollectorHealth.AsNoTracking().Where(h => h.ProjectId == projectId).ToDictionaryAsync(h => h.SourceIdentityId, h => h.ReceivedAt, ct);
            var list = await db.SourceIdentities.AsNoTracking().Where(s => s.ProjectId == projectId).OrderBy(s => s.DisplayName).ToListAsync(ct);
            return Results.Ok(list.Select(s => new SourceIdentityDto(s.SourceIdentityId, s.DisplayName, s.Status, s.RevokedAt,
                health.TryGetValue(s.SourceIdentityId, out var h) ? h : null)));
        });

        g.MapGet("/projects/{projectId:guid}/measurements", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
            await Admin(http) is { } deny ? deny : Results.Ok(await (from m in db.Measurements.AsNoTracking()
                                                                     join q in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals q.QuantityId
                                                                     where m.ProjectId == projectId
                                                                     orderby m.Code
                                                                     select new MeasurementDto(m.MeasurementId, m.Code, q.Code, q.Dimension, q.CanonicalUnit, m.PointId)).ToListAsync(ct)));

        g.MapGet("/projects/{projectId:guid}/signal-links", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http) is { } deny) return deny;
            var rows = await (from s in db.SignalSources.AsNoTracking()
                              where s.ProjectId == projectId
                              join m in db.SourceMappingVersions.AsNoTracking().Where(x => x.SupersededAt == null) on s.SignalSourceId equals m.SignalSourceId into mj
                              from m in mj.DefaultIfEmpty()
                              join me in db.Measurements.AsNoTracking() on m.MeasurementId equals me.MeasurementId into mej
                              from me in mej.DefaultIfEmpty()
                              join c in db.PhysicalChannels.AsNoTracking() on m.ChannelId equals c.ChannelId into cj
                              from c in cj.DefaultIfEmpty()
                              join d in db.Dataloggers.AsNoTracking() on c.DataloggerId equals d.DataloggerId into dj
                              from d in dj.DefaultIfEmpty()
                              orderby d.SerialNumber, c.ChannelCode, me.Code, m.EffectiveFrom
                              select new SignalLinkDto(s.SignalSourceId, s.SourceIdentityId, s.Kind, m == null ? null : m.MeasurementId, me == null ? null : me.Code,
                                  m == null ? null : m.ChannelId, c == null ? null : c.ChannelCode, d == null ? null : d.SerialNumber,
                                  m == null ? null : m.EffectiveFrom, m == null ? null : m.EffectiveTo, m == null ? null : m.Revision)).ToListAsync(ct);
            return Results.Ok(rows);
        });

        // Nối kênh vật lý → phép đo cho một danh tính collector: tạo SignalSource (VIA_CHANNEL) + mapping trong MỘT giao dịch.
        g.MapPost("/projects/{projectId:guid}/signal-links", async (HttpContext http, Guid projectId, CreateSignalLinkRequest r, AitoDbContext db,
            AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } deny) return deny;
            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(r.Reason)) errors.Add("Cần lý do");
            var identity = await db.SourceIdentities.AsNoTracking().SingleOrDefaultAsync(s => s.SourceIdentityId == r.SourceIdentityId, ct);
            if (identity is null || identity.ProjectId != projectId || identity.Status != "active") errors.Add("Danh tính collector không thuộc dự án hoặc đã thu hồi");
            var measurement = await db.Measurements.AsNoTracking().SingleOrDefaultAsync(m => m.MeasurementId == r.MeasurementId, ct);
            if (measurement is null || measurement.ProjectId != projectId) errors.Add("Phép đo không thuộc dự án");
            var channel = await db.PhysicalChannels.AsNoTracking().SingleOrDefaultAsync(c => c.ChannelId == r.ChannelId, ct);
            if (channel is null) errors.Add("Kênh không tồn tại");
            else
            {
                // Kênh phải thuộc datalogger đang gán vào một trạm của CHÍNH dự án này (chống nối chéo dự án).
                var now = clock.GetUtcNow();
                var inProject = await (from a in db.StationDeviceAssignments.AsNoTracking()
                                       join s in db.Stations.AsNoTracking() on a.StationId equals s.StationId
                                       where a.DeviceKind == "DATALOGGER" && a.DeviceId == channel.DataloggerId && a.SupersededAt == null
                                             && a.EffectiveFrom <= now && (a.EffectiveTo == null || a.EffectiveTo > now) && s.ProjectId == projectId
                                       select a).AnyAsync(ct);
                if (!inProject) errors.Add("Datalogger của kênh chưa được gán vào trạm thuộc dự án này");
            }
            if (errors.Count > 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Không nối được kênh.", errors);
            // Cùng kênh + cùng thứ nguyên đã có nguồn đang hiệu lực → mơ hồ, collector sẽ không gửi được.
            var dim = await db.QuantityDefinitions.AsNoTracking().Where(q => q.QuantityId == measurement!.QuantityId).Select(q => q.Dimension).SingleAsync(ct);
            var clash = await (from m in db.SourceMappingVersions.AsNoTracking()
                               join me in db.Measurements.AsNoTracking() on m.MeasurementId equals me.MeasurementId
                               join q in db.QuantityDefinitions.AsNoTracking() on me.QuantityId equals q.QuantityId
                               where m.ChannelId == r.ChannelId && m.SupersededAt == null && q.Dimension == dim
                                     && (m.EffectiveTo == null || m.EffectiveTo > r.EffectiveFrom)
                               select m).AnyAsync(ct);
            if (clash) return ApiProblem.Of(http, 409, "TEMPORAL_OVERLAP", $"Kênh này đã có nguồn '{dim}' đang hiệu lực – đổi ánh xạ thay vì tạo nguồn mới.");
            if (await MeasurementInUseAsync(db, r.MeasurementId, r.EffectiveFrom, null, ct) is { } used)
                return ApiProblem.Of(http, 409, "MEASUREMENT_IN_USE", used);

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var scope = (await http.ScopeAsync())!;
            var src = new SignalSource { SignalSourceId = Guid.CreateVersion7(), ProjectId = projectId, SourceIdentityId = r.SourceIdentityId, Kind = "VIA_CHANNEL" };
            db.SignalSources.Add(src);
            await db.SaveChangesAsync(ct);
            var map = new SourceMappingVersion
            {
                MappingVersionId = Guid.CreateVersion7(), SignalSourceId = src.SignalSourceId, MeasurementId = r.MeasurementId, ChannelId = r.ChannelId,
                EffectiveFrom = r.EffectiveFrom.ToUniversalTime(), RecordedAt = clock.GetUtcNow(), Revision = 1, ChangeReason = r.Reason.Trim(), ChangedBy = scope.AccountId.ToString(),
            };
            db.SourceMappingVersions.Add(map);
            svc.Audit(scope.AccountId.ToString(), "signal_link.create", "signal_source", src.SignalSourceId, projectId,
                new { r.ChannelId, r.MeasurementId, r.EffectiveFrom, r.SourceIdentityId, reason = r.Reason.Trim() }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Created($"/api/v1/signal-sources/{src.SignalSourceId}", new IdDto(src.SignalSourceId));
        });

        return app;
    }

    /// <summary>
    /// Một phép đo chỉ nhận số liệu từ MỘT kênh tại một thời điểm (hai cảm biến cùng ghi một chuỗi → xung đột mẫu, trộn số liệu).
    /// Trả thông báo khi phép đo đã có ánh xạ đang hiệu lực từ nguồn khác <paramref name="exceptSource"/>.
    /// </summary>
    internal static async Task<string?> MeasurementInUseAsync(AitoDbContext db, Guid measurementId, DateTimeOffset from, Guid? exceptSource, CancellationToken ct)
    {
        var at = from.ToUniversalTime();
        var other = await (from m in db.SourceMappingVersions.AsNoTracking()
                           join c in db.PhysicalChannels.AsNoTracking() on m.ChannelId equals c.ChannelId into cj
                           from c in cj.DefaultIfEmpty()
                           join me in db.Measurements.AsNoTracking() on m.MeasurementId equals me.MeasurementId
                           where m.MeasurementId == measurementId && m.SupersededAt == null && (m.EffectiveTo == null || m.EffectiveTo > at)
                                 && (exceptSource == null || m.SignalSourceId != exceptSource)
                           select new { me.Code, Channel = c == null ? null : c.ChannelCode }).FirstOrDefaultAsync(ct);
        return other is null ? null
            : $"Phép đo '{other.Code}' đang nhận số liệu từ kênh '{other.Channel ?? "?"}'. Mỗi phép đo chỉ một kênh tại một thời điểm – tạo phép đo mới cho kênh này.";
    }

    private static async Task<IResult?> Admin(HttpContext http)
    {
        var scope = await http.ScopeAsync();
        if (scope is null) return Results.Unauthorized();
        return scope.IsAitogy ? null : ApiProblem.Forbidden(http);
    }
}
