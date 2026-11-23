using System.Net;
using System.Net.Http.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Domain.Access;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AitoMonitoring.IntegrationTests.Access;

/// <summary>
/// Menu 04 (REQ-ORG) và Menu 17 › Tài khoản &amp; Quyền (REQ-SYS-005/006/007/009/010). Dữ liệu HƯ CẤU.
/// </summary>
public sealed class OrgApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private HttpClient NewClient() => fx.Factory.CreateClient(new WebApplicationFactoryClientOptions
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

    private async Task<HttpClient> Login(string email, string password, HttpStatusCode expect = HttpStatusCode.NoContent)
    {
        var c = NewClient();
        var r = await c.SendAsync(Write(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(email, password)));
        Assert.Equal(expect, r.StatusCode);
        return c;
    }

    private Task<HttpClient> Admin() => Login(fx.Seed.Admin.Email, SeedData.Password);
    private static string U() => Guid.NewGuid().ToString("N")[..8];

    [PostgresFact] // REQ-SYS-010: Viewer gọi trực tiếp API quản trị vẫn bị từ chối
    public async Task Viewer_KhongGoiDuocApiQuanTri_403()
    {
        var c = await Login(fx.Seed.Viewer.Email, SeedData.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/accounts")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.SendAsync(Write(HttpMethod.Post, "/api/v1/customers", new CreateCustomerRequest("KH-" + U(), "x")))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.SendAsync(Write(HttpMethod.Post, "/api/v1/projects",
            new CreateProjectRequest(fx.Seed.Customer, "DA-" + U(), "x", "Asia/Ho_Chi_Minh")))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.SendAsync(Write(HttpMethod.Post, "/api/v1/accounts",
            new CreateAccountRequest($"{U()}@hu-cau.test", "x", Roles.AitogyAdmin, null, "vi")))).StatusCode);
    }

    [PostgresFact]
    public async Task ChuaDangNhap_401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await NewClient().GetAsync("/api/v1/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await NewClient().GetAsync("/api/v1/accounts")).StatusCode);
    }

    [PostgresFact] // REQ-ORG: tạo khách hàng, dự án; trùng mã 409; múi giờ phải hợp lệ
    public async Task Admin_TaoKhachHangVaDuAn()
    {
        var c = await Admin();
        var code = "KH-" + U();
        var r = await c.SendAsync(Write(HttpMethod.Post, "/api/v1/customers", new CreateCustomerRequest(code, "Khách hàng thử")));
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var kh = (await r.Content.ReadFromJsonAsync<CustomerDto>())!;
        Assert.Equal(HttpStatusCode.Conflict, (await c.SendAsync(Write(HttpMethod.Post, "/api/v1/customers", new CreateCustomerRequest(code, "trùng")))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await c.SendAsync(Write(HttpMethod.Post, "/api/v1/customers", new CreateCustomerRequest(" ", "x")))).StatusCode);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await c.SendAsync(Write(HttpMethod.Post, "/api/v1/projects",
            new CreateProjectRequest(kh.CustomerId, "DA-1", "Dự án", "GMT+7")))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await c.SendAsync(Write(HttpMethod.Post, "/api/v1/projects",
            new CreateProjectRequest(Guid.NewGuid(), "DA-1", "Dự án", "Asia/Ho_Chi_Minh")))).StatusCode);
        var rp = await c.SendAsync(Write(HttpMethod.Post, "/api/v1/projects", new CreateProjectRequest(kh.CustomerId, "DA-1", "Dự án thử", "Asia/Ho_Chi_Minh")));
        Assert.Equal(HttpStatusCode.Created, rp.StatusCode);
        var da = (await rp.Content.ReadFromJsonAsync<ProjectDto>())!;
        Assert.Equal(HttpStatusCode.Conflict, (await c.SendAsync(Write(HttpMethod.Post, "/api/v1/projects",
            new CreateProjectRequest(kh.CustomerId, "DA-1", "trùng", "Asia/Ho_Chi_Minh")))).StatusCode);

        Assert.Contains(da.ProjectId, (await c.GetFromJsonAsync<List<ProjectDto>>("/api/v1/projects"))!.Select(p => p.ProjectId));
        Assert.Equal(1, (await c.GetFromJsonAsync<List<CustomerDto>>("/api/v1/customers"))!.Single(x => x.CustomerId == kh.CustomerId).ProjectCount);
    }

    [PostgresFact] // REQ-SYS-006/007: tạo tài khoản khách hàng, mật khẩu tạm một lần, cấp quyền, đổi mật khẩu
    public async Task TaiKhoanKhachHang_VongDoiDayDu()
    {
        var admin = await Admin();
        var email = $"khach-{U()}@hu-cau.test";
        // Sai quy tắc HN-08
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.SendAsync(Write(HttpMethod.Post, "/api/v1/accounts",
            new CreateAccountRequest(email, "Khách", Roles.CustomerViewer, null, "vi")))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.SendAsync(Write(HttpMethod.Post, "/api/v1/accounts",
            new CreateAccountRequest(email, "Khách", "PROJECT_EDITOR", fx.Seed.Customer, "vi")))).StatusCode);

        var r = await admin.SendAsync(Write(HttpMethod.Post, "/api/v1/accounts", new CreateAccountRequest(email.ToUpperInvariant(), "Khách thử", Roles.CustomerViewer, fx.Seed.Customer, "en")));
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        Assert.Equal("no-store", r.Headers.CacheControl?.ToString());
        var issued = (await r.Content.ReadFromJsonAsync<IssuedPasswordDto>())!;
        Assert.Equal(email, issued.Email);
        Assert.Equal(16, issued.TemporaryPassword.Length);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.SendAsync(Write(HttpMethod.Post, "/api/v1/accounts",
            new CreateAccountRequest(email, "trùng", Roles.CustomerViewer, fx.Seed.Customer, "vi")))).StatusCode);

        // Danh sách không bao giờ chứa mật khẩu/băm
        var raw = await admin.GetStringAsync("/api/v1/accounts");
        Assert.DoesNotContain("password", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(issued.TemporaryPassword, raw);

        var viewer = await Login(email, issued.TemporaryPassword);
        Assert.Empty((await viewer.GetFromJsonAsync<List<ProjectDto>>("/api/v1/projects"))!);

        Assert.Equal(HttpStatusCode.Created, (await admin.SendAsync(Write(HttpMethod.Post, "/api/v1/project-grants",
            new GrantRequest(issued.AccountId, fx.Seed.Project, "Thử cấp quyền")))).StatusCode);
        Assert.Equal([fx.Seed.Project], (await viewer.GetFromJsonAsync<List<ProjectDto>>("/api/v1/projects"))!.Select(p => p.ProjectId));
        var acc = (await admin.GetFromJsonAsync<List<AccountDto>>("/api/v1/accounts"))!.Single(a => a.AccountId == issued.AccountId);
        Assert.Equal([fx.Seed.Project], acc.Grants.Select(g => g.ProjectId));
        Assert.Equal("en", acc.PreferredLanguage);

        // Đổi mật khẩu: sai mật khẩu cũ / quá ngắn bị chặn; thành công thì phiên hiện tại vẫn dùng được
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await viewer.SendAsync(Write(HttpMethod.Post, "/api/v1/me/password",
            new ChangePasswordRequest("sai-mat-khau-cu", "MatKhauMoi-Dai-12")))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await viewer.SendAsync(Write(HttpMethod.Post, "/api/v1/me/password",
            new ChangePasswordRequest(issued.TemporaryPassword, "ngan")))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await viewer.SendAsync(Write(HttpMethod.Post, "/api/v1/me/password",
            new ChangePasswordRequest(issued.TemporaryPassword, "MatKhauMoi-Dai-12")))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/v1/me")).StatusCode);
        await Login(email, issued.TemporaryPassword, HttpStatusCode.Unauthorized);
        await Login(email, "MatKhauMoi-Dai-12");

        Assert.Equal(HttpStatusCode.NoContent, (await viewer.SendAsync(Write(HttpMethod.Put, "/api/v1/me/language", new LanguageRequest("vi")))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await viewer.SendAsync(Write(HttpMethod.Put, "/api/v1/me/language", new LanguageRequest("fr")))).StatusCode);
    }

    [PostgresFact] // REQ-SYS-009: khóa tài khoản / đặt lại mật khẩu vô hiệu phiên đang mở
    public async Task KhoaVaDatLaiMatKhau_VoHieuPhien()
    {
        var admin = await Admin();
        var email = $"khoa-{U()}@hu-cau.test";
        var issued = (await (await admin.SendAsync(Write(HttpMethod.Post, "/api/v1/accounts",
            new CreateAccountRequest(email, "Khóa thử", Roles.CustomerViewer, fx.Seed.Customer, "vi")))).Content.ReadFromJsonAsync<IssuedPasswordDto>())!;
        var viewer = await Login(email, issued.TemporaryPassword);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.SendAsync(Write(HttpMethod.Post, $"/api/v1/accounts/{issued.AccountId}/disable", new ReasonRequest(" ")))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.SendAsync(Write(HttpMethod.Post, $"/api/v1/accounts/{issued.AccountId}/disable", new ReasonRequest("Hết hợp đồng")))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await viewer.GetAsync("/api/v1/me")).StatusCode);
        await Login(email, issued.TemporaryPassword, HttpStatusCode.Unauthorized);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.SendAsync(Write(HttpMethod.Post, $"/api/v1/accounts/{issued.AccountId}/enable", new ReasonRequest("Gia hạn")))).StatusCode);
        var viewer2 = await Login(email, issued.TemporaryPassword);
        var reset = (await (await admin.SendAsync(Write(HttpMethod.Post, $"/api/v1/accounts/{issued.AccountId}/reset-password"))).Content.ReadFromJsonAsync<IssuedPasswordDto>())!;
        Assert.NotEqual(issued.TemporaryPassword, reset.TemporaryPassword);
        Assert.Equal(HttpStatusCode.Unauthorized, (await viewer2.GetAsync("/api/v1/me")).StatusCode);
        await Login(email, reset.TemporaryPassword);
    }

    [PostgresFact]
    public async Task Admin_KhongTuKhoaChinhMinh()
    {
        var admin = await Admin();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.SendAsync(Write(HttpMethod.Post, $"/api/v1/accounts/{fx.Seed.Admin.AccountId}/disable", new ReasonRequest("thử")))).StatusCode);
    }
}
