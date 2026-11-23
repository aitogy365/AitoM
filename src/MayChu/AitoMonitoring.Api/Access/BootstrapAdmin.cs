using AitoMonitoring.Domain.Access;
using AitoMonitoring.Infrastructure.Access;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.Access;

/// <summary>
/// Lệnh một lần: tạo tài khoản AITOGY (toàn quyền) đầu tiên.
///   AITO_BOOTSTRAP_PASSWORD=... dotnet AitoMonitoring.Api.dll tao-quan-tri &lt;email&gt; "&lt;tên hiển thị&gt;"
/// Mật khẩu lấy từ biến môi trường (không qua tham số dòng lệnh); chỉ chạy khi CHƯA có tài khoản AITOGY nào.
/// </summary>
public static class BootstrapAdmin
{
    public const string Command = "tao-quan-tri";
    public const int MinPasswordLength = 12;

    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        if (args.Length < 3) { Console.Error.WriteLine($"Cách dùng: {Command} <email> \"<tên hiển thị>\" (mật khẩu trong AITO_BOOTSTRAP_PASSWORD)"); return 2; }
        var password = Environment.GetEnvironmentVariable("AITO_BOOTSTRAP_PASSWORD");
        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
        { Console.Error.WriteLine($"Thiếu AITO_BOOTSTRAP_PASSWORD hoặc ngắn hơn {MinPasswordLength} ký tự."); return 2; }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        if (await db.Accounts.AnyAsync(a => a.Role == Roles.AitogyAdmin))
        { Console.Error.WriteLine("Đã có tài khoản AITOGY – lệnh này chỉ dùng một lần. Không thay đổi gì."); return 1; }

        var acc = new Account
        {
            AccountId = Guid.CreateVersion7(), Email = AccessService.NormalizeEmail(args[1]), DisplayName = args[2],
            Role = Roles.AitogyAdmin, PasswordHash = "", CreatedAt = DateTimeOffset.UtcNow,
        };
        acc.PasswordHash = AccessService.HashPassword(acc, password);
        db.Accounts.Add(acc);
        scope.ServiceProvider.GetRequiredService<AccessService>()
            .Audit("bootstrap-cli", "account.bootstrap_admin", "account", acc.AccountId, null, new { acc.Email }, "cli");
        await db.SaveChangesAsync();
        Console.WriteLine($"Đã tạo tài khoản AITOGY {acc.Email} ({acc.AccountId}).");
        return 0;
    }
}
