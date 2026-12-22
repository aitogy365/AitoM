using AitoGSM.Domain.Access;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AitoGSM.Api.Access;

/// <summary>
/// WEB-16 (yêu cầu 21/12/2026 «Tạo sẵn và lưu 1 tài khoản demo với số liệu giả lập để mọi khách hàng đều có thể vào xem»;
/// chủ dự án chốt công khai email + mật khẩu). Tài khoản demo là CUSTOMER_VIEWER (chỉ xem + tải) của đúng một dự án giả lập.
/// </summary>
public static class DemoAccountEndpoints
{
    /// <summary>Thông tin đăng nhập demo – công khai theo quyết định chủ dự án (trang Đăng nhập điền sẵn).</summary>
    public sealed record DemoCredentialDto(string Email, string Password);

    public static IEndpointRouteBuilder MapDemoAccountEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/auth/demo", (IOptions<DemoOptions> o, HttpContext http) =>
        {
            var d = o.Value;
            if (!d.Enabled) return Results.NotFound();
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new DemoCredentialDto(AccessService.NormalizeEmail(d.Email!), d.Password!));
        }).AllowAnonymous();
        return app;
    }

    /// <summary>
    /// Chặn tài khoản demo (403 DEMO_READONLY): tự đổi mật khẩu / bật-tắt MFA (để demo luôn vào được) và – RS-05 – các thao tác ghi mà tài khoản xem
    /// thường được phép (tiếp nhận cảnh báo, chạy phân tích, dựng báo cáo): mật khẩu demo công khai, ai cũng đăng nhập được.
    /// </summary>
    public static RouteHandlerBuilder DenyDemo(this RouteHandlerBuilder b) => b.AddEndpointFilter(async (ctx, next) =>
    {
        var http = ctx.HttpContext;
        if (http.User.Identity?.IsAuthenticated == true
            && await http.RequestServices.GetRequiredService<AccessService>().IsDemoAsync(http.User.AccountId(), http.RequestAborted))
            return ApiProblem.Of(http, 403, "DEMO_READONLY", "Tài khoản demo chỉ dùng để xem – không thay đổi được dữ liệu, mật khẩu hay bảo mật.");
        return await next(ctx);
    });
}

/// <summary>
/// Lệnh tạo / đồng bộ tài khoản demo (chạy lại được):
///   dotnet AitoGSM.Api.dll tai-khoan-demo   (đọc Demo__Email, Demo__Password, Demo__ProjectCode, Demo__DisplayName)
/// Tạo CUSTOMER_VIEWER thuộc khách hàng của dự án giả lập nếu chưa có; đặt lại mật khẩu theo cấu hình, xóa MFA/khóa tạm;
/// bảo đảm có đúng một quyền xem đang hiệu lực cho dự án đó.
/// </summary>
public static class DemoAccountCli
{
    public const string Command = "tai-khoan-demo";

    public static async Task<int> RunAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var d = scope.ServiceProvider.GetRequiredService<IOptions<DemoOptions>>().Value;
        if (!d.Enabled) { Console.Error.WriteLine("Thiếu Demo__Email / Demo__Password / Demo__ProjectCode – không làm gì."); return 2; }
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var svc = scope.ServiceProvider.GetRequiredService<AccessService>();
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Code == d.ProjectCode);
        if (project is null) { Console.Error.WriteLine($"Không có dự án mã «{d.ProjectCode}»."); return 1; }

        var email = AccessService.NormalizeEmail(d.Email!);
        var now = DateTimeOffset.UtcNow;
        var acc = await db.Accounts.SingleOrDefaultAsync(a => a.Email == email);
        if (acc is not null && acc.Role != Roles.CustomerViewer) { Console.Error.WriteLine($"{email} đã là tài khoản quản trị – không dùng làm demo."); return 1; }
        if (acc is null)
        {
            acc = new Account { AccountId = Guid.CreateVersion7(), Email = email, DisplayName = d.DisplayName, Role = Roles.CustomerViewer,
                CustomerId = project.CustomerId, PasswordHash = "", CreatedAt = now };
            db.Accounts.Add(acc);
        }
        acc.DisplayName = d.DisplayName;
        acc.CustomerId = project.CustomerId;
        acc.Status = "active";
        acc.PasswordHash = AccessService.HashPassword(acc, d.Password!);
        acc.FailedLoginCount = 0; acc.LockoutUntil = null;
        acc.MfaSecretProtected = null; acc.MfaPendingSecretProtected = null; acc.MfaEnabledAt = null; acc.MfaRecoveryHashes = [];
        acc.SecurityStamp++;
        await db.SaveChangesAsync();

        var open = await db.ProjectGrants.AnyAsync(g => g.AccountId == acc.AccountId && g.ProjectId == project.ProjectId
            && g.SupersededAt == null && g.EffectiveFrom <= now && (g.EffectiveTo == null || g.EffectiveTo > now));
        if (!open)
        {
            db.ProjectGrants.Add(new ProjectGrant { GrantId = Guid.CreateVersion7(), AccountId = acc.AccountId, ProjectId = project.ProjectId,
                EffectiveFrom = now, RecordedAt = now, GrantedBy = "demo-cli", ChangeReason = "WEB-16 tài khoản demo công khai" });
        }
        svc.Audit("demo-cli", "account.demo_sync", "account", acc.AccountId, project.ProjectId, new { acc.Email, project = project.Code }, "cli");
        await db.SaveChangesAsync();
        Console.WriteLine($"Tài khoản demo {email} → dự án {project.Code} ({project.Name}).");
        return 0;
    }
}
