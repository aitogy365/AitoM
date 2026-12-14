using System.Security.Cryptography;
using AitoMonitoring.Domain.Access;
using AitoMonitoring.Infrastructure.Access;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.Access;

public sealed record CustomerDto(Guid CustomerId, string Code, string Name, string Status, int ProjectCount);
public sealed record CreateCustomerRequest(string Code, string Name);
public sealed record CreateProjectRequest(Guid CustomerId, string Code, string Name, string Timezone);
public sealed record GrantDto(Guid ProjectId, string ProjectCode, string ProjectName, DateTimeOffset EffectiveFrom);
public sealed record AccountDto(Guid AccountId, string Email, string DisplayName, string Role, Guid? CustomerId, string? CustomerName,
    string PreferredLanguage, string Status, DateTimeOffset CreatedAt, IReadOnlyList<GrantDto> Grants, bool MfaEnabled = false);
public sealed record CreateAccountRequest(string Email, string DisplayName, string Role, Guid? CustomerId, string? PreferredLanguage);
public sealed record IssuedPasswordDto(Guid AccountId, string Email, string TemporaryPassword, string Note);
public sealed record ReasonRequest(string Reason);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record LanguageRequest(string Language);

/// <summary>
/// Menu 04 – Khách hàng &amp; Dự án (REQ-ORG) và Menu 17 – Hệ thống › Tài khoản &amp; Quyền (REQ-SYS-005/006/007).
/// Chỉ tài khoản AITOGY được tạo/sửa; Customer Viewer gọi trực tiếp vẫn bị từ chối (REQ-SYS-010).
/// Mật khẩu: hệ thống sinh mật khẩu tạm, trả về MỘT lần; CSDL chỉ lưu bản băm; không có API đọc lại mật khẩu (REQ-SYS-007).
/// </summary>
public static class OrgEndpoints
{
    public const int MinPasswordLength = 12;
    private static readonly string[] Languages = ["vi", "en"];

    public static IEndpointRouteBuilder MapOrgEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        // ---------- Menu 04: khách hàng ----------
        g.MapGet("/customers", async (HttpContext http, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            var list = await db.Customers.AsNoTracking().OrderBy(c => c.Code)
                .Select(c => new CustomerDto(c.CustomerId, c.Code, c.Name, c.Status, db.Projects.Count(p => p.CustomerId == c.CustomerId)))
                .ToListAsync(ct);
            return Results.Ok(list);
        });

        g.MapPost("/customers", async (HttpContext http, CreateCustomerRequest req, AitoDbContext db, AccessService svc, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            var code = req.Code?.Trim() ?? ""; var name = req.Name?.Trim() ?? "";
            if (code.Length is 0 or > 64 || name.Length is 0 or > 256)
                return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Mã (1–64 ký tự) và tên (1–256 ký tự) khách hàng là bắt buộc.");
            if (await db.Customers.AnyAsync(c => c.Code == code, ct))
                return ApiProblem.Of(http, 409, "VERSION_CONFLICT", "Mã khách hàng đã tồn tại.");
            var c = new Customer { CustomerId = Guid.CreateVersion7(), Code = code, Name = name };
            db.Customers.Add(c);
            svc.Audit(scope.AccountId.ToString(), "customer.create", "customer", c.CustomerId, null, new { c.Code, c.Name }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/customers/{c.CustomerId}", new CustomerDto(c.CustomerId, c.Code, c.Name, c.Status, 0));
        });

        // ---------- Menu 04: dự án ----------
        g.MapPost("/projects", async (HttpContext http, CreateProjectRequest req, AitoDbContext db, AccessService svc, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            var code = req.Code?.Trim() ?? ""; var name = req.Name?.Trim() ?? ""; var tz = req.Timezone?.Trim() ?? "";
            var errors = new List<string>();
            if (code.Length is 0 or > 64) errors.Add("Mã dự án 1–64 ký tự");
            if (name.Length is 0 or > 256) errors.Add("Tên dự án 1–256 ký tự");
            // Múi giờ của dự án quyết định kỳ báo cáo và hiển thị (REQ-SYS-017) – bắt buộc mã IANA hợp lệ.
            if (!tz.Contains('/') || !TimeZoneInfo.TryFindSystemTimeZoneById(tz, out _)) errors.Add("Múi giờ phải là mã IANA hợp lệ, ví dụ Asia/Ho_Chi_Minh");
            if (!await db.Customers.AnyAsync(c => c.CustomerId == req.CustomerId, ct)) errors.Add("Khách hàng không tồn tại");
            if (errors.Count > 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Dữ liệu dự án không hợp lệ.", errors);
            if (await db.Projects.AnyAsync(p => p.CustomerId == req.CustomerId && p.Code == code, ct))
                return ApiProblem.Of(http, 409, "VERSION_CONFLICT", "Mã dự án đã tồn tại trong khách hàng này.");
            var p = new Project { ProjectId = Guid.CreateVersion7(), CustomerId = req.CustomerId, Code = code, Name = name, Timezone = tz };
            db.Projects.Add(p);
            svc.Audit(scope.AccountId.ToString(), "project.create", "project", p.ProjectId, p.ProjectId, new { p.Code, p.Name, p.Timezone, p.CustomerId }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/projects/{p.ProjectId}",
                new ProjectDto(p.ProjectId, p.CustomerId, p.Code, p.Name, p.Timezone, scope.CapabilitiesFor(p.ProjectId).Order().ToList()));
        });

        // ---------- Menu 17: tài khoản ----------
        g.MapGet("/accounts", async (HttpContext http, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            var now = clock.GetUtcNow();
            var accounts = await db.Accounts.AsNoTracking().OrderBy(a => a.Role).ThenBy(a => a.Email).ToListAsync(ct);
            var customers = await db.Customers.AsNoTracking().ToDictionaryAsync(c => c.CustomerId, c => c.Name, ct);
            var grants = await (from gr in db.ProjectGrants.AsNoTracking()
                                join p in db.Projects.AsNoTracking() on gr.ProjectId equals p.ProjectId
                                where gr.SupersededAt == null && gr.EffectiveFrom <= now && (gr.EffectiveTo == null || gr.EffectiveTo > now)
                                select new { gr.AccountId, Dto = new GrantDto(p.ProjectId, p.Code, p.Name, gr.EffectiveFrom) }).ToListAsync(ct);
            return Results.Ok(accounts.Select(a => new AccountDto(a.AccountId, a.Email, a.DisplayName, a.Role, a.CustomerId,
                a.CustomerId is { } cid && customers.TryGetValue(cid, out var cn) ? cn : null, a.PreferredLanguage, a.Status, a.CreatedAt,
                grants.Where(x => x.AccountId == a.AccountId).Select(x => x.Dto).OrderBy(x => x.ProjectCode).ToList(), a.MfaEnabledAt is not null)));
        });

        g.MapPost("/accounts", async (HttpContext http, CreateAccountRequest req, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            var email = AccessService.NormalizeEmail(req.Email ?? ""); var name = req.DisplayName?.Trim() ?? "";
            var lang = req.PreferredLanguage ?? "vi";
            var errors = new List<string>();
            if (email.Length > 254 || !System.Net.Mail.MailAddress.TryCreate(email, out _)) errors.Add("Email không hợp lệ");
            if (name.Length is 0 or > 128) errors.Add("Tên hiển thị 1–128 ký tự");
            if (!Languages.Contains(lang)) errors.Add("Ngôn ngữ chỉ vi hoặc en");
            if (req.Role == Roles.CustomerViewer)
            {
                if (req.CustomerId is null || !await db.Customers.AnyAsync(c => c.CustomerId == req.CustomerId, ct))
                    errors.Add("Tài khoản khách hàng phải thuộc một khách hàng đã có");
            }
            else if (req.Role == Roles.AitogyAdmin)
            {
                if (req.CustomerId is not null) errors.Add("Tài khoản AITOGY không gắn khách hàng");
            }
            else errors.Add("Vai trò chỉ AITOGY_ADMIN hoặc CUSTOMER_VIEWER (HN-08)");
            if (errors.Count > 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Dữ liệu tài khoản không hợp lệ.", errors);
            if (await db.Accounts.AnyAsync(a => a.Email == email, ct))
                return ApiProblem.Of(http, 409, "VERSION_CONFLICT", "Email đã có tài khoản.");

            var temp = NewTemporaryPassword();
            var acc = new Account
            {
                AccountId = Guid.CreateVersion7(), Email = email, DisplayName = name, PasswordHash = "", Role = req.Role,
                CustomerId = req.CustomerId, PreferredLanguage = lang, CreatedAt = clock.GetUtcNow(),
            };
            acc.PasswordHash = AccessService.HashPassword(acc, temp);
            db.Accounts.Add(acc);
            svc.Audit(scope.AccountId.ToString(), "account.create", "account", acc.AccountId, null, new { acc.Email, acc.Role, acc.CustomerId }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Created($"/api/v1/accounts/{acc.AccountId}", new IssuedPasswordDto(acc.AccountId, acc.Email, temp, OneTimeNote));
        });

        g.MapPost("/accounts/{id:guid}/reset-password", async (HttpContext http, Guid id, AitoDbContext db, AccessService svc, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            var acc = await db.Accounts.SingleOrDefaultAsync(a => a.AccountId == id, ct);
            if (acc is null) return ApiProblem.NotFound(http);
            var temp = NewTemporaryPassword();
            acc.PasswordHash = AccessService.HashPassword(acc, temp);
            acc.SecurityStamp++;            // vô hiệu mọi phiên đang mở của tài khoản này
            acc.FailedLoginCount = 0; acc.LockoutUntil = null;
            svc.Audit(scope.AccountId.ToString(), "account.reset_password", "account", acc.AccountId, null, null, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new IssuedPasswordDto(acc.AccountId, acc.Email, temp, OneTimeNote));
        });

        g.MapPost("/accounts/{id:guid}/disable", (HttpContext http, Guid id, ReasonRequest req, AitoDbContext db, AccessService svc, CancellationToken ct) =>
            SetStatusAsync(http, id, "disabled", req, db, svc, ct));
        g.MapPost("/accounts/{id:guid}/enable", (HttpContext http, Guid id, ReasonRequest req, AitoDbContext db, AccessService svc, CancellationToken ct) =>
            SetStatusAsync(http, id, "active", req, db, svc, ct));

        // ---------- Tài khoản của chính mình ----------
        g.MapPost("/me/password", async (HttpContext http, ChangePasswordRequest req, AitoDbContext db, AccessService svc, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            var acc = await db.Accounts.SingleAsync(a => a.AccountId == scope.AccountId, ct);
            if (await svc.VerifyPasswordAsync(acc.Email, req.CurrentPassword ?? "", ct) is null)
                return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Mật khẩu hiện tại không đúng.");
            if ((req.NewPassword ?? "").Length < MinPasswordLength || req.NewPassword!.Length > 128)
                return ApiProblem.Of(http, 422, "VALIDATION_ERROR", $"Mật khẩu mới phải từ {MinPasswordLength} đến 128 ký tự.");
            if (req.NewPassword == req.CurrentPassword)
                return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Mật khẩu mới phải khác mật khẩu hiện tại.");
            await db.Entry(acc).ReloadAsync(ct);
            acc.PasswordHash = AccessService.HashPassword(acc, req.NewPassword);
            acc.SecurityStamp++;            // đăng xuất các phiên khác
            svc.Audit(scope.AccountId.ToString(), "account.change_password", "account", acc.AccountId, null, null, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            await http.SignInAsync(UserAuth.Scheme, UserAuth.Principal(acc)); // giữ phiên hiện tại
            return Results.NoContent();
        });

        g.MapPut("/me/language", async (HttpContext http, LanguageRequest req, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!Languages.Contains(req.Language)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Ngôn ngữ chỉ vi hoặc en.");
            var acc = await db.Accounts.SingleAsync(a => a.AccountId == scope.AccountId, ct);
            acc.PreferredLanguage = req.Language;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        return app;
    }

    private const string OneTimeNote = "Mật khẩu tạm chỉ hiển thị MỘT lần. Gửi cho người dùng qua kênh riêng và yêu cầu đổi ngay sau lần đăng nhập đầu.";

    private static async Task<IResult> SetStatusAsync(HttpContext http, Guid id, string status, ReasonRequest req, AitoDbContext db, AccessService svc, CancellationToken ct)
    {
        var scope = await http.ScopeAsync();
        if (scope is null) return Results.Unauthorized();
        if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
        if (string.IsNullOrWhiteSpace(req.Reason)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Cần nêu lý do.");
        if (id == scope.AccountId) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Không tự khóa tài khoản đang đăng nhập.");
        var acc = await db.Accounts.SingleOrDefaultAsync(a => a.AccountId == id, ct);
        if (acc is null) return ApiProblem.NotFound(http);
        if (acc.Status == status) return Results.NoContent();
        acc.Status = status;
        acc.SecurityStamp++;
        svc.Audit(scope.AccountId.ToString(), status == "active" ? "account.enable" : "account.disable", "account", acc.AccountId, null, new { reason = req.Reason.Trim() }, http.TraceIdentifier);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>16 ký tự ngẫu nhiên mật mã học, bỏ ký tự dễ nhầm (0/O, 1/l/I).</summary>
    private static string NewTemporaryPassword()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
        return RandomNumberGenerator.GetString(alphabet, 16);
    }
}
