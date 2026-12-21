using System.Security.Claims;
using AitoGSM.Domain.Access;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.Access;

public sealed record MfaSetupDto(string SecretBase32, string OtpAuthUri, string Issuer);
public sealed record MfaCodeRequest(string Code);
public sealed record MfaRecoveryDto(IReadOnlyList<string> RecoveryCodes, string Note);
public sealed record MfaDisableRequest(string Password, string Code);

/// <summary>
/// Xác thực hai lớp (REQ-SYS-008): đăng ký → xác nhận bằng mã → mã khôi phục (hiện MỘT lần). AITOGY bắt buộc (chặn mọi API khác đến khi đăng ký);
/// khách hàng tùy chọn. Mất thiết bị: một AITOGY KHÁC đặt lại (có lý do, audit) hoặc lệnh CLI `dat-lai-mfa` trên máy chủ.
/// </summary>
public static class MfaEndpoints
{
    private const string OneTime = "Mã khôi phục chỉ hiện MỘT lần – lưu ở nơi an toàn (không lưu cùng điện thoại). Mỗi mã dùng được một lần.";

    /// <summary>API vẫn dùng được khi AITOGY chưa đăng ký MFA (để tự đăng ký).</summary>
    private static readonly string[] AllowedWhileEnrolling = ["/api/v1/me", "/api/v1/me/mfa", "/api/v1/auth/logout", "/api/v1/me/password", "/api/v1/me/language"];

    public static IApplicationBuilder UseAdminMfaEnforcement(this IApplicationBuilder app) => app.Use(async (http, next) =>
    {
        var path = http.Request.Path.Value ?? "";
        if (path.StartsWith("/api/v1/", StringComparison.Ordinal) && http.User.Identity?.IsAuthenticated == true
            && http.User.IsInRole(Roles.AitogyAdmin) && http.User.FindFirstValue(UserAuth.ClaimMfa) != "ok"
            && http.RequestServices.GetRequiredService<MfaService>().RequireAdminMfa
            && !AllowedWhileEnrolling.Any(a => path == a || path.StartsWith(a + "/", StringComparison.Ordinal)))
        {
            await ApiProblem.Of(http, 403, "MFA_ENROLLMENT_REQUIRED", "Tài khoản AITOGY phải bật xác thực hai lớp trước khi sử dụng.").ExecuteAsync(http);
            return;
        }
        await next(http);
    });

    public static IEndpointRouteBuilder MapMfaEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        g.MapPost("/me/mfa/setup", async (HttpContext http, AitoDbContext db, MfaService mfa, CancellationToken ct) =>
        {
            if (!mfa.Configured) return NotConfigured(http);
            var acc = await Me(http, db, ct);
            if (acc.MfaEnabledAt is not null) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "MFA đã bật.");
            var secret = mfa.NewSecret();
            acc.MfaPendingSecretProtected = mfa.Protect(acc.AccountId, secret);
            await db.SaveChangesAsync(ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new MfaSetupDto(Totp.Base32(secret), Totp.OtpAuthUri(MfaService.Issuer, acc.Email, secret), MfaService.Issuer));
        }).DenyDemo();

        g.MapPost("/me/mfa/enable", async (HttpContext http, MfaCodeRequest r, AitoDbContext db, MfaService mfa, AccessService svc, CancellationToken ct) =>
        {
            if (!mfa.Configured) return NotConfigured(http);
            var acc = await Me(http, db, ct);
            if (acc.MfaEnabledAt is not null) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "MFA đã bật.");
            if (mfa.VerifyPending(acc, r.Code) is not { } step) return ApiProblem.Of(http, 422, "MFA_CODE_INVALID", "Mã không đúng – kiểm tra giờ điện thoại và nhập mã mới.");
            var (codes, hashes) = MfaService.NewRecoveryCodes();
            acc.MfaSecretProtected = acc.MfaPendingSecretProtected; acc.MfaPendingSecretProtected = null;
            acc.MfaEnabledAt = DateTimeOffset.UtcNow; acc.MfaLastStep = step; acc.MfaRecoveryHashes = hashes;
            acc.SecurityStamp++; // đăng xuất các phiên khác (chưa qua MFA)
            svc.Audit(acc.AccountId.ToString(), "account.mfa_enable", "account", acc.AccountId, null, null, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            await http.SignInAsync(UserAuth.Scheme, UserAuth.Principal(acc)); // giữ phiên hiện tại, nay đã qua MFA
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new MfaRecoveryDto(codes, OneTime));
        }).DenyDemo();

        g.MapPost("/me/mfa/recovery-codes", async (HttpContext http, MfaCodeRequest r, AitoDbContext db, MfaService mfa, AccessService svc, CancellationToken ct) =>
        {
            if (!mfa.Configured) return NotConfigured(http);
            var acc = await Me(http, db, ct);
            if (acc.MfaSecretProtected is null) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "MFA chưa bật.");
            if (Totp.Verify(mfa.Unprotect(acc.AccountId, acc.MfaSecretProtected), r.Code, DateTimeOffset.UtcNow, acc.MfaLastStep) is not { } step)
                return ApiProblem.Of(http, 422, "MFA_CODE_INVALID", "Mã không đúng.");
            var (codes, hashes) = MfaService.NewRecoveryCodes();
            acc.MfaLastStep = step; acc.MfaRecoveryHashes = hashes;
            svc.Audit(acc.AccountId.ToString(), "account.mfa_recovery_regenerate", "account", acc.AccountId, null, null, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new MfaRecoveryDto(codes, OneTime));
        }).DenyDemo();

        // Tự tắt: chỉ khi KHÔNG bị bắt buộc (khách hàng). Cần mật khẩu + mã.
        g.MapPost("/me/mfa/disable", async (HttpContext http, MfaDisableRequest r, AitoDbContext db, MfaService mfa, AccessService svc, CancellationToken ct) =>
        {
            if (!mfa.Configured) return NotConfigured(http);
            var acc = await Me(http, db, ct);
            if (acc.Role == Roles.AitogyAdmin && mfa.RequireAdminMfa) return ApiProblem.Of(http, 403, "MFA_REQUIRED_FOR_ROLE", "Tài khoản AITOGY bắt buộc dùng MFA.");
            if (acc.MfaSecretProtected is null) return Results.NoContent();
            if (await svc.VerifyPasswordAsync(acc.Email, r.Password ?? "", ct) is null || !mfa.VerifyLogin(acc, r.Code))
                return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Mật khẩu hoặc mã không đúng.");
            Clear(acc);
            svc.Audit(acc.AccountId.ToString(), "account.mfa_disable", "account", acc.AccountId, null, null, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            await http.SignInAsync(UserAuth.Scheme, UserAuth.Principal(acc));
            return Results.NoContent();
        }).DenyDemo();

        // AITOGY đặt lại MFA cho tài khoản KHÁC (mất điện thoại) – có lý do, đăng xuất mọi phiên của tài khoản đó.
        g.MapPost("/accounts/{id:guid}/mfa/reset", async (HttpContext http, Guid id, ReasonRequest r, AitoDbContext db, AccessService svc, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            if (id == scope.AccountId) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Không tự đặt lại MFA của chính mình – nhờ một tài khoản AITOGY khác.");
            if (string.IsNullOrWhiteSpace(r.Reason)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Cần lý do.");
            var acc = await db.Accounts.SingleOrDefaultAsync(a => a.AccountId == id, ct);
            if (acc is null) return ApiProblem.NotFound(http);
            Clear(acc);
            svc.Audit(scope.AccountId.ToString(), "account.mfa_reset", "account", id, null, new { reason = r.Reason.Trim() }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        return app;
    }

    private static void Clear(Account acc)
    {
        acc.MfaSecretProtected = null; acc.MfaPendingSecretProtected = null; acc.MfaEnabledAt = null;
        acc.MfaRecoveryHashes = []; acc.SecurityStamp++;
    }

    private static async Task<Account> Me(HttpContext http, AitoDbContext db, CancellationToken ct) =>
        await db.Accounts.SingleAsync(a => a.AccountId == http.User.AccountId(), ct);

    private static IResult NotConfigured(HttpContext http) =>
        ApiProblem.Of(http, 503, "MFA_NOT_CONFIGURED", "Máy chủ chưa cấu hình khóa MFA (Security:MfaKey).");
}

/// <summary>
/// Lệnh khẩn cấp trên máy chủ (người có quyền root): đặt lại MFA khi không còn tài khoản AITOGY nào đăng nhập được.
///   AITO_LY_DO="..." dotnet AitoGSM.Api.dll dat-lai-mfa &lt;email&gt;
/// </summary>
public static class ResetMfaCli
{
    public const string Command = "dat-lai-mfa";

    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        var reason = Environment.GetEnvironmentVariable("AITO_LY_DO");
        if (args.Length < 2 || string.IsNullOrWhiteSpace(reason)) { Console.Error.WriteLine($"Cách dùng: AITO_LY_DO=\"lý do\" {Command} <email>"); return 2; }
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var acc = await db.Accounts.SingleOrDefaultAsync(a => a.Email == AccessService.NormalizeEmail(args[1]));
        if (acc is null) { Console.Error.WriteLine("Không có tài khoản này."); return 1; }
        acc.MfaSecretProtected = null; acc.MfaPendingSecretProtected = null; acc.MfaEnabledAt = null; acc.MfaRecoveryHashes = []; acc.SecurityStamp++;
        scope.ServiceProvider.GetRequiredService<AccessService>().Audit("cli-may-chu", "account.mfa_reset", "account", acc.AccountId, null, new { reason }, "cli");
        await db.SaveChangesAsync();
        Console.WriteLine($"Đã đặt lại MFA cho {acc.Email}. Lần đăng nhập tới phải đăng ký lại.");
        return 0;
    }
}
