using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Domain.Access;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.IntegrationTests.Access;

/// <summary>
/// G1-4: xác thực người dùng, quyền theo dự án, capability, danh tính máy – ICD-06 §3–6; HN-08; HN-10 (mức API).
/// Tài khoản và dự án HƯ CẤU.
/// </summary>
public sealed class AccessApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private HttpClient NewClient() => fx.Factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"), HandleCookies = true, AllowAutoRedirect = false,
    });

    private static HttpRequestMessage Write(HttpMethod m, string url, object? body = null, bool csrf = true)
    {
        var r = new HttpRequestMessage(m, url);
        if (body is not null) r.Content = JsonContent.Create(body);
        if (csrf) r.Headers.Add(UserAuth.CsrfHeader, "1");
        return r;
    }

    private async Task<HttpClient> LoginAs(Account a)
    {
        var c = NewClient();
        var r = await c.SendAsync(Write(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(a.Email, SeedData.Password)));
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        return c;
    }

    [PostgresFact]
    public async Task DangNhap_SaiMatKhau_401_KhongLoEmail()
    {
        var c = NewClient();
        var r1 = await c.SendAsync(Write(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(fx.Seed.Viewer.Email, "sai")));
        var r2 = await c.SendAsync(Write(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest("khong-ton-tai@x.test", "sai")));
        Assert.Equal(HttpStatusCode.Unauthorized, r1.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, r2.StatusCode);
        Assert.Equal("LOGIN_FAILED", JsonDocument.Parse(await r1.Content.ReadAsStringAsync()).RootElement.GetProperty("code").GetString());
    }

    [PostgresFact] // Cookie đúng thuộc tính bảo mật (ICD-06 §6)
    public async Task Cookie_HttpOnly_Secure_SameSiteStrict()
    {
        var r = await NewClient().SendAsync(Write(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(fx.Seed.Viewer.Email, SeedData.Password)));
        var setCookie = string.Join(";", r.Headers.GetValues("Set-Cookie")).ToLowerInvariant();
        Assert.Contains("httponly", setCookie);
        Assert.Contains("secure", setCookie);
        Assert.Contains("samesite=strict", setCookie);
    }

    [PostgresFact] // CSRF: thao tác ghi thiếu header bị chặn
    public async Task ThaoTacGhiThieuHeaderCsrf_403()
    {
        var r = await NewClient().SendAsync(Write(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(fx.Seed.Viewer.Email, SeedData.Password), csrf: false));
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    [PostgresFact] // ICD06-T02: Viewer chỉ thấy dự án được cấp
    public async Task Viewer_ChiThayDuAnDuocCap()
    {
        var c = await LoginAs(fx.Seed.Viewer);
        var projects = await c.GetFromJsonAsync<List<ProjectDto>>("/api/v1/projects");
        Assert.Equal([fx.Seed.Project], projects!.Select(p => p.ProjectId));
        Assert.Equal([Capabilities.DataDownload, Capabilities.ProjectRead], projects!.Single().Capabilities);
    }

    [PostgresFact] // ICD06-T01, ICD01-T07: biết ID dự án khác vẫn không đọc được – 404 đồng nhất
    public async Task Viewer_DoiIdDuAnKhac_404()
    {
        var c = await LoginAs(fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/projects/{fx.Seed.OtherProject}/points")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/projects/{Guid.NewGuid()}/points")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/api/v1/projects/{fx.Seed.Project}/points")).StatusCode);
    }

    [PostgresFact] // ICD06-T03: Viewer ghi cấu hình bị chặn ở backend
    public async Task Viewer_TaoDiem_403()
    {
        var c = await LoginAs(fx.Seed.Viewer);
        var r = await c.SendAsync(Write(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/points", new CreatePointRequest("V-01", "x", "piezometer", null)));
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    [PostgresFact] // Quyết định HN-08: AITOGY toàn quyền mọi dự án, không cần cấp quyền dự án
    public async Task Aitogy_ThayVaCauHinhMoiDuAn()
    {
        var c = await LoginAs(fx.Seed.Admin);
        var projects = await c.GetFromJsonAsync<List<ProjectDto>>("/api/v1/projects");
        Assert.Contains(fx.Seed.Customer2Project, projects!.Select(p => p.ProjectId));
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/api/v1/projects/{fx.Seed.Customer2Project}/stations")).StatusCode);
    }

    [PostgresFact] // Quyết định HN-08: không cấp quyền dự án cho tài khoản AITOGY (đã toàn quyền, không có quyền hẹp)
    public async Task CapQuyenDuAnChoTaiKhoanAitogy_422()
    {
        var admin = await LoginAs(fx.Seed.Admin);
        var r = await admin.SendAsync(Write(HttpMethod.Post, "/api/v1/project-grants", new GrantRequest(fx.Seed.Admin.AccountId, fx.Seed.Project, "thử")));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
    }

    [PostgresFact] // MIA-19/QA-12: không cấp được dự án của khách hàng khác – kiểm ở API VÀ ở CSDL (trigger)
    public async Task CapQuyenDuAnKhachHangKhac_BiChanHaiLop()
    {
        var admin = await LoginAs(fx.Seed.Admin);
        var r = await admin.SendAsync(Write(HttpMethod.Post, "/api/v1/project-grants", new GrantRequest(fx.Seed.Outsider.AccountId, fx.Seed.Project, "sai khách hàng")));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);

        await using var db = fx.CreateDb();
        db.ProjectGrants.Add(new ProjectGrant
        {
            GrantId = Guid.CreateVersion7(), AccountId = fx.Seed.Outsider.AccountId, ProjectId = fx.Seed.Project,
            EffectiveFrom = DateTimeOffset.UtcNow, RecordedAt = DateTimeOffset.UtcNow, GrantedBy = "kiem-thu", ChangeReason = "vượt API",
        });
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Contains("khong thuoc khach hang", ex.InnerException?.Message ?? "", StringComparison.Ordinal);
    }

    [PostgresFact] // Khách hàng 2 không thấy dự án khách hàng 1
    public async Task KhachHangKhac_KhongThayDuAn()
    {
        var c = await LoginAs(fx.Seed.Outsider);
        Assert.Empty((await c.GetFromJsonAsync<List<ProjectDto>>("/api/v1/projects"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/projects/{fx.Seed.Project}/points")).StatusCode);
    }

    [PostgresFact] // ICD06-T11: token danh tính máy không dùng được cho API người dùng
    public async Task TokenMay_KhongDungDuocApiNguoiDung_401()
    {
        var c = NewClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fx.Seed.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/v1/projects")).StatusCode);
    }

    [PostgresFact] // Quản trị: tạo điểm có audit; audit chỉ ghi thêm
    public async Task QuanTri_TaoDiem_CoAudit_AuditBatBien()
    {
        var c = await LoginAs(fx.Seed.Admin);
        var code = $"PZ-{Guid.NewGuid():N}"[..10];
        var r = await c.SendAsync(Write(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/points", new CreatePointRequest(code, "Điểm hư cấu", "piezometer", null)));
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var dup = await c.SendAsync(Write(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/points", new CreatePointRequest(code, "trùng", "piezometer", null)));
        Assert.Equal(HttpStatusCode.Conflict, dup.StatusCode);

        await using var db = fx.CreateDb();
        var audit = await db.AuditEvents.SingleAsync(a => a.Action == "point.create" && a.Detail!.RootElement.GetProperty("Code").GetString() == code);
        Assert.Equal(fx.Seed.Admin.AccountId.ToString(), audit.Actor);
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM ops.audit_event WHERE audit_id = {0}", audit.AuditId));
        Assert.Contains("chi ghi them", ex.Message, StringComparison.Ordinal);
    }

    [PostgresFact] // ICD06-T05 (mức API): thu hồi quyền giữa phiên có hiệu lực ngay, không cần đăng nhập lại
    public async Task ThuHoiQuyenGiuaPhien_HieuLucNgay()
    {
        var tmp = new Account { AccountId = Guid.CreateVersion7(), Email = $"tam-{Guid.NewGuid():N}@hu-cau.test", DisplayName = "tạm", Role = Roles.CustomerViewer, CustomerId = fx.Seed.Customer, PasswordHash = "", CreatedAt = DateTimeOffset.UtcNow };
        tmp.PasswordHash = AitoMonitoring.Infrastructure.Access.AccessService.HashPassword(tmp, SeedData.Password);
        await using (var db = fx.CreateDb()) { db.Accounts.Add(tmp); await db.SaveChangesAsync(); }

        var admin = await LoginAs(fx.Seed.Admin);
        Assert.Equal(HttpStatusCode.Created, (await admin.SendAsync(Write(HttpMethod.Post, "/api/v1/project-grants",
            new GrantRequest(tmp.AccountId, fx.Seed.Project, "cấp thử")))).StatusCode);

        var user = await LoginAs(tmp);
        Assert.Equal(HttpStatusCode.OK, (await user.GetAsync($"/api/v1/projects/{fx.Seed.Project}/points")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.SendAsync(Write(HttpMethod.Post, "/api/v1/project-grants/revoke",
            new RevokeGrantRequest(tmp.AccountId, fx.Seed.Project, "thu hồi thử")))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await user.GetAsync($"/api/v1/projects/{fx.Seed.Project}/points")).StatusCode);
    }

    [PostgresFact] // REQ-STA-013: cấp danh tính máy → token dùng được cho tiếp nhận; thu hồi → 401
    public async Task CapVaThuHoiDanhTinhMay()
    {
        var admin = await LoginAs(fx.Seed.Admin);
        var r = await admin.SendAsync(Write(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/source-identities", new IssueCredentialRequest("Collector thử")));
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        Assert.Equal("no-store", r.Headers.CacheControl?.ToString());
        var issued = await r.Content.ReadFromJsonAsync<IssuedCredentialDto>();

        await using (var db = fx.CreateDb())
        {
            var stored = await db.SourceIdentities.SingleAsync(s => s.SourceIdentityId == issued!.SourceIdentityId);
            Assert.NotEqual(issued!.Token, stored.SecretHash); // chỉ lưu băm
        }

        var machine = NewClient();
        machine.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", issued!.Token);
        var body = new StringContent("{}", Encoding.UTF8, "application/json");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await machine.PostAsync("/api/v1/ingestion/batches", body)).StatusCode); // xác thực qua, chỉ sai hợp đồng

        Assert.Equal(HttpStatusCode.NoContent, (await admin.SendAsync(Write(HttpMethod.Post, $"/api/v1/source-identities/{issued.SourceIdentityId}/revoke", new RevokeRequest("thử")))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await machine.PostAsync("/api/v1/ingestion/batches", new StringContent("{}", Encoding.UTF8, "application/json"))).StatusCode);
    }

    [PostgresFact]
    public async Task ChuaDangNhap_401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await NewClient().GetAsync("/api/v1/me")).StatusCode);
    }

    [PostgresFact] // Cột Tổng quan của Bản đồ (QĐ 26/11/2026): chỉ tổng hợp dự án tài khoản được xem
    public async Task TongQuan_MoiDuAn_TheoQuyenXem()
    {
        var admin = JsonDocument.Parse(await (await (await LoginAs(fx.Seed.Admin)).GetAsync("/api/v1/overview/summary")).Content.ReadAsStringAsync()).RootElement;
        var viewer = JsonDocument.Parse(await (await (await LoginAs(fx.Seed.Viewer)).GetAsync("/api/v1/overview/summary")).Content.ReadAsStringAsync()).RootElement;
        Assert.True(admin.GetProperty("projects").GetInt32() > viewer.GetProperty("projects").GetInt32());
        Assert.True(viewer.GetProperty("projects").GetInt32() >= 1);
        Assert.Equal(JsonValueKind.Array, viewer.GetProperty("alarmSensors").ValueKind);
        Assert.Equal(HttpStatusCode.Unauthorized, (await NewClient().GetAsync("/api/v1/overview/summary")).StatusCode);
    }
}
