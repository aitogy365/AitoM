using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Domain.Access;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AitoMonitoring.IntegrationTests.Access;

/// <summary>Xác thực hai lớp (REQ-SYS-008) với cấu hình BẮT BUỘC cho AITOGY như môi trường thật. Tài khoản HƯ CẤU.</summary>
public sealed class MfaApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private AitoApiFactory _api = null!;
    public Task InitializeAsync() { _api = new AitoApiFactory(fx.ConnectionString, new Dictionary<string, string> { ["Security:RequireAdminMfa"] = "true" }); return Task.CompletedTask; }
    public async Task DisposeAsync() => await _api.DisposeAsync();

    private HttpClient Client() => _api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
    private static HttpRequestMessage W(HttpMethod m, string url, object? body = null)
    {
        var r = new HttpRequestMessage(m, url) { Content = body is null ? null : JsonContent.Create(body) };
        r.Headers.Add(UserAuth.CsrfHeader, "1");
        return r;
    }
    private static async Task<HttpResponseMessage> Login(HttpClient c, string email, string pwd, string? code = null) =>
        await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(email, pwd, code)));
    private static async Task<string> Code(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString()!;

    private static byte[] FromBase32(string s)
    {
        const string a = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = new List<byte>(); int buffer = 0, bits = 0;
        foreach (var ch in s) { buffer = (buffer << 5) | a.IndexOf(ch); bits += 5; if (bits >= 8) { bytes.Add((byte)(buffer >> (bits - 8))); bits -= 8; } }
        return [.. bytes];
    }

    /// <summary>Đăng ký MFA cho phiên đang mở; trả khóa (để sinh mã) và mã khôi phục.</summary>
    private static async Task<(byte[] Key, string[] Recovery)> Enroll(HttpClient c)
    {
        var setup = await (await c.SendAsync(W(HttpMethod.Post, "/api/v1/me/mfa/setup"))).Content.ReadFromJsonAsync<MfaSetupDto>();
        Assert.StartsWith("otpauth://totp/AitoMonitoring:", setup!.OtpAuthUri);
        var key = FromBase32(setup.SecretBase32);
        Assert.Equal("MFA_CODE_INVALID", await Code(await c.SendAsync(W(HttpMethod.Post, "/api/v1/me/mfa/enable", new MfaCodeRequest("000000")))));
        var en = await c.SendAsync(W(HttpMethod.Post, "/api/v1/me/mfa/enable", new MfaCodeRequest(Totp.Code(key, Totp.Step(DateTimeOffset.UtcNow)))));
        Assert.Equal(HttpStatusCode.OK, en.StatusCode);
        var rec = (await en.Content.ReadFromJsonAsync<MfaRecoveryDto>())!.RecoveryCodes.ToArray();
        Assert.Equal(10, rec.Length);
        return (key, rec);
    }

    [PostgresFact]
    public async Task AitogyBatBuoc_DangKy_DangNhap_ChongPhatLai_MaKhoiPhuc()
    {
        var c = Client();
        Assert.Equal(HttpStatusCode.NoContent, (await Login(c, fx.Seed.Admin.Email, SeedData.Password)).StatusCode);
        var me = await c.GetFromJsonAsync<MeDto>("/api/v1/me");
        Assert.True(me!.MfaEnrollmentRequired);
        var blocked = await c.GetAsync("/api/v1/projects");
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Equal("MFA_ENROLLMENT_REQUIRED", await Code(blocked));

        var (key, rec) = await Enroll(c);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/v1/projects")).StatusCode); // phiên hiện tại đã qua MFA
        Assert.Equal(HttpStatusCode.Forbidden, (await c.SendAsync(W(HttpMethod.Post, "/api/v1/me/mfa/disable", new MfaDisableRequest(SeedData.Password, "000000")))).StatusCode);

        // Đăng nhập lại: thiếu mã → MFA_REQUIRED, không cấp phiên; sai mã → LOGIN_FAILED
        var c2 = Client();
        var r1 = await Login(c2, fx.Seed.Admin.Email, SeedData.Password);
        Assert.Equal((HttpStatusCode.Unauthorized, "MFA_REQUIRED"), (r1.StatusCode, await Code(r1)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await c2.GetAsync("/api/v1/me")).StatusCode);
        Assert.Equal("LOGIN_FAILED", await Code(await Login(c2, fx.Seed.Admin.Email, SeedData.Password, "123456")));
        // Bước dùng lúc bật đã bị đánh dấu → đợi sang bước kế tiếp để có mã mới hợp lệ
        var stepNow = Totp.Step(DateTimeOffset.UtcNow);
        await Task.Delay(TimeSpan.FromSeconds((stepNow + 1) * Totp.StepSeconds - DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 1));
        var fresh = Totp.Code(key, Totp.Step(DateTimeOffset.UtcNow));
        Assert.Equal(HttpStatusCode.NoContent, (await Login(c2, fx.Seed.Admin.Email, SeedData.Password, fresh)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c2.GetAsync("/api/v1/projects")).StatusCode);
        // Phát lại đúng mã đó → bị từ chối
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(Client(), fx.Seed.Admin.Email, SeedData.Password, fresh)).StatusCode);
        // Mã khôi phục: dùng được một lần
        Assert.Equal(HttpStatusCode.NoContent, (await Login(Client(), fx.Seed.Admin.Email, SeedData.Password, rec[0].ToLowerInvariant())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(Client(), fx.Seed.Admin.Email, SeedData.Password, rec[0])).StatusCode);
        Assert.Equal(9, (await c2.GetFromJsonAsync<MeDto>("/api/v1/me"))!.MfaRecoveryCodesLeft);

        // Bật MFA làm mất hiệu lực phiên cũ chưa qua MFA (security stamp)
        var stale = Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(stale, fx.Seed.Admin.Email, SeedData.Password)).StatusCode);

        // AITOGY thứ hai: tạo, đăng ký MFA, rồi đặt lại MFA cho admin 1 (không tự đặt lại)
        var email2 = $"qt-mfa-{Guid.NewGuid():N}"[..20] + "@hu-cau.test";
        var issued = await (await c2.SendAsync(W(HttpMethod.Post, "/api/v1/accounts", new CreateAccountRequest(email2, "QT 2", Roles.AitogyAdmin, null, "vi")))).Content.ReadFromJsonAsync<IssuedPasswordDto>();
        var b = Client();
        Assert.Equal(HttpStatusCode.NoContent, (await Login(b, email2, issued!.TemporaryPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await b.SendAsync(W(HttpMethod.Post, $"/api/v1/accounts/{fx.Seed.Admin.AccountId}/mfa/reset", new ReasonRequest("x")))).StatusCode);
        await Enroll(b);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await b.SendAsync(W(HttpMethod.Post, $"/api/v1/accounts/{issued.AccountId}/mfa/reset", new ReasonRequest("tự đặt")))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await b.SendAsync(W(HttpMethod.Post, $"/api/v1/accounts/{fx.Seed.Admin.AccountId}/mfa/reset", new ReasonRequest("Mất điện thoại")))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c2.GetAsync("/api/v1/me")).StatusCode); // phiên cũ của admin 1 bị hủy
        var c3 = Client();
        Assert.Equal(HttpStatusCode.NoContent, (await Login(c3, fx.Seed.Admin.Email, SeedData.Password)).StatusCode); // không còn MFA…
        Assert.Equal(HttpStatusCode.Forbidden, (await c3.GetAsync("/api/v1/projects")).StatusCode);               // …nên phải đăng ký lại
    }

    [PostgresFact] // Khách hàng: MFA tùy chọn, tự tắt được bằng mật khẩu + mã
    public async Task KhachHang_TuyChon()
    {
        var v = Client();
        Assert.Equal(HttpStatusCode.NoContent, (await Login(v, fx.Seed.Viewer.Email, SeedData.Password)).StatusCode);
        Assert.False((await v.GetFromJsonAsync<MeDto>("/api/v1/me"))!.MfaEnrollmentRequired);
        Assert.Equal(HttpStatusCode.OK, (await v.GetAsync("/api/v1/projects")).StatusCode);
        var (_, rec) = await Enroll(v);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await v.SendAsync(W(HttpMethod.Post, "/api/v1/me/mfa/disable", new MfaDisableRequest("sai", rec[0])))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await v.SendAsync(W(HttpMethod.Post, "/api/v1/me/mfa/disable", new MfaDisableRequest(SeedData.Password, rec[1])))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Login(Client(), fx.Seed.Viewer.Email, SeedData.Password)).StatusCode);
    }

    [PostgresFact] // Chống dò mã MFA: 5 mã sai liên tiếp → khóa tạm, kể cả khi sau đó nhập đúng mật khẩu + mã
    public async Task DoMaMfa_BiKhoaTam()
    {
        var o = Client();
        Assert.Equal(HttpStatusCode.NoContent, (await Login(o, fx.Seed.Outsider.Email, SeedData.Password)).StatusCode);
        var (_, rec) = await Enroll(o);
        for (var i = 0; i < 5; i++)
            Assert.Equal("LOGIN_FAILED", await Code(await Login(Client(), fx.Seed.Outsider.Email, SeedData.Password, "000000")));
        var locked = await Login(Client(), fx.Seed.Outsider.Email, SeedData.Password, rec[0]);
        Assert.Equal((HttpStatusCode.Unauthorized, "LOGIN_FAILED"), (locked.StatusCode, await Code(locked)));
    }
}
