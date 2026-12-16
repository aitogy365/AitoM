using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Access;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.Access;

/// <summary>
/// C1 (R04, phần 1 – màn hình nhật ký) + A1 (R04 mục 3 – mã commit), 16/12/2026.
/// Tiêu chí: quản trị AITOGY truy được ai đã thao tác gì trên dự án; khách hàng không xem được; /health trả mã commit.
/// </summary>
public sealed class AuditLogApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private async Task<HttpClient> LoginAs(Account a)
    {
        var c = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true, AllowAutoRedirect = false });
        c.DefaultRequestHeaders.Add(UserAuth.CsrfHeader, "1");
        var r = await c.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(a.Email, SeedData.Password));
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        return c;
    }

    [PostgresFact]
    public async Task NhatKy_QuanTriTruyDuocTheoDuAn_KhachHangBiChan()
    {
        using (var scope = fx.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            db.AuditEvents.Add(new AuditEvent
            {
                AuditId = Guid.CreateVersion7(), At = DateTimeOffset.UtcNow, Actor = fx.Seed.Admin.AccountId.ToString(), Action = "trash.purge.c1test",
                TargetKind = "measurement", TargetId = Guid.NewGuid(), ProjectId = fx.Seed.Project, CorrelationId = "c1-test",
                Detail = JsonSerializer.SerializeToDocument(new { channels = 5, model = "Z-8AI" }),
            });
            await db.SaveChangesAsync();
        }

        var admin = await LoginAs(fx.Seed.Admin);
        var page = JsonDocument.Parse(await admin.GetStringAsync($"/api/v1/system/audit?projectId={fx.Seed.Project}&action=trash.purge.c1")).RootElement;
        var row = Assert.Single(page.GetProperty("rows").EnumerateArray());
        Assert.Equal(fx.Seed.Admin.AccountId.ToString(), row.GetProperty("actor").GetString());
        Assert.False(string.IsNullOrEmpty(row.GetProperty("actorName").GetString())); // tên người, không chỉ mã
        Assert.Equal(5, row.GetProperty("detail").GetProperty("channels").GetInt32());

        // Lọc dự án khác → không thấy dòng này
        var other = JsonDocument.Parse(await admin.GetStringAsync($"/api/v1/system/audit?projectId={fx.Seed.OtherProject}&action=trash.purge.c1")).RootElement;
        Assert.Equal(0, other.GetProperty("total").GetInt32());
        // «Đến» trước «Từ» → 422
        Assert.Equal((HttpStatusCode)422, (await admin.GetAsync("/api/v1/system/audit?from=2026-12-16T00:00:00Z&to=2026-12-15T00:00:00Z")).StatusCode);

        var viewer = await LoginAs(fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync("/api/v1/system/audit")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync("/api/v1/system/version")).StatusCode);
    }

    [PostgresFact]
    public async Task Health_TraMaCommit()
    {
        var anon = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var h = JsonDocument.Parse(await anon.GetStringAsync("/health")).RootElement;
        Assert.Equal("OK", h.GetProperty("trangThai").GetString());
        Assert.Equal(AuditLogEndpoints.Commit(), h.GetProperty("commit").GetString());
    }
}
