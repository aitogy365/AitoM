using AitoMonitoring.Domain.Access;
using AitoMonitoring.Infrastructure.Access;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.Access;

public sealed record LoginRequest(string Email, string Password, string? Code = null, bool TrustDevice = false);
public sealed record ProjectDto(Guid ProjectId, Guid CustomerId, string Code, string Name, string Timezone, IReadOnlyList<string> Capabilities,
    string? Description = null, string? Address = null, double? Latitude = null, double? Longitude = null, int? MeasureIntervalSeconds = null);
public sealed record MeDto(Guid AccountId, string Email, string DisplayName, string Role, Guid? CustomerId, string PreferredLanguage, IReadOnlyList<ProjectDto> Projects,
    bool MfaEnabled = false, bool MfaEnrollmentRequired = false, int MfaRecoveryCodesLeft = 0);
public sealed record PointDto(Guid PointId, Guid ProjectId, string Code, string Name, string PointType, string Status);
public sealed record CreatePointRequest(string Code, string Name, string PointType, string? StructureElement);
public sealed record StationDto(Guid StationId, Guid ProjectId, string Code, string Name, string Status);
public sealed record CreateStationRequest(string Code, string Name);
public sealed record IssueCredentialRequest(string DisplayName);
public sealed record IssuedCredentialDto(Guid SourceIdentityId, string Token, string Note);
public sealed record RevokeRequest(string Reason);
public sealed record GrantRequest(Guid AccountId, Guid ProjectId, string Reason);
public sealed record RevokeGrantRequest(Guid AccountId, Guid ProjectId, string Reason);

/// <summary>
/// API người dùng G1-4 (ICD-06 §2–4; ICD-01 §6). Quy tắc: đọc cần project:read (không có → 404 đồng nhất);
/// ghi cần capability cụ thể (có đọc nhưng thiếu quyền → 403); system admin toàn quyền.
/// </summary>
public static class UserEndpoints
{
    public static IEndpointRouteBuilder MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        var pub = app.MapGroup("/api/v1/auth").RequireCsrfHeaderOnWrites();
        pub.MapPost("/login", async (HttpContext http, LoginRequest req, AccessService svc, MfaService mfa, AitoDbContext db, CancellationToken ct) =>
        {
            var acc = await svc.VerifyPasswordAsync(req.Email, req.Password, ct, resetFailuresOnSuccess: false);
            if (acc is null) return ApiProblem.Of(http, 401, "LOGIN_FAILED", "Email hoặc mật khẩu không đúng.");
            if (acc.MfaEnabledAt is not null)
            {
                // Tài khoản đã bật MFA: KHÔNG cấp phiên khi thiếu/sai mã; thiếu khóa cấu hình → không bỏ qua bước này.
                if (!mfa.Configured) return ApiProblem.Of(http, 503, "MFA_NOT_CONFIGURED", "Máy chủ chưa cấu hình MFA – liên hệ quản trị.");
                // Máy tính tin cậy (đã qua MFA trước đó, còn hạn, mật khẩu/MFA chưa đổi) → không hỏi mã 6 số.
                if (mfa.VerifyTrustToken(acc, http.Request.Cookies[UserAuth.TrustCookie]))
                {
                    svc.Audit(acc.AccountId.ToString(), "auth.login.trusted_device", "account", acc.AccountId, null, null, http.TraceIdentifier);
                    await db.SaveChangesAsync(ct);
                }
                else
                {
                    if (string.IsNullOrWhiteSpace(req.Code)) return ApiProblem.Of(http, 401, "MFA_REQUIRED", "Nhập mã xác thực 6 số (hoặc mã khôi phục).");
                    if (!mfa.VerifyLogin(acc, req.Code))
                    {
                        await svc.RegisterFailureAsync(acc, ct);
                        return ApiProblem.Of(http, 401, "LOGIN_FAILED", "Email, mật khẩu hoặc mã xác thực không đúng.");
                    }
                    if (req.TrustDevice)
                    {
                        var (token, exp) = mfa.IssueTrustToken(acc);
                        http.Response.Cookies.Append(UserAuth.TrustCookie, token, new CookieOptions
                        {
                            HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/", Expires = exp, IsEssential = true,
                        });
                        svc.Audit(acc.AccountId.ToString(), "auth.trusted_device.issue", "account", acc.AccountId, null,
                            new { expires = exp, userAgent = http.Request.Headers.UserAgent.ToString() is { Length: > 200 } ua ? ua[..200] : http.Request.Headers.UserAgent.ToString() }, http.TraceIdentifier);
                    }
                    await db.SaveChangesAsync(ct);
                }
            }
            await svc.ResetFailuresAsync(acc, ct); // chỉ khi đã qua đủ các lớp
            await http.SignInAsync(UserAuth.Scheme, UserAuth.Principal(acc));
            return Results.NoContent();
        }).RequireRateLimiting(RateLimits.Login);
        pub.MapPost("/logout", async (HttpContext http) => { await http.SignOutAsync(UserAuth.Scheme); return Results.NoContent(); });
        // Bỏ tin cậy trình duyệt hiện tại (lần đăng nhập sau lại hỏi mã 6 số). Đăng xuất KHÔNG tự bỏ tin cậy.
        pub.MapPost("/trusted-device/forget", (HttpContext http) =>
        {
            http.Response.Cookies.Delete(UserAuth.TrustCookie, new CookieOptions { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/" });
            return Results.NoContent();
        });

        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        g.MapGet("/me", async (HttpContext http, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            var acc = await db.Accounts.AsNoTracking().SingleAsync(a => a.AccountId == scope.AccountId, ct);
            var mfa = http.RequestServices.GetRequiredService<MfaService>();
            return Results.Ok(new MeDto(acc.AccountId, acc.Email, acc.DisplayName, acc.Role, acc.CustomerId, acc.PreferredLanguage,
                await ProjectsAsync(db, scope, ct), acc.MfaEnabledAt is not null,
                acc.MfaEnabledAt is null && acc.Role == Roles.AitogyAdmin && mfa.RequireAdminMfa, acc.MfaRecoveryHashes.Length));
        });

        g.MapGet("/projects", async (HttpContext http, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            return scope is null ? Results.Unauthorized() : Results.Ok(await ProjectsAsync(db, scope, ct));
        });

        g.MapGet("/projects/{projectId:guid}/points", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            return Results.Ok(await db.MonitoringPoints.AsNoTracking().Where(p => p.ProjectId == projectId).OrderBy(p => p.Code)
                .Select(p => new PointDto(p.PointId, p.ProjectId, p.Code, p.Name, p.PointType, p.Status)).ToListAsync(ct));
        });

        g.MapPost("/projects/{projectId:guid}/points", async (HttpContext http, Guid projectId, CreatePointRequest req,
            AitoDbContext db, AccessService svc, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            if (!scope.Has(projectId, Capabilities.ConfigWrite)) return ApiProblem.Forbidden(http);
            if (string.IsNullOrWhiteSpace(req.Code) || string.IsNullOrWhiteSpace(req.Name) || string.IsNullOrWhiteSpace(req.PointType))
                return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Thiếu mã, tên hoặc loại điểm.");
            if (await db.MonitoringPoints.AnyAsync(p => p.ProjectId == projectId && p.Code == req.Code, ct))
                return ApiProblem.Of(http, 409, "VERSION_CONFLICT", "Mã điểm đã tồn tại trong dự án.");
            var p = new MonitoringPoint { PointId = Guid.CreateVersion7(), ProjectId = projectId, Code = req.Code.Trim(), Name = req.Name.Trim(), PointType = req.PointType.Trim(), StructureElement = req.StructureElement };
            db.MonitoringPoints.Add(p);
            svc.Audit(scope.AccountId.ToString(), "point.create", "monitoring_point", p.PointId, projectId, new { p.Code }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/projects/{projectId}/points/{p.PointId}", new PointDto(p.PointId, p.ProjectId, p.Code, p.Name, p.PointType, p.Status));
        });

        g.MapGet("/projects/{projectId:guid}/stations", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            return Results.Ok(await db.Stations.AsNoTracking().Where(s => s.ProjectId == projectId).OrderBy(s => s.Code)
                .Select(s => new StationDto(s.StationId, s.ProjectId, s.Code, s.Name, s.Status)).ToListAsync(ct));
        });

        g.MapPost("/projects/{projectId:guid}/stations", async (HttpContext http, Guid projectId, CreateStationRequest req,
            AitoDbContext db, AccessService svc, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            if (!scope.Has(projectId, Capabilities.ConfigWrite)) return ApiProblem.Forbidden(http);
            if (string.IsNullOrWhiteSpace(req.Code) || string.IsNullOrWhiteSpace(req.Name))
                return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Thiếu mã hoặc tên trạm.");
            if (await db.Stations.AnyAsync(s => s.ProjectId == projectId && s.Code == req.Code, ct))
                return ApiProblem.Of(http, 409, "VERSION_CONFLICT", "Mã trạm đã tồn tại trong dự án.");
            var s = new Station { StationId = Guid.CreateVersion7(), ProjectId = projectId, Code = req.Code.Trim(), Name = req.Name.Trim() };
            db.Stations.Add(s);
            svc.Audit(scope.AccountId.ToString(), "station.create", "station", s.StationId, projectId, new { s.Code }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/projects/{projectId}/stations/{s.StationId}", new StationDto(s.StationId, s.ProjectId, s.Code, s.Name, s.Status));
        });

        // Danh tính máy cho collector (REQ-STA-013; ICD-03 §7). Token chỉ trả một lần.
        g.MapPost("/projects/{projectId:guid}/source-identities", async (HttpContext http, Guid projectId, IssueCredentialRequest req,
            AccessService svc, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            if (!scope.Has(projectId, Capabilities.CredentialWrite)) return ApiProblem.Forbidden(http);
            if (string.IsNullOrWhiteSpace(req.DisplayName)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Thiếu tên hiển thị.");
            var issued = await svc.IssueCredentialAsync(scope, projectId, req.DisplayName.Trim(), http.TraceIdentifier, ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Created($"/api/v1/source-identities/{issued.SourceIdentityId}",
                new IssuedCredentialDto(issued.SourceIdentityId, issued.Token, "Token chỉ hiển thị MỘT lần; lưu vào cấu hình collector, không gửi qua chat/email."));
        });

        g.MapPost("/source-identities/{id:guid}/revoke", async (HttpContext http, Guid id, RevokeRequest req, AccessService svc, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var cred = await svc.FindCredentialAsync(id, ct);
            if (scope is null || cred is null || !scope.CanRead(cred.ProjectId)) return ApiProblem.NotFound(http);
            if (!scope.Has(cred.ProjectId, Capabilities.CredentialWrite)) return ApiProblem.Forbidden(http);
            await svc.RevokeCredentialAsync(scope, id, req.Reason, http.TraceIdentifier, ct);
            return Results.NoContent();
        });

        // Cấp/thu hồi quyền xem dự án cho tài khoản khách hàng: chỉ tài khoản AITOGY.
        g.MapPost("/project-grants", async (HttpContext http, GrantRequest req, AccessService svc, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            var (grant, errors) = await svc.GrantAsync(scope, req.AccountId, req.ProjectId, req.Reason, http.TraceIdentifier, ct);
            return grant is null
                ? ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Cấp quyền không hợp lệ.", errors)
                : Results.Created($"/api/v1/project-grants/{grant.GrantId}", new { grant.GrantId, grant.AccountId, grant.ProjectId, grant.EffectiveFrom });
        });

        g.MapPost("/project-grants/revoke", async (HttpContext http, RevokeGrantRequest req, AccessService svc, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            return await svc.RevokeGrantAsync(scope, req.AccountId, req.ProjectId, req.Reason, http.TraceIdentifier, ct)
                ? Results.NoContent() : ApiProblem.NotFound(http);
        });

        return app;
    }

    private static async Task<List<ProjectDto>> ProjectsAsync(AitoDbContext db, AccessScope scope, CancellationToken ct)
    {
        var q = db.Projects.AsNoTracking();
        if (!scope.IsAitogy)
        {
            var ids = scope.ViewerProjects.ToList();
            q = q.Where(p => ids.Contains(p.ProjectId));
        }
        var list = await q.OrderBy(p => p.Code).ToListAsync(ct);
        return list.Select(p => new ProjectDto(p.ProjectId, p.CustomerId, p.Code, p.Name, p.Timezone,
            scope.CapabilitiesFor(p.ProjectId).Order().ToList(), p.Description, p.Address, p.Latitude, p.Longitude, p.MeasureIntervalSeconds)).ToList();
    }
}
