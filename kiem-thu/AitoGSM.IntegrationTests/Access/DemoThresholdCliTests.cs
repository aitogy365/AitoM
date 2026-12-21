using AitoGSM.Infrastructure.Alarms;
using AitoGSM.Domain.Alarms;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.Access;

/// <summary>
/// WEB-17 (chủ dự án 21/12/2026): lệnh «nguong-mau» cài ngưỡng mẫu nhiều mức cho dự án GIẢ LẬP. Khoảng giá trị cảm biến giả (không cần ClickHouse).
/// </summary>
public sealed class DemoThresholdCliTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private sealed record DuAn(Guid ProjectId, string Code, List<Guid> Chinh, Guid TanSo, Guid DaCoNguong, Guid KhongSoLieu);

    private async Task<DuAn> TaoDuAn(AitoDbContext db, string code)
    {
        var kh = new Customer { CustomerId = Guid.CreateVersion7(), Code = "KH-" + Guid.NewGuid().ToString("N")[..8], Name = "KH giả lập" };
        var p = new Project { ProjectId = Guid.CreateVersion7(), CustomerId = kh.CustomerId, Code = code, Name = "Giả lập", Timezone = "Asia/Ho_Chi_Minh" };
        var ap = new QuantityDefinition { QuantityId = Guid.CreateVersion7(), Code = "ap_" + Guid.NewGuid().ToString("N")[..8], Dimension = "pressure", CanonicalUnit = "kPa" };
        var hz = new QuantityDefinition { QuantityId = Guid.CreateVersion7(), Code = "hz_" + Guid.NewGuid().ToString("N")[..8], Dimension = "frequency", CanonicalUnit = "Hz" };
        db.AddRange(kh, p, ap, hz);
        Measurement M(string c, Guid q) { var m = new Measurement { MeasurementId = Guid.CreateVersion7(), ProjectId = p.ProjectId, QuantityId = q, Code = c }; db.Add(m); return m; }
        var chinh = Enumerable.Range(1, 60).Select(i => M($"MC{i % 5 + 1}-PZ{i:00}", ap.QuantityId).MeasurementId).ToList();
        var tanSo = M("MC1-PZ01.freq", hz.QuantityId).MeasurementId;
        var daCo = M("MC9-DA-CO-NGUONG", ap.QuantityId).MeasurementId;
        var khong = M("MC9-KHONG-SO-LIEU", ap.QuantityId).MeasurementId;
        await db.SaveChangesAsync();
        var lv = DemoThresholdPlan.Levels(DemoThresholdPlan.Normal, 0, 1)!;
        db.ThresholdRules.Add(new ThresholdRule
        {
            RuleId = Guid.CreateVersion7(), RuleKey = Guid.CreateVersion7(), Revision = 1, ProjectId = p.ProjectId, MeasurementId = daCo, Unit = "kPa",
            Levels = System.Text.Json.JsonSerializer.SerializeToDocument(lv, AlarmService.Json), Status = AlarmRuleStatuses.Active,
            EffectiveFrom = DateTimeOffset.UtcNow.AddDays(-1), CreatedBy = "ky-su", CreatedAt = DateTimeOffset.UtcNow.AddDays(-1),
        });
        await db.SaveChangesAsync();
        return new DuAn(p.ProjectId, code, chinh, tanSo, daCo, khong);
    }

    [PostgresFact]
    public async Task CaiNguongMau_NhieuMuc_KhongGhiDe_ChayLaiKhongDoi_ChiDuAnGiaLap()
    {
        using var scope = fx.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var svc = scope.ServiceProvider.GetRequiredService<AccessService>();
        var da = await TaoDuAn(db, "GIALAP-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant());
        Task<(double, double)?> Khoang(Guid _, DemoThresholdSeeder.Target t) =>
            Task.FromResult<(double, double)?>(t.MeasurementId == da.KhongSoLieu ? null : (100.0, 140.0));

        var r = await DemoThresholdSeeder.ApplyAsync(db, svc, da.Code, Khoang, CancellationToken.None);

        var rules = await db.ThresholdRules.AsNoTracking().Where(x => x.ProjectId == da.ProjectId && x.CreatedBy == DemoThresholdSeeder.Actor).ToListAsync();
        Assert.Equal(r.Created, rules.Count);
        Assert.All(rules, x => { Assert.Equal(AlarmRuleStatuses.Active, x.Status); Assert.Equal(DemoThresholdSeeder.Source, x.SourceDocument); Assert.Equal("kPa", x.Unit); });
        Assert.DoesNotContain(rules, x => x.MeasurementId == da.TanSo || x.MeasurementId == da.DaCoNguong || x.MeasurementId == da.KhongSoLieu);
        foreach (var m in new[] { DemoThresholdPlan.Red, DemoThresholdPlan.Orange, DemoThresholdPlan.Yellow, DemoThresholdPlan.Normal })
            Assert.True(r.ByCategory.GetValueOrDefault(m) > 0, $"thiếu mức {m}");
        var coState = await db.AlarmStates.AsNoTracking().Where(s => s.ProjectId == da.ProjectId).Select(s => s.MeasurementId).ToListAsync();
        Assert.All(rules, x => Assert.Contains(x.MeasurementId, coState));
        Assert.Equal(1, await db.ThresholdRules.CountAsync(x => x.MeasurementId == da.DaCoNguong)); // ngưỡng có sẵn giữ nguyên

        var lan2 = await DemoThresholdSeeder.ApplyAsync(db, svc, da.Code, Khoang, CancellationToken.None);
        Assert.Equal(0, lan2.Created);

        await Assert.ThrowsAsync<InvalidOperationException>(() => DemoThresholdSeeder.ApplyAsync(db, svc, "DA-01", Khoang, CancellationToken.None));
        Assert.Equal(0, await db.ThresholdRules.CountAsync(x => x.ProjectId == fx.Seed.Project && x.CreatedBy == DemoThresholdSeeder.Actor));
    }
}
