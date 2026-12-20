using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Access;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Geo;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AitoGSM.Api.BanDo;

public sealed record CreateGeometryRequest(string ObjectKind, Guid ObjectId, string Kind, string SourceCrs, double East, double North, double? Elevation,
    string? ElevationType, string? VerticalDatum, double? AccuracyM, string Method, string SourceDoc, DateTimeOffset? SourceDate, DateTimeOffset EffectiveFrom, string? Note);
public sealed record CreateDepthRequest(Guid PointId, Guid SensorId, Guid? ElementId, double MeasuredDepthM, double? TipElevationM, string? VerticalDatum,
    bool Inclined, string SourceDoc, DateTimeOffset EffectiveFrom, string? Note);
public sealed record CreateLocalCrsRequest(string Code, string Name, string ProjDefinition, string SourceDoc, double ProbeEast, double ProbeNorth);
public sealed record ApproveLocalCrsRequest(string VerificationNote);
public sealed record GeoDecisionRequest(string? Reason);
public sealed record CreateImportRequest(string Format, string FileName, string ContentBase64, string? SourceCrs, string Kind, string Method, string SourceDoc,
    DateTimeOffset? SourceDate, DateTimeOffset EffectiveFrom);

/// <summary>
/// GIS-W1 – API bản đồ (GIS_CORE R01, GIS-R03, GIS-R05; QĐ-GIS-01…05 duyệt 23/11/2026).
/// Đọc: mọi tài khoản có quyền dự án; 404 đồng nhất chống dò ID (GISR05-SRS-003/004); không cache dùng chung (GISR05-ICD-008).
/// Chỉ trả marker cho vị trí ĐÃ DUYỆT, còn hiệu lực tại asOf và đã chuyển WGS84 có căn cứ; còn lại vào danh sách chưa định vị (GISR01-ICD-005).
/// Bốn trục trạng thái tách riêng; Cảnh báo/QA chưa có lõi → trả "chưa có", không tô xanh giả (GISR05-SRS-019/024).
/// Ghi: chỉ AITOGY; mọi phiên bản cần duyệt, người duyệt khác người nhập khi có ≥ 2 quản trị (như G3).
/// </summary>
public static partial class GisEndpoints
{
    private static readonly string[] ObjectKinds = ["POINT", "STATION"];
    private static readonly string[] Kinds = ["DESIGN", "AS_BUILT"];
    private static readonly string[] ElevationTypes = ["ENGINEERING", "ELLIPSOIDAL"];
    /// <summary>Lỗi đầu vào chặn ngay; lỗi thiếu căn cứ chuyển (datum, hệ địa phương chưa duyệt) vẫn lưu nhưng ở danh sách chưa định vị (GISR05-SRS-007).</summary>
    private static readonly string[] QuarantineCodes = ["NO_DATUM_TRANSFORM", "LOCAL_CRS_NOT_APPROVED"];
    private const int MaxFeatures = 5000;
    private const int MaxImportBytes = 5 * 1024 * 1024;
    private const int MaxImportRows = 5000;

    public static IEndpointRouteBuilder MapGisEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites()
            .AddEndpointFilter(async (ctx, next) => { ctx.HttpContext.Response.Headers.CacheControl = "private, no-store"; return await next(ctx); });

        // ---------------------------------------------------------------- đọc
        g.MapGet("/projects/{projectId:guid}/map/crs", async (HttpContext http, Guid projectId, GeoService geo, CancellationToken ct) =>
            await ReadScope(http, projectId) ?? Results.Ok(await geo.CatalogAsync(ct)));

        // GD-6 (hồ sơ giao diện v3 – 2.2, 22): tìm theo tọa độ VN-2000 / UTM – đổi sang kinh độ, vĩ độ để bay tới. Không ghi crs → hệ dùng nhiều nhất trong hồ sơ tọa độ của dự án.
        g.MapGet("/projects/{projectId:guid}/map/locate", async (HttpContext http, Guid projectId, double east, double north, string? crs, AitoDbContext db, GeoService geo, CancellationToken ct) =>
        {
            if (await ReadScope(http, projectId) is { } d) return d;
            var code = string.IsNullOrWhiteSpace(crs)
                ? await db.GeometryVersions.AsNoTracking().Where(x => x.ProjectId == projectId).GroupBy(x => x.SourceCrs).OrderByDescending(x => x.Count()).Select(x => x.Key).FirstOrDefaultAsync(ct)
                : crs.Trim();
            if (string.IsNullOrWhiteSpace(code)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Dự án chưa có hồ sơ tọa độ – không biết hệ tọa độ để đổi; ghi tọa độ dạng vĩ độ, kinh độ.");
            var t = await geo.TransformAsync(code, east, north, ct);
            if (t.Lon is null || t.Lat is null) return ApiProblem.Of(http, 422, t.ErrorCode ?? "TRANSFORM_FAILED", t.Note);
            return Results.Ok(new { lon = t.Lon, lat = t.Lat, crs = code, note = t.Note });
        });

        g.MapGet("/projects/{projectId:guid}/map/layers", async (HttpContext http, Guid projectId, AitoDbContext db, IConfiguration cfg, TimeProvider clock, CancellationToken ct) =>
        {
            if (await ReadScope(http, projectId) is { } d) return d;
            var now = clock.GetUtcNow();
            var located = await Effective(db, projectId, now).Where(x => x.Wgs84Lon != null).GroupBy(x => x.ObjectKind).Select(x => new { x.Key, N = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
            var points = await db.MonitoringPoints.CountAsync(p => p.ProjectId == projectId, ct);
            var stations = await db.Stations.CountAsync(s => s.ProjectId == projectId, ct);
            var basemap = BasemapEndpoints.TilesInfo(cfg).Exists;
            object L(string id, string group, string name, bool available, bool defaultOn, string? note, object? extra = null) =>
                new { layerId = id, group, name, available, defaultOn = available && defaultOn, note, extra };
            return Results.Ok(new
            {
                projectId, generatedAt = now,
                layers = new[]
                {
                    L("L01", "NEN", "Nền đường và địa danh", basemap, true,
                        basemap ? BasemapEndpoints.Attribution + ", không gọi máy chủ tile cộng đồng" : "Chưa cài tệp bản đồ nền tự lưu trên máy chủ (QĐ-GIS-01)"),
                    L("L02", "NEN", "Ảnh vệ tinh / ảnh trực giao", BasemapEndpoints.SatelliteInfo(cfg).Exists, false,
                        BasemapEndpoints.SatelliteInfo(cfg).Exists ? "Ảnh tự lưu trên máy chủ (nút Nền bản đồ)" : "Cần nguồn có giấy phép – đặt tệp ve-tinh.pmtiles vào thư mục bản đồ nền"),
                    L("L03", "NEN", "Địa hình / đường đồng mức", false, false, "Cần bản đồ khảo sát đã kiểm chứng – đợt sau"),
                    L("L04", "CONG_TRINH", "Ranh giới dự án / vùng quản lý", false, false, "Chưa có dữ liệu ranh giới"),
                    L("L05", "CONG_TRINH", "Công trình", false, false, "Chưa có dữ liệu công trình"),
                    L("L06", "QUAN_TRAC", "Điểm quan trắc kỹ thuật", true, true, "Chỉ điểm có vị trí đã duyệt",
                        new { total = points, located = located.GetValueOrDefault("POINT"), unlocated = points - located.GetValueOrDefault("POINT") }),
                    L("L07", "QUAN_TRAC", "Trạm/DAQ", true, false, "Mạng logic, không phải tuyến cáp thực",
                        new { total = stations, located = located.GetValueOrDefault("STATION"), unlocated = stations - located.GetValueOrDefault("STATION") }),
                    L("L08", "CONG_TRINH", "Mặt cắt / tuyến đo / hố khoan", false, false, "Đợt sau"),
                    L("L09", "TRANG_THAI", "Trạng thái và cảnh báo", true, true, "Bốn trục tách riêng; Cảnh báo (M15) và Chất lượng (Analytics) chưa có lõi – hiển thị 'chưa có'"),
                    L("L10", "QUAN_TRAC", "Kết quả theo thời gian", false, false, "Đợt GIS-W3"),
                    L("L11", "CONG_TRINH", "Bản đồ kỹ thuật CAD/GIS", false, false, "Cần thẩm định CRS – đợt sau"),
                    L("L12", "TRANG_THAI", "Phụ trợ dự án", false, false, "Đợt sau"),
                },
            });
        });

        g.MapGet("/projects/{projectId:guid}/map/features", async (HttpContext http, Guid projectId, string? bbox, DateTimeOffset? asOf, string? layers, int? limit,
            AitoDbContext db, TimeProvider clock, AitoGSM.Infrastructure.Alarms.AlarmService alarms, CancellationToken ct) =>
        {
            if (await ReadScope(http, projectId) is { } d) return d;
            var at = (asOf ?? clock.GetUtcNow()).ToUniversalTime();
            var kinds = (layers ?? "L06,L07").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l switch { "L06" => "POINT", "L07" => "STATION", _ => null }).OfType<string>().Distinct().ToList();
            var take = Math.Clamp(limit ?? 2000, 1, MaxFeatures);
            var q = Effective(db, projectId, at).Where(x => x.Wgs84Lon != null && kinds.Contains(x.ObjectKind));
            if (bbox is not null)
            {
                if (ParseBbox(bbox) is not { } b) return Bad(http, "bbox phải là minLon,minLat,maxLon,maxLat (WGS84, min < max).");
                q = q.Where(x => x.Wgs84Lon >= b[0] && x.Wgs84Lon <= b[2] && x.Wgs84Lat >= b[1] && x.Wgs84Lat <= b[3]);
            }
            var geoms = await q.OrderBy(x => x.ObjectId).Take(take + 1).ToListAsync(ct);
            var truncated = geoms.Count > take;
            if (truncated) geoms.RemoveAt(geoms.Count - 1);
            var info = await ObjectInfo(db, projectId, geoms.Select(x => x.ObjectId).ToList(), at, ct);
            var alarmBy = await AlarmByPoint(projectId, at, db, alarms, clock, ct);
            var axes = await PointHealth.ForPointsAsync(db, projectId, geoms.Where(x => x.ObjectKind == "POINT").Select(x => x.ObjectId).ToList(),
                info.ToDictionary(k => k.Key, v => v.Value.MeasuredAt), at, clock.GetUtcNow(), ct);
            var features = geoms.Where(x => info.ContainsKey(x.ObjectId)).Select(x => Feature(x, info[x.ObjectId], at, alarmBy.GetValueOrDefault(x.ObjectId), axes.GetValueOrDefault(x.ObjectId))).ToList();
            return Results.Ok(new { type = "FeatureCollection", projectId, asOf = at, truncated, limit = take, features });
        });

        g.MapGet("/projects/{projectId:guid}/map/unlocated", async (HttpContext http, Guid projectId, DateTimeOffset? asOf, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (await ReadScope(http, projectId) is { } d) return d;
            var at = (asOf ?? clock.GetUtcNow()).ToUniversalTime();
            var objs = await db.MonitoringPoints.AsNoTracking().Where(p => p.ProjectId == projectId).Select(p => new { Id = p.PointId, Kind = "POINT", p.Code, p.Name })
                .Concat(db.Stations.AsNoTracking().Where(s => s.ProjectId == projectId).Select(s => new { Id = s.StationId, Kind = "STATION", s.Code, s.Name }))
                .ToListAsync(ct);
            var all = await db.GeometryVersions.AsNoTracking().Where(x => x.ProjectId == projectId && x.SupersededAt == null).ToListAsync(ct);
            var rows = new List<object>();
            foreach (var o in objs.OrderBy(o => o.Kind).ThenBy(o => o.Code))
            {
                var mine = all.Where(x => x.ObjectId == o.Id).ToList();
                var eff = mine.FirstOrDefault(x => x.Status == ApprovalStatuses.Approved && x.EffectiveFrom <= at && (x.EffectiveTo == null || x.EffectiveTo > at));
                if (eff?.Wgs84Lon is not null) continue;
                var (reason, detail) = eff is not null ? ("NOT_TRANSFORMABLE", eff.TransformNote)
                    : mine.Any(x => x.Status == ApprovalStatuses.Draft) ? ("PENDING_APPROVAL", "Có vị trí đang chờ duyệt")
                    : mine.Any(x => x.Status == ApprovalStatuses.Approved) ? ("NOT_EFFECTIVE_AT_ASOF", "Không có vị trí đã duyệt hiệu lực tại thời điểm xem")
                    : ("NO_GEOMETRY", "Chưa có hồ sơ vị trí");
                rows.Add(new { objectKind = o.Kind, objectId = o.Id, o.Code, o.Name, reason, detail, geometry = (object?)null });
            }
            return Results.Ok(new { projectId, asOf = at, items = rows });
        });

        g.MapGet("/projects/{projectId:guid}/map/search", async (HttpContext http, Guid projectId, string? q, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (await ReadScope(http, projectId) is { } d) return d;
            var term = (q ?? "").Trim();
            if (term.Length is < 1 or > 100) return Bad(http, "Từ khóa 1–100 ký tự.");
            var like = "%" + term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            var found = await db.MonitoringPoints.AsNoTracking().Where(p => p.ProjectId == projectId && (EF.Functions.ILike(p.Code, like) || EF.Functions.ILike(p.Name, like)))
                .Select(p => new { Id = p.PointId, Kind = "POINT", p.Code, p.Name })
                .Concat(db.Stations.AsNoTracking().Where(s => s.ProjectId == projectId && (EF.Functions.ILike(s.Code, like) || EF.Functions.ILike(s.Name, like)))
                    .Select(s => new { Id = s.StationId, Kind = "STATION", s.Code, s.Name }))
                .OrderBy(x => x.Code).Take(50).ToListAsync(ct);
            var ids = found.Select(f => f.Id).ToList();
            var now = clock.GetUtcNow();
            var loc = await Effective(db, projectId, now).Where(x => ids.Contains(x.ObjectId) && x.Wgs84Lon != null).ToDictionaryAsync(x => x.ObjectId, ct);
            return Results.Ok(found.Select(f => new
            {
                objectKind = f.Kind, objectId = f.Id, f.Code, f.Name, located = loc.ContainsKey(f.Id),
                coordinates = loc.TryGetValue(f.Id, out var x) ? new[] { x.Wgs84Lon!.Value, x.Wgs84Lat!.Value } : null,
            }));
        });

        g.MapGet("/projects/{projectId:guid}/map/points/{pointId:guid}", async (HttpContext http, Guid projectId, Guid pointId, DateTimeOffset? asOf,
            AitoDbContext db, TimeProvider clock, AitoGSM.Infrastructure.Alarms.AlarmService alarms, SpatialValueQueries values, CancellationToken ct) =>
        {
            if (await ReadScope(http, projectId) is { } d) return d;
            var p = await db.MonitoringPoints.AsNoTracking().SingleOrDefaultAsync(x => x.PointId == pointId && x.ProjectId == projectId, ct);
            if (p is null) return ApiProblem.NotFound(http);
            var scope = (await http.ScopeAsync())!;
            var at = (asOf ?? clock.GetUtcNow()).ToUniversalTime();
            var history = await db.GeometryVersions.AsNoTracking().Where(x => x.ObjectId == pointId && x.ProjectId == projectId && x.SupersededAt == null
                    && (scope.IsAitogy || x.Status == ApprovalStatuses.Approved)).OrderByDescending(x => x.EffectiveFrom).ToListAsync(ct);
            var eff = history.FirstOrDefault(x => x.Status == ApprovalStatuses.Approved && x.EffectiveFrom <= at && (x.EffectiveTo == null || x.EffectiveTo > at));
            var sensors = await (from i in db.InstallationVersions.AsNoTracking()
                                 join s in db.PhysicalSensors.AsNoTracking() on i.SensorId equals s.SensorId
                                 join e in db.MeasurementElements.AsNoTracking() on i.ElementId equals e.ElementId into ej
                                 from e in ej.DefaultIfEmpty()
                                 where i.PointId == pointId && i.SupersededAt == null && i.EffectiveFrom <= at && (i.EffectiveTo == null || i.EffectiveTo > at)
                                 select new { i.SensorId, SerialNo = s.SerialNumber, s.ModelCode, ElementCode = e == null ? null : e.ElementCode }).ToListAsync(ct);
            var meas = await (from m in db.Measurements.AsNoTracking()
                              join qd in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals qd.QuantityId
                              where m.PointId == pointId
                              orderby m.Code
                              select new { m.MeasurementId, m.Code, Quantity = qd.Code, Unit = qd.CanonicalUnit }).ToListAsync(ct);
            // Theo cảm biến (QĐ 24/11/2026): không liệt kê số đọc thô đầu vào; giá trị kỹ thuật lấy mốc thời gian theo số đọc đầu vào của nó.
            var roles = await AitoGSM.Infrastructure.Setup.SensorRoleMap.LoadAsync(db, projectId, ct);
            meas = meas.Where(m => roles.Visible(m.MeasurementId)).ToList();
            var src = meas.ToDictionary(m => m.MeasurementId, m => roles.PrimaryOf.TryGetValue(m.MeasurementId, out var pr) ? pr : m.MeasurementId);
            var bySrc = await LastSamples(db, src.Values.Distinct().ToList(), at, ct);
            var last = src.Where(kv => bySrc.ContainsKey(kv.Value)).ToDictionary(kv => kv.Key, kv => bySrc[kv.Value]);
            var lastAll = last.Values.OrderByDescending(v => v.MeasuredAt).FirstOrDefault();
            // Giá trị gần nhất (27/11/2026 – chủ dự án: ô điểm chỉ có thời điểm, không thấy giá trị): cảm biến có công thức → giá trị kỹ thuật, còn lại → số đo.
            // Cùng nguồn trang Tổng quan; kho số liệu lỗi → bỏ giá trị, vẫn trả phần còn lại.
            Dictionary<Guid, (double? V, string Unit, string? Quality)> val = [];
            try
            {
                var ids = meas.Select(m => m.MeasurementId).ToList();
                foreach (var r in await values.LatestRawAsync(projectId, ids.Where(i => !roles.Outputs.Contains(i)).ToList(), at, at, ct))
                    val[r.MeasurementId] = (r.RawNumber, r.SourceUnit, null);
                foreach (var e in await values.LatestEngineeringAsync(projectId, ids.Where(i => roles.Outputs.Contains(i)).ToList(), at, at, ct))
                    val[e.MeasurementId] = (e.Value, e.Unit, e.Quality);
            }
            catch (Exception ex) when (ex is ClickHouseException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) { val = []; }
            return Results.Ok(new
            {
                projectId, asOf = at,
                point = new { p.PointId, p.Code, p.Name, p.PointType, p.StructureElement, p.Status },
                location = eff is null || eff.Wgs84Lon is null ? null : new { coordinates = new[] { eff.Wgs84Lon.Value, eff.Wgs84Lat!.Value }, crs = "EPSG:4326" },
                unlocatedReason = eff is null ? "NO_APPROVED_GEOMETRY" : eff.Wgs84Lon is null ? "NOT_TRANSFORMABLE" : null,
                geometry = eff is null ? null : Geometry(eff),
                geometryHistory = history.Select(Geometry),
                sensors,
                measurements = meas.Select(m => new
                {
                    m.MeasurementId, m.Code, m.Quantity, m.Unit,
                    measuredAt = last.TryGetValue(m.MeasurementId, out var l) ? l.MeasuredAt : (DateTimeOffset?)null,
                    receivedAt = last.TryGetValue(m.MeasurementId, out var l2) ? l2.ReceivedAt : (DateTimeOffset?)null,
                    value = val.TryGetValue(m.MeasurementId, out var v1) ? v1.V : null,
                    valueUnit = val.TryGetValue(m.MeasurementId, out var v2) ? v2.Unit : null,
                    valueQuality = val.TryGetValue(m.MeasurementId, out var v3) ? v3.Quality : null,
                }),
                status = Status(lastAll?.MeasuredAt, at, (await AlarmByPoint(projectId, at, db, alarms, clock, ct)).GetValueOrDefault(pointId),
                    (await PointHealth.ForPointsAsync(db, projectId, [pointId], new Dictionary<Guid, DateTimeOffset?> { [pointId] = lastAll?.MeasuredAt }, at, clock.GetUtcNow(), ct))
                        .GetValueOrDefault(pointId)),
            });
        });

        g.MapGet("/projects/{projectId:guid}/map/points/{pointId:guid}/depth", async (HttpContext http, Guid projectId, Guid pointId, DateTimeOffset? asOf,
            AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (await ReadScope(http, projectId) is { } d) return d;
            if (!await db.MonitoringPoints.AnyAsync(x => x.PointId == pointId && x.ProjectId == projectId, ct)) return ApiProblem.NotFound(http);
            var at = (asOf ?? clock.GetUtcNow()).ToUniversalTime();
            var depths = await (from x in db.DepthPositions.AsNoTracking()
                                join s in db.PhysicalSensors.AsNoTracking() on x.SensorId equals s.SensorId
                                join e in db.MeasurementElements.AsNoTracking() on x.ElementId equals e.ElementId into ej
                                from e in ej.DefaultIfEmpty()
                                where x.PointId == pointId && x.ProjectId == projectId && x.Status == ApprovalStatuses.Approved && x.SupersededAt == null
                                      && x.EffectiveFrom <= at && (x.EffectiveTo == null || x.EffectiveTo > at)
                                orderby x.MeasuredDepthM
                                select new { x, SerialNo = s.SerialNumber, s.ModelCode, ElementCode = e == null ? null : e.ElementCode }).ToListAsync(ct);
            var current = await db.InstallationVersions.AsNoTracking().Where(i => i.PointId == pointId && i.SupersededAt == null && i.EffectiveFrom <= at
                && (i.EffectiveTo == null || i.EffectiveTo > at)).Select(i => i.SensorId).Distinct().ToListAsync(ct);
            var withDepth = depths.Select(r => r.x.SensorId).ToHashSet();
            return Results.Ok(new
            {
                projectId, pointId, asOf = at,
                // R02-07: sơ đồ theo cao độ chỉ khi mọi đầu đo có cao độ + mốc; nếu không chỉ hiển thị theo MD.
                elevationVerified = depths.Count > 0 && depths.All(r => r.x.TipElevationM is not null && !string.IsNullOrEmpty(r.x.VerticalDatum)),
                items = depths.Select(r => new
                {
                    r.x.DepthId, r.x.SensorId, r.SerialNo, r.ModelCode, r.ElementCode, measuredDepthM = r.x.MeasuredDepthM, tipElevationM = r.x.TipElevationM,
                    r.x.VerticalDatum, r.x.Inclined, sourceDoc = r.x.SourceDoc, r.x.EffectiveFrom,
                }),
                sensorsWithoutDepth = current.Where(s => !withDepth.Contains(s)).ToList(),
            });
        });

        // ---------------------------------------------------------------- hệ tọa độ địa phương (AITOGY)
        g.MapGet("/local-crs", async (HttpContext http, AitoDbContext db, CancellationToken ct) =>
            await Admin(http) ?? Results.Ok(await db.LocalCrs.AsNoTracking().OrderBy(x => x.Code).ToListAsync(ct)));

        g.MapPost("/local-crs", async (HttpContext http, CreateLocalCrsRequest r, AitoDbContext db, GeoService geo, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var code = (r.Code ?? "").Trim();
            if (code.Length is < 2 or > 64 || !code.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')) return Bad(http, "Mã hệ 2–64 ký tự (chữ, số, - _ .).");
            if (string.IsNullOrWhiteSpace(r.Name) || string.IsNullOrWhiteSpace(r.SourceDoc) || string.IsNullOrWhiteSpace(r.ProjDefinition) || r.ProjDefinition.Length > 2000)
                return Bad(http, "Cần tên, định nghĩa PROJ (≤ 2000 ký tự) và tài liệu nguồn.");
            if (await db.LocalCrs.AnyAsync(x => x.Code == code, ct)) return ApiProblem.Of(http, 409, "DUPLICATE", "Mã hệ đã tồn tại.");
            if (await geo.ProbeProjAsync(r.ProjDefinition.Trim(), r.ProbeEast, r.ProbeNorth, ct) is { } err) return Bad(http, err);
            var l = new LocalCrs
            {
                Code = code, Name = r.Name.Trim(), ProjDefinition = r.ProjDefinition.Trim(), SourceDoc = r.SourceDoc.Trim(), Status = ApprovalStatuses.Draft,
                CreatedBy = Actor(http), CreatedAt = clock.GetUtcNow(),
            };
            db.LocalCrs.Add(l);
            svc.Audit(Actor(http), "local_crs.create", "local_crs", Guid.Empty, null, new { l.Code, l.Name, l.ProjDefinition, l.SourceDoc }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/local-crs/{code}", l);
        });

        // Duyệt cần kết quả kiểm chứng trên điểm khống chế ĐỘC LẬP (QĐ-GIS-02; GIS-D11).
        g.MapPost("/local-crs/{code}/approve", async (HttpContext http, string code, ApproveLocalCrsRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var l = await db.LocalCrs.SingleOrDefaultAsync(x => x.Code == code, ct);
            if (l is null) return ApiProblem.NotFound(http);
            if (l.Status != ApprovalStatuses.Draft) return Bad(http, "Chỉ quyết định được bản ở trạng thái DRAFT.");
            if (string.IsNullOrWhiteSpace(r.VerificationNote) || r.VerificationNote.Trim().Length < 20)
                return Bad(http, "Cần ghi kết quả kiểm chứng trên điểm khống chế độc lập (tên điểm, sai lệch, người kiểm).");
            if (await SodViolation(http, db, l.CreatedBy, ct) is { } sod) return sod;
            l.Status = ApprovalStatuses.Approved; l.VerificationNote = r.VerificationNote.Trim(); l.ApprovedBy = Actor(http); l.ApprovedAt = clock.GetUtcNow();
            svc.Audit(Actor(http), "local_crs.approve", "local_crs", Guid.Empty, null, new { code, l.VerificationNote }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapPost("/local-crs/{code}/reject", async (HttpContext http, string code, GeoDecisionRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var l = await db.LocalCrs.SingleOrDefaultAsync(x => x.Code == code, ct);
            if (l is null) return ApiProblem.NotFound(http);
            if (l.Status != ApprovalStatuses.Draft) return Bad(http, "Chỉ quyết định được bản ở trạng thái DRAFT.");
            if (string.IsNullOrWhiteSpace(r.Reason)) return Bad(http, "Từ chối cần nêu lý do.");
            l.Status = ApprovalStatuses.Rejected; l.VerificationNote = "Từ chối: " + r.Reason.Trim(); l.ApprovedBy = Actor(http); l.ApprovedAt = clock.GetUtcNow();
            svc.Audit(Actor(http), "local_crs.reject", "local_crs", Guid.Empty, null, new { code, r.Reason }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // ---------------------------------------------------------------- phiên bản vị trí (AITOGY)
        g.MapGet("/projects/{projectId:guid}/geometries", async (HttpContext http, Guid projectId, Guid? objectId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var q = db.GeometryVersions.AsNoTracking().Where(x => x.ProjectId == projectId);
            if (objectId is { } oid) q = q.Where(x => x.ObjectId == oid);
            return Results.Ok((await q.OrderByDescending(x => x.RecordedAt).Take(1000).ToListAsync(ct)).Select(Geometry));
        });

        g.MapPost("/projects/{projectId:guid}/geometries", async (HttpContext http, Guid projectId, CreateGeometryRequest r, AitoDbContext db, GeoService geo,
            AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            if (!await db.Projects.AnyAsync(p => p.ProjectId == projectId, ct)) return ApiProblem.NotFound(http);
            var row = new GeoRow(r.ObjectKind, r.ObjectId, null, r.East, r.North, r.Elevation, r.ElevationType, r.VerticalDatum, r.AccuracyM);
            var meta = new GeoMeta(r.Kind, r.SourceCrs, r.Method, r.SourceDoc, r.SourceDate, r.EffectiveFrom);
            var (gv, errors) = await BuildAsync(db, geo, projectId, row, meta, Actor(http), clock.GetUtcNow(), r.Note, null, ct);
            if (gv is null) return Bad(http, "Vị trí không hợp lệ.", errors);
            db.GeometryVersions.Add(gv);
            svc.Audit(Actor(http), "geometry.create", "geometry_version", gv.GeometryId, projectId,
                new { gv.ObjectKind, gv.ObjectId, gv.Kind, gv.SourceCrs, gv.SourceEast, gv.SourceNorth, gv.Elevation, gv.ElevationType, gv.VerticalDatum, gv.Wgs84Lon, gv.Wgs84Lat, gv.TransformNote },
                http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/geometries/{gv.GeometryId}", Geometry(gv));
        });

        g.MapPost("/geometries/{id:guid}/approve", async (HttpContext http, Guid id, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var gv = await db.GeometryVersions.SingleOrDefaultAsync(x => x.GeometryId == id, ct);
            if (gv is null) return ApiProblem.NotFound(http);
            if (gv.Status != ApprovalStatuses.Draft) return Bad(http, "Chỉ quyết định được bản ở trạng thái DRAFT.");
            if (await SodViolation(http, db, gv.CreatedBy, ct) is { } sod) return sod;
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            // Bản mở cũ đóng tại hiệu lực bản mới (lịch sử giữ nguyên – GISR05-SRS-005).
            foreach (var o in await db.GeometryVersions.Where(x => x.ObjectKind == gv.ObjectKind && x.ObjectId == gv.ObjectId && x.Status == ApprovalStatuses.Approved
                         && x.SupersededAt == null && x.EffectiveTo == null && x.EffectiveFrom < gv.EffectiveFrom).ToListAsync(ct))
                o.EffectiveTo = gv.EffectiveFrom;
            gv.Status = ApprovalStatuses.Approved; gv.ApprovedBy = Actor(http); gv.ApprovedAt = clock.GetUtcNow();
            svc.Audit(Actor(http), "geometry.approve", "geometry_version", id, gv.ProjectId, new { gv.ObjectId, gv.Revision }, http.TraceIdentifier);
            return await Commit(http, db, tx, ct);
        });

        g.MapPost("/geometries/{id:guid}/reject", async (HttpContext http, Guid id, GeoDecisionRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var gv = await db.GeometryVersions.SingleOrDefaultAsync(x => x.GeometryId == id, ct);
            if (gv is null) return ApiProblem.NotFound(http);
            if (gv.Status != ApprovalStatuses.Draft) return Bad(http, "Chỉ quyết định được bản ở trạng thái DRAFT.");
            if (string.IsNullOrWhiteSpace(r.Reason)) return Bad(http, "Từ chối cần nêu lý do.");
            gv.Status = ApprovalStatuses.Rejected; gv.ApprovedBy = Actor(http); gv.ApprovedAt = clock.GetUtcNow();
            gv.Note = (gv.Note is { Length: > 0 } n ? n + " | " : "") + "Từ chối: " + r.Reason.Trim();
            svc.Audit(Actor(http), "geometry.reject", "geometry_version", id, gv.ProjectId, new { r.Reason }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // ---------------------------------------------------------------- vị trí chiều sâu (AITOGY)
        g.MapGet("/projects/{projectId:guid}/depths", async (HttpContext http, Guid projectId, Guid? pointId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var q = db.DepthPositions.AsNoTracking().Where(x => x.ProjectId == projectId);
            if (pointId is { } pid) q = q.Where(x => x.PointId == pid);
            return Results.Ok(await q.OrderBy(x => x.PointId).ThenBy(x => x.MeasuredDepthM).Take(2000).ToListAsync(ct));
        });

        g.MapPost("/projects/{projectId:guid}/depths", async (HttpContext http, Guid projectId, CreateDepthRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var errors = new List<string>();
            if (!await db.MonitoringPoints.AnyAsync(p => p.PointId == r.PointId && p.ProjectId == projectId, ct)) errors.Add("Điểm không thuộc dự án");
            if (!await db.InstallationVersions.AnyAsync(i => i.PointId == r.PointId && i.SensorId == r.SensorId && i.SupersededAt == null, ct))
                errors.Add("Cảm biến chưa từng lắp tại điểm này");
            if (r.ElementId is { } eid && !await db.InstallationVersions.AnyAsync(i => i.PointId == r.PointId && i.SensorId == r.SensorId && i.ElementId == eid && i.SupersededAt == null, ct))
                errors.Add("Phần tử đo không khớp lắp đặt của cảm biến tại điểm");
            if (!double.IsFinite(r.MeasuredDepthM) || r.MeasuredDepthM < 0 || r.MeasuredDepthM > 5000) errors.Add("Chiều sâu dọc hố (MD) 0–5000 m");
            if (r.TipElevationM is { } te && (!double.IsFinite(te) || string.IsNullOrWhiteSpace(r.VerticalDatum))) errors.Add("Cao độ đầu đo cần giá trị hữu hạn và mốc cao độ");
            if (string.IsNullOrWhiteSpace(r.SourceDoc)) errors.Add("Cần tài liệu nguồn (hồ sơ lắp đặt/khoan)");
            if (errors.Count > 0) return Bad(http, "Vị trí chiều sâu không hợp lệ.", errors);
            var x = new DepthPosition
            {
                DepthId = Guid.CreateVersion7(), ProjectId = projectId, PointId = r.PointId, SensorId = r.SensorId, ElementId = r.ElementId, MeasuredDepthM = r.MeasuredDepthM,
                TipElevationM = r.TipElevationM, VerticalDatum = Clean(r.VerticalDatum), Inclined = r.Inclined, SourceDoc = r.SourceDoc.Trim(),
                EffectiveFrom = r.EffectiveFrom.ToUniversalTime(), RecordedAt = clock.GetUtcNow(), Status = ApprovalStatuses.Draft, CreatedBy = Actor(http), Note = Clean(r.Note),
            };
            db.DepthPositions.Add(x);
            svc.Audit(Actor(http), "depth.create", "depth_position", x.DepthId, projectId, new { x.PointId, x.SensorId, x.MeasuredDepthM, x.TipElevationM, x.VerticalDatum, x.Inclined }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/depths/{x.DepthId}", x);
        });

        g.MapPost("/depths/{id:guid}/approve", async (HttpContext http, Guid id, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var x = await db.DepthPositions.SingleOrDefaultAsync(v => v.DepthId == id, ct);
            if (x is null) return ApiProblem.NotFound(http);
            if (x.Status != ApprovalStatuses.Draft) return Bad(http, "Chỉ quyết định được bản ở trạng thái DRAFT.");
            if (await SodViolation(http, db, x.CreatedBy, ct) is { } sod) return sod;
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            foreach (var o in await db.DepthPositions.Where(v => v.SensorId == x.SensorId && v.Status == ApprovalStatuses.Approved && v.SupersededAt == null
                         && v.EffectiveTo == null && v.EffectiveFrom < x.EffectiveFrom).ToListAsync(ct))
                o.EffectiveTo = x.EffectiveFrom;
            x.Status = ApprovalStatuses.Approved; x.ApprovedBy = Actor(http); x.ApprovedAt = clock.GetUtcNow();
            svc.Audit(Actor(http), "depth.approve", "depth_position", id, x.ProjectId, null, http.TraceIdentifier);
            return await Commit(http, db, tx, ct);
        });

        g.MapPost("/depths/{id:guid}/reject", async (HttpContext http, Guid id, GeoDecisionRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var x = await db.DepthPositions.SingleOrDefaultAsync(v => v.DepthId == id, ct);
            if (x is null) return ApiProblem.NotFound(http);
            if (x.Status != ApprovalStatuses.Draft) return Bad(http, "Chỉ quyết định được bản ở trạng thái DRAFT.");
            if (string.IsNullOrWhiteSpace(r.Reason)) return Bad(http, "Từ chối cần nêu lý do.");
            x.Status = ApprovalStatuses.Rejected; x.ApprovedBy = Actor(http); x.ApprovedAt = clock.GetUtcNow();
            x.Note = (x.Note is { Length: > 0 } n ? n + " | " : "") + "Từ chối: " + r.Reason.Trim();
            svc.Audit(Actor(http), "depth.reject", "depth_position", id, x.ProjectId, new { r.Reason }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // ---------------------------------------------------------------- nhập lô CSV / GeoJSON (GIS-R03 SRS-017…027)
        g.MapPost("/projects/{projectId:guid}/map/imports", async (HttpContext http, Guid projectId, CreateImportRequest r, AitoDbContext db, GeoService geo,
            AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            if (!await db.Projects.AnyAsync(p => p.ProjectId == projectId, ct)) return ApiProblem.NotFound(http);
            var format = (r.Format ?? "").ToUpperInvariant();
            if (format is not ("CSV" or "GEOJSON")) return Bad(http, "Định dạng hỗ trợ: CSV, GEOJSON (GeoPackage/DXF/SHP đợt sau).");
            byte[] bytes;
            try { bytes = Convert.FromBase64String(r.ContentBase64 ?? ""); } catch (FormatException) { return Bad(http, "Nội dung tệp không hợp lệ."); }
            if (bytes.Length is 0 or > MaxImportBytes) return Bad(http, "Tệp rỗng hoặc vượt 5 MB.");
            string text;
            try { text = new UTF8Encoding(false, true).GetString(bytes).TrimStart('﻿'); } catch (DecoderFallbackException) { return Bad(http, "Tệp phải mã hóa UTF-8."); }
            var crs = format == "GEOJSON" ? "EPSG:4326" : (r.SourceCrs ?? "").Trim();
            var (rows, fileErrors) = format == "CSV" ? ImportParser.Csv(text) : ImportParser.GeoJson(text);
            if (fileErrors.Count > 0) return Bad(http, "Không đọc được tệp.", fileErrors);
            if (rows.Count > MaxImportRows) return Bad(http, $"Tối đa {MaxImportRows} dòng mỗi lô.");
            var meta = new GeoMeta(r.Kind, crs, r.Method, r.SourceDoc, r.SourceDate, r.EffectiveFrom);
            var now = clock.GetUtcNow();
            var preview = new List<object>();
            int errorCount = 0;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                var errs = new List<string>(row.Errors);
                if (row.Code is { } c && !seen.Add((row.ObjectKind ?? "POINT") + "|" + c)) errs.Add("Mã bị trùng trong tệp");
                GeometryVersion? gv = null;
                if (errs.Count == 0)
                {
                    var id = await ResolveCode(db, projectId, row.ObjectKind ?? "POINT", row.Code, ct);
                    if (id is null) errs.Add($"Không tìm thấy mã '{row.Code}' trong dự án");
                    else
                    {
                        (gv, var e2) = await BuildAsync(db, geo, projectId, row with { ObjectId = id.Value }, meta, Actor(http), now, null, null, ct);
                        errs.AddRange(e2);
                    }
                }
                if (errs.Count > 0) errorCount++;
                preview.Add(new
                {
                    line = row.Line, code = row.Code, objectKind = row.ObjectKind ?? "POINT", objectId = gv?.ObjectId, east = row.East, north = row.North,
                    elevation = row.Elevation, elevationType = row.ElevationType, verticalDatum = row.VerticalDatum, accuracyM = row.AccuracyM,
                    lon = gv?.Wgs84Lon, lat = gv?.Wgs84Lat, transformNote = gv?.TransformNote, status = errs.Count == 0 ? "OK" : "ERROR", errors = errs,
                });
            }
            var batch = new GeoImportBatch
            {
                BatchId = Guid.CreateVersion7(), ProjectId = projectId, Format = format, FileName = Path.GetFileName(r.FileName ?? "tep"), Content = bytes,
                Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)), Status = "PREVIEW", RowCount = rows.Count, ErrorCount = errorCount,
                Preview = JsonSerializer.SerializeToDocument(new { meta, rows = preview }, JsonSerializerOptions.Web), CreatedBy = Actor(http), CreatedAt = now,
            };
            db.GeoImportBatches.Add(batch);
            svc.Audit(Actor(http), "geo_import.create", "import_batch", batch.BatchId, projectId, new { batch.FileName, batch.Sha256, batch.RowCount, batch.ErrorCount, crs }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/projects/{projectId}/map/imports/{batch.BatchId}", Batch(batch));
        }).WithMetadata(new RequestSizeLimitAttribute(8 * 1024 * 1024));

        g.MapGet("/projects/{projectId:guid}/map/imports/{batchId:guid}", async (HttpContext http, Guid projectId, Guid batchId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var b = await db.GeoImportBatches.AsNoTracking().SingleOrDefaultAsync(x => x.BatchId == batchId && x.ProjectId == projectId, ct);
            return b is null ? ApiProblem.NotFound(http) : Results.Ok(Batch(b));
        });

        // Xác nhận: tạo bản NHÁP cho các dòng OK (vẫn phải duyệt từng vị trí). Dòng lỗi bị bỏ qua, có ghi trong lô.
        g.MapPost("/projects/{projectId:guid}/map/imports/{batchId:guid}/confirm", async (HttpContext http, Guid projectId, Guid batchId, AitoDbContext db, GeoService geo,
            AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var b = await db.GeoImportBatches.SingleOrDefaultAsync(x => x.BatchId == batchId && x.ProjectId == projectId, ct);
            if (b is null) return ApiProblem.NotFound(http);
            if (b.Status != "PREVIEW") return ApiProblem.Of(http, 409, "BATCH_NOT_PREVIEW", "Lô đã được xác nhận hoặc hủy.");
            var meta = b.Preview.RootElement.GetProperty("meta").Deserialize<GeoMeta>(JsonSerializerOptions.Web)!;
            var now = clock.GetUtcNow();
            var created = 0;
            var errors = new List<string>();
            foreach (var row in b.Preview.RootElement.GetProperty("rows").EnumerateArray())
            {
                if (row.GetProperty("status").GetString() != "OK") continue;
                var gr = new GeoRow(row.GetProperty("objectKind").GetString()!, row.GetProperty("objectId").GetGuid(), row.GetProperty("code").GetString(),
                    row.GetProperty("east").GetDouble(), row.GetProperty("north").GetDouble(), Num(row, "elevation"), Str(row, "elevationType"), Str(row, "verticalDatum"), Num(row, "accuracyM"));
                var (gv, e) = await BuildAsync(db, geo, projectId, gr, meta, Actor(http), now, null, b.BatchId, ct);
                if (gv is null) { errors.Add($"Dòng {row.GetProperty("line").GetInt32()}: {string.Join("; ", e)}"); continue; }
                db.GeometryVersions.Add(gv);
                await db.SaveChangesAsync(ct); // số phiên bản của đối tượng tăng đúng khi tệp có nhiều đối tượng
                created++;
            }
            b.Status = "CONFIRMED"; b.ConfirmedBy = Actor(http); b.ConfirmedAt = now;
            svc.Audit(Actor(http), "geo_import.confirm", "import_batch", b.BatchId, projectId, new { created, errors }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { batchId = b.BatchId, created, errors });
        });

        g.MapPost("/projects/{projectId:guid}/map/imports/{batchId:guid}/discard", async (HttpContext http, Guid projectId, Guid batchId, AitoDbContext db, AccessService svc, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var b = await db.GeoImportBatches.SingleOrDefaultAsync(x => x.BatchId == batchId && x.ProjectId == projectId, ct);
            if (b is null) return ApiProblem.NotFound(http);
            if (b.Status != "PREVIEW") return ApiProblem.Of(http, 409, "BATCH_NOT_PREVIEW", "Lô đã được xác nhận hoặc hủy.");
            b.Status = "DISCARDED";
            svc.Audit(Actor(http), "geo_import.discard", "import_batch", b.BatchId, projectId, null, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        MapCardEndpoints(g); // GD-v3 2.2 – ngăn chi tiết điểm, nhãn hồ, lớp bản vẽ nền (GisEndpoints.MapCard.cs)
        return app;
    }

    // ==================================================================== dựng phiên bản vị trí (dùng chung nhập tay + nhập lô)
    internal sealed record GeoRow(string? ObjectKind, Guid ObjectId, string? Code, double East, double North, double? Elevation, string? ElevationType,
        string? VerticalDatum, double? AccuracyM, int Line = 0, IReadOnlyList<string>? ParseErrors = null)
    {
        public IReadOnlyList<string> Errors => ParseErrors ?? [];
    }

    internal sealed record GeoMeta(string Kind, string SourceCrs, string Method, string SourceDoc, DateTimeOffset? SourceDate, DateTimeOffset EffectiveFrom);

    private static async Task<(GeometryVersion? Gv, List<string> Errors)> BuildAsync(AitoDbContext db, GeoService geo, Guid projectId, GeoRow row, GeoMeta m,
        string actor, DateTimeOffset now, string? note, Guid? batchId, CancellationToken ct)
    {
        var errors = new List<string>();
        var objectKind = (row.ObjectKind ?? "").ToUpperInvariant();
        if (!ObjectKinds.Contains(objectKind)) errors.Add("Loại đối tượng phải là POINT hoặc STATION");
        else if (!await ObjectInProject(db, projectId, objectKind, row.ObjectId, ct)) errors.Add("Đối tượng không thuộc dự án");
        var kind = (m.Kind ?? "").ToUpperInvariant();
        if (!Kinds.Contains(kind)) errors.Add("Loại vị trí phải là DESIGN (thiết kế) hoặc AS_BUILT (hoàn công)");
        if (string.IsNullOrWhiteSpace(m.Method) || m.Method.Length > 64) errors.Add("Cần phương pháp xác định vị trí (≤ 64 ký tự)");
        if (string.IsNullOrWhiteSpace(m.SourceDoc) || m.SourceDoc.Length > 500) errors.Add("Cần tài liệu chứng cứ (≤ 500 ký tự)");
        if (kind == "AS_BUILT" && m.SourceDate is null) errors.Add("Vị trí hoàn công cần ngày của biên bản/hồ sơ hoàn công");
        if (row.Elevation is { } el)
        {
            if (!double.IsFinite(el)) errors.Add("Cao độ phải là số hữu hạn");
            var et = (row.ElevationType ?? "").ToUpperInvariant();
            if (!ElevationTypes.Contains(et)) errors.Add("Có cao độ thì phải nêu loại: ENGINEERING (cao độ kỹ thuật theo mốc) hoặc ELLIPSOIDAL");
            else if (et == "ENGINEERING" && string.IsNullOrWhiteSpace(row.VerticalDatum)) errors.Add("Cao độ kỹ thuật cần tên mốc cao độ (vd. Hòn Dấu)");
        }
        else if (!string.IsNullOrWhiteSpace(row.ElevationType)) errors.Add("Có loại cao độ nhưng thiếu giá trị cao độ");
        if (row.AccuracyM is { } acc && (!double.IsFinite(acc) || acc <= 0 || acc > 10000)) errors.Add("Độ chính xác (m) phải > 0");
        if (errors.Count > 0) return (null, errors);

        var t = await geo.TransformAsync(m.SourceCrs.Trim(), row.East, row.North, ct);
        if (t.ErrorCode is { } code && !QuarantineCodes.Contains(code)) return (null, [$"[{code}] {t.Note}"]);
        var revision = await db.GeometryVersions.CountAsync(x => x.ObjectKind == objectKind && x.ObjectId == row.ObjectId, ct)
                       + db.GeometryVersions.Local.Count(x => x.ObjectKind == objectKind && x.ObjectId == row.ObjectId && db.Entry(x).State == EntityState.Added) + 1;
        return (new GeometryVersion
        {
            GeometryId = Guid.CreateVersion7(), ProjectId = projectId, ObjectKind = objectKind, ObjectId = row.ObjectId, Kind = kind, SourceCrs = m.SourceCrs.Trim(),
            SourceEast = row.East, SourceNorth = row.North, Elevation = row.Elevation, ElevationType = row.Elevation is null ? null : row.ElevationType!.ToUpperInvariant(),
            VerticalDatum = Clean(row.VerticalDatum), AccuracyM = row.AccuracyM, Method = m.Method.Trim(), SourceDoc = m.SourceDoc.Trim(), SourceDate = m.SourceDate?.ToUniversalTime(),
            HorizontalDatum = t.HorizontalDatum, Wgs84Lon = t.Lon, Wgs84Lat = t.Lat, TransformNote = t.ErrorCode is null ? t.Note : $"[{t.ErrorCode}] {t.Note}",
            TransformRevision = t.Revision, EffectiveFrom = m.EffectiveFrom.ToUniversalTime(), RecordedAt = now, Revision = revision, Status = ApprovalStatuses.Draft,
            CreatedBy = actor, Note = Clean(note), ImportBatchId = batchId,
        }, []);
    }

    private static async Task<bool> ObjectInProject(AitoDbContext db, Guid projectId, string kind, Guid id, CancellationToken ct) => kind == "POINT"
        ? await db.MonitoringPoints.AnyAsync(p => p.PointId == id && p.ProjectId == projectId, ct)
        : await db.Stations.AnyAsync(s => s.StationId == id && s.ProjectId == projectId, ct);

    private static async Task<Guid?> ResolveCode(AitoDbContext db, Guid projectId, string kind, string? code, CancellationToken ct) => kind == "STATION"
        ? await db.Stations.Where(s => s.ProjectId == projectId && s.Code == code).Select(s => (Guid?)s.StationId).SingleOrDefaultAsync(ct)
        : await db.MonitoringPoints.Where(p => p.ProjectId == projectId && p.Code == code).Select(p => (Guid?)p.PointId).SingleOrDefaultAsync(ct);

    // ==================================================================== truy vấn chung
    internal static IQueryable<GeometryVersion> Effective(AitoDbContext db, Guid projectId, DateTimeOffset at) =>
        db.GeometryVersions.AsNoTracking().Where(x => x.ProjectId == projectId && x.Status == ApprovalStatuses.Approved && x.SupersededAt == null
            && x.EffectiveFrom <= at && (x.EffectiveTo == null || x.EffectiveTo > at));

    private sealed record ObjInfo(string Code, string Name, int Sensors, DateTimeOffset? MeasuredAt, DateTimeOffset? ReceivedAt);
    private sealed record LastSample(DateTimeOffset MeasuredAt, DateTimeOffset ReceivedAt);

    private static async Task<Dictionary<Guid, ObjInfo>> ObjectInfo(AitoDbContext db, Guid projectId, List<Guid> ids, DateTimeOffset at, CancellationToken ct)
    {
        var points = await db.MonitoringPoints.AsNoTracking().Where(p => p.ProjectId == projectId && ids.Contains(p.PointId)).Select(p => new { p.PointId, p.Code, p.Name }).ToListAsync(ct);
        var stations = await db.Stations.AsNoTracking().Where(s => s.ProjectId == projectId && ids.Contains(s.StationId)).Select(s => new { s.StationId, s.Code, s.Name }).ToListAsync(ct);
        var pids = points.Select(p => p.PointId).ToList();
        var sensors = await db.InstallationVersions.AsNoTracking().Where(i => pids.Contains(i.PointId) && i.SupersededAt == null && i.EffectiveFrom <= at
                && (i.EffectiveTo == null || i.EffectiveTo > at))
            .GroupBy(i => i.PointId).Select(x => new { x.Key, N = x.Select(i => i.SensorId).Distinct().Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var meas = await db.Measurements.AsNoTracking().Where(m => m.PointId != null && pids.Contains(m.PointId.Value)).Select(m => new { m.MeasurementId, m.PointId }).ToListAsync(ct);
        var last = await LastSamples(db, meas.Select(m => m.MeasurementId).ToList(), at, ct);
        var result = new Dictionary<Guid, ObjInfo>();
        foreach (var p in points)
        {
            var l = meas.Where(m => m.PointId == p.PointId && last.ContainsKey(m.MeasurementId)).Select(m => last[m.MeasurementId]).OrderByDescending(x => x.MeasuredAt).FirstOrDefault();
            result[p.PointId] = new ObjInfo(p.Code, p.Name, sensors.GetValueOrDefault(p.PointId), l?.MeasuredAt, l?.ReceivedAt);
        }
        foreach (var s in stations) result[s.StationId] = new ObjInfo(s.Code, s.Name, 0, null, null);
        return result;
    }

    /// <summary>Số đo ACCEPTED mới nhất theo measuredAt ≤ asOf (không lấy số đo tương lai – GISR05-SRS-014).</summary>
    private static async Task<Dictionary<Guid, LastSample>> LastSamples(AitoDbContext db, List<Guid> mids, DateTimeOffset at, CancellationToken ct)
    {
        if (mids.Count == 0) return [];
        // mỗi phép đo lấy 1 dòng mới nhất (LATERAL … LIMIT 1 trên ix_sample_ledger_measurement): 3 ms thay vì đọc mọi mẫu của dự án 435 ms (04/12/2026)
        var rows = await db.Measurements.AsNoTracking().Where(m => mids.Contains(m.MeasurementId))
            .Select(m => db.IngestSamples.Where(s => s.MeasurementId == m.MeasurementId && s.Status == "ACCEPTED" && s.MeasuredAt <= at)
                .OrderByDescending(s => s.MeasuredAt).ThenByDescending(s => s.ServerReceivedAt)
                .Select(s => new { s.MeasurementId, s.MeasuredAt, s.ServerReceivedAt }).FirstOrDefault())
            .ToListAsync(ct);
        return rows.Where(r => r is not null).ToDictionary(r => r!.MeasurementId, r => new LastSample(r!.MeasuredAt, r.ServerReceivedAt));
    }

    /// <summary>Bốn trục trạng thái độc lập (R02-08, GISR05-SRS-019). Không có chính sách độ mới duyệt → không kết luận STALE/OK (QĐ-GIS04-08).</summary>
    /// <summary>Trạng thái cảnh báo theo điểm (ALM-SRS-40). Chỉ có ý nghĩa cho thời điểm hiện tại; xem lại quá khứ → HISTORICAL_NOT_EVALUATED.</summary>
    private static async Task<Dictionary<Guid, (string State, string? Level, string? Label, string Reason)>> AlarmByPoint(Guid projectId, DateTimeOffset at, AitoDbContext db,
        AitoGSM.Infrastructure.Alarms.AlarmService alarms, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if ((now - at).Duration() > TimeSpan.FromMinutes(5)) return [];
        var states = await AitoGSM.Api.CanhBao.AlarmEndpoints.StatesAsync(projectId, db, alarms, clock, ct);
        return states.Where(s => s.PointId is not null).GroupBy(s => s.PointId!.Value).ToDictionary(g => g.Key, g => AitoGSM.Api.CanhBao.AlarmEndpoints.Combine(g));
    }

    private static object Status(DateTimeOffset? measuredAt, DateTimeOffset at, (string State, string? Level, string? Label, string Reason) alarm = default, PointAxes? h = null) => new
    {
        alarm = alarm.State is null ? new { state = "NOT_CONFIGURED", level = (string?)null, label = (string?)null, reason = "Chưa cấu hình ngưỡng (hoặc xem thời điểm quá khứ)" }
            : new { state = alarm.State, level = alarm.Level, label = alarm.Label, reason = alarm.Reason ?? "" },
        quality = new { state = h?.Quality ?? "NOT_EVALUATED", reason = h?.QualityReason ?? "Chưa có lần đánh giá nào" },
        connectivity = new { state = h?.Connectivity ?? "UNKNOWN", reason = h?.ConnectivityReason ?? "Cảm biến chưa nối vào datalogger nào" },
        freshness = measuredAt is null
            ? new { state = "NO_DATA", ageSeconds = (long?)null, reason = "Chưa có số đo được chấp nhận" }
            : new { state = h?.Freshness ?? "STALE", ageSeconds = (long?)(long)(at - measuredAt.Value).TotalSeconds, reason = h?.FreshnessReason ?? "" },
    };

    private static object Feature(GeometryVersion x, ObjInfo o, DateTimeOffset at, (string State, string? Level, string? Label, string Reason) alarm = default, PointAxes? h = null) => new
    {
        type = "Feature",
        id = x.ObjectId,
        geometry = new { type = "Point", coordinates = new[] { x.Wgs84Lon!.Value, x.Wgs84Lat!.Value } },
        properties = new
        {
            projectId = x.ProjectId, objectKind = x.ObjectKind, pointId = x.ObjectKind == "POINT" ? x.ObjectId : (Guid?)null,
            stationId = x.ObjectKind == "STATION" ? x.ObjectId : (Guid?)null, code = o.Code, name = o.Name,
            geometryId = x.GeometryId, geometryRevision = x.Revision, geometryStatus = x.Kind, verifiedGeometry = true, crs = "EPSG:4326",
            sourceCrs = x.SourceCrs, horizontalDatum = x.HorizontalDatum, verticalDatum = x.VerticalDatum, elevation = x.Elevation, elevationType = x.ElevationType,
            evidenceId = x.SourceDoc, surveyMethod = x.Method, accuracyM = x.AccuracyM, transformRevision = x.TransformRevision,
            sensorCount = o.Sensors, measuredAt = o.MeasuredAt, receivedAt = o.ReceivedAt,
            alarmLevel = alarm.Level, alarmState = alarm.State ?? "NOT_CONFIGURED", alarmLabel = alarm.Label, dataQuality = h?.Quality ?? "NOT_EVALUATED", connectivity = h?.Connectivity ?? "UNKNOWN",
            freshness = o.MeasuredAt is null ? "NO_DATA" : h?.Freshness ?? "STALE",
            ageSeconds = o.MeasuredAt is null ? (long?)null : (long)(at - o.MeasuredAt.Value).TotalSeconds,
        },
    };

    private static object Geometry(GeometryVersion x) => new
    {
        x.GeometryId, x.ObjectKind, x.ObjectId, geometryStatus = x.Kind, x.SourceCrs, sourceEast = x.SourceEast, sourceNorth = x.SourceNorth, x.Elevation, x.ElevationType,
        x.VerticalDatum, x.AccuracyM, surveyMethod = x.Method, evidenceId = x.SourceDoc, x.SourceDate, x.HorizontalDatum, lon = x.Wgs84Lon, lat = x.Wgs84Lat,
        x.TransformNote, x.TransformRevision, x.EffectiveFrom, x.EffectiveTo, x.RecordedAt, x.Revision, x.Status, x.CreatedBy, x.ApprovedBy, x.ApprovedAt, x.Note, x.ImportBatchId,
    };

    private static object Batch(GeoImportBatch b) => new
    {
        b.BatchId, b.ProjectId, b.Format, b.FileName, b.Sha256, b.Status, b.RowCount, b.ErrorCount, b.CreatedBy, b.CreatedAt, b.ConfirmedBy, b.ConfirmedAt,
        preview = b.Preview.RootElement.Clone(),
    };

    internal static double[]? ParseBbox(string s)
    {
        var parts = s.Split(',');
        if (parts.Length != 4) return null;
        var v = new double[4];
        for (var i = 0; i < 4; i++)
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]) || !double.IsFinite(v[i])) return null;
        return v[0] < v[2] && v[1] < v[3] && v[0] >= -180 && v[2] <= 180 && v[1] >= -90 && v[3] <= 90 ? v : null;
    }

    private static async Task<IResult> Commit(HttpContext http, AitoDbContext db, Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction tx, CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation })
        {
            return ApiProblem.Of(http, 409, "TEMPORAL_OVERLAP", "Khoảng hiệu lực chồng lấn với bản đã duyệt khác.");
        }
        return Results.NoContent();
    }

    private static async Task<IResult?> SodViolation(HttpContext http, AitoDbContext db, string createdBy, CancellationToken ct)
    {
        var admins = await db.Accounts.CountAsync(a => a.Role == Roles.AitogyAdmin && a.Status == "active", ct);
        return admins >= 2 && createdBy == Actor(http) ? ApiProblem.Of(http, 403, "SEPARATION_OF_DUTIES", "Người duyệt phải khác người nhập.") : null;
    }

    internal static async Task<IResult?> ReadScope(HttpContext http, Guid projectId)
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
    internal static IResult Bad(HttpContext http, string msg, IEnumerable<string>? errors = null) => ApiProblem.Of(http, 422, "VALIDATION_ERROR", msg, errors);
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static double? Num(JsonElement e, string p) => e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
    private static string? Str(JsonElement e, string p) => e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
