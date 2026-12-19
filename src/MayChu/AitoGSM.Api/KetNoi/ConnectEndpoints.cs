using AitoGSM.Api.Access;
using AitoGSM.Domain.Gateway;
using AitoGSM.Infrastructure.Gateway;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.KetNoi;

/// <summary>
/// Giai đoạn C (Kiến trúc R01, chủ dự án 15/12/2026: "AitoGSM cũng chính là một máy chủ, có địa chỉ, API… để truyền dữ liệu từ hiện trường về"):
/// - GET /api/v1/overview/health – Tổng quan nhẹ: mỗi dự án số cảm biến có số mới / đã cũ (đọc bảng giá trị hiện thời), gateway + máy thu thập mất kết nối.
/// - GET /api/v1/connect/info – địa chỉ máy chủ, cổng MQTT, các API nhận dữ liệu (AITOGY).
/// - GET /api/v1/connect/devices – mọi thiết bị truyền tin (gateway USR-M100/M300/WECON, máy thu thập PC) của mọi dự án: trực tuyến, lần cuối, mạng (AITOGY).
/// </summary>
public static class ConnectEndpoints
{
    /// <summary>Trực tuyến khi lần liên lạc cuối trong 3 chu kỳ đo của dự án (ít nhất 15 phút).</summary>
    public static TimeSpan OnlineWindow(int? intervalSeconds) => TimeSpan.FromSeconds(Math.Max(900, 3 * (intervalSeconds ?? 300)));

    /// <summary>GD-6: khóa «Đo ngay» 60 giây theo gateway (trong tiến trình API).</summary>
    internal static readonly MeasureCooldown MeasureLock = new(TimeSpan.FromSeconds(60));

    public static IEndpointRouteBuilder MapConnectEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/overview/health", async (HttpContext http, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            var now = clock.GetUtcNow();
            var projects = (await db.Projects.AsNoTracking().OrderBy(p => p.Code).Select(p => new { p.ProjectId, p.Code, p.Name, p.MeasureIntervalSeconds }).ToListAsync(ct))
                .Where(p => scope.CanRead(p.ProjectId)).ToList();
            var ids = projects.Select(p => p.ProjectId).ToList();
            var latest = await db.LatestValues.AsNoTracking().Where(v => ids.Contains(v.ProjectId) && v.Source == "ENG")
                .Select(v => new { v.ProjectId, v.MeasuredAt }).ToListAsync(ct);
            // D3 / BC B3: kênh có số thô nhưng chưa có giá trị kỹ thuật (chưa gắn cảm biến) – đếm để Tổng quan không hiện "0/0 · Bình thường"
            var rawCh = (await db.LatestValues.AsNoTracking().Where(v => ids.Contains(v.ProjectId) && v.Source != "ENG")
                    .Select(v => new { v.ProjectId, v.MeasurementId }).ToListAsync(ct))
                .GroupBy(v => v.ProjectId).ToDictionary(g => g.Key, g => g.Select(v => v.MeasurementId).Distinct().Count());
            var raw = await db.LatestValues.AsNoTracking().Where(v => ids.Contains(v.ProjectId))
                .GroupBy(v => v.ProjectId).Select(g => new { ProjectId = g.Key, Last = g.Max(v => v.MeasuredAt) }).ToDictionaryAsync(x => x.ProjectId, x => x.Last, ct);
            var gws = scope.IsAitogy ? await db.Gateways.AsNoTracking().Where(g => ids.Contains(g.ProjectId) && g.Status == "active")
                .Select(g => new { g.ProjectId, g.LastSeenAt, g.MqttConnectedAt, g.MqttDisconnectedAt }).ToListAsync(ct) : [];
            var machines = scope.IsAitogy ? await (from l in db.EdgeMachineIdentities.AsNoTracking()
                                                  join m in db.EdgeMachines.AsNoTracking() on l.MachineId equals m.MachineId
                                                  join s in db.SourceIdentities.AsNoTracking() on l.SourceIdentityId equals s.SourceIdentityId
                                                  where ids.Contains(s.ProjectId)
                                                  select new { s.ProjectId, m.MachineId, m.LastSeenAt }).ToListAsync(ct) : [];
            // Cảnh báo đang mở theo dự án – cùng nguồn với trang Cảnh báo (alm.episode ACTIVE)
            var alarms = (await db.AlarmEpisodes.AsNoTracking().Where(e => ids.Contains(e.ProjectId) && e.Status == "ACTIVE")
                    .Select(e => new { e.ProjectId, e.LevelRank, e.LevelCode, e.LevelLabel }).ToListAsync(ct))
                .GroupBy(e => e.ProjectId).ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.LevelRank).First());
            var rows = projects.Select(p =>
            {
                var win = OnlineWindow(p.MeasureIntervalSeconds);
                var mine = latest.Where(v => v.ProjectId == p.ProjectId).ToList();
                var g = gws.Where(x => x.ProjectId == p.ProjectId).ToList();
                var m = machines.Where(x => x.ProjectId == p.ProjectId).DistinctBy(x => x.MachineId).ToList();
                var cycle = Domain.Alarms.DataFreshness.CycleSeconds(null, p.MeasureIntervalSeconds);
                var freshN = mine.Count(v => Domain.Alarms.DataFreshness.Of(v.MeasuredAt, cycle, now) == Domain.Alarms.DataFreshness.Fresh);
                var offN = g.Count(x => !GatewayPresence.Up(x.LastSeenAt, x.MqttConnectedAt, x.MqttDisconnectedAt, now, win)) + m.Count(x => now - x.LastSeenAt > win);
                alarms.TryGetValue(p.ProjectId, out var al);
                // B3 (R04, S1): trạng thái tính ở máy chủ theo thứ tự ưu tiên – giao diện chỉ hiển thị
                var unassigned = mine.Count == 0 ? rawCh.GetValueOrDefault(p.ProjectId) : 0;
                var st = Domain.Alarms.ProjectStatus.Of(al?.LevelRank, al?.LevelCode, al?.LevelLabel, offN, mine.Count, mine.Count - freshN, unassigned);
                return new
                {
                    p.ProjectId, p.Code, p.Name, intervalSeconds = p.MeasureIntervalSeconds,
                    status = st.Status, statusLabel = st.LabelVi, statusLabelEn = st.LabelEn, statusOrder = Domain.Alarms.ProjectStatus.Order(st.Status),
                    alarmLevel = st.AlarmLevel, alarmRank = st.AlarmRank,
                    // Độ mới cảm biến: hàm chung DataFreshness (A1, 16/12/2026) theo tần suất dự án
                    sensors = mine.Count, unassignedChannels = unassigned,
                    fresh = freshN, stale = mine.Count - freshN,
                    lastMeasuredAtUtc = raw.TryGetValue(p.ProjectId, out var last) ? last : (DateTimeOffset?)null,
                    gateways = g.Count, gatewaysOffline = g.Count(x => !GatewayPresence.Up(x.LastSeenAt, x.MqttConnectedAt, x.MqttDisconnectedAt, now, win)),
                    collectors = m.Count, collectorsOffline = m.Count(x => now - x.LastSeenAt > win),
                };
            }).ToList();
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { serverTimeUtc = now, projects = rows });
        }).RequireAuthorization();

        var g = app.MapGroup("/api/v1/connect").RequireAuthorization().RequireCsrfHeaderOnWrites();
        g.MapGet("/info", async (HttpContext http, GatewayService gw) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.IsAitogy) return ApiProblem.Forbidden(http);
            var mqtt = Uri.TryCreate(gw.MqttPublicUrl, UriKind.Absolute, out var u) ? u : null;
            return Results.Ok(new
            {
                baseUrl = gw.PublicBaseUrl,
                mqtt = new { url = gw.MqttPublicUrl, host = mqtt?.Host, port = mqtt?.Port, tls = "TLS 1.2", topicRoot = "aitomonitoring/v1/{dự án}/{trạm}/{gateway}" },
                endpoints = new object[]
                {
                    new { name = "Tiếp nhận lô số liệu chuẩn (canonical-reading-batch v1)", method = "POST", path = "/api/v1/ingestion/batches", auth = "Bearer token của nguồn" },
                    new { name = "Gateway – cấu hình", method = "GET", path = "/api/v1/gateway-ingestion/config?gatewayId=…", auth = "mã gateway (M300 / WECON)" },
                    new { name = "Gateway – bản tin số liệu", method = "POST", path = "/api/v1/gateway-ingestion/telemetry", auth = "mã gateway (M300 / WECON)" },
                    new { name = "Gateway – nhịp tim", method = "POST", path = "/api/v1/gateway-ingestion/heartbeat", auth = "mã gateway (M300 / WECON)" },
                    new { name = "Máy thu thập PC – cấu hình / số liệu / nhịp tim", method = "GET·POST", path = "/api/v1/edge/…", auth = "khóa máy (X-Aito-Machine)" },
                    new { name = "USR-M100 – truyền trong suốt (máy chủ hỏi)", method = "MQTT", path = "…/comN/down → …/comN/up, …/will", auth = "tài khoản MQTT riêng từng gateway" },
                    new { name = "Nhập tệp CSV / TOA5 / số đo tay", method = "POST", path = "/api/v1/projects/{id}/import/csv/…", auth = "đăng nhập AITOGY / quản trị dự án" },
                    new { name = "Giá trị hiện thời + luồng cập nhật trực tiếp (SSE)", method = "GET", path = "/api/v1/projects/{id}/latest · /stream", auth = "đăng nhập" },
                },
            });
        });

        // «Đo ngay» cho USR-M100 (máy chủ hỏi): hỏi mọi ADL-200A của gateway ngay, không chờ mốc chu kỳ – phục vụ lắp đặt / thử thiết bị thật
        g.MapPost("/gateways/{gatewayId:guid}/measure-now", async (HttpContext http, Guid gatewayId, AitoDbContext db, IServiceProvider sp, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.IsAitogy) return ApiProblem.Forbidden(http);
            var x = await db.Gateways.AsNoTracking().SingleOrDefaultAsync(z => z.GatewayId == gatewayId && z.Status == "active", ct);
            if (x is null) return ApiProblem.NotFound(http);
            if (x.Model != UsrM100.Model) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "«Đo ngay» dành cho USR-M100 (máy chủ hỏi). USR-M300 / WECON tự đo theo chu kỳ.");
            var poller = sp.GetRequiredService<IM100Control>(); // AR2: chung tiến trình = bộ hỏi; tách tiến trình = gửi lệnh sang «thu-nhan»
            if (!poller.Available) return ApiProblem.Of(http, 503, "MQTT_UNAVAILABLE", "Máy chủ chưa bật MQTT – không hỏi được USR-M100.");
            // GD-6 (5.1 – 38): khóa 60 giây sau mỗi lần bấm, theo từng gateway
            var left = MeasureLock.TryStart(gatewayId, DateTimeOffset.UtcNow);
            if (left > TimeSpan.Zero)
            {
                http.Response.Headers.RetryAfter = ((int)Math.Ceiling(left.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                return ApiProblem.Of(http, 429, "COOLDOWN", $"Vừa gửi lệnh đo – chờ {(int)Math.Ceiling(left.TotalSeconds)} giây rồi bấm lại.");
            }
            if (poller.TryMeasureNow(gatewayId)) return Results.Accepted(value: new { started = true, lockSeconds = (int)MeasureLock.Window.TotalSeconds });
            MeasureLock.Cancel(gatewayId);
            return ApiProblem.Of(http, 409, "BUSY", "Gateway đang được hỏi – chờ lượt hiện tại xong (tối đa vài phút).");
        });

        // «Dò ADL-200A» qua USR-M100: hỏi giờ ID 1–7 trên COM1/COM2 (chỉ đọc) – kết quả hiện ở danh sách thiết bị (discovery)
        g.MapPost("/gateways/{gatewayId:guid}/discover", async (HttpContext http, Guid gatewayId, AitoDbContext db, IServiceProvider sp, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.IsAitogy) return ApiProblem.Forbidden(http);
            var x = await db.Gateways.AsNoTracking().SingleOrDefaultAsync(z => z.GatewayId == gatewayId && z.Status == "active", ct);
            if (x is null) return ApiProblem.NotFound(http);
            if (x.Model != UsrM100.Model) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Tự dò ADL-200A dành cho USR-M100 (máy chủ hỏi).");
            var poller = sp.GetRequiredService<IM100Control>(); // AR2: chung tiến trình = bộ hỏi; tách tiến trình = gửi lệnh sang «thu-nhan»
            if (!poller.Available) return ApiProblem.Of(http, 503, "MQTT_UNAVAILABLE", "Máy chủ chưa bật MQTT – không hỏi được USR-M100.");
            return poller.TryDiscover(gatewayId) ? Results.Accepted(value: new { started = true, seconds = 2 * AitoGSM.Contracts.Devices.AceAdl200a.MaxLogger * UsrM100Poller.DiscoverTimeoutMs / 1000 })
                : ApiProblem.Of(http, 409, "BUSY", "Gateway đang được hỏi – thử lại sau ít phút.");
        });

        g.MapGet("/devices", async (HttpContext http, AitoDbContext db, GatewayService svc, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.IsAitogy) return ApiProblem.Forbidden(http);
            var now = clock.GetUtcNow();
            var projects = await db.Projects.AsNoTracking().ToDictionaryAsync(p => p.ProjectId, p => new { p.Code, p.Name, p.MeasureIntervalSeconds }, ct);
            var list = new List<object>();
            var gwList = await db.Gateways.AsNoTracking().Where(x => x.Status == "active").OrderBy(x => x.Code).ToListAsync(ct);
            var sids = gwList.Select(x => x.SourceIdentityId).ToList();
            var health = await db.CollectorHealth.AsNoTracking().Where(h => sids.Contains(h.SourceIdentityId)).ToDictionaryAsync(h => h.SourceIdentityId, h => h.Snapshot, ct);
            foreach (var x in gwList)
            {
                System.Text.Json.JsonElement? disc = health.TryGetValue(x.SourceIdentityId, out var snap) && snap.RootElement.TryGetProperty("m100.discovery", out var dv) ? dv.Clone() : null;
                if (!projects.TryGetValue(x.ProjectId, out var p)) continue; // dự án trong Thùng rác
                var count = (await svc.LoggersAsync(x, ct)).Count;
                list.Add(new
                {
                    kind = "GATEWAY", id = x.GatewayId, code = x.Code, name = x.Name, model = x.Model, projectId = x.ProjectId, projects = new[] { p.Code },
                    // N2: «online» = gateway hoạt động (MQTT đang nối hoặc có số gần đây); «loggerAnswering» = có số trong cửa sổ – hiển thị tách riêng
                    lastSeenAtUtc = x.LastSeenAt, online = GatewayPresence.Up(x.LastSeenAt, x.MqttConnectedAt, x.MqttDisconnectedAt, now, OnlineWindow(p.MeasureIntervalSeconds)),
                    loggerAnswering = x.LastSeenAt is { } ls && now - ls <= OnlineWindow(p.MeasureIntervalSeconds),
                    mqttOnline = GatewayPresence.Online(x.MqttConnectedAt, x.MqttDisconnectedAt), mqttConnectedAtUtc = x.MqttConnectedAt, mqttDisconnectedAtUtc = x.MqttDisconnectedAt,
                    network = x.LastNetwork, transport = x.Model == UsrM100.Model ? "MQTT (máy chủ hỏi)" : x.LastTransport, dataloggers = count, version = (string?)null, discovery = disc,
                });
            }
            var links = await (from l in db.EdgeMachineIdentities.AsNoTracking()
                               join s in db.SourceIdentities.AsNoTracking() on l.SourceIdentityId equals s.SourceIdentityId
                               select new { l.MachineId, s.ProjectId }).ToListAsync(ct);
            foreach (var m in await db.EdgeMachines.AsNoTracking().OrderBy(m => m.Hostname).ToListAsync(ct))
            {
                var ps = links.Where(l => l.MachineId == m.MachineId && projects.ContainsKey(l.ProjectId)).Select(l => l.ProjectId).Distinct().ToList();
                var win = ps.Count == 0 ? OnlineWindow(null) : ps.Select(id => OnlineWindow(projects[id].MeasureIntervalSeconds)).Max();
                list.Add(new
                {
                    kind = "COLLECTOR", id = m.MachineId, code = m.Hostname, name = m.Hostname, model = "Máy thu thập PC", projectId = ps.Count > 0 ? ps[0] : (Guid?)null,
                    projects = ps.Select(id => projects[id].Code).ToArray(), lastSeenAtUtc = (DateTimeOffset?)m.LastSeenAt, online = now - m.LastSeenAt <= win,
                    network = (string?)null, transport = "HTTPS", dataloggers = (int?)null, version = m.CollectorVersion, discovery = (System.Text.Json.JsonElement?)null,
                });
            }
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { serverTimeUtc = now, devices = list });
        });
        return app;
    }
}
