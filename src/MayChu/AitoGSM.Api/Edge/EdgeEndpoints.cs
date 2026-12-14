using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Contracts.Edge;
using AitoMonitoring.Infrastructure.Access;
using AitoMonitoring.Infrastructure.Edge;
using AitoMonitoring.Infrastructure.Ingestion;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.Edge;

public sealed record DeviceProfileDto(string Code, string Manufacturer, string ModelCode, string InterfaceType, string SpecVersion,
    string ClockPolicy, int? MinCycleSeconds, string ApprovalStatus, string SourceDoc, string? Notes);
public sealed record DataloggerConnectionRequest(string? ProfileCode, string? Transport, JsonElement? ConnectionConfig, string? ClockTimezone, string Reason);
public sealed record CollectorHealthDto(Guid SourceIdentityId, DateTimeOffset? ReportedAt, DateTimeOffset? ReceivedAt, string? CollectorVersion,
    JsonElement? Snapshot, IReadOnlyList<DiagnosticDto> RecentDiagnostics, IReadOnlyList<UnregisteredDto> UnregisteredDevices, ClockStatusDto Clock);
/// <summary>
/// Đồng hồ (QĐ 25/11): TimestampSkewMs = giờ bộ thu ghi trên heartbeat − giờ máy chủ nhận (gồm độ trễ mạng) → đúng là độ lệch của giờ số liệu;
/// PcOffsetMs = độ lệch đồng hồ máy tính bộ thu đo theo kiểu NTP (bộ thu đã tự hiệu chỉnh giờ số liệu khi Corrected = true).
/// State: OK ≤ 2 s · WARN ≤ 60 s · BAD &gt; 60 s (giờ số liệu chưa tin cậy) · UNKNOWN chưa có heartbeat.
/// </summary>
public sealed record ClockStatusDto(string State, double? TimestampSkewMs, double? PcOffsetMs, bool Corrected)
{
    public static ClockStatusDto From(DateTimeOffset? reportedAt, DateTimeOffset? receivedAt, JsonElement? snapshot)
    {
        double? pc = null; var corrected = false;
        if (snapshot is { ValueKind: JsonValueKind.Object } s && s.TryGetProperty("clock", out var c) && c.ValueKind == JsonValueKind.Object)
        {
            if (c.TryGetProperty("offsetMs", out var o) && o.ValueKind == JsonValueKind.Number) pc = o.GetDouble();
            corrected = c.TryGetProperty("corrected", out var k) && k.ValueKind == JsonValueKind.True;
        }
        if (reportedAt is not { } r || receivedAt is not { } v) return new("UNKNOWN", null, pc, corrected);
        var skew = Math.Round((r - v).TotalMilliseconds);
        var a = Math.Abs(skew);
        return new(a <= 2000 ? "OK" : a <= 60000 ? "WARN" : "BAD", skew, pc, corrected);
    }
}
public sealed record DiagnosticDto(DateTimeOffset OccurredAt, string Code, string? DeviceSerial, JsonElement? Detail);
public sealed record UnregisteredDto(string Manufacturer, string SerialNumber, DateTimeOffset FirstSeenAt, DateTimeOffset LastSeenAt, long SeenCount);

/// <summary>
/// API collector (ICD-R01-03 §8) – chỉ danh tính máy (Bearer), không nhận phiên người dùng; và API quản trị thiết bị (G2-1).
/// </summary>
public static class EdgeEndpoints
{
    private static readonly string[] SecretLikeKeys = ["pass", "secret", "token", "key", "pwd", "apn_pass", "credential"];

    public static IEndpointRouteBuilder MapEdgeEndpoints(this IEndpointRouteBuilder app)
    {
        var edge = app.MapGroup("/api/v1/edge").RequireRateLimiting(RateLimits.Ingestion);

        // QĐ 25/11: không còn "mã kết nối" – máy tự đăng ký bằng khóa máy tự sinh; máy chưa gán nhận cấu hình rỗng.
        edge.MapGet("/configuration", async (HttpContext http, EdgeService svc, CancellationToken ct) =>
        {
            var caller = await svc.ResolveAsync(Bearer(http), Machine(http), ct);
            if (caller is null) return Unauthorized(http);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(caller.Identities.Count > 0 ? await svc.BuildConfigurationAsync(caller.Identities, ct) : svc.Unbound());
        });

        edge.MapPost("/raw-artifacts", async (HttpContext http, RawArtifactUpload req, EdgeService svc, CancellationToken ct) =>
        {
            // máy phục vụ nhiều dự án: bản tin thuộc dự án của thiết bị (sourceIdentityId gửi kèm, phải là danh tính của máy)
            var id = (await svc.ResolveAsync(Bearer(http), Machine(http), ct))?.Pick(req.SourceIdentityId);
            if (id is null) return Unauthorized(http);
            var (result, receipt, error) = await svc.StoreRawAsync(id, req, ct);
            return result switch
            {
                RawUploadResult.Created => Results.Json(receipt, statusCode: 201),
                RawUploadResult.Duplicate => Results.Ok(receipt),
                RawUploadResult.TooLarge => ApiProblem.Of(http, 413, "PAYLOAD_TOO_LARGE", error!),
                RawUploadResult.HashMismatch => ApiProblem.Of(http, 422, "HASH_MISMATCH", error!),
                _ => ApiProblem.Of(http, 422, "CONTRACT_INVALID", error!),
            };
        }).WithMetadata(new RequestSizeLimitAttribute(12 * 1024 * 1024));

        edge.MapPost("/heartbeats", async (HttpContext http, HeartbeatRequest req, EdgeService svc, Infrastructure.Setup.SensorSetupService setup,
            ILoggerFactory logs, CancellationToken ct) =>
        {
            var caller = await svc.ResolveAsync(Bearer(http), Machine(http), ct);
            if (caller is null) return Unauthorized(http);
            if (req.Snapshot.ValueKind != JsonValueKind.Object || req.Snapshot.GetRawText().Length > 32000)
                return ApiProblem.Of(http, 422, "CONTRACT_INVALID", "snapshot phải là đối tượng JSON ≤ 32000 ký tự.");
            await svc.RecordMachineSnapshotAsync(caller.Machine, req, ct);
            foreach (var id in caller.Identities) await svc.RecordHeartbeatAsync(id, req, ct); // sức khỏe máy hiện ở mọi dự án máy phục vụ
            // tự gán datalogger chưa gán máy mà máy này đang thấy (28/11/2026) – lỗi ở đây không được làm hỏng nhịp tim
            try { await setup.AutoBindDiscoveredAsync(caller.Machine.MachineId, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { logs.CreateLogger("AutoBind").LogWarning(ex, "Tự gán theo thiết bị dò thấy lỗi"); }
            return Results.NoContent();
        });

        edge.MapPost("/diagnostics", async (HttpContext http, DiagnosticRequest req, EdgeService svc, CancellationToken ct) =>
        {
            var caller = await svc.ResolveAsync(Bearer(http), Machine(http), ct);
            if (caller is null) return Unauthorized(http);
            if (caller.Pick(req.SourceIdentityId) is not { } id) return Results.NoContent(); // máy chưa gán: bỏ qua chẩn đoán
            var error = await svc.RecordDiagnosticAsync(id, req, ct);
            return error is null ? Results.NoContent() : ApiProblem.Of(http, 422, "CONTRACT_INVALID", error);
        });

        // ---------- Quản trị (phiên người dùng) ----------
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        g.MapGet("/device-profiles", async (HttpContext http, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            return Results.Ok(await db.DeviceProfiles.AsNoTracking().OrderBy(p => p.Manufacturer).ThenBy(p => p.ModelCode)
                .Select(p => new DeviceProfileDto(p.Code, p.Manufacturer, p.ModelCode, p.InterfaceType, p.SpecVersion, p.ClockPolicy,
                    p.MinCycleSeconds, p.ApprovalStatus, p.SourceDoc, p.Notes)).ToListAsync(ct));
        });

        g.MapPut("/dataloggers/{id:guid}/connection", async (HttpContext http, Guid id, DataloggerConnectionRequest req, AitoDbContext db,
            AccessService svc, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            var d = await db.Dataloggers.SingleOrDefaultAsync(x => x.DataloggerId == id, ct);
            if (d is null) return ApiProblem.NotFound(http);

            var errors = new List<string>();
            DeviceProfile? profile = null;
            if (req.ProfileCode is not null)
            {
                profile = await db.DeviceProfiles.AsNoTracking().SingleOrDefaultAsync(p => p.Code == req.ProfileCode, ct);
                if (profile is null) errors.Add("Hồ sơ thiết bị không tồn tại");
                else if (!string.Equals(profile.Manufacturer, d.Manufacturer, StringComparison.OrdinalIgnoreCase)
                         || !string.Equals(profile.ModelCode, d.ModelCode, StringComparison.OrdinalIgnoreCase))
                    errors.Add($"Hồ sơ dành cho {profile.Manufacturer} {profile.ModelCode}, không khớp thiết bị {d.Manufacturer} {d.ModelCode}");
            }
            if (req.Transport is not null && !Transports.All.Contains(req.Transport)) errors.Add("Tuyến truyền không hỗ trợ");
            if (req.ClockTimezone is not null && (!req.ClockTimezone.Contains('/') || !TimeZoneInfo.TryFindSystemTimeZoneById(req.ClockTimezone, out _)))
                errors.Add("Múi giờ đồng hồ thiết bị phải là mã IANA hợp lệ");
            if (req.ConnectionConfig is { } cc)
            {
                if (cc.ValueKind != JsonValueKind.Object || cc.GetRawText().Length > 4000) errors.Add("connectionConfig phải là đối tượng JSON ≤ 4000 ký tự");
                else if (cc.EnumerateObject().Any(p => SecretLikeKeys.Any(k => p.Name.Contains(k, StringComparison.OrdinalIgnoreCase))))
                    errors.Add("connectionConfig không được chứa bí mật (mật khẩu/khóa/token) – bí mật lưu ở kho bí mật của collector");
            }
            if (errors.Count > 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Cấu hình kết nối không hợp lệ.", errors);

            var before = new { d.ProfileCode, d.Transport, d.ClockTimezone, Connection = d.ConnectionConfig?.RootElement.GetRawText() };
            d.ProfileCode = req.ProfileCode;
            d.Transport = req.Transport;
            d.ClockTimezone = req.ClockTimezone;
            d.ConnectionConfig = req.ConnectionConfig is { } c2 ? JsonDocument.Parse(c2.GetRawText()) : null;
            svc.Audit(scope.AccountId.ToString(), "datalogger.connection", "datalogger", d.DataloggerId, null,
                new { before, after = new { d.ProfileCode, d.Transport, d.ClockTimezone, Connection = req.ConnectionConfig?.GetRawText() }, reason = Reasons.Or(req.Reason) },
                http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapGet("/collectors/{sourceIdentityId:guid}/health", async (HttpContext http, Guid sourceIdentityId, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var identity = await db.SourceIdentities.AsNoTracking().SingleOrDefaultAsync(s => s.SourceIdentityId == sourceIdentityId, ct);
            if (scope is null || identity is null || !scope.CanRead(identity.ProjectId)) return ApiProblem.NotFound(http);
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http); // sức khỏe collector là thông tin vận hành (Menu 05/16)
            var h = await db.CollectorHealth.AsNoTracking().SingleOrDefaultAsync(x => x.SourceIdentityId == sourceIdentityId, ct);
            var diags = await db.EdgeDiagnostics.AsNoTracking().Where(x => x.SourceIdentityId == sourceIdentityId)
                .OrderByDescending(x => x.OccurredAt).Take(50).ToListAsync(ct);
            var unreg = await db.UnregisteredDevices.AsNoTracking().Where(x => x.SourceIdentityId == sourceIdentityId)
                .OrderByDescending(x => x.LastSeenAt).ToListAsync(ct);
            return Results.Ok(new CollectorHealthDto(sourceIdentityId, h?.ReportedAt, h?.ReceivedAt, h?.CollectorVersion, h?.Snapshot.RootElement.Clone(),
                diags.Select(x => new DiagnosticDto(x.OccurredAt, x.Code, x.DeviceSerial, x.Detail?.RootElement.Clone())).ToList(),
                unreg.Select(x => new UnregisteredDto(x.Manufacturer, x.SerialNumber, x.FirstSeenAt, x.LastSeenAt, x.SeenCount)).ToList(),
                ClockStatusDto.From(h?.ReportedAt, h?.ReceivedAt, h?.Snapshot.RootElement)));
        });

        return app;
    }

    private static string? Bearer(HttpContext http)
    {
        var h = http.Request.Headers.Authorization.ToString();
        return h.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? h["Bearer ".Length..].Trim() : null;
    }

    /// <summary>Tên máy tính do collector báo (hiển thị để nhận ra máy khi Gán).</summary>
    private static string? Machine(HttpContext http) => http.Request.Headers["X-Aito-Machine"].ToString() is { Length: > 0 } m ? m : null;

    private static IResult Unauthorized(HttpContext http) =>
        ApiProblem.Of(http, 401, "SOURCE_AUTH_FAILED", "Danh tính nguồn không hợp lệ hoặc đã thu hồi.");
}
