using System.Globalization;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Engineering;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.KyThuat;

/// <summary>
/// GL-SP (sự cố VPS 20/12/2026) – lệnh quản trị trên máy chủ, sửa MỘT LẦN các kết quả kỹ thuật rỗng vì thiếu đầu vào đi kèm (nhiệt độ / khí áp / dây phụ về muộn)
/// cũ hơn khoảng tự chữa của lõi tính (<see cref="EngineeringService.RepairWindow"/>):
///   AITO_LY_DO="..." dotnet AitoGSM.Api.dll tinh-lai-thieu-dau-vao [MÃ DỰ ÁN] [--tu yyyy-MM-dd]
/// Chỉ tính lại thời điểm mà đầu vào nay đã đủ; lần tính RECALC mới, bản cũ giữ nguyên (REQ-ENG-013); có nhật ký kiểm toán.
/// </summary>
public static class RepairInputsCli
{
    public const string Command = "tinh-lai-thieu-dau-vao";
    private const string Actor = "cli-may-chu";

    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        var reason = Environment.GetEnvironmentVariable("AITO_LY_DO");
        if (string.IsNullOrWhiteSpace(reason)) { Console.Error.WriteLine($"Cách dùng: AITO_LY_DO=\"lý do\" {Command} [mã dự án] [--tu yyyy-MM-dd]"); return 2; }
        var i = Array.IndexOf(args, "--tu");
        var from = i > 0 && i + 1 < args.Length && DateTime.TryParseExact(args[i + 1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? new DateTimeOffset(d, TimeSpan.FromHours(7)) : DateTimeOffset.UtcNow.AddDays(-400);
        var code = args.Skip(1).FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal) && a != (i > 0 && i + 1 < args.Length ? args[i + 1] : null));
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        Guid? pid = null;
        if (code is not null)
        {
            var p = await db.Projects.AsNoTracking().FirstOrDefaultAsync(x => x.Code == code);
            if (p is null) { Console.Error.WriteLine($"Không có dự án {code}."); return 1; }
            pid = p.ProjectId;
        }
        var n = await scope.ServiceProvider.GetRequiredService<EngineeringService>().RepairMissingInputsAsync(pid, from, reason.Trim(), Actor, CancellationToken.None);
        scope.ServiceProvider.GetRequiredService<AccessService>().Audit(Actor, "engineering.repair_missing_inputs", "project", pid, pid, new { from, recalculated = n, reason }, "cli");
        await db.SaveChangesAsync();
        Console.WriteLine($"Đã tính lại {n} kết quả kỹ thuật (thiếu đầu vào đi kèm, nay đã đủ){(code is null ? "" : $" – dự án {code}")} từ {from:dd/MM/yyyy}.");
        return 0;
    }
}
