using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.TongQuan;

public sealed record OverviewDevice(Guid DataloggerId, string Serial, string Model, string? Station, string Status, string? Detail,
    DateTimeOffset? LastHeartbeat, int? ResponseMs, JsonElement? Channels);
public sealed record OverviewSensor(Guid MeasurementId, string Code, string? Point, string Unit, string? Device, string? Channel,
    double? Value, DateTimeOffset? MeasuredAt, string Status);
public sealed record OverviewDto(Guid ProjectId, string ProjectCode, string ProjectName, string Timezone, DateTimeOffset At,
    int DevicesOk, int DevicesProblem, int SensorsOk, int SensorsLate, int SensorsNoData,
    IReadOnlyList<OverviewDevice> Devices, IReadOnlyList<OverviewSensor> Sensors, OverviewSamples? Samples24h = null);
/// <summary>Số mẫu 24 giờ qua (theo thời điểm đo): nhận được (mọi trạng thái), hợp lệ (ACCEPTED), bị loại (cách ly) và số mẫu theo lịch đo khai báo
/// (mỗi kênh đang nối × 24 h / chu kỳ đo; kênh nối chưa đủ 24 h tính từ lúc nối).</summary>
public sealed record OverviewSamples(long Received, long Accepted, long Quarantined, long Expected);

/// <summary>
/// Tổng quan một dự án (trang chủ): thiết bị đang chạy/lỗi (từ heartbeat collector) và từng cảm biến – giá trị mới nhất, trễ hay mất số liệu.
/// Trạng thái tính tự động, người xem không phải hiểu khái niệm nội bộ (ánh xạ, nguồn tín hiệu…).
/// "Trễ" = quá 3 chu kỳ đọc của thiết bị (mặc định 15 phút khi chưa biết chu kỳ).
/// </summary>
public static class OverviewEndpoints
{
    public static IEndpointRouteBuilder MapOverviewEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/projects/{projectId:guid}/overview", async (HttpContext http, Guid projectId, AitoDbContext db, SpatialValueQueries values,
            TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            var project = await db.Projects.AsNoTracking().SingleAsync(p => p.ProjectId == projectId, ct);
            var now = clock.GetUtcNow();

            // Thiết bị đang gán vào trạm của dự án
            var devices = await (from a in db.StationDeviceAssignments.AsNoTracking()
                                 join s in db.Stations.AsNoTracking() on a.StationId equals s.StationId
                                 join d in db.Dataloggers.AsNoTracking() on a.DeviceId equals d.DataloggerId
                                 where s.ProjectId == projectId && a.DeviceKind == "DATALOGGER" && a.SupersededAt == null
                                       && a.EffectiveFrom <= now && (a.EffectiveTo == null || a.EffectiveTo > now)
                                 select new { d, Station = s.Code }).ToListAsync(ct);
            var health = await db.CollectorHealth.AsNoTracking().Where(h => h.ProjectId == projectId).ToListAsync(ct);

            var devOut = new List<OverviewDevice>();
            var pollOf = new Dictionary<Guid, int>();
            foreach (var x in devices)
            {
                var poll = AitoGSM.Api.BanDo.PointHealth.PollOf(x.d.ConnectionConfig);
                if (AitoGSM.Api.BanDo.PointHealth.PollOfOrNull(x.d.ConnectionConfig) is { } declared) pollOf[x.d.DataloggerId] = declared;
                JsonElement? chans = null;
                foreach (var h in health.OrderByDescending(h => h.ReceivedAt))
                {
                    foreach (var p in h.Snapshot.RootElement.EnumerateObject())
                        if (p.Name.EndsWith($".{x.d.SerialNumber}.channels", StringComparison.Ordinal)) chans = p.Value.Clone();
                    if (chans is not null) break;
                }
                // Cùng logic Bản đồ: thiết bị máy thu thập hỏi (".comm") hoặc tự gửi (".lastFrameAt")
                var dev = AitoGSM.Api.BanDo.PointHealth.Device(health, x.d.SerialNumber, poll, now);
                var (comm, hb) = (dev.Comm, dev.Heartbeat);
                var (status, detail) = dev.State switch
                {
                    "ONLINE" => ("OK", dev.Comm is null ? dev.Reason : "Đang đọc bình thường"),
                    "OFFLINE" => ("MAT_LIEN_LAC", dev.Reason),
                    "DEVICE_ERROR" => ("LOI", dev.Reason),
                    AitoGSM.Api.BanDo.PointHealth.WaitingGateway => ("MAT_LIEN_LAC", dev.Reason), // N1: chờ gateway – không phải lỗi datalogger
                    _ => ("CHUA_KET_NOI", "Chưa có máy trạm nào báo về thiết bị này"),
                };
                int? ms = null;
                if (comm?.TryGetProperty("elapsedMs", out var el) == true && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var elv)) ms = elv; // null khi không đọc được (vd. PORT_NOT_FOUND)
                devOut.Add(new OverviewDevice(x.d.DataloggerId, x.d.SerialNumber, $"{x.d.Manufacturer} {x.d.ModelCode}", x.Station, status, detail, hb, ms, chans));
            }

            // Cảm biến = phép đo của dự án; kèm kênh/thiết bị đang nối (nếu có)
            var meas = await (from m in db.Measurements.AsNoTracking()
                              join q in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals q.QuantityId
                              join pt in db.MonitoringPoints.AsNoTracking() on m.PointId equals pt.PointId into pj
                              from pt in pj.DefaultIfEmpty()
                              where m.ProjectId == projectId
                              select new { m.MeasurementId, m.Code, Point = pt == null ? null : pt.Code, q.CanonicalUnit }).ToListAsync(ct);
            var links = await (from mv in db.SourceMappingVersions.AsNoTracking()
                               join c in db.PhysicalChannels.AsNoTracking() on mv.ChannelId equals c.ChannelId
                               join d in db.Dataloggers.AsNoTracking() on c.DataloggerId equals d.DataloggerId
                               where mv.SupersededAt == null && (mv.EffectiveTo == null || mv.EffectiveTo > now)
                               select new { mv.MeasurementId, c.ChannelCode, d.DataloggerId, d.SerialNumber }).ToListAsync(ct);
            var linkOf = links.GroupBy(l => l.MeasurementId).ToDictionary(g => g.Key, g => g.First());
            // Hiển thị theo cảm biến (QĐ 24/11/2026): ẩn số đọc thô đầu vào; cảm biến có công thức hiện GIÁ TRỊ KỸ THUẬT.
            var roles = await AitoGSM.Infrastructure.Setup.SensorRoleMap.LoadAsync(db, projectId, ct);
            meas = meas.Where(m => roles.Visible(m.MeasurementId)).ToList();
            Dictionary<Guid, (double? V, DateTime At)> last = [];
            try
            {
                foreach (var r in await values.LatestRawAsync(projectId, meas.Where(m => !roles.Outputs.Contains(m.MeasurementId)).Select(m => m.MeasurementId).ToList(), now, now, ct))
                    last[r.MeasurementId] = (r.RawNumber, r.MeasuredAt);
                foreach (var e in await values.LatestEngineeringAsync(projectId, meas.Where(m => roles.Outputs.Contains(m.MeasurementId)).Select(m => m.MeasurementId).ToList(), now, now, ct))
                    last[e.MeasurementId] = (e.Value, e.MeasuredAt);
            }
            catch (Exception) { last = []; } // ClickHouse tạm lỗi: vẫn trả danh sách, không có giá trị

            var sensors = meas.Select(m =>
            {
                var linkId = roles.PrimaryOf.TryGetValue(m.MeasurementId, out var prim) ? prim : m.MeasurementId;
                linkOf.TryGetValue(linkId, out var l);
                var has = last.TryGetValue(m.MeasurementId, out var v);
                // Độ mới – hàm chung DataFreshness (A1, 16/12/2026): thiết bị đang nối → tần suất dự án → 300 s
                var cycle = AitoGSM.Domain.Alarms.DataFreshness.CycleSeconds(l is not null && pollOf.TryGetValue(l.DataloggerId, out var p) ? p : null, project.MeasureIntervalSeconds);
                var status = !has ? "CHUA_CO_SO_LIEU"
                    : AitoGSM.Domain.Alarms.DataFreshness.Of(new DateTimeOffset(v.At, TimeSpan.Zero), cycle, now) == AitoGSM.Domain.Alarms.DataFreshness.Fresh ? "OK" : "TRE";
                if (l is null && !has) status = "CHUA_NOI";
                return new OverviewSensor(m.MeasurementId, m.Code, m.Point, m.CanonicalUnit, l?.SerialNumber, l?.ChannelCode, has ? v.V : null,
                    has ? new DateTimeOffset(v.At, TimeSpan.Zero) : null, status);
            }).OrderBy(s => s.Status == "OK").ThenBy(s => s.Device).ThenBy(s => s.Channel).ThenBy(s => s.Code).ToList();

            // Dữ liệu 24 giờ (trang Dữ liệu – cột Trạng thái dự án, chủ dự án 27/11/2026)
            var since = now.AddHours(-24);
            var got = await db.IngestSamples.AsNoTracking().Where(s => s.ProjectId == projectId && s.MeasuredAt >= since && s.MeasuredAt < now)
                .GroupBy(s => s.Status).Select(g => new { g.Key, N = g.LongCount() }).ToListAsync(ct);
            var plan = await (from mv in db.SourceMappingVersions.AsNoTracking()
                              join m in db.Measurements.AsNoTracking() on mv.MeasurementId equals m.MeasurementId
                              join c in db.PhysicalChannels.AsNoTracking() on mv.ChannelId equals c.ChannelId
                              join d in db.Dataloggers.AsNoTracking() on c.DataloggerId equals d.DataloggerId
                              where m.ProjectId == projectId && mv.SupersededAt == null && mv.EffectiveFrom < now && (mv.EffectiveTo == null || mv.EffectiveTo > since)
                              select new { mv.MeasurementId, mv.EffectiveFrom, mv.EffectiveTo, d.ConnectionConfig }).ToListAsync(ct);
            var expected = plan.Sum(x =>
            {
                var a = x.EffectiveFrom > since ? x.EffectiveFrom : since;
                var b = x.EffectiveTo is { } e && e < now ? e : now;
                return b > a ? (long)((b - a).TotalSeconds / AitoGSM.Api.BanDo.PointHealth.PollOf(x.ConnectionConfig)) : 0;
            });
            var acc = got.Where(g => g.Key == "ACCEPTED").Sum(g => g.N);
            var qua = got.Where(g => g.Key == "QUARANTINED").Sum(g => g.N);

            return Results.Ok(new OverviewDto(projectId, project.Code, project.Name, project.Timezone, now,
                devOut.Count(d => d.Status == "OK"), devOut.Count(d => d.Status != "OK"),
                sensors.Count(s => s.Status == "OK"), sensors.Count(s => s.Status == "TRE"), sensors.Count(s => s.Status is "CHUA_CO_SO_LIEU" or "CHUA_NOI"),
                devOut, sensors, new OverviewSamples(acc + qua, acc, qua, expected)));
        }).RequireAuthorization();

        // Tổng quan MỌI dự án được xem (QĐ chủ dự án 26/11/2026 – cột phải của Bản đồ, gọn như thanh menu): số dự án, số cảm biến,
        // dự án có cảnh báo, cảm biến đang cảnh báo. Không có bảng thiết bị/cảm biến chi tiết (xem ở Bản đồ và Dữ liệu).
        app.MapGet("/api/v1/overview/summary", async (HttpContext http, AitoDbContext db, AitoGSM.Infrastructure.Alarms.AlarmService alarms,
            TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            var projects = (await db.Projects.AsNoTracking().OrderBy(p => p.Code).ToListAsync(ct)).Where(p => scope.CanRead(p.ProjectId)).ToList();
            var ids = projects.Select(p => p.ProjectId).ToList();
            var sensors = await db.MonitoringPoints.AsNoTracking().CountAsync(p => ids.Contains(p.ProjectId), ct);
            var episodes = await db.AlarmEpisodes.AsNoTracking().Where(e => ids.Contains(e.ProjectId) && e.Status == "ACTIVE").ToListAsync(ct);
            var dtos = await AitoGSM.Api.CanhBao.AlarmEndpoints.ToDtos(episodes, scope.AccountId, db, alarms, clock, ct);
            var projOf = episodes.ToDictionary(e => e.EpisodeId, e => e.ProjectId);
            var byId = projects.ToDictionary(p => p.ProjectId);
            var sensorAlarms = dtos.Select(a => (A: a, P: byId[projOf[a.EpisodeId]])).OrderByDescending(x => x.A.LevelRank).ThenByDescending(x => x.A.LastMeasuredAt)
                .Select(x => new { projectId = x.P.ProjectId, projectCode = x.P.Code, x.A.MeasurementId, code = x.A.MeasurementCode, x.A.PointId, x.A.PointCode,
                    x.A.LevelRank, x.A.Level, x.A.LevelLabel, x.A.Value, x.A.Unit, x.A.LastMeasuredAt, x.A.Read }).ToList();
            var alarmProjects = sensorAlarms.GroupBy(x => x.projectId).Select(g => new
            {
                projectId = g.Key, code = byId[g.Key].Code, name = byId[g.Key].Name, active = g.Select(x => x.MeasurementId).Distinct().Count(),
                levelRank = g.Max(x => x.LevelRank), level = g.MaxBy(x => x.LevelRank)!.Level, levelLabel = g.MaxBy(x => x.LevelRank)!.LevelLabel,
            }).OrderByDescending(x => x.levelRank).ThenByDescending(x => x.active).ToList();
            return Results.Ok(new
            {
                at = clock.GetUtcNow(), projects = projects.Count, sensors, sensorsAlarm = sensorAlarms.Select(x => x.MeasurementId).Distinct().Count(),
                projectsAlarm = alarmProjects.Count, alarmProjects, alarmSensors = sensorAlarms.Take(200),
            });
        }).RequireAuthorization();

        // GD-v3 2.1 (17) «Xuất bản tin trạng thái»: PDF 1 trang tải xuống trực tiếp – 5 chỉ số, danh sách cần xử lý, trạng thái từng dự án; giờ lập + người lập
        // (lấy từ phiên đăng nhập, không do trình duyệt gửi); không gửi tự động. ?projectId= = dự án đang chọn; ?lang=en = tiếng Anh. Ghi nhật ký «overview.bulletin».
        app.MapGet("/api/v1/overview/bulletin.pdf", async (HttpContext http, Guid? projectId, string? lang, AitoDbContext db, AitoGSM.Infrastructure.Alarms.AlarmService alarms,
            AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (projectId is { } pid && !scope.CanRead(pid)) return ApiProblem.NotFound(http);
            var en = string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase);
            var now = clock.GetUtcNow();
            var rows = await OverviewHealth.ComputeAsync(scope, db, now, projectId, ct);
            var ids = rows.Select(r => r.ProjectId).ToList();
            var open = await db.AlarmEpisodes.AsNoTracking().Where(e => e.ClosedAt == null && ids.Contains(e.ProjectId))
                .OrderByDescending(e => e.LevelRank).ThenBy(e => e.LevelSince ?? e.OpenedAt).Take(200).ToListAsync(ct);
            var dtos = await AitoGSM.Api.CanhBao.AlarmEndpoints.ToDtos(open, scope.AccountId, db, alarms, clock, ct);
            var me = await db.Accounts.AsNoTracking().Where(a => a.AccountId == scope.AccountId).Select(a => a.DisplayName).SingleOrDefaultAsync(ct) ?? "";
            var one = projectId is null ? null : rows.SingleOrDefault();
            var tz = one?.Timezone ?? rows.Select(r => r.Timezone).FirstOrDefault();
            string L(string vi, string e) => en ? e : vi;
            var fresh = rows.Sum(r => r.Fresh);
            var total = rows.Sum(r => r.Fresh + r.Stale);
            var exceed = rows.Sum(r => r.AlarmSensors);
            var off = rows.Sum(r => r.GatewaysOffline + r.CollectorsOffline);
            var b = new AitoGSM.Domain.Reporting.StatusBulletin(
                L("Bản tin trạng thái quan trắc", "Monitoring status bulletin"),
                one is not null ? $"{one.Name} · {one.Code}" : L($"Tất cả dự án ({rows.Count})", $"All projects ({rows.Count})"),
                L($"Lập lúc {AitoGSM.Domain.Reporting.StatusBulletinText.Local(now, tz)} · người lập {me}", $"Made at {AitoGSM.Domain.Reporting.StatusBulletinText.Local(now, tz)} · by {me}"),
                [
                    new(L("Dự án", "Projects"), rows.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    new(L("Cảm biến có số mới", "Sensors with fresh data"), $"{fresh} / {total}"),
                    new(L("Mất dữ liệu", "Data lost"), rows.Sum(r => r.Stale).ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    new(L("Đang vượt ngưỡng", "Exceeding thresholds"), exceed.ToString(System.Globalization.CultureInfo.InvariantCulture), exceed > 0),
                    new(L("Thiết bị mất kết nối", "Devices offline"), off.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                ],
                L("Cần xử lý ngay", "Needs action now"),
                [L("Mức", "Level"), L("Cảm biến", "Sensor"), L("Dự án", "Project"), L("Giá trị / ngưỡng", "Value / limit"), L("Chưa tiếp nhận", "Unacknowledged")],
                dtos.Where(a => a.AwaitingAck || a.Status == "ACTIVE").Select(a => new AitoGSM.Domain.Reporting.BulletinAlarm(
                    en ? AitoGSM.Domain.Alarms.ProjectStatus.LevelEn(a.Level, a.LevelLabel) : a.LevelLabel, a.PointCode ?? a.MeasurementCode, a.ProjectName ?? "",
                    $"{AitoGSM.Domain.Reporting.StatusBulletinText.Num(a.Value, a.Unit, en)} / {AitoGSM.Domain.Reporting.StatusBulletinText.Num(a.Limit, a.Unit, en)} {a.Unit}",
                    a.AwaitingAck ? AitoGSM.Domain.Reporting.StatusBulletinText.Due(a.AckDueAt, now, en) : L("Đã tiếp nhận", "Acknowledged"),
                    a.AwaitingAck && a.AckDueAt < now)).ToList(),
                L("Không có hồ sơ cảnh báo nào cần xử lý.", "No alarm records need action."),
                L("Dự án", "Projects"),
                [L("Dự án", "Project"), L("Trạng thái", "Status"), L("Có số mới", "Fresh"), L("Lần đo cuối", "Last reading"), L("Thiết bị", "Devices")],
                rows.OrderBy(r => r.StatusOrder).ThenBy(r => r.Code).Select(r => new AitoGSM.Domain.Reporting.BulletinProject(r.Name, r.Code, en ? r.StatusLabelEn : r.StatusLabel,
                    r.UnassignedChannels > 0 && r.Sensors == 0 ? L($"{r.UnassignedChannels} kênh thô", $"{r.UnassignedChannels} raw ch.") : $"{r.Fresh}/{r.Fresh + r.Stale}",
                    r.LastMeasuredAtUtc is { } t ? AitoGSM.Domain.Reporting.StatusBulletinText.Local(t, r.Timezone) : "—",
                    $"{r.Gateways - r.GatewaysOffline + r.Collectors - r.CollectorsOffline}/{r.Gateways + r.Collectors}")).ToList(),
                L("AitoGSM · bản tin lập theo yêu cầu, không gửi tự động · số liệu tại thời điểm lập", "AitoGSM · bulletin made on request, not sent automatically · data as at the time made"));
            var bytes = AitoGSM.Infrastructure.BaoCao.StatusBulletinPdf.Render(b);
            svc.Audit(scope.AccountId.ToString(), "overview.bulletin", "project", projectId, projectId, new { projects = rows.Count, alarms = b.Alarms.Count, lang = en ? "en" : "vi" }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.File(bytes, "application/pdf", AitoGSM.Domain.Reporting.StatusBulletinText.FileName(now, tz, one?.Code));
        }).RequireAuthorization();
        return app;
    }
}
