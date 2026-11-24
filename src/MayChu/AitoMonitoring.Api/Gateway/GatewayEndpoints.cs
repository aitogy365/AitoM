using System.Text.Json;
using System.Text.Json.Nodes;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Domain.Gateway;
using AitoMonitoring.Infrastructure.Access;
using AitoMonitoring.Infrastructure.Gateway;
using AitoMonitoring.Infrastructure.Ingestion;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.Gateway;

public sealed record CreateGatewayRequest(string Code, string Name, string StationCode);
public sealed record UpdateGatewayRequest(string? Name, string? StationCode, int? PollSeconds, int? PublishSeconds, int? HeartbeatSeconds,
    List<ProfileSetting>? Profiles, string? Status);
public sealed record ProfileSetting(string Id, bool Enabled, int Priority);

/// <summary>
/// WECON H-AG R03 – ICD-03 (HTTPS, P3/P4) và quản trị gateway. Gateway xác thực bằng MÃ KẾT NỐI riêng (danh tính máy hiện có):
/// header "Authorization: Bearer …" hoặc trường "gatewayToken" trong thân (tài liệu Lua WECON chưa chứng minh đặt được header) – mã bị bỏ trước khi lưu.
/// Thành công 202 (ACCEPTED) / 200 (DUPLICATE – đã nhận logic); 400 bản tin sai; 401 mã sai; 403 không khớp gateway/dự án; 503 thử lại sau.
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

        // Cấu hình do website điều khiển: GET (có header) hoặc POST {"gatewayToken": "..."}
        gw.MapMethods("/config", ["GET", "POST"], async (HttpContext http, IngestionService ing, GatewayService svc, CancellationToken ct) =>
        {
            var (g, _, fail) = await AuthAsync(http, ing, svc, ct, allowEmpty: true);
            if (fail is not null) return fail;
            http.Response.Headers.CacheControl = "no-store";
            return Results.Text((await svc.BuildConfigAsync(g!, ct)).ToJsonString(), "application/json");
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
                    config = x.Config.RootElement, devices = loggers.Select(l => new { l.DataloggerId, l.SerialNumber, connection = l.ConnectionConfig?.RootElement }),
                    health = h?.Snapshot.RootElement, mqttUser = GatewayService.MqttUser(x),
                });
            }
            return Results.Ok(rows);
        });

        g.MapPost("", async (HttpContext http, Guid projectId, CreateGatewayRequest r, AitoDbContext db, AccessService access, GatewayService svc, IGatewayMqtt mqtt,
            CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var project = await db.Projects.SingleOrDefaultAsync(p => p.ProjectId == projectId, ct);
            if (project is null) return ApiProblem.NotFound(http);
            var code = r.Code?.Trim() ?? ""; var name = r.Name?.Trim() ?? ""; var station = r.StationCode?.Trim() ?? "";
            var errors = new List<string>();
            if (!System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Za-z0-9_-]{1,32}$")) errors.Add("Mã gateway 1–32 ký tự chữ/số/-/_ (dùng trong chủ đề MQTT).");
            if (name.Length is 0 or > 80) errors.Add("Tên 1–80 ký tự.");
            if (!System.Text.RegularExpressions.Regex.IsMatch(station, "^[A-Za-z0-9_-]{1,32}$")) errors.Add("Mã trạm 1–32 ký tự chữ/số/-/_.");
            if (await db.Gateways.AnyAsync(x => x.ProjectId == projectId && x.Code == code, ct)) errors.Add($"Đã có gateway {code}.");
            if (errors.Count > 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chưa thêm được gateway.", errors);
            var scope = (await http.ScopeAsync())!;
            var cred = await access.IssueCredentialAsync(scope, projectId, $"Gateway WECON {code}", http.TraceIdentifier, ct);
            var gwy = new Infrastructure.Persistence.Gateway
            {
                GatewayId = Guid.CreateVersion7(), ProjectId = projectId, Code = code, Name = name, Model = "WECON-H-AG", StationCode = station,
                SourceIdentityId = cred.SourceIdentityId, Config = JsonSerializer.SerializeToDocument(GatewayService.DefaultConfig()), CreatedAt = DateTimeOffset.UtcNow,
                CreatedBy = scope.AccountId.ToString(),
            };
            db.Gateways.Add(gwy);
            access.Audit(scope.AccountId.ToString(), "gateway.create", "gateway", gwy.GatewayId, projectId, new { code, name, station }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            var mqttNote = await mqtt.ProvisionAsync(GatewayService.MqttUser(gwy), cred.Token, GatewayService.TopicBase(project.Code, gwy), ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { gwy.GatewayId, token = cred.Token, mqttUser = GatewayService.MqttUser(gwy), mqttNote, config = await svc.BuildConfigAsync(gwy, ct) });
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
            if (r.Profiles is { } ps)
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
            await mqtt.PublishConfigAsync(GatewayService.TopicBase(project.Code, x), await svc.BuildConfigAsync(x, ct), ct);
            return Results.Ok(new { x.ConfigVersion });
        });

        g.MapGet("/{gatewayId:guid}/config", async (HttpContext http, Guid projectId, Guid gatewayId, AitoDbContext db, GatewayService svc, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var x = await db.Gateways.AsNoTracking().SingleOrDefaultAsync(z => z.GatewayId == gatewayId && z.ProjectId == projectId, ct);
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

    /// <summary>Xác thực gateway: header Bearer hoặc trường gatewayToken trong thân JSON.</summary>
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
        var header = http.Request.Headers.Authorization.ToString();
        var token = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..].Trim()
            : payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty(GatewayEnvelopeParser.TokenField, out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
        SourceIdentity? identity;
        try { identity = await ing.AuthenticateAsync(token, ct); }
        catch (Exception ex) when (StoreFailures.IsUnavailable(ex)) { return (null, default, Results.Json(new { status = "RETRY" }, statusCode: 503)); }
        var g = identity is null ? null : await svc.ByIdentityAsync(identity.SourceIdentityId, ct);
        if (g is null) return (null, default, Results.Json(new { status = "UNAUTHORIZED" }, statusCode: 401));
        return (g, payload, null);
    }

    private static async Task<IResult?> Admin(HttpContext http)
    {
        var scope = await http.ScopeAsync();
        if (scope is null) return Results.Unauthorized();
        return scope.IsAitogy ? null : ApiProblem.Forbidden(http);
    }
}
