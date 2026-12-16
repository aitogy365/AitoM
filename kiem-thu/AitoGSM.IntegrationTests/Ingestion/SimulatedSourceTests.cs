using AitoGSM.Domain.Ingestion;
using AitoGSM.Infrastructure.Ingestion;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.Ingestion;

/// <summary>AR1 (R04, 16/12/2026): nguồn gắn cờ SIMULATED gửi số liệu vào môi trường chính thức thì bị từ chối; môi trường kiểm thử vẫn nhận.</summary>
public sealed class SimulatedSourceTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task NguonGiaLap_ChinhThucTuChoi_KiemThuVanNhan()
    {
        using var scope = fx.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var token = $"tok-gia-lap-{Guid.NewGuid():N}";
        var sim = new SourceIdentity { SourceIdentityId = Guid.CreateVersion7(), ProjectId = fx.Seed.Project, DisplayName = "GIA-LAP-DEMO", SecretHash = IngestionService.HashToken(token), Simulated = true };
        db.SourceIdentities.Add(sim);
        await db.SaveChangesAsync();

        var prod = new IngestionService(db, TimeProvider.System, IngestionPolicy.Default with { RejectSimulated = true });
        Assert.Null(await prod.AuthenticateAsync(token, CancellationToken.None));

        var test = new IngestionService(db, TimeProvider.System, IngestionPolicy.Default);
        Assert.Equal(sim.SourceIdentityId, (await test.AuthenticateAsync(token, CancellationToken.None))!.SourceIdentityId);

        // nguồn thật vẫn được nhận ở môi trường chính thức
        Assert.Equal(fx.Seed.Identity, (await prod.AuthenticateAsync(fx.Seed.Token, CancellationToken.None))!.SourceIdentityId);
    }
}
