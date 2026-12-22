using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Access;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.Access;

/// <summary>
/// WEB-16 (yêu cầu 21/12/2026 «Tạo sẵn và lưu 1 tài khoản demo với số liệu giả lập để mọi khách hàng đều có thể vào xem»;
/// chủ dự án chốt: công khai email + mật khẩu). Tài khoản demo = CUSTOMER_VIEWER chỉ xem dự án cấu hình; máy chủ chặn đổi mật khẩu / MFA
/// và KHÔNG khóa tài khoản khi nhập sai (mật khẩu đã công khai – khóa chỉ giúp người lạ phá demo).
/// </summary>
public sealed class DemoAccountApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private const string DemoEmail = "demo@aitogsm.test", DemoPassword = "Demo-AitoGSM-2026";

    private AitoApiFactory DemoFactory(string? password = DemoPassword) => new(fx.ConnectionString, new Dictionary<string, string>
    {
        ["Demo:Email"] = DemoEmail, ["Demo:Password"] = password ?? DemoPassword, ["Demo:ProjectCode"] = "DA-01", ["Demo:DisplayName"] = "Khách tham quan (demo)",
    });

    private static HttpClient Client(AitoApiFactory f) => f.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"), HandleCookies = true, AllowAutoRedirect = false,
    });

    private static HttpRequestMessage Write(HttpMethod m, string url, object? body = null)
    {
        var r = new HttpRequestMessage(m, url);
        if (body is not null) r.Content = JsonContent.Create(body);
        r.Headers.Add(UserAuth.CsrfHeader, "1");
        return r;
    }

    private static Task<HttpResponseMessage> Login(HttpClient c, string password) =>
        c.SendAsync(Write(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(DemoEmail, password)));

    private static async Task<AitoApiFactory> WithDemo(AitoApiFactory f)
    {
        Assert.Equal(0, await DemoAccountCli.RunAsync(f.Services));
        return f;
    }

    [PostgresFact]
    public async Task ChuaCauHinh_ApiDemo404()
    {
        var r = await Client(fx.Factory).GetAsync("/api/v1/auth/demo");
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [PostgresFact]
    public async Task DaCauHinh_ApiDemoTraEmailMatKhauCongKhai_KhongCanDangNhap()
    {
        await using var f = DemoFactory();
        var r = await Client(f).GetAsync("/api/v1/auth/demo");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var j = JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(DemoEmail, j.GetProperty("email").GetString());
        Assert.Equal(DemoPassword, j.GetProperty("password").GetString());
    }

    [PostgresFact]
    public async Task LenhTaoDemo_TaoTaiKhoanXem_CapDungDuAn_ChayLaiKhongNhanBan_DoiMatKhauTheoCauHinh()
    {
        await using (var f = await WithDemo(DemoFactory()))
        {
            await WithDemo(f); // chạy lại: không tạo trùng
            using var scope = f.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            var acc = await db.Accounts.SingleAsync(a => a.Email == DemoEmail);
            Assert.Equal(Roles.CustomerViewer, acc.Role);
            Assert.Equal(fx.Seed.Customer, acc.CustomerId);
            var grants = await db.ProjectGrants.Where(g => g.AccountId == acc.AccountId && g.EffectiveTo == null).ToListAsync();
            Assert.Equal([fx.Seed.Project], grants.Select(g => g.ProjectId));
        }
        await using var f2 = await WithDemo(DemoFactory("Mat-Khau-Demo-Moi-2027"));
        Assert.Equal(HttpStatusCode.NoContent, (await Login(Client(f2), "Mat-Khau-Demo-Moi-2027")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(Client(f2), DemoPassword)).StatusCode);
    }

    [PostgresFact]
    public async Task Demo_NhapSaiNhieuLan_KhongBiKhoa()
    {
        await using var f = await WithDemo(DemoFactory());
        var c = Client(f);
        for (var i = 0; i < AccessService.MaxFailedLogins + 2; i++) Assert.Equal(HttpStatusCode.Unauthorized, (await Login(c, "sai-" + i)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Login(c, DemoPassword)).StatusCode);
    }

    [PostgresFact]
    public async Task Demo_ChiXemDuAnGiaLap_KhongDoiMatKhau_KhongBatMfa()
    {
        await using var f = await WithDemo(DemoFactory());
        var c = Client(f);
        Assert.Equal(HttpStatusCode.NoContent, (await Login(c, DemoPassword)).StatusCode);
        var projects = await c.GetFromJsonAsync<List<ProjectDto>>("/api/v1/projects");
        Assert.Equal([fx.Seed.Project], projects!.Select(p => p.ProjectId));

        foreach (var (url, body) in new (string, object?)[]
        {
            ("/api/v1/me/password", new { currentPassword = DemoPassword, newPassword = "Mat-Khau-Pha-Demo-123" }),
            ("/api/v1/me/mfa/setup", null), ("/api/v1/me/mfa/enable", new { code = "123456" }),
            ("/api/v1/me/mfa/recovery-codes", new { code = "123456" }), ("/api/v1/me/mfa/disable", new { password = DemoPassword, code = "123456" }),
        })
        {
            var r = await c.SendAsync(Write(HttpMethod.Post, url, body));
            Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
            Assert.Equal("DEMO_READONLY", JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.GetProperty("code").GetString());
        }
        Assert.Equal(HttpStatusCode.NoContent, (await Login(Client(f), DemoPassword)).StatusCode); // mật khẩu vẫn nguyên
    }

    /// <summary>
    /// RS-05: mật khẩu demo công khai (GET /api/v1/auth/demo) → ai cũng đăng nhập được. Các thao tác GHI mà tài khoản xem vẫn làm được
    /// (tiếp nhận cảnh báo – dừng nhắc lặp; chạy phân tích 400 ngày – phình CSDL/tốn CPU; dựng báo cáo nháp / báo cáo Dam Safe không giới hạn)
    /// phải bị chặn với tài khoản demo.
    /// </summary>
    [PostgresFact]
    public async Task Demo_KhongGhiDuoc_TiepNhanCanhBao_PhanTich_BaoCao()
    {
        await using var f = await WithDemo(DemoFactory());
        var c = Client(f);
        Assert.Equal(HttpStatusCode.NoContent, (await Login(c, DemoPassword)).StatusCode);
        var p = fx.Seed.Project;
        foreach (var (url, body) in new (string, object?)[]
        {
            ($"/api/v1/alarms/{Guid.NewGuid()}/ack", null),
            ($"/api/v1/projects/{p}/analytics/runs", new { measurementId = fx.Seed.Measurement, from = DateTimeOffset.UtcNow.AddDays(-400), to = DateTimeOffset.UtcNow }),
            ($"/api/v1/analytics/runs/{Guid.NewGuid()}/conclusion", new { classification = "SENSOR_FAULT" }),
            ($"/api/v1/projects/{p}/reports/drafts", new { }),
            ($"/api/v1/projects/{p}/damsafe/reports", new { }),
        })
        {
            var r = await c.SendAsync(Write(HttpMethod.Post, url, body));
            Assert.True(r.StatusCode == HttpStatusCode.Forbidden, $"{url}: {(int)r.StatusCode} {await r.Content.ReadAsStringAsync()}");
            Assert.Equal("DEMO_READONLY", JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.GetProperty("code").GetString());
        }
    }

    [PostgresFact]
    public async Task TaiKhoanThuong_VanBiKhoaKhiSaiNhieuLan()
    {
        await using var f = await WithDemo(DemoFactory());
        var c = Client(f);
        Account acc;
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            acc = new Account { AccountId = Guid.CreateVersion7(), Email = $"thuong-{Guid.NewGuid():N}@x.test", DisplayName = "Thường", Role = Roles.CustomerViewer, CustomerId = fx.Seed.Customer, PasswordHash = "", CreatedAt = DateTimeOffset.UtcNow };
            acc.PasswordHash = AccessService.HashPassword(acc, SeedData.Password);
            db.Accounts.Add(acc);
            await db.SaveChangesAsync();
        }
        for (var i = 0; i < AccessService.MaxFailedLogins; i++) await c.SendAsync(Write(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(acc.Email, "sai")));
        var r = await c.SendAsync(Write(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(acc.Email, SeedData.Password)));
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }
}
