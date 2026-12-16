using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AitoGSM.Infrastructure.Maintenance;

/// <summary>
/// F4 (R04, 16/12/2026): thiết bị truyền tin (gateway, máy thu thập) mất liên lạc quá N chu kỳ đo của dự án → tự tạo MỘT việc bảo trì
/// «Xác minh lỗi» cho đợt mất liên lạc đó. Khóa chống trùng theo (thiết bị, lần cuối liên lạc): chạy lại không tạo trùng; thiết bị
/// liên lạc lại rồi mất lần nữa → việc mới. Thiết bị chưa từng kết nối không tính (chưa lắp đặt xong ≠ mất liên lạc).
/// </summary>
public static class OfflineMaintenance
{
    public const string SourceKind = "AUTO_OFFLINE";
    public const int DefaultCycles = 12;

    public static async Task<int> RunAsync(AitoDbContext db, DateTimeOffset now, int cycles, CancellationToken ct)
    {
        cycles = Math.Max(3, cycles);
        var projects = await db.Projects.AsNoTracking().Select(p => new { p.ProjectId, p.MeasureIntervalSeconds }).ToDictionaryAsync(p => p.ProjectId, p => p.MeasureIntervalSeconds, ct);
        TimeSpan Limit(Guid pid) => TimeSpan.FromSeconds(cycles * Math.Max(60, projects.GetValueOrDefault(pid) ?? 300));

        var lost = new List<(Guid ProjectId, Guid DeviceId, string Label, DateTimeOffset LastSeen)>();
        foreach (var g in await db.Gateways.AsNoTracking().Where(g => g.Status == "active" && g.LastSeenAt != null).ToListAsync(ct))
            if (now - g.LastSeenAt!.Value > Limit(g.ProjectId)) lost.Add((g.ProjectId, g.GatewayId, $"Gateway {g.Code} ({g.Model})", g.LastSeenAt.Value));
        var machines = await (from l in db.EdgeMachineIdentities.AsNoTracking()
                              join m in db.EdgeMachines.AsNoTracking() on l.MachineId equals m.MachineId
                              join s in db.SourceIdentities.AsNoTracking() on l.SourceIdentityId equals s.SourceIdentityId
                              select new { s.ProjectId, m.MachineId, m.Hostname, m.LastSeenAt }).ToListAsync(ct);
        foreach (var m in machines.DistinctBy(x => (x.ProjectId, x.MachineId)))
            if (now - m.LastSeenAt > Limit(m.ProjectId)) lost.Add((m.ProjectId, m.MachineId, $"Máy thu thập {m.Hostname}", m.LastSeenAt));

        var created = 0;
        foreach (var x in lost)
        {
            var key = $"{SourceKind}:{x.DeviceId}:{x.LastSeen.UtcDateTime:O}";
            if (await db.WorkOrders.IgnoreQueryFilters().AnyAsync(w => w.ProjectId == x.ProjectId && w.IdempotencyKey == key, ct)) continue;
            var n = await db.WorkOrders.IgnoreQueryFilters().CountAsync(w => w.ProjectId == x.ProjectId, ct) + 1;
            var hours = (now - x.LastSeen).TotalHours;
            db.WorkOrders.Add(new WorkOrder
            {
                WorkOrderId = Guid.CreateVersion7(), ProjectId = x.ProjectId, Code = $"BT-{now:yyyy}-{n:0000}", TargetKind = "OTHER", TargetLabel = x.Label,
                SourceKind = SourceKind, SourceId = x.DeviceId, IdempotencyKey = key, Category = "XAC_MINH_LOI", Priority = "CAO",
                Reason = $"Tự tạo: {x.Label} mất liên lạc từ {x.LastSeen.ToOffset(TimeSpan.FromHours(7)):HH:mm dd/MM/yyyy} (UTC+7) – {hours:0.#} giờ, quá {cycles} chu kỳ đo. Kiểm tra nguồn, đường truyền 4G/LAN.",
                DueAt = now.AddHours(24), Status = WorkOrderStatuses.Todo, CreatedBy = "he-thong", CreatedAt = now, UpdatedAt = now,
            });
            await db.SaveChangesAsync(ct);
            created++;
        }
        return created;
    }
}

/// <summary>F4: chạy kiểm tra mất liên lạc mỗi 5 phút (tắt bằng Maintenance:AutoOfflineTask=false; số chu kỳ Maintenance:OfflineCycles, mặc định 12).</summary>
public sealed class OfflineMaintenanceWorker(IServiceScopeFactory scopes, IConfiguration cfg, TimeProvider clock, ILogger<OfflineMaintenanceWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var cycles = cfg.GetValue("Maintenance:OfflineCycles", OfflineMaintenance.DefaultCycles);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var n = await OfflineMaintenance.RunAsync(scope.ServiceProvider.GetRequiredService<AitoDbContext>(), clock.GetUtcNow(), cycles, ct);
                if (n > 0) log.LogInformation("Bảo trì: tự tạo {N} việc xác minh lỗi do thiết bị mất liên lạc", n);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "Bảo trì: không kiểm tra được thiết bị mất liên lạc"); }
            await Task.Delay(TimeSpan.FromMinutes(5), clock, ct);
        }
    }
}
