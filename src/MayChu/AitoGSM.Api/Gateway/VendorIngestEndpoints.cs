using System.Text.Json;
using System.Text.Json.Nodes;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Gateway;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Gateway;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.Gateway;

public sealed record CreateVendorGatewayRequest(string Code, string Name, string StationCode, string? CustomTopic = null);
public sealed record VendorOptionsRequest(string? CustomTopic, bool? AllowTokenInUrl, bool? AllowPlain);

/// <summary>
/// G1/G2 – Thiết kế "Kênh truyền dữ liệu" 15/12/2026 §1–3 (chủ dự án duyệt): thiết bị của hãng đẩy thẳng về VPS, hiện trường chỉ điền trường do hệ thống sinh.
///
/// HTTP mở (thiết bị → máy chủ):
///   POST /api/v1/ingest/{mã-gateway}            – token ở header "Authorization: Bearer …" (hoặc "X-Aito-Token")
///   POST /api/v1/ingest/{mã-gateway}/{token}    – token trong URL, CHỈ khi bật cho thiết bị đó (thiết bị không khai được header)
///   Thân: JSON / CSV (một hoặc nhiều dòng) / key=value / form – theo mẫu thiết bị. ≤ 256 KB.
///   202 ACCEPTED (kèm số giá trị) | 202 LEARNING (chưa có mẫu – đã giữ bản tin) | 200 DUPLICATE | 400 QUARANTINED (giữ bản gốc, xử lý lại được)
///   | 401 sai mã/token (không phân biệt để không lộ mã) | 403 HTTPS_REQUIRED | 413 quá lớn | 429 gửi quá dày | 503 RETRY.
///
/// Quản trị (AITOGY): /api/v1/projects/{projectId}/vendor-gateways – tạo gateway GENERIC, phiếu cài đặt, chế độ học, lưu mẫu, tùy chọn, cấp lại token, xử lý lại.
/// </summary>
public static class VendorIngestEndpoints
{
    private const long MaxBody = VendorPayloadParser.MaxBytes;

    public static IEndpointRouteBuilder MapVendorIngestEndpoints(this IEndpointRouteBuilder app)
    {
        var ing = app.MapGroup("/api/v1/ingest").RequireRateLimiting(RateLimits.Ingestion);
        ing.MapPost("/{code}", (HttpContext http, string code, GatewayService svc, IHostEnvironment env, CancellationToken ct) => IngestAsync(http, code, null, svc, env, ct));
        ing.MapPost("/{code}/{token}", (HttpContext http, string code, string token, GatewayService svc, IHostEnvironment env, CancellationToken ct) => IngestAsync(http, code, token, svc, env, ct));

        var g = app.MapGroup("/api/v1/projects/{projectId:guid}/vendor-gateways").RequireAuthorization().RequireCsrfHeaderOnWrites();

        // ---- tạo gateway GENERIC: danh tính máy + tài khoản MQTT riêng + token HTTP + datalogger giữ kênh → trả phiếu cài đặt
        g.MapPost("", async (HttpContext http, Guid projectId, CreateVendorGatewayRequest r, AitoDbContext db, AccessService access, GatewayService svc, IGatewayMqtt mqtt,
            MqttSecret secret, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var project = await db.Projects.SingleOrDefaultAsync(p => p.ProjectId == projectId, ct);
            if (project is null) return ApiProblem.NotFound(http);
            var code = r.Code?.Trim() ?? ""; var name = r.Name?.Trim() ?? ""; var station = r.StationCode?.Trim() ?? "";
            var topic = string.IsNullOrWhiteSpace(r.CustomTopic) ? null : r.CustomTopic.Trim();
            var errors = new List<string>();
            if (!System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Za-z0-9_-]{1,32}$")) errors.Add("Mã thiết bị 1–32 ký tự chữ/số/-/_ (dùng trong chủ đề MQTT và URL).");
            if (name.Length is 0 or > 80) errors.Add("Tên 1–80 ký tự.");
            if (!System.Text.RegularExpressions.Regex.IsMatch(station, "^[A-Za-z0-9_-]{1,32}$")) errors.Add("Mã trạm 1–32 ký tự chữ/số/-/_.");
            if (await db.Gateways.AnyAsync(x => x.Code == code, ct)) errors.Add($"Đã có gateway mã {code} (mã duy nhất toàn hệ thống).");
            if (topic is not null) errors.AddRange(await TopicErrorsAsync(db, topic, null, ct));
            if (errors.Count > 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chưa thêm được thiết bị.", errors);

            var scope = (await http.ScopeAsync())!;
            var identity = new SourceIdentity { SourceIdentityId = Guid.CreateVersion7(), ProjectId = projectId, DisplayName = $"Thiết bị chung {code}",
                SecretHash = Infrastructure.Setup.SensorSetupService.Unusable() };
            db.SourceIdentities.Add(identity);
            var config = GatewayService.DefaultVendorConfig();
            var mqttPassword = GatewayService.NewMqttPassword();
            config[GatewayService.MqttPasswordKey] = secret.Protect(mqttPassword); // C2: mã hóa khi lưu
            if (topic is not null) config[GatewayService.CustomTopicKey] = topic;
            var gwy = new Infrastructure.Persistence.Gateway
            {
                GatewayId = Guid.CreateVersion7(), ProjectId = projectId, Code = code, Name = name, Model = VendorGateway.Model, StationCode = station,
                SourceIdentityId = identity.SourceIdentityId, Config = JsonSerializer.SerializeToDocument(config), CreatedAt = DateTimeOffset.UtcNow,
                CreatedBy = scope.AccountId.ToString(),
            };
            db.Gateways.Add(gwy);
            access.Audit(scope.AccountId.ToString(), "gateway.vendor.create", "gateway", gwy.GatewayId, projectId, new { code, name, station, topic }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            await svc.EnsureVendorLoggerAsync(gwy, null, ct);
            var mqttNote = await mqtt.ProvisionAsync(GatewayService.MqttUser(gwy), mqttPassword, GatewayService.VendorAcls(GatewayService.TopicBase(project.Code, gwy), topic), ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { gwy.GatewayId, model = VendorGateway.Model, mqttNote, sheet = Sheet(gwy, project.Code, svc, http) });
        });

        // ---- phiếu cài đặt: Host/Port/User/Password/Topic (MQTT) và URL/Token (HTTP) – AITOGY chép sang thiết bị
        g.MapGet("/{gatewayId:guid}/sheet", async (HttpContext http, Guid projectId, Guid gatewayId, AitoDbContext db, GatewayService svc, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var (x, code) = await FindAsync(db, projectId, gatewayId, ct);
            if (x is null) return ApiProblem.NotFound(http);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(Sheet(x, code!, svc, http));
        });

        // ---- chế độ học: bản tin mới nhất + các trường tìm thấy + mẫu hiện hành + kết quả lần đọc gần nhất
        g.MapGet("/{gatewayId:guid}/learn", async (HttpContext http, Guid projectId, Guid gatewayId, AitoDbContext db, GatewayService svc, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var (x, _) = await FindAsync(db, projectId, gatewayId, ct);
            if (x is null) return ApiProblem.NotFound(http);
            var latest = await svc.LatestVendorSampleAsync(x, ct);
            var health = await db.CollectorHealth.AsNoTracking().SingleOrDefaultAsync(h => h.SourceIdentityId == x.SourceIdentityId, ct);
            JsonNode? last = null;
            if (health is not null && health.Snapshot.RootElement.TryGetProperty("vendor.last", out var l)) last = JsonNode.Parse(l.GetRawText());
            var pending = await db.RawArtifacts.CountAsync(a => a.SourceIdentityId == x.SourceIdentityId && a.Adapter == GatewayService.VendorAdapter && a.ParseStatus != "PARSED", ct);
            return Results.Ok(new
            {
                template = GatewayService.TemplateOf(x), lastSeenAt = x.LastSeenAt, lastTransport = x.LastTransport, pending,
                sample = latest is { } s ? new { s.Sample, s.ReceivedAt, s.Status, discovery = s.Discovery } : null, last,
            });
        });

        // ---- lưu mẫu thiết bị → xử lý lại ngay các bản tin đang chờ / trong khu cách ly
        g.MapPut("/{gatewayId:guid}/template", async (HttpContext http, Guid projectId, Guid gatewayId, VendorTemplate t, AitoDbContext db, AccessService access,
            GatewayService svc, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var x = await db.Gateways.SingleOrDefaultAsync(z => z.GatewayId == gatewayId && z.ProjectId == projectId && z.Model == VendorGateway.Model, ct);
            if (x is null) return ApiProblem.NotFound(http);
            var errors = t.Validate();
            if (errors.Count > 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Mẫu thiết bị chưa đúng.", errors.ToList());
            var cfg = JsonNode.Parse(x.Config.RootElement.GetRawText())!.AsObject();
            cfg[GatewayService.VendorKey] = JsonSerializer.SerializeToNode(t, VendorTemplate.Json);
            x.Config = JsonSerializer.SerializeToDocument(cfg);
            x.ConfigVersion++;
            access.Audit(http.User.AccountId().ToString(), "gateway.vendor.template", "gateway", x.GatewayId, projectId, t, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            var (done, readings, still) = await svc.ReprocessVendorAsync(x, 500, ct);
            return Results.Ok(new { configVersion = x.ConfigVersion, reprocessed = done, readings, stillPending = still });
        });

        // ---- tùy chọn theo từng thiết bị (QĐ 15/12/2026): topic tùy chỉnh, token trong URL, cổng không mã hóa – mặc định tắt
        g.MapPut("/{gatewayId:guid}/options", async (HttpContext http, Guid projectId, Guid gatewayId, VendorOptionsRequest r, AitoDbContext db, AccessService access,
            IGatewayMqtt mqtt, MqttSecret secret, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var x = await db.Gateways.SingleOrDefaultAsync(z => z.GatewayId == gatewayId && z.ProjectId == projectId && z.Model == VendorGateway.Model, ct);
            if (x is null) return ApiProblem.NotFound(http);
            var cfg = JsonNode.Parse(x.Config.RootElement.GetRawText())!.AsObject();
            string? topic = GatewayService.CustomTopicOf(x);
            if (r.CustomTopic is not null)
            {
                topic = r.CustomTopic.Trim().Length == 0 ? null : r.CustomTopic.Trim();
                if (topic is not null && await TopicErrorsAsync(db, topic, x.GatewayId, ct) is { Count: > 0 } te) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Topic chưa dùng được.", te);
                if (topic is null) cfg.Remove(GatewayService.CustomTopicKey); else cfg[GatewayService.CustomTopicKey] = topic;
            }
            if (r.AllowTokenInUrl is { } u) cfg[GatewayService.TokenInUrlKey] = u;
            if (r.AllowPlain is { } p) cfg[GatewayService.PlainKey] = p;
            x.Config = JsonSerializer.SerializeToDocument(cfg);
            access.Audit(http.User.AccountId().ToString(), "gateway.vendor.options", "gateway", x.GatewayId, projectId, r, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            string? mqttNote = null;
            if (r.CustomTopic is not null && cfg[GatewayService.MqttPasswordKey]?.GetValue<string>() is { } stored && secret.Unprotect(stored) is { } pw)
            {
                var project = await db.Projects.AsNoTracking().SingleAsync(z => z.ProjectId == projectId, ct);
                mqttNote = await mqtt.ProvisionAsync(GatewayService.MqttUser(x), pw, GatewayService.VendorAcls(GatewayService.TopicBase(project.Code, x), topic), ct);
            }
            return Results.Ok(new { customTopic = topic, allowTokenInUrl = GatewayService.Flag(x, GatewayService.TokenInUrlKey), allowPlain = GatewayService.Flag(x, GatewayService.PlainKey), mqttNote });
        });

        // ---- cấp lại token HTTP (token cũ hết hiệu lực ngay)
        g.MapPost("/{gatewayId:guid}/token", async (HttpContext http, Guid projectId, Guid gatewayId, AitoDbContext db, AccessService access, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var x = await db.Gateways.SingleOrDefaultAsync(z => z.GatewayId == gatewayId && z.ProjectId == projectId && z.Model == VendorGateway.Model, ct);
            if (x is null) return ApiProblem.NotFound(http);
            var cfg = JsonNode.Parse(x.Config.RootElement.GetRawText())!.AsObject();
            var token = GatewayService.NewIngestToken();
            cfg[GatewayService.IngestTokenKey] = token;
            x.Config = JsonSerializer.SerializeToDocument(cfg);
            access.Audit(http.User.AccountId().ToString(), "gateway.vendor.token", "gateway", x.GatewayId, projectId, new { x.Code }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { token });
        });

        // ---- xử lý lại khu cách ly (vd. sau khi sửa đồng hồ thiết bị / thêm datalogger)
        g.MapPost("/{gatewayId:guid}/reprocess", async (HttpContext http, Guid projectId, Guid gatewayId, AitoDbContext db, GatewayService svc, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var x = await db.Gateways.SingleOrDefaultAsync(z => z.GatewayId == gatewayId && z.ProjectId == projectId && z.Model == VendorGateway.Model, ct);
            if (x is null) return ApiProblem.NotFound(http);
            var (done, readings, still) = await svc.ReprocessVendorAsync(x, 500, ct);
            return Results.Ok(new { reprocessed = done, readings, stillPending = still });
        });

        return app;
    }

    // ======================================================================= HTTP mở
    private static async Task<IResult> IngestAsync(HttpContext http, string code, string? pathToken, GatewayService svc, IHostEnvironment env, CancellationToken ct)
    {
        if (http.Request.ContentLength is > MaxBody) return Results.Json(new { status = "REJECTED", errors = new[] { "Bản tin quá lớn (> 256 KB)" } }, statusCode: 413);
        Infrastructure.Persistence.Gateway? g;
        try { g = code.Length is > 0 and <= 32 ? await svc.VendorByCodeAsync(code, ct) : null; }
        catch (Exception ex) when (StoreFailures.IsUnavailable(ex)) { return Results.Json(new { status = "RETRY" }, statusCode: 503); }
        var header = http.Request.Headers.Authorization.ToString();
        var token = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..].Trim()
            : http.Request.Headers["X-Aito-Token"].ToString() is { Length: > 0 } xt ? xt.Trim() : null;
        if (token is null && g is not null && GatewayService.Flag(g, GatewayService.TokenInUrlKey))
            token = pathToken ?? (http.Request.Query["token"].ToString() is { Length: > 0 } q ? q : null);
        if (g is null || !GatewayService.TokenMatches(g, token)) return Results.Json(new { status = "UNAUTHORIZED" }, statusCode: 401);
        if (!http.Request.IsHttps && !env.IsDevelopment() && !GatewayService.Flag(g, GatewayService.PlainKey))
            return Results.Json(new { status = "HTTPS_REQUIRED", errors = new[] { "Thiết bị này chưa được phép gửi không mã hóa – dùng https://" } }, statusCode: 403);

        byte[] body;
        using (var ms = new MemoryStream())
        {
            var buf = new byte[16 * 1024]; int n;
            while ((n = await http.Request.Body.ReadAsync(buf, ct)) > 0)
            {
                if (ms.Length + n > MaxBody) return Results.Json(new { status = "REJECTED", errors = new[] { "Bản tin quá lớn (> 256 KB)" } }, statusCode: 413);
                ms.Write(buf, 0, n);
            }
            body = ms.ToArray();
        }
        if (body.Length == 0) return Results.Json(new { status = "REJECTED", errors = new[] { "Thân bản tin rỗng" } }, statusCode: 400);

        VendorOutcome r;
        try { r = await svc.ProcessVendorAsync(g, body, http.Request.IsHttps ? "HTTPS" : "HTTP", ct); }
        catch (Exception ex) when (StoreFailures.IsUnavailable(ex)) { return Results.Json(new { status = "RETRY" }, statusCode: 503); }
        return r.Status switch
        {
            "ACCEPTED" => Results.Json(new { status = r.Status, readings = r.Readings, warnings = r.Errors.Take(10), unmapped = r.Unmapped.Take(20) }, statusCode: 202),
            "LEARNING" => Results.Json(new { status = r.Status, note = "Đã giữ bản tin – chờ lập mẫu thiết bị trên AitoGSM" }, statusCode: 202),
            "DUPLICATE" => Results.Json(new { status = r.Status }, statusCode: 200),
            "RETRY" => Results.Json(new { status = r.Status, errors = r.Errors }, statusCode: 503),
            _ => Results.Json(new { status = r.Status, errors = r.Errors.Take(10), unmapped = r.Unmapped.Take(20) }, statusCode: 400),
        };
    }

    // ======================================================================= tiện ích
    private static object Sheet(Infrastructure.Persistence.Gateway g, string projectCode, GatewayService svc, HttpContext http)
    {
        var mqttUri = Uri.TryCreate(svc.MqttPublicUrl, UriKind.Absolute, out var u) ? u : new Uri("ssl://mqtt.aitogy.vn:8883");
        var cfg = g.Config.RootElement;
        var token = GatewayService.Str(cfg, GatewayService.IngestTokenKey);
        var topicBase = GatewayService.TopicBase(projectCode, g);
        var custom = GatewayService.CustomTopicOf(g);
        var plain = GatewayService.Flag(g, GatewayService.PlainKey);
        var tokenInUrl = GatewayService.Flag(g, GatewayService.TokenInUrlKey);
        var url = $"{svc.PublicBaseUrl}/api/v1/ingest/{g.Code}";
        return new
        {
            code = g.Code, name = g.Name, station = g.StationCode,
            mqtt = new
            {
                host = mqttUri.Host, port = mqttUri.Port, tls = "TLS 1.2", user = GatewayService.MqttUser(g), password = GatewayService.Str(cfg, GatewayService.MqttPasswordKey) is null ? null : "(ẩn – bấm Xem)", // B1: xem qua GET …/mqtt-password
                topic = custom ?? $"{topicBase}/data", clientId = $"{g.Code}-{g.GatewayId.ToString("N")[..8]}", qos = 1,
                plainPort = plain ? (int?)1883 : null,
                note = plain ? "Cổng 1883 không mã hóa đang BẬT cho thiết bị này – mật khẩu đi trên mạng ở dạng đọc được." : null,
            },
            http = new
            {
                url, method = "POST", header = "Authorization: Bearer <token>", token,
                urlWithToken = tokenInUrl ? $"{url}/{token}" : null,
                plainAllowed = plain,
            },
            formats = new[] { "JSON", "JSON lồng / mảng bản ghi", "CSV (một hoặc nhiều dòng)", "key=value / form" },
            template = GatewayService.TemplateOf(g) is not null ? "đã có" : "chưa có – thiết bị gửi bản tin đầu tiên rồi lập mẫu ở mục «Học bản tin»",
        };
    }

    private static async Task<(Infrastructure.Persistence.Gateway? G, string? ProjectCode)> FindAsync(AitoDbContext db, Guid projectId, Guid gatewayId, CancellationToken ct)
    {
        var row = await (from g in db.Gateways.AsNoTracking() join p in db.Projects.AsNoTracking() on g.ProjectId equals p.ProjectId
                         where g.GatewayId == gatewayId && g.ProjectId == projectId && g.Model == VendorGateway.Model select new { g, p.Code }).SingleOrDefaultAsync(ct);
        return (row?.g, row?.Code);
    }

    /// <summary>Topic tùy chỉnh: không ký tự đại diện, không đè không gian chủ đề hệ thống, không trùng thiết bị khác.</summary>
    private static async Task<List<string>> TopicErrorsAsync(AitoDbContext db, string topic, Guid? self, CancellationToken ct)
    {
        var e = new List<string>();
        if (topic.Length > 200 || topic.Contains('#') || topic.Contains('+') || topic.StartsWith('$') || topic.Contains('\0'))
            e.Add("Topic tối đa 200 ký tự, không chứa # + và không bắt đầu bằng $.");
        if (topic.StartsWith("aitomonitoring/", StringComparison.Ordinal)) e.Add("Topic tùy chỉnh không được nằm trong không gian aitomonitoring/ (để dùng mặc định …/data).");
        var others = await db.Gateways.AsNoTracking().Where(x => x.Model == VendorGateway.Model && x.Status == "active" && (self == null || x.GatewayId != self)).ToListAsync(ct);
        if (others.Any(x => GatewayService.CustomTopicOf(x) == topic)) e.Add("Topic đã được thiết bị khác dùng.");
        return e;
    }

    private static async Task<IResult?> Admin(HttpContext http)
    {
        var scope = await http.ScopeAsync();
        if (scope is null) return Results.Unauthorized();
        return scope.IsAitogy ? null : ApiProblem.Forbidden(http);
    }
}
