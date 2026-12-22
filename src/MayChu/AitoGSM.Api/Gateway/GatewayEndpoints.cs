using AitoGSM.Contracts.Devices;
using System.Text.Json;
using System.Text.Json.Nodes;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Gateway;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Gateway;
using AitoGSM.Infrastructure.Ingestion;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.Gateway;

/// <summary>Model: "WECON-H-AG" (mặc định) hoặc "USR-M300" (QĐ 26/11/2026 – Node-RED trên M300, Ethernet + 4G).</summary>
public sealed record CreateGatewayRequest(string Code, string Name, string StationCode, string? Model = null);
/// <summary>AceMeasureTimeoutMs / AceGapMs: thời gian chờ một lần đo ACE ADL-200A và thời gian im lặng kết thúc phản hồi (chủ dự án tự thử nghiệm, 25/11).</summary>
public sealed record UpdateGatewayRequest(string? Name, string? StationCode, int? PollSeconds, int? PublishSeconds, int? HeartbeatSeconds,
    List<ProfileSetting>? Profiles, string? Status, int? AceMeasureTimeoutMs = null, int? AceGapMs = null);
public sealed record ProfileSetting(string Id, bool Enabled, int Priority);

/// <summary>
/// WECON H-AG R03 – ICD-03 (HTTPS, P3/P4) và quản trị gateway. QĐ 25/11: KHÔNG còn mã kết nối – gateway nhận diện bằng MÃ GATEWAY ("gatewayId"
/// trong thân; GET /config dùng ?gatewayId=) – mã duy nhất toàn hệ thống. Đường truyền vẫn TLS. Mật khẩu MQTT máy chủ tự sinh, gửi kèm cấu hình HTTPS.
/// Thành công 202 (ACCEPTED) / 200 (DUPLICATE – đã nhận logic); 400 bản tin sai; 401 không có gateway mã này; 403 không khớp dự án; 503 thử lại sau.
/// </summary>
public static class GatewayEndpoints
{
    private const long MaxBody = 256 * 1024;

    public static IEndpointRouteBuilder MapGatewayEndpoints(this IEndpointRouteBuilder app)
    {
        var gw = app.MapGroup("/api/v1/gateway-ingestion").RequireRateLimiting(RateLimits.Ingestion);

        gw.MapPost("/telemetry", async (HttpContext http, IngestionService ing, GatewayService svc, CancellationToken ct) =>
        {
            var (g, payload, fail) = await AuthAsync(http, ing, svc, ct);
            if (fail is not null) return fail;
            var r = await svc.ProcessTelemetryAsync(g!, payload, "HTTPS", ct);
            return r.Kind switch
            {
                GatewayResultKind.Accepted => Results.Json(new { status = "ACCEPTED", readings = r.Readings, configVersion = r.ConfigVersion, missing = Missing(r) }, statusCode: 202),
                GatewayResultKind.Duplicate => Results.Json(new { status = "DUPLICATE", configVersion = r.ConfigVersion }, statusCode: 200),
                GatewayResultKind.Forbidden => Results.Json(new { status = "FORBIDDEN", errors = r.Errors }, statusCode: 403),
                GatewayResultKind.Unavailable => Results.Json(new { status = "RETRY", errors = r.Errors }, statusCode: 503),
                _ => Results.Json(new { status = "REJECTED", errors = r.Errors }, statusCode: 400),
            };
        });

        gw.MapPost("/heartbeat", async (HttpContext http, IngestionService ing, GatewayService svc, CancellationToken ct) =>
        {
            var (g, payload, fail) = await AuthAsync(http, ing, svc, ct);
            if (fail is not null) return fail;
            return Results.Json(new { status = "OK", configVersion = await svc.ProcessHeartbeatAsync(g!, payload, "HTTPS", ct) }, statusCode: 200);
        });

        // Cấu hình do website điều khiển: GET ?gatewayId=VBOX001 hoặc POST {"gatewayId": "VBOX001"} – kèm mật khẩu MQTT (gateway giữ trong RAM).
        gw.MapMethods("/config", ["GET", "POST"], async (HttpContext http, IngestionService ing, GatewayService svc, AitoDbContext db, IGatewayMqtt mqtt, MqttSecret secret, CancellationToken ct) =>
        {
            var (g, _, fail) = await AuthAsync(http, ing, svc, ct, allowEmpty: true);
            if (fail is not null) return fail;
            // Gateway tạo trước QĐ 25/11 chưa có mật khẩu MQTT tự sinh → sinh + cấp tài khoản MQTT ngay lần tải cấu hình đầu.
            var node = JsonNode.Parse(g!.Config.RootElement.GetRawText())!.AsObject();
            if (node[GatewayService.MqttPasswordKey] is null)
            {
                var pw = GatewayService.NewMqttPassword();
                node[GatewayService.MqttPasswordKey] = secret.Protect(pw); // C2: mã hóa khi lưu
                var tracked = await db.Gateways.SingleAsync(x => x.GatewayId == g.GatewayId, ct);
                tracked.Config = JsonSerializer.SerializeToDocument(node);
                await db.SaveChangesAsync(ct);
                var project = await db.Projects.AsNoTracking().SingleAsync(p => p.ProjectId == g.ProjectId, ct);
                await mqtt.ProvisionAsync(GatewayService.MqttUser(g), pw, GatewayService.TopicBase(project.Code, g), ct);
                g = tracked;
            }
            http.Response.Headers.CacheControl = "no-store";
            return Results.Text((await svc.BuildConfigAsync(g, ct, forGateway: true)).ToJsonString(), "application/json");
        });

        // ---------- quản trị (AITOGY)
        var g = app.MapGroup("/api/v1/projects/{projectId:guid}/gateways").RequireAuthorization().RequireCsrfHeaderOnWrites();
        g.MapGet("", async (HttpContext http, Guid projectId, AitoDbContext db, GatewayService svc, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var list = await db.Gateways.AsNoTracking().Where(x => x.ProjectId == projectId).OrderBy(x => x.Code).ToListAsync(ct);
            var ids = list.Select(x => x.SourceIdentityId).ToList();
            var health = await db.CollectorHealth.AsNoTracking().Where(h => ids.Contains(h.SourceIdentityId)).ToDictionaryAsync(h => h.SourceIdentityId, ct);
            var rows = new List<object>();
            foreach (var x in list)
            {
                health.TryGetValue(x.SourceIdentityId, out var h);
                var loggers = await svc.LoggersAsync(x, ct);
                rows.Add(new
                {
                    x.GatewayId, x.Code, x.Name, x.Model, x.StationCode, x.Status, x.ConfigVersion, x.LastSeenAt, x.LastNetwork, x.LastTransport,
                    mqttOnline = AitoGSM.Domain.Gateway.GatewayPresence.Online(x.MqttConnectedAt, x.MqttDisconnectedAt), x.MqttConnectedAt, x.MqttDisconnectedAt, // N2
                    config = GatewayService.Redacted(x.Config), devices = loggers.Select(l => new { l.DataloggerId, l.SerialNumber, connection = l.ConnectionConfig?.RootElement }),
                    health = h?.Snapshot.RootElement, mqttUser = GatewayService.MqttUser(x),
                });
            }
            return Results.Ok(rows);
        });

        g.MapPost("", async (HttpContext http, Guid projectId, CreateGatewayRequest r, AitoDbContext db, AccessService access, GatewayService svc, IGatewayMqtt mqtt,
            MqttSecret secret, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var project = await db.Projects.SingleOrDefaultAsync(p => p.ProjectId == projectId, ct);
            if (project is null) return ApiProblem.NotFound(http);
            var code = r.Code?.Trim() ?? ""; var name = r.Name?.Trim() ?? ""; var station = r.StationCode?.Trim() ?? "";
            var errors = new List<string>();
            if (!System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Za-z0-9_-]{1,32}$")) errors.Add("Mã gateway 1–32 ký tự chữ/số/-/_ (dùng trong chủ đề MQTT).");
            if (name.Length is 0 or > 80) errors.Add("Tên 1–80 ký tự.");
            if (!System.Text.RegularExpressions.Regex.IsMatch(station, "^[A-Za-z0-9_-]{1,32}$")) errors.Add("Mã trạm 1–32 ký tự chữ/số/-/_.");
            if (await db.Gateways.AnyAsync(x => x.Code == code, ct)) errors.Add($"Đã có gateway mã {code} (mã gateway duy nhất toàn hệ thống – gateway tự nhận diện bằng mã này).");
            var model = string.IsNullOrWhiteSpace(r.Model) ? "WECON-H-AG" : r.Model.Trim();
            if (model is not ("WECON-H-AG" or UsrM300.Model or UsrM100.Model)) errors.Add("Loại gateway: USR-M100, USR-M300 hoặc WECON-H-AG.");
            var m300 = model == UsrM300.Model;
            var m100 = model == UsrM100.Model; // khôi phục 15/12/2026: máy chủ gửi lệnh ACE qua MQTT truyền trong suốt
            if (errors.Count > 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chưa thêm được gateway.", errors);
            var scope = (await http.ScopeAsync())!;
            // QĐ 25/11: không cấp mã kết nối. Danh tính máy (để ghi số liệu) không có khóa nào khớp; mật khẩu MQTT tự sinh nằm trong cấu hình.
            var identity = new SourceIdentity { SourceIdentityId = Guid.CreateVersion7(), ProjectId = projectId, DisplayName = m100 ? $"Gateway USR-M100 {code}" : m300 ? $"Gateway USR-M300 {code}" : $"Gateway WECON {code}",
                SecretHash = Infrastructure.Setup.SensorSetupService.Unusable() };
            db.SourceIdentities.Add(identity);
            var mqttPassword = GatewayService.NewMqttPassword();
            // QĐ 26/11/2026: mật khẩu luôn xem được với AITOGY (AITOGY tự cài đặt) – lưu trong cấu hình
            var config = m100 ? GatewayService.DefaultM100Config() : m300 ? GatewayService.DefaultM300Config() : GatewayService.DefaultConfig();
            config[GatewayService.MqttPasswordKey] = secret.Protect(mqttPassword); // C2: mã hóa khi lưu
            var gwy = new Infrastructure.Persistence.Gateway
            {
                GatewayId = Guid.CreateVersion7(), ProjectId = projectId, Code = code, Name = name, Model = model, StationCode = station,
                SourceIdentityId = identity.SourceIdentityId, Config = JsonSerializer.SerializeToDocument(config), CreatedAt = DateTimeOffset.UtcNow,
                CreatedBy = scope.AccountId.ToString(),
            };
            db.Gateways.Add(gwy);
            access.Audit(scope.AccountId.ToString(), "gateway.create", "gateway", gwy.GatewayId, projectId, new { code, name, station, model }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            var topicBase = GatewayService.TopicBase(project.Code, gwy);
            var mqttNote = m100 ? await mqtt.ProvisionAsync(GatewayService.MqttUser(gwy), mqttPassword, GatewayService.M100Acls(topicBase), ct)
                : await mqtt.ProvisionAsync(GatewayService.MqttUser(gwy), mqttPassword, topicBase, ct);
            return Results.Ok(new { gwy.GatewayId, model, mqttUser = GatewayService.MqttUser(gwy), mqttNote, mqttPassword,
                config = await svc.BuildConfigAsync(gwy, ct) });
        });

        // Cấp lại mật khẩu MQTT (mật khẩu cũ hết hiệu lực ngay) – lưu trong cấu hình, luôn xem được với AITOGY (QĐ 26/11/2026)
        g.MapPost("/{gatewayId:guid}/mqtt-password", async (HttpContext http, Guid projectId, Guid gatewayId, AitoDbContext db, AccessService access, IGatewayMqtt mqtt,
            MqttSecret secret, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var x = await db.Gateways.SingleOrDefaultAsync(z => z.GatewayId == gatewayId && z.ProjectId == projectId, ct);
            if (x is null) return ApiProblem.NotFound(http);
            var project = await db.Projects.AsNoTracking().SingleAsync(z => z.ProjectId == projectId, ct);
            var pw = GatewayService.NewMqttPassword();
            var note = x.Model == UsrM100.Model
                ? await mqtt.ProvisionAsync(GatewayService.MqttUser(x), pw, GatewayService.M100Acls(GatewayService.TopicBase(project.Code, x)), ct)
                : await mqtt.ProvisionAsync(GatewayService.MqttUser(x), pw, GatewayService.TopicBase(project.Code, x), ct);
            if (note is not null) return ApiProblem.Of(http, 503, "MQTT_UNAVAILABLE", note, []);
            var cfg = JsonNode.Parse(x.Config.RootElement.GetRawText())!.AsObject();
            cfg[GatewayService.MqttPasswordKey] = secret.Protect(pw); // C2: lưu mã hóa – xem qua GET …/mqtt-password (có nhật ký)
            x.Config = JsonSerializer.SerializeToDocument(cfg);
            access.Audit(http.User.AccountId().ToString(), "gateway.mqtt_password", "gateway", x.GatewayId, projectId, new { x.Code }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { mqttUser = GatewayService.MqttUser(x), mqttPassword = pw });
        });

        // Xem mật khẩu MQTT hiện hành (B1, 16/12/2026): CHỈ qua endpoint riêng, quyền quản trị, ghi nhật ký (ai, giờ, IP), không lưu đệm.
        // Danh sách / phiếu cài đặt / cấu hình xem trên website KHÔNG còn chứa mật khẩu.
        g.MapGet("/{gatewayId:guid}/mqtt-password", async (HttpContext http, Guid projectId, Guid gatewayId, AitoDbContext db, AccessService access, MqttSecret secret, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var x = await db.Gateways.AsNoTracking().SingleOrDefaultAsync(z => z.GatewayId == gatewayId && z.ProjectId == projectId, ct);
            if (x is null) return ApiProblem.NotFound(http);
            var pw = x.Config.RootElement.TryGetProperty(GatewayService.MqttPasswordKey, out var v) && v.ValueKind == JsonValueKind.String ? secret.Unprotect(v.GetString()!) : null;
            access.Audit(http.User.AccountId().ToString(), "gateway.mqtt_password_view", "gateway", x.GatewayId, projectId,
                new { x.Code, ip = http.Connection.RemoteIpAddress?.ToString() }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { mqttUser = GatewayService.MqttUser(x), mqttPassword = pw, showSeconds = 30 });
        });

        g.MapPut("/{gatewayId:guid}", async (HttpContext http, Guid projectId, Guid gatewayId, UpdateGatewayRequest r, AitoDbContext db, AccessService access, GatewayService svc,
            IGatewayMqtt mqtt, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var x = await db.Gateways.SingleOrDefaultAsync(z => z.GatewayId == gatewayId && z.ProjectId == projectId, ct);
            if (x is null) return ApiProblem.NotFound(http);
            var errors = new List<string>();
            var c = JsonNode.Parse(x.Config.RootElement.GetRawText())!.AsObject();
            if (r.PollSeconds is { } p) { if (p is < 5 or > 86400) errors.Add("Chu kỳ đo 5–86400 giây."); else c["pollSeconds"] = p; }
            if (r.PublishSeconds is { } s) { if (s is < 5 or > 86400) errors.Add("Chu kỳ gửi 5–86400 giây."); else c["publishSeconds"] = s; }
            if (r.HeartbeatSeconds is { } hb) { if (hb is < 30 or > 86400) errors.Add("Chu kỳ heartbeat 30–86400 giây."); else c["heartbeatSeconds"] = hb; }
            if (r.AceMeasureTimeoutMs is { } am) { if (am is < 5_000 or > 600_000) errors.Add("Thời gian chờ đo ACE 5–600 giây."); else c["aceMeasureTimeoutMs"] = am; }
            if (r.AceGapMs is { } ag) { if (ag is < 500 or > 30_000) errors.Add("Thời gian im lặng kết thúc phản hồi ACE 0,5–30 giây."); else c["aceGapMs"] = ag; }
            // ACE ADL-200A: chu kỳ nhanh nhất 5 phút (chủ dự án 25/11)
            if (r.PollSeconds is { } pa && pa < AceAdl200a.MinPollSeconds
                && (x.Model == UsrM100.Model || (await svc.LoggersAsync(x, ct)).Any(l => l.ProfileCode == AceAdl200a.ProfileCode)))
                errors.Add("Gateway có ACE ADL-200A: chu kỳ đo ít nhất 5 phút.");
            if (r.Profiles is { } ps && c["profiles"] is JsonArray)
            {
                var arr = c["profiles"]!.AsArray();
                foreach (var ps1 in ps)
                    if (arr.FirstOrDefault(n => n!["id"]!.GetValue<string>() == ps1.Id) is JsonObject o) { o["enabled"] = ps1.Enabled; o["priority"] = ps1.Priority; }
                if (!arr.Any(n => n!["enabled"]!.GetValue<bool>())) errors.Add("Phải bật ít nhất một đường truyền.");
            }
            if (r.Name is { } nm && nm.Trim().Length is 0 or > 80) errors.Add("Tên 1–80 ký tự.");
            if (r.Status is { } stt && stt is not ("active" or "disabled")) errors.Add("Trạng thái: active / disabled.");
            if (errors.Count > 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chưa lưu được.", errors);
            var old = x.Config.RootElement.GetRawText();
            x.Config = JsonSerializer.SerializeToDocument(c); x.ConfigVersion++;
            if (r.Name is { } n2) x.Name = n2.Trim();
            if (r.Status is { } st2) x.Status = st2;
            access.Audit(http.User.AccountId().ToString(), "gateway.update", "gateway", x.GatewayId, projectId, new { old, config = c.ToJsonString(), x.Name, x.Status }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            var project = await db.Projects.AsNoTracking().SingleAsync(z => z.ProjectId == projectId, ct);
            if (x.Model != UsrM100.Model) await mqtt.PublishConfigAsync(GatewayService.TopicBase(project.Code, x), await svc.BuildConfigAsync(x, ct), ct);
            return Results.Ok(new { x.ConfigVersion });
        });

        // USR-M300: chương trình Node-RED đã điền mã gateway + địa chỉ máy chủ (nhập vào Node-RED của M300: Menu › Import)
        g.MapGet("/{gatewayId:guid}/node-red-flow", async (HttpContext http, Guid projectId, Guid gatewayId, AitoDbContext db, GatewayService svc, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var x = await db.Gateways.SingleOrDefaultAsync(z => z.GatewayId == gatewayId && z.ProjectId == projectId, ct);
            if (x is null) return ApiProblem.NotFound(http);
            if (x.Model != UsrM300.Model) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chương trình Node-RED chỉ dành cho USR-M300.");
            if (GatewayService.EnsureIngestToken(x)) await db.SaveChangesAsync(ct); // RS-04: gateway cũ chưa có token
            await using var res = typeof(GatewayEndpoints).Assembly.GetManifestResourceStream("aito-m300-flow.json")!;
            var text = await new StreamReader(res).ReadToEndAsync(ct);
            static string J(string s) => JsonSerializer.Serialize(s)[1..^1]; // thoát ký tự cho chuỗi JSON
            text = text.Replace("__AITO_GATEWAY_ID__", J(x.Code)).Replace("__AITO_SERVER__", J(svc.PublicBaseUrl))
                .Replace("__AITO_GATEWAY_TOKEN__", J(GatewayService.Str(x.Config.RootElement, GatewayService.IngestTokenKey) ?? ""));
            return Results.File(System.Text.Encoding.UTF8.GetBytes(text), "application/json", $"aito-m300-{x.Code}.json");
        });

        g.MapGet("/{gatewayId:guid}/config", async (HttpContext http, Guid projectId, Guid gatewayId, AitoDbContext db, GatewayService svc, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var x = await db.Gateways.SingleOrDefaultAsync(z => z.GatewayId == gatewayId && z.ProjectId == projectId, ct);
            if (x is not null && GatewayService.EnsureIngestToken(x)) await db.SaveChangesAsync(ct); // RS-04: gateway cũ chưa có token → cấp để cài vào thiết bị
            return x is null ? ApiProblem.NotFound(http) : Results.Text((await svc.BuildConfigAsync(x, ct)).ToJsonString(new JsonSerializerOptions { WriteIndented = true }), "application/json");
        });

        g.MapGet("/{gatewayId:guid}/events", async (HttpContext http, Guid projectId, Guid gatewayId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var x = await db.Gateways.AsNoTracking().SingleOrDefaultAsync(z => z.GatewayId == gatewayId && z.ProjectId == projectId, ct);
            if (x is null) return ApiProblem.NotFound(http);
            var ev = await db.EdgeDiagnostics.AsNoTracking().Where(e => e.SourceIdentityId == x.SourceIdentityId).OrderByDescending(e => e.OccurredAt).Take(200).ToListAsync(ct);
            return Results.Ok(ev.Select(e => new { e.OccurredAt, e.Code, e.DeviceSerial, detail = e.Detail?.RootElement }));
        });
        return app;
    }

    private static object? Missing(GatewayResult r) => r.Missing is { } m ? new { from = m.From, to = m.To } : null;

    /// <summary>Nhận diện gateway theo mã: trường "gatewayId" trong thân JSON, hoặc ?gatewayId= (GET /config). Không còn mã kết nối (QĐ 25/11).</summary>
    private static async Task<(Infrastructure.Persistence.Gateway? G, JsonElement Payload, IResult? Fail)> AuthAsync(HttpContext http, IngestionService ing, GatewayService svc,
        CancellationToken ct, bool allowEmpty = false)
    {
        if (http.Request.ContentLength is > MaxBody) return (null, default, Results.Json(new { status = "REJECTED", errors = new[] { "Bản tin quá lớn" } }, statusCode: 413));
        JsonElement payload = default;
        if (http.Request.ContentLength is > 0 || http.Request.Headers.ContentType.ToString().Contains("json"))
        {
            try { using var doc = await JsonDocument.ParseAsync(http.Request.Body, cancellationToken: ct); payload = doc.RootElement.Clone(); }
            catch (JsonException) { if (!allowEmpty) return (null, default, Results.Json(new { status = "REJECTED", errors = new[] { "Thân không phải JSON" } }, statusCode: 400)); }
        }
        else if (!allowEmpty) return (null, default, Results.Json(new { status = "REJECTED", errors = new[] { "Thiếu thân JSON" } }, statusCode: 400));
        var code = payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("gatewayId", out var gi) && gi.ValueKind == JsonValueKind.String ? gi.GetString()
            : http.Request.Query["gatewayId"].ToString() is { Length: > 0 } q ? q : null;
        Infrastructure.Persistence.Gateway? g;
        try { g = await svc.ByCodeAsync(code?.Trim(), ct); }
        catch (Exception ex) when (StoreFailures.IsUnavailable(ex)) { return (null, default, Results.Json(new { status = "RETRY" }, statusCode: 503)); }
        // USR-M100 không dùng các endpoint này: số liệu do máy chủ tự hỏi qua MQTT
        // Gateway GENERIC (QĐ 15/12/2026) chỉ nhận qua /api/v1/ingest có token – không qua đường nhận diện bằng mã
        if (g is null || g.Model == UsrM100.Model || g.Model == VendorGateway.Model) return (null, default, Results.Json(new { status = "UNAUTHORIZED" }, statusCode: 401));
        // RS-04: phải kèm token riêng của gateway (so hằng thời gian) – chỉ biết mã gateway không đủ để gửi số liệu / lấy cấu hình
        var token = GatewayService.GatewayTokenFrom(http.Request.Headers.Authorization.ToString(), http.Request.Headers["X-Aito-Gateway-Token"].ToString(),
            http.Request.Query["token"].ToString());
        if (!GatewayService.TokenMatches(g, token)) return (null, default, Results.Json(new { status = "UNAUTHORIZED" }, statusCode: 401));
        return (g, payload, null);
    }

    private static async Task<IResult?> Admin(HttpContext http)
    {
        var scope = await http.ScopeAsync();
        if (scope is null) return Results.Unauthorized();
        return scope.IsAitogy ? null : ApiProblem.Forbidden(http);
    }
}
