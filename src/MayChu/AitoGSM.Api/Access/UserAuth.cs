using System.Security.Claims;
using AitoGSM.Domain.Access;
using AitoGSM.Infrastructure.Access;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace AitoGSM.Api.Access;

/// <summary>
/// Xác thực người dùng bằng cookie HttpOnly + Secure + SameSite=Strict (ICD-06 §6). Mỗi yêu cầu đối chiếu lại tài khoản
/// và security stamp trong CSDL → khóa tài khoản/đổi mật khẩu vô hiệu phiên ngay. API trả 401/403, không chuyển hướng.
/// Danh tính máy (Bearer) KHÔNG được chấp nhận ở API người dùng (ICD06-T11).
/// </summary>
public static class UserAuth
{
    public const string Scheme = CookieAuthenticationDefaults.AuthenticationScheme;
    public const string CookieName = "aito.phien";
    public const string CsrfHeader = "X-Aito-Csrf";
    /// <summary>Cookie "máy tính tin cậy" (thay bước mã 6 số trong N ngày) – __Host-: chỉ HTTPS, Path=/, không Domain.</summary>
    public const string TrustCookie = "__Host-aito.tin-cay";
    public const string ClaimAccount = "aito:account";
    public const string ClaimStamp = "aito:stamp";
    /// <summary>"ok" = đã qua MFA trong phiên này; "none" = tài khoản chưa bật MFA.</summary>
    public const string ClaimMfa = "aito:mfa";

    public static IServiceCollection AddAitoUserAuth(this IServiceCollection services)
    {
        services.AddAuthentication(Scheme).AddCookie(Scheme, o =>
        {
            o.Cookie.Name = CookieName;
            o.Cookie.HttpOnly = true;
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.ExpireTimeSpan = TimeSpan.FromHours(8);
            o.SlidingExpiration = true;
            o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
            o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
            o.Events.OnValidatePrincipal = async ctx =>
            {
                var svc = ctx.HttpContext.RequestServices.GetRequiredService<AccessService>();
                var id = ctx.Principal?.FindFirstValue(ClaimAccount);
                var stamp = ctx.Principal?.FindFirstValue(ClaimStamp);
                var acc = Guid.TryParse(id, out var g) ? await svc.FindActiveAsync(g, ctx.HttpContext.RequestAborted) : null;
                if (acc is null || acc.SecurityStamp.ToString(System.Globalization.CultureInfo.InvariantCulture) != stamp)
                {
                    ctx.RejectPrincipal();
                    await ctx.HttpContext.SignOutAsync(Scheme);
                }
            };
        });
        services.AddAuthorization();
        return services;
    }

    public static ClaimsPrincipal Principal(Infrastructure.Persistence.Account a) => new(new ClaimsIdentity(
    [
        new Claim(ClaimAccount, a.AccountId.ToString()),
        new Claim(ClaimStamp, a.SecurityStamp.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        new Claim(ClaimTypes.Role, a.Role),
        new Claim(ClaimMfa, a.MfaEnabledAt is null ? "none" : "ok"),
    ], Scheme));

    public static Guid AccountId(this ClaimsPrincipal p) => Guid.Parse(p.FindFirstValue(ClaimAccount)!);

    /// <summary>
    /// Chống CSRF cho API JSON dùng cookie: yêu cầu thay đổi phải mang header tùy biến (trình duyệt không gửi được từ form
    /// chéo site; không bật CORS) – bổ sung cho SameSite=Strict.
    /// </summary>
    public static RouteGroupBuilder RequireCsrfHeaderOnWrites(this RouteGroupBuilder g) =>
        g.AddEndpointFilter(async (ctx, next) =>
        {
            var http = ctx.HttpContext;
            if (!HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method)
                && http.Request.Headers[CsrfHeader] != "1")
                return ApiProblem.Of(http, 403, "CSRF_HEADER_REQUIRED", $"Thiếu header {CsrfHeader}: 1.");
            return await next(ctx);
        });

    /// <summary>Phạm vi quyền hiện tại – đọc lại từ CSDL ở mỗi yêu cầu (một lần/yêu cầu: cổng N3 và handler dùng chung kết quả).</summary>
    public static async Task<AccessScope?> ScopeAsync(this HttpContext http)
    {
        if (http.User.Identity?.IsAuthenticated != true) return null;
        if (http.Items.TryGetValue(typeof(AccessScope), out var cached)) return cached as AccessScope;
        var scope = await http.RequestServices.GetRequiredService<AccessService>().GetScopeAsync(http.User.AccountId(), http.RequestAborted);
        http.Items[typeof(AccessScope)] = scope;
        return scope;
    }
}

public static class ApiProblem
{
    public static IResult Of(HttpContext http, int status, string code, string detail, IEnumerable<string>? violations = null)
    {
        var ext = new Dictionary<string, object?> { ["code"] = code, ["correlationId"] = http.TraceIdentifier };
        if (violations is not null) ext["violations"] = violations.ToList();
        return Results.Problem(detail: detail, statusCode: status, title: code, extensions: ext);
    }

    /// <summary>404 đồng nhất cho "không tồn tại" và "không có quyền đọc" – chống dò ID dự án khác (ICD-06 §3).</summary>
    public static IResult NotFound(HttpContext http) => Of(http, 404, "RESOURCE_NOT_FOUND", "Không tìm thấy tài nguyên.");

    public static IResult Forbidden(HttpContext http) => Of(http, 403, "PROJECT_ACCESS_DENIED", "Không có quyền thực hiện thao tác này.");
}
