using AitoGSM.Infrastructure.Maintenance;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.Access;

/// <summary>
/// F4 (R04, 16/12/2026): mô phỏng gateway mất liên lạc quá N chu kỳ → tự tạo một việc bảo trì «Xác minh lỗi»;
/// chạy lại không tạo trùng; gateway đang trực tuyến hoặc chưa từng kết nối thì không tạo.
/// </summary>
public sealed class OfflineMaintenanceTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task MatLienLacLau_TaoMotViecXacMinhLoi_KhongTrung()
    {
        using var scope = fx.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var now = DateTimeOffset.UtcNow;
        var project = await db.Projects.SingleAsync(p => p.ProjectId == fx.Seed.Project);
        project.MeasureIntervalSeconds = 300; // chu kỳ 5 phút → 12 chu kỳ = 1 giờ
        Gateway G(string code, DateTimeOffset? seen)
        {
            var sid = new SourceIdentity { SourceIdentityId = Guid.CreateVersion7(), ProjectId = project.ProjectId, DisplayName = code, SecretHash = $"f4-{Guid.NewGuid():N}" }; // băm phải duy nhất (ix_source_identity_secret_hash)
            db.SourceIdentities.Add(sid);
            return new()
            {
                GatewayId = Guid.CreateVersion7(), ProjectId = project.ProjectId, Code = code, Name = code, Model = "USR-M100", StationCode = "ST-F4", Status = "active",
                SourceIdentityId = sid.SourceIdentityId, Config = System.Text.Json.JsonDocument.Parse("{}"), LastSeenAt = seen, CreatedAt = now.AddDays(-10), CreatedBy = "test",
            };
        }
        var lost = G("F4-LOST", now.AddHours(-3));
        db.Gateways.AddRange(lost, G("F4-OK", now.AddMinutes(-2)), G("F4-NEVER", null));
        await db.SaveChangesAsync();

        var created = await OfflineMaintenance.RunAsync(db, now, cycles: 12, CancellationToken.None);
        Assert.Equal(1, created);
        var wo = await db.WorkOrders.SingleAsync(w => w.ProjectId == project.ProjectId && w.SourceKind == OfflineMaintenance.SourceKind);
        Assert.Equal("XAC_MINH_LOI", wo.Category);
        Assert.Equal(lost.GatewayId, wo.SourceId);
        Assert.Contains("F4-LOST", wo.TargetLabel);
        Assert.Equal(WorkOrderStatuses.Todo, wo.Status);

        Assert.Equal(0, await OfflineMaintenance.RunAsync(db, now.AddMinutes(10), cycles: 12, CancellationToken.None)); // không trùng
    }
}
