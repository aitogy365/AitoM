using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.Persistence.Migrations;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.Access;

/// <summary>D1 (R04): không còn dự án nào nằm ở Hồ Hoàn Kiếm (tọa độ mặc định cũ) – chỉ đúng cặp mặc định bị xóa, tọa độ thật giữ nguyên.</summary>
public sealed class DefaultCoordinateCleanupTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task ToaDoMacDinh_VeChuaCoToaDo_ToaDoThatGiuNguyen()
    {
        using var scope = fx.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var a = await db.Projects.SingleAsync(p => p.ProjectId == fx.Seed.Project);
        var b = await db.Projects.SingleAsync(p => p.ProjectId == fx.Seed.OtherProject);
        a.Latitude = 21.0285; a.Longitude = 105.8542;
        b.Latitude = 21.5932; b.Longitude = 105.8431;
        await db.SaveChangesAsync();

        await db.Database.ExecuteSqlRawAsync(DATA_002_BoToaDoMacDinh.Sql);

        db.ChangeTracker.Clear();
        a = await db.Projects.SingleAsync(p => p.ProjectId == fx.Seed.Project);
        b = await db.Projects.SingleAsync(p => p.ProjectId == fx.Seed.OtherProject);
        Assert.Null(a.Latitude); Assert.Null(a.Longitude);
        Assert.Equal(21.5932, b.Latitude); Assert.Equal(105.8431, b.Longitude);
    }
}
