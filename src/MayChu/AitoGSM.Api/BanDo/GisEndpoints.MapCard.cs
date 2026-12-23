using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Access;
using AitoGSM.Domain.Alarms;
using AitoGSM.Domain.Engineering;
using AitoGSM.Domain.GeoConvert;
using AitoGSM.Domain.Map;
using AitoGSM.Infrastructure.Alarms;
using AitoGSM.Infrastructure.Analytics;
using AitoGSM.Infrastructure.Drawing;
using AitoGSM.Infrastructure.Engineering;
using AitoGSM.Infrastructure.GeoConvert;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.Setup;
using AitoGSM.Infrastructure.TimeSeries;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.BanDo;

/// <summary>
/// GD-v3 2.2 (hồ sơ giao diện v3 trang 21–23) – API phục vụ màn hình Bản đồ:
///  • ngăn chi tiết điểm (một lần gọi): phép đo chính, giá trị + thời điểm, mức + thời điểm vượt, hồ sơ mở (để Tiếp nhận), vạch ngưỡng các cấp,
///    chuỗi 7 ngày, cao độ đầu đo, thiết bị · kênh, trạng thái số liệu;
///  • nhãn hồ «Hồ chứa · mực nước … m (hh:mm)» từ điểm có đại lượng «Mực nước hồ»;
///  • lớp bản vẽ nền: ảnh mặt bằng đã nắn 2 điểm và có hệ tọa độ → 4 góc WGS84 cho MapLibre.
/// Chỉ đọc; quyền như các API bản đồ khác (404 đồng nhất). Kho số liệu lỗi → bỏ phần giá trị / chuỗi, vẫn trả phần còn lại.
/// </summary>
public static partial class GisEndpoints
{
    private const string ReservoirTerm = "RESERVOIR_WATER_LEVEL";

    private static void MapCardEndpoints(RouteGroupBuilder g)
    {
        g.MapGet("/projects/{projectId:guid}/map/points/{pointId:guid}/card", async (HttpContext http, Guid projectId, Guid pointId, AitoDbContext db, TimeProvider clock,
            SpatialValueQueries values, AnalyticsService analytics, CancellationToken ct) =>
        {
            if (await ReadScope(http, projectId) is { } d) return d;
            var p = await db.MonitoringPoints.AsNoTracking().SingleOrDefaultAsync(x => x.PointId == pointId && x.ProjectId == projectId, ct);
            if (p is null) return ApiProblem.NotFound(http);
            var now = clock.GetUtcNow();

            var meas = await (from m in db.Measurements.AsNoTracking()
                              join qd in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals qd.QuantityId
                              where m.PointId == pointId
                              select new { m.MeasurementId, m.Code, Quantity = qd.Code, Unit = qd.CanonicalUnit }).ToListAsync(ct);
            var roles = await SensorRoleMap.LoadAsync(db, projectId, ct);
            meas = meas.Where(m => roles.Visible(m.MeasurementId)).ToList();
            var ids = meas.Select(m => m.MeasurementId).ToList();
            var rules = await db.ThresholdRules.AsNoTracking().Where(r => ids.Contains(r.MeasurementId) && r.Status == AlarmRuleStatuses.Active
                && r.EffectiveFrom <= now && (r.EffectiveTo == null || r.EffectiveTo > now)).ToListAsync(ct);
            var episodes = await db.AlarmEpisodes.AsNoTracking().Where(e => ids.Contains(e.MeasurementId) && e.ClosedAt == null).ToListAsync(ct);
            var main = PointCard.PickMain(meas.Select(m => new CardCandidate(m.MeasurementId, m.Code,
                episodes.Where(e => e.MeasurementId == m.MeasurementId).Select(e => (int?)e.LevelRank).Max(),
                rules.Any(r => r.MeasurementId == m.MeasurementId), roles.Outputs.Contains(m.MeasurementId))).ToList(), p.Code);

            var info = main is null ? null : meas.Single(m => m.MeasurementId == main.MeasurementId);
            var mid = main?.MeasurementId;

            // Giá trị gần nhất (đầu ra công thức → giá trị kỹ thuật; còn lại → số đo)
            double? value = null; string? unit = info?.Unit; string? quality = null; DateTimeOffset? measuredAt = null;
            List<CardSample> series = [];
            if (mid is { } m0)
            {
                try
                {
                    if (roles.Outputs.Contains(m0))
                    {
                        var e = (await values.LatestEngineeringAsync(projectId, [m0], now, now, ct)).FirstOrDefault();
                        if (e is not null) { value = e.Value; unit = e.Unit; quality = e.Quality; measuredAt = new DateTimeOffset(DateTime.SpecifyKind(e.MeasuredAt, DateTimeKind.Utc)); }
                    }
                    else
                    {
                        var r = (await values.LatestRawAsync(projectId, [m0], now, now, ct)).FirstOrDefault();
                        if (r is not null) { value = r.RawNumber; unit = r.SourceUnit; measuredAt = new DateTimeOffset(DateTime.SpecifyKind(r.MeasuredAt, DateTimeKind.Utc)); }
                    }
                    var (pts, sUnit, _, _, _) = await analytics.SeriesAsync(projectId, m0, now.AddDays(-7), now, now, new AnalysisParams(), ct);
                    series = PointCard.Downsample(pts.Where(x => x.Value is { } v && x.Quality != "INVALID").Select(x => new CardSample(x.MeasuredAt, x.Value!.Value)));
                    unit ??= sUnit;
                }
                catch (Exception ex) when (ex is ClickHouseException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) { /* kho số liệu lỗi – bỏ giá trị, chuỗi */ }
            }

            // Ngưỡng các cấp (quy tắc đang hiệu lực của phép đo chính)
            var rule = mid is null ? null : rules.Where(r => r.MeasurementId == mid).OrderByDescending(r => r.EffectiveFrom).FirstOrDefault();
            var marks = rule is null ? [] : PointCard.Marks(AlarmService.Levels(rule));

            // Hồ sơ cảnh báo (chưa đóng) của phép đo chính; trạng thái khi không có hồ sơ: theo lần đánh giá trực tiếp gần nhất
            var ep = episodes.Where(e => e.MeasurementId == mid).OrderByDescending(e => e.LevelRank).ThenByDescending(e => e.OpenedAt).FirstOrDefault();
            var lastState = mid is null ? null : await db.AlarmStates.AsNoTracking().Where(s => s.MeasurementId == mid).Select(s => s.LastLiveState).FirstOrDefaultAsync(ct);
            object alarm = ep is not null
                ? new
                {
                    state = ep.Status == "ACTIVE" ? AlarmStates.Active : "CLEARED", level = ep.LevelCode, levelLabel = ep.LevelLabel, levelRank = ep.LevelRank,
                    since = ep.LevelSince ?? ep.OpenedAt, openedAt = ep.OpenedAt, episodeId = (Guid?)ep.EpisodeId,
                    awaitingAck = AlarmHandling.AwaitingAck(ep.LevelRank, ep.AckedRank, false), ackedAt = ep.AckedAt,
                }
                : new
                {
                    state = rule is null ? AlarmStates.NotConfigured : lastState ?? AlarmStates.InsufficientData, level = (string?)null, levelLabel = (string?)null, levelRank = 0,
                    since = (DateTimeOffset?)null, openedAt = (DateTimeOffset?)null, episodeId = (Guid?)null, awaitingAck = false, ackedAt = (DateTimeOffset?)null,
                };

            // Cao độ đầu đo: vị trí chiều sâu đã duyệt (có cao độ) → tham số công thức (nhập ở Gán cảm biến)
            var depth = await db.DepthPositions.AsNoTracking().Where(x => x.PointId == pointId && x.ProjectId == projectId && x.Status == ApprovalStatuses.Approved
                    && x.SupersededAt == null && x.EffectiveFrom <= now && (x.EffectiveTo == null || x.EffectiveTo > now) && x.TipElevationM != null)
                .OrderBy(x => x.MeasuredDepthM).Select(x => new { x.TipElevationM, x.VerticalDatum }).FirstOrDefaultAsync(ct);
            double? tip = depth?.TipElevationM; var tipSource = depth is null ? null : "DEPTH";
            if (tip is null && mid is not null)
            {
                var f = await db.Formulas.AsNoTracking().Where(x => x.OutputMeasurementId == mid && x.Status == ApprovalStatuses.Approved && x.SupersededAt == null)
                    .OrderByDescending(x => x.EffectiveFrom).Select(x => x.Parameters).FirstOrDefaultAsync(ct);
                try { tip = f is null ? null : JsonSerializer.Deserialize<FormulaParameters>(f.RootElement.GetRawText(), EngineeringService.ParamJson)?.SensorElevationM; }
                catch (JsonException) { tip = null; }
                if (tip is not null) tipSource = "FORMULA";
            }

            // Thiết bị · kênh: ánh xạ hiện hành của phép đo chính (đầu ra công thức → số đọc đầu vào của nó)
            object? device = null;
            if (mid is { } m1)
            {
                var src = roles.PrimaryOf.TryGetValue(m1, out var pr) ? pr : m1;
                device = await (from mv in db.SourceMappingVersions.AsNoTracking()
                                join c in db.PhysicalChannels.AsNoTracking() on mv.ChannelId equals c.ChannelId
                                join dl in db.Dataloggers.AsNoTracking() on c.DataloggerId equals dl.DataloggerId
                                where (mv.MeasurementId == src || mv.MeasurementId == m1) && mv.SupersededAt == null && mv.EffectiveFrom <= now && (mv.EffectiveTo == null || mv.EffectiveTo > now)
                                orderby mv.EffectiveFrom descending
                                select new { model = dl.ModelCode, serial = dl.SerialNumber, channel = c.ChannelCode }).FirstOrDefaultAsync(ct);
            }

            // Trạng thái số liệu (độ mới) – cùng định nghĩa DataFreshness với Tổng quan / Cảnh báo
            var health = (await PointHealth.ForPointsAsync(db, projectId, [pointId], new Dictionary<Guid, DateTimeOffset?> { [pointId] = measuredAt }, now, now, ct)).GetValueOrDefault(pointId);

            return Results.Ok(new
            {
                projectId, generatedAt = now,
                point = new { p.PointId, p.Code, p.Name, p.PointType, p.StructureElement, p.QuantityTerm },
                measurement = info is null ? null : new { info.MeasurementId, info.Code, info.Quantity, info.Unit },
                value, unit, quality, measuredAt,
                alarm,
                thresholdUnit = rule?.Unit,
                thresholds = marks.Select(x => new { code = x.Code, rank = x.Rank, label = x.Label, comparator = x.Comparator, limit = x.Limit }),
                series = series.Select(x => new { t = x.T, v = x.V }),
                tipElevationM = tip, tipElevationSource = tipSource, verticalDatum = depth?.VerticalDatum,
                device,
                freshness = new
                {
                    state = measuredAt is null ? DataFreshness.NoData : health?.Freshness ?? DataFreshness.Stale,
                    reason = measuredAt is null ? "Chưa có số đo được chấp nhận" : health?.FreshnessReason ?? "",
                    ageSeconds = measuredAt is null ? (long?)null : (long)(now - measuredAt.Value).TotalSeconds,
                },
            });
        });

        // Nhãn hồ: điểm có đại lượng «Mực nước hồ» (chọn khi thiết lập) – giá trị kỹ thuật ưu tiên đơn vị m; không có → reservoir = null.
        g.MapGet("/projects/{projectId:guid}/map/reservoir", async (HttpContext http, Guid projectId, AitoDbContext db, TimeProvider clock, SpatialValueQueries values, CancellationToken ct) =>
        {
            if (await ReadScope(http, projectId) is { } d) return d;
            var now = clock.GetUtcNow();
            var pts = await db.MonitoringPoints.AsNoTracking().Where(p => p.ProjectId == projectId && p.QuantityTerm == ReservoirTerm).Select(p => new { p.PointId, p.Code }).ToListAsync(ct);
            if (pts.Count == 0) return Results.Ok(new { reservoir = (object?)null });
            var pids = pts.Select(p => (Guid?)p.PointId).ToList();
            var roles = await SensorRoleMap.LoadAsync(db, projectId, ct);
            var meas = (await (from m in db.Measurements.AsNoTracking()
                               join qd in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals qd.QuantityId
                               where pids.Contains(m.PointId)
                               select new { m.MeasurementId, PointId = m.PointId!.Value, Unit = qd.CanonicalUnit }).ToListAsync(ct))
                .Where(m => roles.Visible(m.MeasurementId) && !roles.HiddenInputs.Contains(m.MeasurementId)).ToList();
            var pick = meas.OrderByDescending(m => m.Unit == "m").ThenByDescending(m => roles.Outputs.Contains(m.MeasurementId)).FirstOrDefault();
            if (pick is null) return Results.Ok(new { reservoir = (object?)null });
            double? value = null; string unit = pick.Unit; DateTimeOffset? at = null;
            try
            {
                if (roles.Outputs.Contains(pick.MeasurementId))
                {
                    var e = (await values.LatestEngineeringAsync(projectId, [pick.MeasurementId], now, now, ct)).FirstOrDefault();
                    if (e is not null) { value = e.Value; unit = e.Unit; at = new DateTimeOffset(DateTime.SpecifyKind(e.MeasuredAt, DateTimeKind.Utc)); }
                }
                else
                {
                    var r = (await values.LatestRawAsync(projectId, [pick.MeasurementId], now, now, ct)).FirstOrDefault();
                    if (r is not null) { value = r.RawNumber; unit = r.SourceUnit; at = new DateTimeOffset(DateTime.SpecifyKind(r.MeasuredAt, DateTimeKind.Utc)); }
                }
            }
            catch (Exception ex) when (ex is ClickHouseException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) { /* kho số liệu lỗi */ }
            var loc = await Effective(db, projectId, now).Where(x => x.ObjectId == pick.PointId && x.Wgs84Lon != null).Select(x => new[] { x.Wgs84Lon!.Value, x.Wgs84Lat!.Value }).FirstOrDefaultAsync(ct);
            return Results.Ok(new
            {
                reservoir = new { pick.PointId, code = pts.First(p => p.PointId == pick.PointId).Code, pick.MeasurementId, value, unit, measuredAt = at, coordinates = loc },
            });
        });

        // Lớp bản vẽ nền: ảnh mặt bằng (PLAN, IMAGE) đã nắn 2 điểm VÀ có hệ tọa độ → type IMAGE + 4 góc kinh/vĩ (trên-trái, trên-phải, dưới-phải, dưới-trái).
        // GL-BD (23/12/2026): mặt bằng CAD (DWG/DXF) có hệ tọa độ → type VECTOR, nét đã đổi sang kinh/vĩ lấy ở url (…/wgs84, dùng chung với 3D).
        // Bản vẽ thiếu hệ tọa độ / không chuyển được → liệt kê ở skipped kèm lý do.
        g.MapGet("/projects/{projectId:guid}/map/drawing-overlays", async (HttpContext http, Guid projectId, AitoDbContext db, GcCatalog catalog, CancellationToken ct) =>
        {
            if (await ReadScope(http, projectId) is { } d) return d;
            var list = await db.Drawings.AsNoTracking().Where(x => x.ProjectId == projectId && x.Kind == "PLAN")
                .OrderBy(x => x.SortOrder).ThenBy(x => x.Name)
                .Select(x => new { x.DrawingId, x.Name, x.Code, x.SourceType, x.CrsId, x.Georef }).ToListAsync(ct);
            var wgs = (await catalog.ResolveAsync("EPSG:4326", null, ct)).Crs;
            var items = new List<object>(); var skipped = new List<object>();
            foreach (var x in list)
            {
                if (x.SourceType != "IMAGE")
                {
                    if (x.CrsId is null || wgs is null) { skipped.Add(new { x.DrawingId, x.Name, reason = "NO_CRS" }); continue; }
                    var src = (await catalog.ResolveAsync(x.CrsId, null, ct)).Crs;
                    if (src is null || CrsOperation.Create(src, wgs).Item1 is null) { skipped.Add(new { x.DrawingId, x.Name, reason = "NOT_TRANSFORMABLE" }); continue; }
                    items.Add(new { x.DrawingId, x.Name, x.Code, x.CrsId, type = "VECTOR", url = $"/api/v1/projects/{projectId}/drawings/{x.DrawingId}/wgs84", coordinates = (double[][]?)null });
                    continue;
                }
                if (x.CrsId is null || x.Georef is null || wgs is null) { skipped.Add(new { x.DrawingId, x.Name, reason = "NO_CRS" }); continue; }
                var dst = (await catalog.ResolveAsync(x.CrsId, null, ct)).Crs;
                var (op, _, _) = dst is null ? (null, null, null) : CrsOperation.Create(dst, wgs);
                var gr = JsonSerializer.Deserialize<Georef>(x.Georef, new JsonSerializerOptions(JsonSerializerDefaults.Web));
                // ảnh chỉ đọc khi cần (bản vẽ CAD không tải vector) – lấy kích thước điểm ảnh từ đầu tệp
                var head = await db.Drawings.AsNoTracking().Where(y => y.DrawingId == x.DrawingId).Select(y => y.Vector).FirstAsync(ct);
                var size = DrawingGeoref.ReadImageSize(head);
                if (op is null || gr is null || size is null) { skipped.Add(new { x.DrawingId, x.Name, reason = "NOT_TRANSFORMABLE" }); continue; }
                var (w, h) = size.Value;
                var corners = new[] { (0.0, 0.0), (w, 0.0), (w, h), (0.0, h) }.Select(c => { var (e, n) = DrawingGeoref.Apply(gr, c.Item1, c.Item2); var (lon, lat) = op.Apply(e, n); return new[] { lon, lat }; }).ToArray();
                if (corners.Any(c => !double.IsFinite(c[0]) || !double.IsFinite(c[1]))) { skipped.Add(new { x.DrawingId, x.Name, reason = "NOT_TRANSFORMABLE" }); continue; }
                items.Add(new { x.DrawingId, x.Name, x.Code, x.CrsId, type = "IMAGE", url = $"/api/v1/projects/{projectId}/drawings/{x.DrawingId}/vector", coordinates = (double[][]?)corners });
            }
            return Results.Ok(new { items, skipped });
        });
    }
}
