using System.Net.WebSockets;
using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Contracts.Camera;
using AitoMonitoring.Domain.Camera;
using AitoMonitoring.Infrastructure.Camera;
using AitoMonitoring.Infrastructure.Edge;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.Camera;

public sealed record CamDiscoverRequest(Guid? MachineId);
public sealed record CamConfirmRequest(int Width, int Height, bool Confirmed);
public sealed record CamReconnectRequest(Guid TestId, string? TransportKind);
public sealed record CamLinkRequest(Guid PointId, string? RelationKind);
public sealed record CamViewRequest(string? Quality);
public sealed record CamPtzRequest(double Pan, double Tilt, double Zoom);
public sealed record CamCloudRequest(string Provider, string AppId, string AppSecret, string? Endpoint);
public sealed record MediaMtxAuth(string? User, string? Password, string? Token, string? Ip, string? Action, string? Path, string? Protocol, string? Id, string? Query);

/// <summary>
/// AitoCamera R04 – bảng đối chiếu ICD §3 (hợp đồng logic) → API thật (giữ chuẩn dự án /api/v1/projects/{p}/…):
/// POST /camera-discovery-sessions → POST …/cameras/discovery · GET /camera-discovery-sessions/{id} → GET …/cameras/discovery/{id}
/// POST /camera-connections/test → POST …/cameras/tests (+ POST …/cameras/tests/{id}/confirm khi trình duyệt thấy khung hình)
/// POST /cameras → POST …/cameras · GET /sensors/{id}/cameras → GET …/points/{pointId}/cameras · POST /cameras/{id}/view-sessions → POST …/cameras/{id}/view-sessions
/// POST/DELETE /cameras/{id}/links → POST …/cameras/{id}/links, DELETE …/cameras/{id}/links/{pointId} · GET /cameras/{id}/health → GET …/cameras/{id}/health
/// Máy thu thập: GET /api/v1/edge/camera/poll, POST /api/v1/edge/camera/discovery, POST /api/v1/edge/camera/tunnel-failure, WS /api/v1/edge/camera/tunnel/{id}.
/// Quyền (QĐ Q5): AITOGY thêm / sửa / xóa / PTZ; khách hàng xem camera của dự án mình. Không endpoint nào trả mật khẩu, địa chỉ thật, URL RTSP.
/// </summary>
public static class CameraEndpoints
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static void MapCameraEndpoints(this WebApplication app)
    {
        // ================================================================ máy thu thập (danh tính máy – Bearer khóa máy)
        var edge = app.MapGroup("/api/v1/edge/camera");
        edge.MapGet("/poll", async (HttpContext http, EdgeService svc, CameraTunnelBroker broker, CancellationToken ct) =>
        {
            var caller = await svc.ResolveAsync(Bearer(http), Machine(http), ct);
            if (caller is null) return Results.Unauthorized();
            var tasks = await broker.PollAsync(caller.Machine.MachineId, TimeSpan.FromSeconds(25), ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Json(new CameraPollResponse(tasks, CameraTunnelBroker.MaxTunnelsPerMachine, CameraTunnelBroker.MaxBitsPerSecond), Json);
        });
        edge.MapPost("/discovery", async (HttpContext http, DiscoveryReport r, EdgeService svc, CameraService cams, CancellationToken ct) =>
        {
            var caller = await svc.ResolveAsync(Bearer(http), Machine(http), ct);
            if (caller is null) return Results.Unauthorized();
            if (r.Devices.Count > 512) return ApiProblem.Of(http, 422, "CONTRACT_INVALID", "Quá nhiều thiết bị.");
            return await cams.ReportDiscoveryAsync(caller.Machine.MachineId, r, ct) ? Results.NoContent() : ApiProblem.NotFound(http);
        }).WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(1024 * 1024));
        edge.MapPost("/tunnel-failure", async (HttpContext http, TunnelFailure f, EdgeService svc, CameraTunnelBroker broker, CancellationToken ct) =>
        {
            var caller = await svc.ResolveAsync(Bearer(http), Machine(http), ct);
            if (caller is null) return Results.Unauthorized();
            broker.Fail(f.TunnelId, caller.Machine.MachineId, f.Code);
            return Results.NoContent();
        });
        edge.Map("/tunnel/{tunnelId:guid}", async (HttpContext http, Guid tunnelId, EdgeService svc, CameraTunnelBroker broker, CancellationToken ct) =>
        {
            if (!http.WebSockets.IsWebSocketRequest) return Results.BadRequest();
            var caller = await svc.ResolveAsync(Bearer(http), Machine(http), ct);
            if (caller is null) return Results.Unauthorized();
            using var ws = await http.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext { KeepAliveInterval = TimeSpan.FromSeconds(20) });
            var done = broker.Accept(tunnelId, caller.Machine.MachineId, ws);
            if (done is null) { await ws.CloseAsync(WebSocketCloseStatus.PolicyViolation, "unknown tunnel", ct); return Results.Empty; }
            try { await done.WaitAsync(http.RequestAborted); } catch (OperationCanceledException) { }
            return Results.Empty;
        });

        // ================================================================ máy chủ video (MediaMTX) hỏi quyền – chỉ trong mạng docker
        // nginx chặn /api/v1/internal/ từ Internet; thêm lớp chặn: yêu cầu đi qua nginx (có X-Forwarded-For) → 404
        app.MapPost("/api/v1/internal/mediamtx/auth", (HttpContext http, MediaMtxAuth a, CameraVideo video) =>
            !FromDockerNetwork(http) ? Results.NotFound()
            : video.Authorize(a.Action, a.Path, a.User, a.Password, a.Query) ? Results.NoContent() : Results.Unauthorized());

        // ================================================================ người dùng
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        g.MapGet("/projects/{projectId:guid}/cameras/connectors", async (HttpContext http, Guid projectId, CameraService cams, CancellationToken ct) =>
        {
            if (await Admin(http, projectId) is { } d) return d;
            var list = await cams.ConnectorsAsync(projectId, ct);
            return Results.Json(list.Select(c => new { c.MachineId, c.Hostname, c.Version, c.Online, c.CameraCapable, c.LastSeenAt, networkCount = c.Networks.Count }), Json);
        });

        g.MapPost("/projects/{projectId:guid}/cameras/discovery", async (HttpContext http, Guid projectId, CamDiscoverRequest r, CameraService cams, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http, projectId) is { } d) return d;
            return await Guard(http, async () =>
            {
                var s = await cams.StartDiscoveryAsync(projectId, r.MachineId, await Actor(http, db, ct), ct);
                return Results.Json(new { s.SessionId, s.Status, s.ExpiresAt }, Json, statusCode: 202);
            });
        });
        g.MapGet("/projects/{projectId:guid}/cameras/discovery/{sessionId:guid}", async (HttpContext http, Guid projectId, Guid sessionId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http, projectId) is { } d) return d;
            var s = await db.CameraDiscoverySessions.AsNoTracking().FirstOrDefaultAsync(x => x.SessionId == sessionId && x.ProjectId == projectId, ct);
            if (s is null) return ApiProblem.NotFound(http);
            var cands = CameraService.Candidates(s).Select(c => new { c.CandidateId, c.Brand, c.Model, c.Name, c.MaskedAddress, c.RegisteredCameraId, c.Capabilities, c.Confidence });
            return Results.Json(new { s.SessionId, s.Status, s.ErrorCode, s.ExpiresAt, candidates = cands }, Json);
        });

        g.MapPost("/projects/{projectId:guid}/cameras/tests", async (HttpContext http, Guid projectId, CamTestRequest r, CameraService cams, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http, projectId) is { } d) return d;
            return await Guard(http, async () =>
            {
                var (t, ticket, cloudUrl) = await cams.TestAsync(projectId, r, http.User.AccountId(), await Actor(http, db, ct), ct);
                return Results.Json(TestDto(t, ticket, cloudUrl), Json);
            });
        });
        g.MapPost("/projects/{projectId:guid}/cameras/tests/{testId:guid}/confirm", async (HttpContext http, Guid projectId, Guid testId, CamConfirmRequest r, CameraService cams, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http, projectId) is { } d) return d;
            if (!r.Confirmed) return ApiProblem.Of(http, 422, CamError.VideoUnavailable, "Người dùng chưa xác nhận đúng camera.");
            return await Guard(http, async () => Results.Json(TestDto(await cams.ConfirmFrameAsync(projectId, testId, r.Width, r.Height, await Actor(http, db, ct), ct), null, null), Json));
        });

        g.MapGet("/projects/{projectId:guid}/cameras", async (HttpContext http, Guid projectId, AitoDbContext db, CameraTunnelBroker broker, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var admin = (await http.ScopeAsync())!.IsAitogy;
            return Results.Json(await ListAsync(db, broker, projectId, null, admin, ct), Json);
        });
        g.MapGet("/projects/{projectId:guid}/points/{pointId:guid}/cameras", async (HttpContext http, Guid projectId, Guid pointId, AitoDbContext db, CameraTunnelBroker broker, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var admin = (await http.ScopeAsync())!.IsAitogy;
            return Results.Json(await ListAsync(db, broker, projectId, pointId, admin, ct), Json);
        });
        g.MapPost("/projects/{projectId:guid}/cameras", async (HttpContext http, Guid projectId, CamCreateRequest r, CameraService cams, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http, projectId) is { } d) return d;
            return await Guard(http, async () => { var c = await cams.CreateAsync(projectId, r, await Actor(http, db, ct), ct); return Results.Json(new { c.CameraId, c.Status }, Json, statusCode: 201); });
        });
        g.MapPatch("/projects/{projectId:guid}/cameras/{cameraId:guid}", async (HttpContext http, Guid projectId, Guid cameraId, CamUpdateRequest r, CameraService cams, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http, projectId) is { } d) return d;
            return await Guard(http, async () => { await cams.UpdateAsync(projectId, cameraId, r, await Actor(http, db, ct), ct); return Results.NoContent(); });
        });
        g.MapPost("/projects/{projectId:guid}/cameras/{cameraId:guid}/reconnect", async (HttpContext http, Guid projectId, Guid cameraId, CamReconnectRequest r, CameraService cams, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http, projectId) is { } d) return d;
            return await Guard(http, async () => { var c = await cams.ReconnectAsync(projectId, cameraId, r.TestId, r.TransportKind, await Actor(http, db, ct), ct); return Results.Json(new { c.CameraId, c.Status }, Json); });
        });
        g.MapDelete("/projects/{projectId:guid}/cameras/{cameraId:guid}", async (HttpContext http, Guid projectId, Guid cameraId, CameraService cams, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http, projectId) is { } d) return d;
            return await Guard(http, async () => { await cams.DeleteAsync(projectId, cameraId, await Actor(http, db, ct), ct); return Results.NoContent(); });
        });
        g.MapPost("/projects/{projectId:guid}/cameras/{cameraId:guid}/links", async (HttpContext http, Guid projectId, Guid cameraId, CamLinkRequest r, CameraService cams, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http, projectId) is { } d) return d;
            return await Guard(http, async () => { await cams.LinkAsync(projectId, cameraId, r.PointId, r.RelationKind, await Actor(http, db, ct), ct); return Results.NoContent(); });
        });
        g.MapDelete("/projects/{projectId:guid}/cameras/{cameraId:guid}/links/{pointId:guid}", async (HttpContext http, Guid projectId, Guid cameraId, Guid pointId, CameraService cams, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http, projectId) is { } d) return d;
            return await Guard(http, async () => { await cams.UnlinkAsync(projectId, cameraId, pointId, await Actor(http, db, ct), ct); return Results.NoContent(); });
        });

        g.MapPost("/projects/{projectId:guid}/cameras/{cameraId:guid}/view-sessions", async (HttpContext http, Guid projectId, Guid cameraId, CamViewRequest r, CameraService cams, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            return await Guard(http, async () =>
            {
                var v = await cams.ViewAsync(projectId, cameraId, r.Quality != "main", http.User.AccountId(), await Actor(http, db, ct), ct);
                return Results.Json(new { v.Kind, v.Token, v.ExpiresAt, v.Sub, url = v.Kind == "HLS" ? $"/cam/hls/{v.Path}/index.m3u8" : v.Url }, Json);
            });
        });
        g.MapPost("/view-sessions/{token}/keepalive", (HttpContext http, string token, CameraVideo video) =>
            video.Keepalive(token, http.User.AccountId()) is { } t ? Results.Json(new { t.ExpiresAt }, Json) : ApiProblem.NotFound(http));
        g.MapDelete("/view-sessions/{token}", (HttpContext http, string token, CameraVideo video) => { video.Close(token, http.User.AccountId()); return Results.NoContent(); });

        g.MapGet("/projects/{projectId:guid}/cameras/{cameraId:guid}/health", async (HttpContext http, Guid projectId, Guid cameraId, AitoDbContext db, CameraTunnelBroker broker, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var x = await (from c in db.Cameras.AsNoTracking() where c.CameraId == cameraId && c.ProjectId == projectId
                           join k in db.CameraConnections.AsNoTracking() on c.CameraId equals k.CameraId into kj from k in kj.DefaultIfEmpty()
                           select new { c.Status, c.LastError, c.LastFrameAt, c.VerifiedAt, LastSuccessAt = k != null ? k.LastSuccessAt : null, MachineId = k != null ? k.MachineId : null,
                               NextCheckAt = k != null ? k.NextCheckAt : null }).FirstOrDefaultAsync(ct);
            if (x is null) return ApiProblem.NotFound(http);
            return Results.Json(new { x.Status, x.LastError, x.LastFrameAt, x.VerifiedAt, x.LastSuccessAt, x.NextCheckAt, connectorOnline = x.MachineId is { } m && broker.IsOnline(m) }, Json);
        });
        g.MapPost("/projects/{projectId:guid}/cameras/{cameraId:guid}/ptz", async (HttpContext http, Guid projectId, Guid cameraId, CamPtzRequest r, CameraService cams, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http, projectId) is { } d) return d;
            return await Guard(http, async () => { await cams.PtzAsync(projectId, cameraId, r.Pan, r.Tilt, r.Zoom, await Actor(http, db, ct), ct); return Results.NoContent(); });
        });
        g.MapGet("/projects/{projectId:guid}/cameras/{cameraId:guid}/snapshot", async (HttpContext http, Guid projectId, Guid cameraId, CameraService cams, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            return await Guard(http, async () => { http.Response.Headers.CacheControl = "no-store"; return Results.File(await cams.SnapshotAsync(projectId, cameraId, ct), "image/jpeg"); });
        });

        // ảnh tham khảo theo đợt cảnh báo (QĐ Q6)
        g.MapGet("/projects/{projectId:guid}/cameras/episodes/{episodeId:guid}", async (HttpContext http, Guid projectId, Guid episodeId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var rows = await (from l in db.CameraEventLinks.AsNoTracking() join c in db.Cameras.AsNoTracking() on l.CameraId equals c.CameraId
                              where l.EpisodeId == episodeId && l.ProjectId == projectId
                              select new { l.LinkId, l.CameraId, c.DisplayName, l.EventTime, l.Status, l.ErrorCode, hasImage = l.Snapshot != null }).ToListAsync(ct);
            return Results.Json(rows, Json);
        });
        g.MapGet("/projects/{projectId:guid}/cameras/event-images/{linkId:guid}", async (HttpContext http, Guid projectId, Guid linkId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var img = await db.CameraEventLinks.AsNoTracking().Where(l => l.LinkId == linkId && l.ProjectId == projectId).Select(l => l.Snapshot).FirstOrDefaultAsync(ct);
            return img is null ? ApiProblem.NotFound(http) : Results.File(img, "image/jpeg");
        });

        // tài khoản nền tảng đám mây theo dự án (QĐ Q3) – chỉ AITOGY; không trả lại khóa
        g.MapGet("/projects/{projectId:guid}/cameras/cloud-accounts", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http, projectId) is { } d) return d;
            return Results.Json(await db.CameraCloudAccounts.AsNoTracking().Where(a => a.ProjectId == projectId)
                .Select(a => new { a.Provider, a.AppId, a.Endpoint, a.CreatedAt, a.CreatedBy, hasSecret = true }).ToListAsync(ct), Json);
        });
        g.MapPut("/projects/{projectId:guid}/cameras/cloud-accounts", async (HttpContext http, Guid projectId, CamCloudRequest r, CameraService cams, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http, projectId) is { } d) return d;
            return await Guard(http, async () => { await cams.SetCloudAccountAsync(projectId, r.Provider, r.AppId, r.AppSecret, r.Endpoint, await Actor(http, db, ct), ct); return Results.NoContent(); });
        });

        // ngữ cảnh cho Trợ lý (chỉ đọc, không bí mật – ICD §6 getCameraSetupContext / getDiscoveryStatus)
        g.MapGet("/projects/{projectId:guid}/cameras/assistant-context", async (HttpContext http, Guid projectId, CameraService cams, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var conns = await cams.ConnectorsAsync(projectId, ct);
            var byStatus = await db.Cameras.AsNoTracking().Where(c => c.ProjectId == projectId).GroupBy(c => c.Status).Select(x => new { status = x.Key, count = x.Count() }).ToListAsync(ct);
            var lastDisc = await db.CameraDiscoverySessions.AsNoTracking().Where(s => s.ProjectId == projectId).OrderByDescending(s => s.StartedAt)
                .Select(s => new { s.Status, s.ErrorCode, s.StartedAt }).FirstOrDefaultAsync(ct);
            var errors = await db.Cameras.AsNoTracking().Where(c => c.ProjectId == projectId && c.LastError != null).GroupBy(c => c.LastError).Select(x => new { code = x.Key, count = x.Count() }).ToListAsync(ct);
            return Results.Json(new
            {
                hasConnector = conns.Any(c => c.Online && c.CameraCapable), connectors = conns.Select(c => new { c.Online, c.CameraCapable, c.Version }),
                cameras = byStatus, lastDiscovery = lastDisc, errors,
            }, Json);
        });
    }

    private static object TestDto(CameraConnectionTest t, ViewTicket? ticket, string? cloudUrl)
    {
        var r = t.Result.RootElement;
        object? P(string n) => r.TryGetProperty(n, out var v) ? v : null;
        return new
        {
            t.TestId, t.Status, t.ErrorCode, t.ExpiresAt, frameConfirmed = t.FrameConfirmedAt is not null,
            brand = P("brand"), model = P("model"), codec = P("codec"), channel = P("channel"), channels = P("channels"), needChannel = P("needChannel"),
            maskedAddress = P("maskedAddress"), capabilities = P("capabilities"), registeredCameraId = P("registeredCameraId"), kind = P("kind"),
            preview = ticket is null ? (cloudUrl is null ? null : new { kind = "CLOUD", url = cloudUrl, token = (string?)null })
                : new { kind = "HLS", url = $"/cam/hls/{ticket.Path}/index.m3u8", token = (string?)ticket.Token },
        };
    }

    private static async Task<object> ListAsync(AitoDbContext db, CameraTunnelBroker broker, Guid projectId, Guid? pointId, bool admin, CancellationToken ct)
    {
        var q = db.Cameras.AsNoTracking().Where(c => c.ProjectId == projectId);
        if (pointId is { } p) q = q.Where(c => db.CameraSensorLinks.Any(l => l.CameraId == c.CameraId && l.PointId == p) || c.LocationPointId == p);
        var cams = await q.OrderBy(c => c.DisplayName).ToListAsync(ct);
        var ids = cams.Select(c => c.CameraId).ToList();
        var conns = await db.CameraConnections.AsNoTracking().Where(c => ids.Contains(c.CameraId)).ToListAsync(ct);
        var links = await (from l in db.CameraSensorLinks.AsNoTracking() join pt in db.MonitoringPoints.AsNoTracking() on l.PointId equals pt.PointId
                           where ids.Contains(l.CameraId) select new { l.CameraId, l.PointId, pt.Code, pt.Name, l.RelationKind }).ToListAsync(ct);
        var locIds = cams.Where(c => c.LocationPointId != null).Select(c => c.LocationPointId!.Value).ToList();
        var locs = await db.MonitoringPoints.AsNoTracking().Where(pt => locIds.Contains(pt.PointId)).Select(pt => new { pt.PointId, pt.Code, pt.Name }).ToListAsync(ct);
        var machines = conns.Where(c => c.MachineId != null).Select(c => c.MachineId!.Value).Distinct().ToList();
        var hosts = await db.EdgeMachines.AsNoTracking().Where(m => machines.Contains(m.MachineId)).Select(m => new { m.MachineId, m.Hostname }).ToListAsync(ct);
        return cams.Select(c =>
        {
            var k = conns.FirstOrDefault(x => x.CameraId == c.CameraId);
            return new
            {
                c.CameraId, c.DisplayName, c.Brand, c.Model, c.DeviceKind, c.Status, c.LastError, c.VerifiedAt, c.LastFrameAt, c.Latitude, c.Longitude,
                location = locs.FirstOrDefault(l => l.PointId == c.LocationPointId), capabilities = c.Capabilities.RootElement,
                links = links.Where(l => l.CameraId == c.CameraId).Select(l => new { l.PointId, l.Code, l.Name, l.RelationKind }),
                transportKind = k?.TransportKind, sourceKind = k?.SourceKind, channel = k?.ChannelNumber, lastSuccessAt = k?.LastSuccessAt,
                connectorOnline = k?.MachineId is { } m ? broker.IsOnline(m) : k?.Protocol == "CLOUD",
                connector = admin && k?.MachineId is { } mm ? hosts.FirstOrDefault(h => h.MachineId == mm)?.Hostname : null,
                maskedAddress = admin && k?.Host is { } h ? NetScope.Mask(h) : null,
            };
        }).ToList();
    }

    private static async Task<IResult> Guard(HttpContext http, Func<Task<IResult>> f)
    {
        try { return await f(); }
        catch (CameraException ex)
        {
            var status = ex.Code switch
            {
                CamError.NotFound => 404, CamError.RateLimited => 429, "ALREADY_REGISTERED" => 409, CamError.ConnectorMissing => 409,
                CamError.Timeout => 504, CamError.Unreachable => 502, _ => 422,
            };
            return ApiProblem.Of(http, status, ex.Code, ex.Message);
        }
    }

    private static async Task<IResult?> Read(HttpContext http, Guid projectId)
    {
        var scope = await http.ScopeAsync();
        return scope is null || !scope.CanRead(projectId) ? ApiProblem.NotFound(http) : null;
    }

    private static async Task<IResult?> Admin(HttpContext http, Guid projectId)
    {
        var scope = await http.ScopeAsync();
        if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
        return scope.IsAitogy ? null : ApiProblem.Forbidden(http);
    }

    private static async Task<string> Actor(HttpContext http, AitoDbContext db, CancellationToken ct)
    {
        var id = http.User.AccountId();
        return await db.Accounts.AsNoTracking().Where(a => a.AccountId == id).Select(a => a.DisplayName).FirstOrDefaultAsync(ct) ?? id.ToString();
    }

    /// <summary>Gọi trực tiếp trong mạng docker: không có dấu vết proxy (X-Forwarded-For / X-Original-For do UseForwardedHeaders để lại) và địa chỉ nguồn là mạng riêng / loopback.</summary>
    private static bool FromDockerNetwork(HttpContext http)
    {
        if (http.Request.Headers.ContainsKey("X-Forwarded-For") || http.Request.Headers.ContainsKey("X-Original-For")) return false;
        var ip = http.Connection.RemoteIpAddress;
        if (ip is null) return true; // máy chủ kiểm thử trong tiến trình
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        return System.Net.IPAddress.IsLoopback(ip) || NetScope.IsPrivate(ip);
    }

    private static string? Bearer(HttpContext http)
    {
        var h = http.Request.Headers.Authorization.ToString();
        return h.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? h["Bearer ".Length..].Trim() : null;
    }
    private static string? Machine(HttpContext http) => http.Request.Headers["X-Aito-Machine"].ToString() is { Length: > 0 } m ? m : null;
}
