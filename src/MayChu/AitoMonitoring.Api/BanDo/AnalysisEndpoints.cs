using System.Data.Common;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Domain.Engineering;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.Infrastructure.TimeSeries;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AitoMonitoring.Api.BanDo;

public sealed record SnapshotRequest(DateTimeOffset? AsOfUtc, string QuantityCode, double[]? Bbox, string? QualityPolicy, int? PageSize);
public sealed record CompareRequest(Guid PointIdA, Guid PointIdB, Guid? MeasurementIdA, Guid? MeasurementIdB, string? QuantityCode, DateTimeOffset? AsOfUtc, int? MaxSkewSeconds);
public sealed record AreaRequest(double[][] Polygon, DateTimeOffset? AsOfUtc, string? QuantityCode, string? GeometryKind);

/// <summary>
/// GIS-W3 – phân tích không gian trong Menu 02 (GIS-R04; QĐ-GIS04-01…06 duyệt 23/11/2026). Chỉ ĐỌC, không ghi số đo/Alarm.
/// Nguyên tắc: giá trị lấy từ số đo thật gần nhất TRƯỚC asOf theo measuredAt (A03), không nội suy (QĐ-GIS04-03), không 0 giả;
/// chỉ vị trí ĐÃ DUYỆT hiệu lực tại asOf tham gia tính khoảng cách/vùng (SRS-022/028); khoảng cách bằng geography mét (A10);
/// đếm theo điểm, không theo kênh (A06); bốn trục trạng thái độc lập; độ mới chưa có chính sách duyệt → POLICY_NOT_SET + tuổi (QĐ-GIS04-08).
/// Mọi kết quả kèm method/version/dataCutoff/inputCount/excludedCount (SRS-055). Không cache dùng chung.
/// </summary>
public static class AnalysisEndpoints
{
    public const string MethodVersion = "GIS-R04-W3-1.0";
    private const int MaxPoints = 2000;
    private const int MaxRadiusM = 50_000;
    private const int MaxPolygonVertices = 500;
    private static readonly string[] Policies = ["VALID_ONLY", "SHOW_WITH_FLAGS"];

    public static IEndpointRouteBuilder MapAnalysisEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/projects/{projectId:guid}/map/analysis").RequireAuthorization().RequireCsrfHeaderOnWrites()
            .AddEndpointFilter(async (ctx, next) => { ctx.HttpContext.Response.Headers.CacheControl = "private, no-store"; return await next(ctx); });

        // Đại lượng có ở các điểm đã định vị – để chọn trước khi xem giá trị (SRS-019: phải chọn đại lượng).
        g.MapGet("/quantities", async (HttpContext http, Guid projectId, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (await GisEndpoints.ReadScope(http, projectId) is { } d) return d;
            var located = GisEndpoints.Effective(db, projectId, clock.GetUtcNow()).Where(x => x.ObjectKind == "POINT" && x.Wgs84Lon != null).Select(x => x.ObjectId);
            var rows = await (from m in db.Measurements.AsNoTracking()
                              join q in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals q.QuantityId
                              where m.ProjectId == projectId && m.PointId != null
                              select new { q.Code, q.Dimension, q.CanonicalUnit, PointId = m.PointId!.Value, m.MeasurementId }).ToListAsync(ct);
            var codeOf = await db.MonitoringPoints.AsNoTracking().Where(p => p.ProjectId == projectId).ToDictionaryAsync(p => p.PointId, p => p.Code, ct);
            var roles = await AitoMonitoring.Infrastructure.Setup.SensorRoleMap.LoadAsync(db, projectId, ct);
            rows = rows.Where(x => roles.Visible(x.MeasurementId)).ToList(); // bản đồ phân tích chọn theo giá trị kỹ thuật, không theo Hz/mA đầu vào
            var loc = (await located.ToListAsync(ct)).ToHashSet();
            return Results.Ok(rows.GroupBy(r => (r.Code, r.Dimension, r.CanonicalUnit)).OrderBy(x => x.Key.Code).Select(x => new
            {
                code = x.Key.Code, dimension = x.Key.Dimension, unit = x.Key.CanonicalUnit,
                points = x.Select(r => r.PointId).Distinct().Count(), locatedPoints = x.Where(r => loc.Contains(r.PointId)).Select(r => r.PointId).Distinct().Count(),
                measurements = x.Count(),
                // tên điểm đo (CV1, WTL1…) để người dùng chọn theo điểm, không theo mã đại lượng (chủ dự án 25/11)
                pointCodes = x.Where(r => loc.Contains(r.PointId)).Select(r => codeOf.GetValueOrDefault(r.PointId, "")).Where(c => c.Length > 0).Distinct()
                    .Order(StringComparer.Ordinal).ToList(),
            }));
        });

        // ---------------------------------------------------------------- ảnh chụp theo asOf (ICD-011/012, A02/A03/A04/A05)
        g.MapPost("/snapshot", async (HttpContext http, Guid projectId, SnapshotRequest r, AitoDbContext db, SpatialValueQueries values, TimeProvider clock, CancellationToken ct) =>
        {
            if (await GisEndpoints.ReadScope(http, projectId) is { } d) return d;
            var cutoff = clock.GetUtcNow();
            var asOf = (r.AsOfUtc ?? cutoff).ToUniversalTime();
            if (asOf > cutoff.AddMinutes(1)) return Problem(http, "GISR04_E_TIME", "asOf không được ở tương lai (không có số đo tương lai).");
            var policy = (r.QualityPolicy ?? "VALID_ONLY").ToUpperInvariant();
            if (!Policies.Contains(policy)) return Problem(http, "GISR04_E_QA", "qualityPolicy: VALID_ONLY hoặc SHOW_WITH_FLAGS.");
            var q = await db.QuantityDefinitions.AsNoTracking().SingleOrDefaultAsync(x => x.Code == r.QuantityCode, ct);
            if (q is null) return Problem(http, "GISR04_E_UNIT", "Đại lượng không tồn tại – chọn từ danh sách /quantities.");
            double[]? bbox = null;
            if (r.Bbox is { } b)
            {
                bbox = b.Length == 4 ? GisEndpoints.ParseBbox(string.Join(',', b.Select(v => v.ToString(CultureInfo.InvariantCulture)))) : null;
                if (bbox is null) return Problem(http, "GISR04_E_CRS", "bbox phải là [minLon, minLat, maxLon, maxLat] WGS84.");
            }
            var take = Math.Clamp(r.PageSize ?? MaxPoints, 1, MaxPoints);

            var geoQ = GisEndpoints.Effective(db, projectId, asOf).Where(x => x.ObjectKind == "POINT" && x.Wgs84Lon != null);
            if (bbox is not null) geoQ = geoQ.Where(x => x.Wgs84Lon >= bbox[0] && x.Wgs84Lon <= bbox[2] && x.Wgs84Lat >= bbox[1] && x.Wgs84Lat <= bbox[3]);
            var geoms = await geoQ.OrderBy(x => x.ObjectId).Take(take + 1).ToListAsync(ct);
            var truncated = geoms.Count > take;
            if (truncated) geoms.RemoveAt(geoms.Count - 1);
            var pointIds = geoms.Select(x => x.ObjectId).ToList();
            var points = await db.MonitoringPoints.AsNoTracking().Where(p => p.ProjectId == projectId && pointIds.Contains(p.PointId))
                .ToDictionaryAsync(p => p.PointId, ct);
            var readings = await ReadingsAsync(db, values, projectId, q, pointIds, asOf, cutoff, policy, ct);

            var axes = await PointHealth.ForPointsAsync(db, projectId, pointIds,
                pointIds.ToDictionary(id => id, id => readings.Where(x => x.PointId == id && x.MeasuredAt is not null).Select(x => x.MeasuredAt).DefaultIfEmpty().Max()),
                asOf, clock.GetUtcNow(), ct);
            var outPoints = new List<object>();
            var eligibleValues = new List<double>();
            int withValue = 0, noData = 0, multiple = 0, noMeasurement = 0, excluded = 0;
            foreach (var gv in geoms)
            {
                if (!points.TryGetValue(gv.ObjectId, out var p)) continue;
                var mine = readings.Where(x => x.PointId == p.PointId).OrderBy(x => x.MeasurementCode, StringComparer.Ordinal).ToList();
                var eligible = mine.Where(x => x.Eligible).ToList();
                string valueStatus;
                double? value = null;
                if (mine.Count == 0) { valueStatus = "NO_MEASUREMENT"; noMeasurement++; }
                else if (eligible.Count == 1) { valueStatus = "OK"; value = eligible[0].Value; withValue++; eligibleValues.Add(value!.Value); }
                else if (eligible.Count > 1) { valueStatus = "MULTIPLE_ELEMENTS"; multiple++; }
                else if (mine.All(x => x.Status == "NO_DATA")) { valueStatus = "NO_DATA"; noData++; }
                else { valueStatus = "EXCLUDED"; excluded++; }
                var latest = mine.Where(x => x.MeasuredAt is not null).OrderByDescending(x => x.MeasuredAt).FirstOrDefault();
                outPoints.Add(new
                {
                    pointId = p.PointId, code = p.Code, name = p.Name, pointType = p.PointType,
                    geometryId = gv.GeometryId, geometryRevision = gv.Revision, locationStatus = gv.Kind == "AS_BUILT" ? "AS_BUILT_VERIFIED" : "DESIGN_VERIFIED",
                    coordinates = new[] { gv.Wgs84Lon!.Value, gv.Wgs84Lat!.Value },
                    value, unit = q.CanonicalUnit, valueStatus,
                    measuredAtUtc = valueStatus == "OK" ? eligible[0].MeasuredAt : latest?.MeasuredAt,
                    readings = mine.Select(x => x.Dto()),
                    alarm = "NOT_AVAILABLE", dataQuality = valueStatus == "OK" ? eligible[0].Quality : axes.GetValueOrDefault(p.PointId)?.Quality ?? "NOT_EVALUATED",
                    connectivity = axes.GetValueOrDefault(p.PointId)?.Connectivity ?? "UNKNOWN",
                    freshness = latest?.MeasuredAt is null ? "NO_DATA" : axes.GetValueOrDefault(p.PointId)?.Freshness ?? "STALE",
                    ageSeconds = latest?.MeasuredAt is { } t ? (long?)(long)(asOf - t).TotalSeconds : null,
                });
            }
            var unlocated = await db.MonitoringPoints.CountAsync(p => p.ProjectId == projectId, ct)
                            - await GisEndpoints.Effective(db, projectId, asOf).Where(x => x.ObjectKind == "POINT" && x.Wgs84Lon != null).CountAsync(ct);
            var fingerprint = Fingerprint(http, projectId, asOf, q.Code, bbox, policy, cutoff);
            return Results.Ok(new
            {
                snapshotId = fingerprint[..16], requestFingerprint = fingerprint, projectId, asOfUtc = asOf, dataCutoffUtc = cutoff,
                quantity = new { code = q.Code, dimension = q.Dimension, unit = q.CanonicalUnit }, qualityPolicy = policy, truncated, limit = take,
                points = outPoints,
                summary = new { distinctPoints = outPoints.Count, withValue, noData, multipleElements = multiple, excluded, noMeasurement, unlocatedInProject = Math.Max(0, unlocated) },
                legend = new
                {
                    mode = "MEASURED_POINT", unit = q.CanonicalUnit,
                    min = eligibleValues.Count > 0 ? eligibleValues.Min() : (double?)null, max = eligibleValues.Count > 0 ? eligibleValues.Max() : (double?)null,
                    fixedScale = false, scaleNote = "Thang màu theo dải giá trị của ảnh chụp này – chưa có thang cố định được duyệt cho đại lượng (QĐ-GIS04-06). Khóa thang ở giao diện khi so các thời điểm.",
                },
                provenance = new
                {
                    methodId = "GIS-R04-A03", methodVersion = MethodVersion, estimated = false, interpolation = "LOCKED",
                    inputCount = readings.Count, excludedCount = readings.Count(x => !x.Eligible),
                    freshnessPolicy = "AUTO – mới khi tuổi số đo ≤ 3 chu kỳ đọc của datalogger (mặc định 300 s), QĐ đơn giản hóa 24/11",
                    qaNote = "Số đo gốc chưa qua lõi QA/Analytics → dataQuality NOT_EVALUATED; kết quả kỹ thuật dùng chất lượng của Sensor Engine.",
                    lookbackDays = (int)SpatialValueQueries.Lookback.TotalDays,
                },
            });
        });

        // ---------------------------------------------------------------- so sánh 2 điểm (ICD-014/028, A07)
        g.MapPost("/compare", async (HttpContext http, Guid projectId, CompareRequest r, AitoDbContext db, SpatialValueQueries values, TimeProvider clock, CancellationToken ct) =>
        {
            if (await GisEndpoints.ReadScope(http, projectId) is { } d) return d;
            var cutoff = clock.GetUtcNow();
            var asOf = (r.AsOfUtc ?? cutoff).ToUniversalTime();
            if (asOf > cutoff.AddMinutes(1)) return Problem(http, "GISR04_E_TIME", "asOf không được ở tương lai.");
            var maxSkew = Math.Clamp(r.MaxSkewSeconds ?? 600, 0, 7 * 86400);
            if (r.PointIdA == r.PointIdB) return Problem(http, "GISR04_E_CONFLICT", "Chọn hai điểm khác nhau.");
            var pts = await db.MonitoringPoints.AsNoTracking().Where(p => p.ProjectId == projectId && (p.PointId == r.PointIdA || p.PointId == r.PointIdB)).ToListAsync(ct);
            if (pts.Count != 2) return ApiProblem.NotFound(http);

            async Task<(List<Reading> All, Reading? Chosen, string? Reason)> Side(Guid pointId, Guid? measurementId)
            {
                var ms = await (from m in db.Measurements.AsNoTracking()
                                join qd in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals qd.QuantityId
                                where m.ProjectId == projectId && m.PointId == pointId && (r.QuantityCode == null || qd.Code == r.QuantityCode)
                                select new { m, qd }).ToListAsync(ct);
                var all = new List<Reading>();
                foreach (var grp in ms.GroupBy(x => x.qd.QuantityId))
                    all.AddRange(await ReadingsAsync(db, values, projectId, grp.First().qd, [pointId], asOf, cutoff, "SHOW_WITH_FLAGS", ct,
                        grp.Select(x => x.m.MeasurementId).ToList()));
                if (measurementId is { } mid)
                {
                    var c = all.FirstOrDefault(x => x.MeasurementId == mid);
                    return c is null ? (all, null, "MEASUREMENT_NOT_AT_POINT") : (all, c, null);
                }
                return all.Count switch { 0 => (all, null, "NO_MEASUREMENT"), 1 => (all, all[0], null), _ => (all, null, "NEED_ELEMENT_SELECTION") };
            }

            var (allA, a, ra) = await Side(r.PointIdA, r.MeasurementIdA);
            var (allB, b, rb) = await Side(r.PointIdB, r.MeasurementIdB);
            var reasons = new List<string>();
            if (ra is not null) reasons.Add("A_" + ra);
            if (rb is not null) reasons.Add("B_" + rb);
            double? delta = null; long? skew = null;
            if (a is not null && b is not null)
            {
                if (a.QuantityCode != b.QuantityCode) reasons.Add("QUANTITY_MISMATCH");
                else if (a.Unit != b.Unit) reasons.Add("UNIT_MISMATCH");
                if (!a.Eligible) reasons.Add("A_" + a.Status);
                if (!b.Eligible) reasons.Add("B_" + b.Status);
                if (a.MeasuredAt is { } ta && b.MeasuredAt is { } tb)
                {
                    skew = (long)Math.Abs((ta - tb).TotalSeconds);
                    if (skew > maxSkew) reasons.Add("TIME_SKEW_EXCEEDED");
                }
                if (reasons.Count == 0) delta = a.Value - b.Value;
            }
            var distance = await DistanceAsync(db, projectId, r.PointIdA, r.PointIdB, asOf, ct);
            if (distance is null) reasons.Add("NOT_BOTH_LOCATED"); // không chặn so sánh giá trị, chỉ không có khoảng cách
            var comparable = delta is not null;
            object Pt(Guid id) { var p = pts.Single(x => x.PointId == id); return new { pointId = p.PointId, code = p.Code, name = p.Name }; }
            return Results.Ok(new
            {
                projectId, asOfUtc = asOf, dataCutoffUtc = cutoff, comparable,
                reasons = reasons.Where(x => comparable ? x == "NOT_BOTH_LOCATED" : true).Distinct(),
                metric = "A_MINUS_B", delta, unit = comparable ? a!.Unit : null, timestampSkewSeconds = skew, maxSkewSeconds = maxSkew, distanceMeters = distance,
                a = new { point = Pt(r.PointIdA), reading = a?.Dto(), options = allA.Select(x => x.Dto()) },
                b = new { point = Pt(r.PointIdB), reading = b?.Dto(), options = allB.Select(x => x.Dto()) },
                limitations = new[]
                {
                    "So sánh số đo cùng đại lượng và đơn vị chuẩn; chưa kiểm quy ước dấu và baseline (chưa có mô hình duyệt) – không kết luận an toàn.",
                    "Độ lệch thời điểm đo so với maxSkewSeconds do người dùng chọn; chưa có chính sách đồng bộ theo lịch đo (QĐ-GIS04-08).",
                },
                provenance = new { methodId = "GIS-R04-A07", methodVersion = MethodVersion, estimated = false },
            });
        });

        // ---------------------------------------------------------------- lân cận theo bán kính mét (ICD-016/027, A10)
        g.MapGet("/nearby", async (HttpContext http, Guid projectId, Guid pointId, double? radiusMeters, DateTimeOffset? asOf, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (await GisEndpoints.ReadScope(http, projectId) is { } d) return d;
            if (!await db.MonitoringPoints.AnyAsync(p => p.ProjectId == projectId && p.PointId == pointId, ct)) return ApiProblem.NotFound(http);
            var radius = radiusMeters ?? 500;
            if (!double.IsFinite(radius) || radius <= 0 || radius > MaxRadiusM) return Problem(http, "GISR04_E_LIMIT", $"Bán kính 1–{MaxRadiusM} m.");
            var at = (asOf ?? clock.GetUtcNow()).ToUniversalTime();
            var rows = new List<(Guid Id, string Kind, double Distance)>();
            bool located;
            await using (var cmd = await Cmd(db, ct, $"""
                WITH me AS ({EffectiveSql("g0")} AND g0.object_kind = 'POINT' AND g0.object_id = @pt LIMIT 1)
                SELECT (SELECT count(*) FROM me), g.object_id, g.kind, ST_Distance(g.geom::geography, me.geom::geography)
                FROM me CROSS JOIN LATERAL (
                  SELECT * FROM geo.geometry_version g WHERE {EffectiveWhere("g")} AND g.object_kind = 'POINT' AND g.object_id <> @pt
                    AND ST_DWithin(g.geom::geography, me.geom::geography, @r)) g
                ORDER BY 4 LIMIT 200
                """, ("p", projectId), ("pt", pointId), ("at", at), ("r", radius)))
            await using (var rd = await cmd.ExecuteReaderAsync(ct))
                while (await rd.ReadAsync(ct)) rows.Add((rd.GetGuid(1), rd.GetString(2), rd.GetDouble(3)));
            await using (var c2 = await Cmd(db, ct, $"SELECT count(*) FROM ({EffectiveSql("g0")} AND g0.object_kind = 'POINT' AND g0.object_id = @pt) x", ("p", projectId), ("pt", pointId), ("at", at)))
                located = Convert.ToInt64(await c2.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) > 0;
            if (!located) return Problem(http, "GISR04_E_CRS", "Điểm chưa có vị trí đã duyệt tại thời điểm xem – không tính khoảng cách (SRS-022).");
            var ids = rows.Select(x => x.Id).ToList();
            var names = await db.MonitoringPoints.AsNoTracking().Where(p => ids.Contains(p.PointId)).ToDictionaryAsync(p => p.PointId, p => new { p.Code, p.Name, p.PointType }, ct);
            return Results.Ok(new
            {
                projectId, pointId, radiusMeters = radius, asOfUtc = at,
                items = rows.Where(x => names.ContainsKey(x.Id)).Select(x => new
                {
                    pointId = x.Id, names[x.Id].Code, names[x.Id].Name, names[x.Id].PointType, geometryStatus = x.Kind, distanceMeters = Math.Round(x.Distance, 2),
                }),
                provenance = new { methodId = "GIS-R04-A10", methodVersion = MethodVersion, distance = "PostGIS ST_Distance(geography) – mét trên ellipsoid WGS84" },
            });
        });

        // ---------------------------------------------------------------- thống kê vùng (ICD-013/026, A06/A11/A21)
        g.MapPost("/areas/summary", async (HttpContext http, Guid projectId, AreaRequest r, AitoDbContext db, SpatialValueQueries values, TimeProvider clock, CancellationToken ct) =>
        {
            if (await GisEndpoints.ReadScope(http, projectId) is { } d) return d;
            var cutoff = clock.GetUtcNow();
            var asOf = (r.AsOfUtc ?? cutoff).ToUniversalTime();
            if (asOf > cutoff.AddMinutes(1)) return Problem(http, "GISR04_E_TIME", "asOf không được ở tương lai.");
            var kind = (r.GeometryKind ?? "ALL").ToUpperInvariant();
            if (kind is not ("ALL" or "DESIGN" or "AS_BUILT")) return Problem(http, "GISR04_E_CONFLICT", "geometryKind: ALL, DESIGN hoặc AS_BUILT.");
            var ring = r.Polygon;
            if (ring is null || ring.Length < 4 || ring.Length > MaxPolygonVertices + 1 || ring.Any(p => p is null || p.Length != 2 || !double.IsFinite(p[0]) || !double.IsFinite(p[1])))
                return Problem(http, "GISR04_E_CRS", $"Vùng là vòng [kinh độ, vĩ độ] WGS84, 3–{MaxPolygonVertices} đỉnh.");
            if (ring.Any(p => p[0] is < 90 or > 125 || p[1] is < 0 or > 30)) return Problem(http, "GISR04_E_CRS", "Vùng nằm ngoài khu vực Việt Nam – Lào.");
            if (ring[0][0] != ring[^1][0] || ring[0][1] != ring[^1][1]) ring = [.. ring, ring[0]];
            var gj = JsonSerializer.Serialize(new { type = "Polygon", coordinates = new[] { ring } });

            double areaM2; string? invalid;
            await using (var c0 = await Cmd(db, ct, "SELECT ST_IsValid(x), ST_IsValidReason(x), ST_Area(x::geography) FROM (SELECT ST_SetSRID(ST_GeomFromGeoJSON(@gj), 4326) x) s", ("gj", gj)))
            await using (var rd = await c0.ExecuteReaderAsync(ct))
            {
                await rd.ReadAsync(ct);
                invalid = rd.GetBoolean(0) ? null : rd.GetString(1);
                areaM2 = rd.GetDouble(2);
            }
            if (invalid is not null) return Problem(http, "GISR04_E_CRS", "Vùng không hợp lệ (cạnh tự cắt…): " + invalid);

            var inside = new List<(string ObjectKind, Guid Id, string Kind)>();
            await using (var c1 = await Cmd(db, ct, $"""
                SELECT g.object_kind, g.object_id, g.kind FROM geo.geometry_version g
                WHERE {EffectiveWhere("g")} AND ST_Intersects(g.geom, ST_SetSRID(ST_GeomFromGeoJSON(@gj), 4326)) AND (@k = 'ALL' OR g.kind = @k)
                """, ("p", projectId), ("at", asOf), ("gj", gj), ("k", kind)))
            await using (var rd = await c1.ExecuteReaderAsync(ct))
                while (await rd.ReadAsync(ct)) inside.Add((rd.GetString(0), rd.GetGuid(1), rd.GetString(2)));

            var pointIds = inside.Where(x => x.ObjectKind == "POINT").Select(x => x.Id).Distinct().ToList();
            var pts = await db.MonitoringPoints.AsNoTracking().Where(p => p.ProjectId == projectId && pointIds.Contains(p.PointId)).OrderBy(p => p.Code)
                .Select(p => new { p.PointId, p.Code, p.Name, p.PointType }).ToListAsync(ct);
            var sensors = await db.InstallationVersions.AsNoTracking().Where(i => pointIds.Contains(i.PointId) && i.SupersededAt == null && i.EffectiveFrom <= asOf
                && (i.EffectiveTo == null || i.EffectiveTo > asOf)).Select(i => i.SensorId).Distinct().CountAsync(ct);
            var unlocated = await db.MonitoringPoints.CountAsync(p => p.ProjectId == projectId, ct)
                            - await GisEndpoints.Effective(db, projectId, asOf).Where(x => x.ObjectKind == "POINT" && x.Wgs84Lon != null).CountAsync(ct);

            object? quantity = null;
            if (!string.IsNullOrWhiteSpace(r.QuantityCode))
            {
                var q = await db.QuantityDefinitions.AsNoTracking().SingleOrDefaultAsync(x => x.Code == r.QuantityCode, ct);
                if (q is null) return Problem(http, "GISR04_E_UNIT", "Đại lượng không tồn tại.");
                var rs = await ReadingsAsync(db, values, projectId, q, pointIds, asOf, cutoff, "VALID_ONLY", ct);
                var perPoint = rs.GroupBy(x => x.PointId).ToList();
                var mixed = new List<string>();
                if (perPoint.Any(x => x.Count() > 1)) mixed.Add("MULTIPLE_ELEMENTS_PER_POINT – chọn độ sâu/phần tử trước khi tổng hợp");
                if (rs.Select(x => x.Source).Distinct().Count() > 1) mixed.Add("MIXED_MEASURED_AND_DERIVED");
                var vals = rs.Where(x => x.Eligible).Select(x => x.Value!.Value).OrderBy(v => v).ToList();
                quantity = new
                {
                    code = q.Code, unit = q.CanonicalUnit, pointsWithMeasurement = perPoint.Count, measurements = rs.Count,
                    validReadings = vals.Count, noData = rs.Count(x => x.Status == "NO_DATA"), excluded = rs.Count(x => x.Status is not ("OK" or "NO_DATA")),
                    mixedContext = mixed.Count > 0, mixedReasons = mixed,
                    // A21: chỉ tổng hợp khi cùng bối cảnh; luôn nêu mẫu số n.
                    stats = mixed.Count > 0 || vals.Count == 0 ? null : new
                    {
                        n = vals.Count, min = vals[0], max = vals[^1], median = vals.Count % 2 == 1 ? vals[vals.Count / 2] : (vals[vals.Count / 2 - 1] + vals[vals.Count / 2]) / 2,
                        mean = vals.Average(),
                    },
                };
            }
            return Results.Ok(new
            {
                projectId, asOfUtc = asOf, dataCutoffUtc = cutoff, geometryKind = kind, areaSquareMeters = Math.Round(areaM2, 1),
                distinctPoints = pts.Count, stations = inside.Count(x => x.ObjectKind == "STATION"), sensorsInstalled = sensors,
                unlocatedInProject = Math.Max(0, unlocated), points = pts.Take(500), quantity,
                note = "Đếm theo điểm (một điểm nhiều kênh vẫn là một điểm). Điểm chưa định vị không thể xét trong vùng – xem danh sách Chưa định vị.",
                provenance = new { methodId = "GIS-R04-A11", methodVersion = MethodVersion, estimated = false, area = "ST_Area(geography) – m²" },
            });
        });

        // ---------------------------------------------------------------- việc cần xem xét (ICD-018/032, A20) – không quyết định an toàn
        g.MapGet("/recommendations", async (HttpContext http, Guid projectId, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (await GisEndpoints.ReadScope(http, projectId) is { } d) return d;
            var scope = (await http.ScopeAsync())!;
            var now = clock.GetUtcNow();
            var items = new List<object>();
            void Add(string reason, string kind, Guid id, string code, string name, string menu, string action, params string[] evidence) =>
                items.Add(new { actionKey = $"{reason}:{id}", reasonCode = reason, objectKind = kind, objectId = id, code, name, targetMenu = menu, action, evidenceRefs = evidence, reviewState = "OPEN" });

            var points = await db.MonitoringPoints.AsNoTracking().Where(p => p.ProjectId == projectId && p.Status == "active").OrderBy(p => p.Code).ToListAsync(ct);
            var pids = points.Select(p => p.PointId).ToList();
            var located = (await GisEndpoints.Effective(db, projectId, now).Where(x => x.ObjectKind == "POINT").Select(x => new { x.ObjectId, x.Wgs84Lon }).ToListAsync(ct))
                .ToDictionary(x => x.ObjectId, x => x.Wgs84Lon is not null);
            var drafts = await db.GeometryVersions.AsNoTracking().Where(x => x.ProjectId == projectId && x.Status == ApprovalStatuses.Draft && x.SupersededAt == null)
                .Select(x => new { x.ObjectId, x.GeometryId }).ToListAsync(ct);
            var installed = (await db.InstallationVersions.AsNoTracking().Where(i => pids.Contains(i.PointId) && i.SupersededAt == null && i.EffectiveFrom <= now
                && (i.EffectiveTo == null || i.EffectiveTo > now)).Select(i => i.PointId).Distinct().ToListAsync(ct)).ToHashSet();
            var derived = (await db.Formulas.AsNoTracking().Where(f => f.ProjectId == projectId && f.SupersededAt == null).Select(f => f.OutputMeasurementId).ToListAsync(ct)).ToHashSet();
            var meas = await db.Measurements.AsNoTracking().Where(m => m.ProjectId == projectId && m.PointId != null)
                .Select(m => new { m.MeasurementId, m.Code, PointId = m.PointId!.Value, HasData = db.IngestSamples.Any(s => s.MeasurementId == m.MeasurementId && s.Status == "ACCEPTED") })
                .ToListAsync(ct);

            foreach (var p in points)
            {
                var hasDraft = drafts.Where(x => x.ObjectId == p.PointId).ToList();
                if (!located.TryGetValue(p.PointId, out var ok))
                {
                    if (hasDraft.Count > 0) { if (scope.IsAitogy) Add("GEOMETRY_PENDING_APPROVAL", "POINT", p.PointId, p.Code, p.Name, "02", "Duyệt vị trí đang chờ", hasDraft.Select(x => "geometry:" + x.GeometryId).ToArray()); }
                    else Add("NOT_LOCATED", "POINT", p.PointId, p.Code, p.Name, "02", "Bổ sung vị trí đã duyệt từ hồ sơ trắc địa", "point:" + p.PointId);
                }
                else if (!ok) Add("NOT_TRANSFORMABLE", "POINT", p.PointId, p.Code, p.Name, "02", "Kiểm tra hệ tọa độ/datum của vị trí đã duyệt", "point:" + p.PointId);
                if (scope.IsAitogy && !installed.Contains(p.PointId)) Add("NO_SENSOR_INSTALLED", "POINT", p.PointId, p.Code, p.Name, "03", "Ghi lắp đặt cảm biến cho điểm", "point:" + p.PointId);
                var mine = meas.Where(m => m.PointId == p.PointId).ToList();
                if (mine.Count == 0) { if (scope.IsAitogy) Add("NO_MEASUREMENT", "POINT", p.PointId, p.Code, p.Name, "05", "Liên kết kênh tín hiệu → phép đo của điểm", "point:" + p.PointId); }
                else foreach (var m in mine.Where(m => !m.HasData && !derived.Contains(m.MeasurementId)))
                    Add("NO_DATA", "MEASUREMENT", m.MeasurementId, m.Code, p.Code, "07", "Kiểm tra dữ liệu chưa về (collector, kênh, ánh xạ)", "measurement:" + m.MeasurementId);
            }
            if (scope.IsAitogy)
            {
                foreach (var f in await db.Formulas.AsNoTracking().Where(f => f.ProjectId == projectId && f.Status == ApprovalStatuses.Draft && f.SupersededAt == null).ToListAsync(ct))
                    Add("FORMULA_PENDING_APPROVAL", "FORMULA", f.FormulaId, f.Method, "", "08", "Duyệt công thức tính đang chờ", "formula:" + f.FormulaId);
                foreach (var dp in await db.DepthPositions.AsNoTracking().Where(x => x.ProjectId == projectId && x.Status == ApprovalStatuses.Draft && x.SupersededAt == null).ToListAsync(ct))
                    Add("DEPTH_PENDING_APPROVAL", "DEPTH", dp.DepthId, points.FirstOrDefault(p => p.PointId == dp.PointId)?.Code ?? "", "", "02", "Duyệt vị trí chiều sâu đang chờ", "depth:" + dp.DepthId);
            }
            return Results.Ok(new
            {
                projectId, generatedAt = now, items,
                note = "Gợi ý là hỗ trợ xem xét theo quy tắc minh bạch – không phải kết luận an toàn và không tạo cảnh báo (QĐ-GIS04-05). Dị thường/cảnh báo sẽ bổ sung khi có lõi Analytics (M09) và Alarm (M15).",
                provenance = new { methodId = "GIS-R04-A20", methodVersion = MethodVersion },
            });
        });

        return app;
    }

    // ==================================================================== đọc giá trị theo asOf
    internal sealed record Reading(Guid PointId, Guid MeasurementId, string MeasurementCode, string QuantityCode, string Source, double? Value, string Unit,
        DateTimeOffset? MeasuredAt, DateTimeOffset? ReceivedAt, string Quality, string Status, string? Reason, Guid? SampleId, Guid? RunId, Guid? CalibrationId, string? Method, bool Eligible)
    {
        public object Dto() => new
        {
            measurementId = MeasurementId, measurementCode = MeasurementCode, quantityCode = QuantityCode, source = Source, value = Value, unit = Unit,
            measuredAtUtc = MeasuredAt, receivedAtUtc = Source == "MEASURED" ? ReceivedAt : null, computedAtUtc = Source == "DERIVED" ? ReceivedAt : null,
            dataQuality = Quality, status = Status, reason = Reason, sampleId = SampleId, calculationRunId = RunId, calibrationId = CalibrationId, method = Method, eligible = Eligible,
        };
    }

    /// <summary>
    /// Mỗi phép đo của đại lượng tại các điểm: MEASURED (số gốc, raw_reading) hoặc DERIVED (đầu ra công thức, engineering_result).
    /// Đủ điều kiện (Eligible) = có số, đúng đơn vị chuẩn, chất lượng không bị gắn cờ: DERIVED cần VALID; MEASURED chưa có QA →
    /// NOT_EVALUATED nhưng nhận nếu nguồn không gắn cờ lỗi. SHOW_WITH_FLAGS: vẫn trả giá trị bị gắn cờ để hiển thị, không tính thống kê.
    /// </summary>
    internal static async Task<List<Reading>> ReadingsAsync(AitoDbContext db, SpatialValueQueries values, Guid projectId, QuantityDefinition q, List<Guid> pointIds,
        DateTimeOffset asOf, DateTimeOffset cutoff, string policy, CancellationToken ct, List<Guid>? onlyMeasurements = null)
    {
        if (pointIds.Count == 0) return [];
        var ms = await db.Measurements.AsNoTracking().Where(m => m.ProjectId == projectId && m.PointId != null && pointIds.Contains(m.PointId!.Value) && m.QuantityId == q.QuantityId)
            .Select(m => new { m.MeasurementId, m.Code, PointId = m.PointId!.Value }).ToListAsync(ct);
        if (onlyMeasurements is not null) ms = ms.Where(m => onlyMeasurements.Contains(m.MeasurementId)).ToList();
        if (ms.Count == 0) return [];
        var ids = ms.Select(m => m.MeasurementId).ToList();
        var derived = (await db.Formulas.AsNoTracking().Where(f => f.ProjectId == projectId && ids.Contains(f.OutputMeasurementId) && f.SupersededAt == null)
            .Select(f => f.OutputMeasurementId).Distinct().ToListAsync(ct)).ToHashSet();
        var raw = (await values.LatestRawAsync(projectId, ids.Where(i => !derived.Contains(i)).ToList(), asOf, cutoff, ct)).ToDictionary(x => x.MeasurementId);
        var eng = (await values.LatestEngineeringAsync(projectId, ids.Where(derived.Contains).ToList(), asOf, cutoff, ct)).ToDictionary(x => x.MeasurementId);
        var showFlags = policy == "SHOW_WITH_FLAGS";
        var list = new List<Reading>();
        foreach (var m in ms)
        {
            if (derived.Contains(m.MeasurementId))
            {
                if (!eng.TryGetValue(m.MeasurementId, out var e))
                { list.Add(new(m.PointId, m.MeasurementId, m.Code, q.Code, "DERIVED", null, q.CanonicalUnit, null, null, "NOT_EVALUATED", "NO_DATA", null, null, null, null, null, false)); continue; }
                var status = e.Value is null ? "NOT_COMPUTED" : e.Unit != q.CanonicalUnit ? "UNIT_MISMATCH" : e.Quality == ResultQuality.Valid ? "OK" : "FLAGGED_" + e.Quality;
                var show = status == "OK" || (showFlags && status.StartsWith("FLAGGED_", StringComparison.Ordinal));
                list.Add(new(m.PointId, m.MeasurementId, m.Code, q.Code, "DERIVED", show ? e.Value : null, e.Unit, e.MeasuredAt, e.ComputedAt, e.Quality, status, e.Reason,
                    null, e.RunId, e.CalibrationId, e.Method, status == "OK"));
            }
            else
            {
                if (!raw.TryGetValue(m.MeasurementId, out var x))
                { list.Add(new(m.PointId, m.MeasurementId, m.Code, q.Code, "MEASURED", null, q.CanonicalUnit, null, null, "NOT_EVALUATED", "NO_DATA", null, null, null, null, null, false)); continue; }
                var status = x.RawKind != "number" || x.RawNumber is null ? "NOT_NUMERIC" : x.SourceUnit != q.CanonicalUnit ? "UNIT_MISMATCH"
                    : x.QualitySource is not null ? "FLAGGED_SOURCE" : "OK";
                var show = status == "OK" || (showFlags && status == "FLAGGED_SOURCE");
                list.Add(new(m.PointId, m.MeasurementId, m.Code, q.Code, "MEASURED", show ? x.RawNumber : null, x.SourceUnit, x.MeasuredAt, x.ServerReceivedAt, "NOT_EVALUATED", status,
                    x.QualitySource ?? (x.TimestampQuality != "SOURCE_CLOCK" ? "TIMESTAMP_" + x.TimestampQuality : null), x.SampleId, null, null, null, status == "OK"));
            }
        }
        return list;
    }

    // ==================================================================== PostGIS
    private static string EffectiveWhere(string a) =>
        $"{a}.project_id = @p AND {a}.status = 'APPROVED' AND {a}.superseded_at IS NULL AND {a}.effective_from <= @at AND ({a}.effective_to IS NULL OR {a}.effective_to > @at) AND {a}.geom IS NOT NULL";
    private static string EffectiveSql(string a) => $"SELECT {a}.geom FROM geo.geometry_version {a} WHERE {EffectiveWhere(a)}";

    private static async Task<double?> DistanceAsync(AitoDbContext db, Guid projectId, Guid a, Guid b, DateTimeOffset at, CancellationToken ct)
    {
        await using var cmd = await Cmd(db, ct, $"""
            SELECT ST_Distance(ga.geom::geography, gb.geom::geography)
            FROM ({EffectiveSql("x")} AND x.object_kind = 'POINT' AND x.object_id = @a LIMIT 1) ga,
                 ({EffectiveSql("y")} AND y.object_kind = 'POINT' AND y.object_id = @b LIMIT 1) gb
            """, ("p", projectId), ("at", at), ("a", a), ("b", b));
        var v = await cmd.ExecuteScalarAsync(ct);
        return v is null or DBNull ? null : Math.Round(Convert.ToDouble(v, CultureInfo.InvariantCulture), 2);
    }

    /// <summary>Lệnh SQL tham số hóa trên kết nối của DbContext (đóng reader trước lệnh kế tiếp – bài học GIS-W1).</summary>
    private static async Task<DbCommand> Cmd(AitoDbContext db, CancellationToken ct, string sql, params (string Name, object Value)[] ps)
    {
        var conn = db.Database.GetDbConnection();
        if (conn.State != System.Data.ConnectionState.Open) await db.Database.OpenConnectionAsync(ct);
        var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        foreach (var (n, v) in ps) { var p = cmd.CreateParameter(); p.ParameterName = n; p.Value = v; cmd.Parameters.Add(p); }
        return cmd;
    }

    private static string Fingerprint(HttpContext http, Guid projectId, DateTimeOffset asOf, string q, double[]? bbox, string policy, DateTimeOffset cutoff)
    {
        var s = string.Join('|', projectId, http.User.AccountId(), asOf.ToString("O", CultureInfo.InvariantCulture), q,
            bbox is null ? "" : string.Join(',', bbox.Select(v => v.ToString("R", CultureInfo.InvariantCulture))), policy, MethodVersion, cutoff.ToString("O", CultureInfo.InvariantCulture));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
    }

    private static IResult Problem(HttpContext http, string code, string msg) => ApiProblem.Of(http, 422, code, msg);
}
