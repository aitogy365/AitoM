using AitoMonitoring.Domain.Access;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.Infrastructure.Setup;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.ThietLap;

/// <summary>
/// Lệnh quản trị trên máy chủ (30/11/2026 – chủ dự án QĐ Q7 xóa dự án mẫu "đập 100 VW"):
///   AITO_LY_DO="..." dotnet AitoMonitoring.Api.dll xoa-du-an &lt;MÃ DỰ ÁN&gt;
/// Đi ĐÚNG luồng Thùng rác: đưa vào Thùng rác rồi xóa vĩnh viễn – TỰ SAO LƯU (PostgreSQL + ClickHouse) vào thư mục sao lưu trước khi xóa; không sao lưu được → không xóa.
/// </summary>
public static class PurgeProjectCli
{
    public const string Command = "xoa-du-an";

    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        var reason = Environment.GetEnvironmentVariable("AITO_LY_DO");
        if (args.Length < 2 || string.IsNullOrWhiteSpace(reason)) { Console.Error.WriteLine($"Cách dùng: AITO_LY_DO=\"lý do\" {Command} <mã dự án>"); return 2; }
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        db.Database.SetCommandTimeout(TimeSpan.FromHours(1)); // dự án lớn (hàng triệu dòng sổ mẫu) – chạy với ClickHouse__TimeoutSeconds lớn
        var p = await db.Projects.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Code == args[1]);
        if (p is null) { Console.WriteLine($"Không có dự án {args[1]} – không làm gì."); return 0; }
        var admin = await db.Accounts.AsNoTracking().Where(a => a.Role == Roles.AitogyAdmin).OrderBy(a => a.AccountId).Select(a => a.AccountId).FirstAsync();
        var trash = scope.ServiceProvider.GetRequiredService<TrashService>();
        var item = await db.TrashItems.AsNoTracking().FirstOrDefaultAsync(t => t.ObjectId == p.ProjectId && t.PurgedAt == null)
            ?? await trash.TrashAsync("PROJECT", p.ProjectId, admin, CancellationToken.None);
        var file = await trash.PurgeAsync(item.TrashId, "cli-may-chu", CancellationToken.None);
        Console.WriteLine($"Đã xóa vĩnh viễn dự án {p.Code} – {p.Name} ({p.ProjectId}); sao lưu: {file}. Lý do: {reason}");
        return 0;
    }
}
