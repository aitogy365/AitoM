using System.IO.Compression;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Engineering;
using AitoGSM.Domain.GeoConvert;
using AitoGSM.Infrastructure.GeoConvert;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.DoHoa;

/// <summary>
/// 3D bản sao số – bước 3D-1 (Kiến trúc R01 tầng ⑤, chủ dự án 15/12/2026; CesiumJS tự chủ):
/// - GET /projects/{id}/scene3d – điểm đo theo WGS-84 + cao độ (hồ sơ vị trí đã duyệt), vị trí đầu đo trong lỗ khoan (độ sâu / cao độ đầu đo), tâm dự án;
/// - GET /projects/{id}/drawings/{drawingId}/wgs84 – bản vẽ MẶT BẰNG có hệ tọa độ đổi sang kinh độ / vĩ độ để phủ lên địa cầu (tối đa 300 000 đỉnh).
/// Địa hình thật (DEM) là bước 3D-2; DWG 3D / IFC là bước 3D-3.
/// </summary>
public static class Scene3dEndpoints
{
    public const int MaxVertices = 300_000;

    public static IEndpointRouteBuilder MapScene3dEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/projects/{projectId:guid}").RequireAuthorization();

        g.MapGet("/scene3d", async (HttpContext http, Guid projectId, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            var at = clock.GetUtcNow();
            var points = await db.MonitoringPoints.AsNoTracking().Where(p => p.ProjectId == projectId).Select(p => new { p.PointId, p.Code, p.Name, p.PointType }).ToListAsync(ct);
            var geo = (await db.GeometryVersions.AsNoTracking().Where(x => x.ProjectId == projectId && x.SupersededAt == null && x.Status == ApprovalStatuses.Approved
                    && x.EffectiveFrom <= at && (x.EffectiveTo == null || x.EffectiveTo > at) && x.Wgs84Lon != null && x.Wgs84Lat != null).ToListAsync(ct))
                .GroupBy(x => (x.ObjectKind, x.ObjectId)).ToDictionary(x => x.Key, x => x.OrderByDescending(v => v.EffectiveFrom).First());
            var depths = (await db.DepthPositions.AsNoTracking().Where(d => d.ProjectId == projectId && d.SupersededAt == null && d.Status == ApprovalStatuses.Approved
                    && d.EffectiveFrom <= at && (d.EffectiveTo == null || d.EffectiveTo > at)).ToListAsync(ct))
                .GroupBy(d => d.PointId).ToDictionary(x => x.Key, x => x.ToList());
            var meas = (await db.Measurements.AsNoTracking().Where(m => m.ProjectId == projectId && m.PointId != null).Select(m => new { m.MeasurementId, m.PointId }).ToListAsync(ct))
                .GroupBy(m => m.PointId!.Value).ToDictionary(x => x.Key, x => x.Select(m => m.MeasurementId).ToArray());
            var rows = new List<object>();
            foreach (var p in points)
            {
                if (!geo.TryGetValue(("POINT", p.PointId), out var gv)) continue;
                var ground = gv.Elevation;
                var tips = depths.GetValueOrDefault(p.PointId, []).Select(d => new { d.MeasuredDepthM, tipElevationM = d.TipElevationM ?? (ground is { } gz ? gz - d.MeasuredDepthM : (double?)null) }).ToList();
                rows.Add(new { p.PointId, p.Code, p.Name, p.PointType, lon = gv.Wgs84Lon, lat = gv.Wgs84Lat, elevation = ground, elevationType = gv.ElevationType, tips,
                    measurementIds = meas.GetValueOrDefault(p.PointId, []) });
            }
            var proj = geo.Values.FirstOrDefault(v => v.ObjectKind == "PROJECT" && v.ObjectId == projectId);
            double? clon = proj?.Wgs84Lon, clat = proj?.Wgs84Lat;
            if (clon is null && rows.Count > 0)
            {
                var ll = geo.Where(k => k.Key.ObjectKind == "POINT").Select(k => k.Value).ToList();
                clon = ll.Average(v => v.Wgs84Lon!.Value); clat = ll.Average(v => v.Wgs84Lat!.Value);
            }
            var prj = await db.Projects.AsNoTracking().Where(x => x.ProjectId == projectId).Select(x => new { x.Latitude, x.Longitude }).SingleOrDefaultAsync(ct);
            clon ??= prj?.Longitude; clat ??= prj?.Latitude;
            return Results.Ok(new { center = clon is null || clat is null ? null : new { lon = clon, lat = clat }, points = rows });
        });

        g.MapGet("/drawings/{drawingId:guid}/wgs84", async (HttpContext http, Guid projectId, Guid drawingId, AitoDbContext db, GcCatalog catalog, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            var d = await db.Drawings.AsNoTracking().Where(x => x.DrawingId == drawingId && x.ProjectId == projectId)
                .Select(x => new { x.Kind, x.SourceType, x.CrsId, x.Vector, x.Sha256 }).SingleOrDefaultAsync(ct);
            if (d is null) return ApiProblem.NotFound(http);
            if (d.Kind != "PLAN" || d.SourceType != "CAD" || d.CrsId is null)
                return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chỉ bản vẽ MẶT BẰNG dạng DWG/DXF có khai báo hệ tọa độ mới đặt được lên địa cầu 3D.");
            var src = (await catalog.ResolveAsync(d.CrsId, null, ct)).Crs; var wgs = (await catalog.ResolveAsync("EPSG:4326", null, ct)).Crs;
            if (src is null || wgs is null) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Không dựng được phép chuyển hệ tọa độ của bản vẽ.");
            var (op, _, msg) = CrsOperation.Create(src, wgs);
            if (op is null) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", msg ?? "Không chuyển được hệ tọa độ.");
            using var gz = new GZipStream(new MemoryStream(d.Vector), CompressionMode.Decompress);
            using var doc = await JsonDocument.ParseAsync(gz, cancellationToken: ct);
            var layers = doc.RootElement.GetProperty("layers").EnumerateArray().Select(l => new { n = l.GetProperty("n").GetString(), c = l.TryGetProperty("c", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetInt32() : (int?)null }).ToList();
            var items = new List<object>(); var total = 0;
            foreach (var it in doc.RootElement.GetProperty("items").EnumerateArray())
            {
                var k = it.GetProperty("k").GetString();
                var p = it.GetProperty("p").EnumerateArray().Select(x => x.GetDouble()).ToArray();
                if (total + p.Length / 2 > MaxVertices) break;
                var outP = new double[p.Length];
                for (var i = 0; i < p.Length; i += 2) { var (lon, lat) = op.Apply(p[i], p[i + 1]); outP[i] = Math.Round(lon, 8); outP[i + 1] = Math.Round(lat, 8); }
                total += p.Length / 2;
                items.Add(new { k, l = it.GetProperty("l").GetInt32(), c = it.TryGetProperty("c", out var cc) && cc.ValueKind == JsonValueKind.Number ? cc.GetInt32() : (int?)null,
                    p = outP, t = it.TryGetProperty("t", out var tt) ? tt.GetString() : null });
            }
            http.Response.Headers.CacheControl = "private, max-age=86400";
            http.Response.Headers.ETag = $"\"{d.Sha256}-wgs\"";
            return Results.Ok(new { layers, items, truncated = total >= MaxVertices });
        });
        return app;
    }
}
