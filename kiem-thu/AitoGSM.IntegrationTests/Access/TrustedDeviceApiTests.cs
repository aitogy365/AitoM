using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Domain.Access;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AitoMonitoring.IntegrationTests.Access;

/// <summary>
/// Máy tính tin cậy (chủ dự án quyết 24/11/2026): sau khi qua mật khẩu + mã MFA và chọn "tin cậy", trình duyệt đó chỉ cần mật khẩu.
/// Không bỏ qua mật khẩu; mã không dùng được cho máy khác khi bị sửa; bỏ tin cậy / đổi mật khẩu → hỏi lại mã. Tài khoản HƯ CẤU.
/// Cookie quản lý thủ công để kiểm đúng cookie gửi đi.
/// </summary>
public sealed class TrustedDeviceApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private AitoApiFactory _api = null!;
    public Task InitializeAsync() { _api = new AitoApiFactory(fx.ConnectionString, new Dictionary<string, string> { ["Security:RequireAdminMfa"] = "true" }); return Task.CompletedTask; }
    public async Task DisposeAsync() => await _api.DisposeAsync();

    private HttpClient Raw() => _api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });

    private static HttpRequestMessage W(HttpMethod m, string url, object? body, params string?[] cookies)
    {
        var r = new HttpRequestMessage(m, url) { Content = body is null ? null : JsonContent.Create(body) };
        r.Headers.Add(UserAuth.CsrfHeader, "1");
        var c = string.Join("; ", cookies.Where(x => x is not null));
        if (c.Length > 0) r.Headers.Add("Cookie", c);
        return r;
    }

    /// <summary>Lấy "tên=giá trị" của cookie trong Set-Cookie (null nếu không có / bị xóa).</summary>
    private static string? SetCookie(HttpResponseMessage r, string name) =>
        r.Headers.TryGetValues("Set-Cookie", out var v)
            ? v.Select(x => x.Split(';')[0]).FirstOrDefault(x => x.StartsWith(name + "=", StringComparison.Ordinal) && x.Length > name.Length + 1)
            : null;

    private static async Task<string> Code(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString()!;

    private static byte[] FromBase32(string s)
    {
        const string a = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = new List<byte>(); int buffer = 0, bits = 0;
        foreach (var ch in s) { buffer = (buffer << 5) | a.IndexOf(ch); bits += 5; if (bits >= 8) { bytes.Add((byte)(buffer >> (bits - 8))); bits -= 8; } }
        return [.. bytes];
    }

    private static async Task NextStep()
    {
        var stepNow = Totp.Step(DateTimeOffset.UtcNow);
        await Task.Delay(TimeSpan.FromSeconds((stepNow + 1) * Totp.StepSeconds - DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 1));
    }

    [PostgresFact]
    public async Task MayTinCay_ChiCanMatKhau_ThuHoiKhiBoTinCayHoacDoiMatKhau()
    {
        var c = Raw();
        var email = fx.Seed.Admin.Email;
        const string trust = UserAuth.TrustCookie;

        // Đăng ký MFA cho tài khoản AITOGY
        var login0 = await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(email, SeedData.Password)));
        Assert.Equal(HttpStatusCode.NoContent, login0.StatusCode);
        var session = SetCookie(login0, UserAuth.CookieName);
        var setup = await (await c.SendAsync(W(HttpMethod.Post, "/api/v1/me/mfa/setup", null, session))).Content.ReadFromJsonAsync<MfaSetupDto>();
        var key = FromBase32(setup!.SecretBase32);
        var en = await c.SendAsync(W(HttpMethod.Post, "/api/v1/me/mfa/enable", new MfaCodeRequest(Totp.Code(key, Totp.Step(DateTimeOffset.UtcNow))), session));
        Assert.Equal(HttpStatusCode.OK, en.StatusCode);

        // Đăng nhập có mã nhưng KHÔNG chọn tin cậy → không cấp cookie tin cậy
        await NextStep();
        var l1 = await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(email, SeedData.Password, Totp.Code(key, Totp.Step(DateTimeOffset.UtcNow)))));
        Assert.Equal(HttpStatusCode.NoContent, l1.StatusCode);
        Assert.Null(SetCookie(l1, trust));

        // Sai mã + chọn tin cậy → không cấp
        var bad = await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(email, SeedData.Password, "000000", TrustDevice: true)));
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
        Assert.Null(SetCookie(bad, trust));

        // Có mã + chọn tin cậy → cấp cookie HttpOnly, Secure, SameSite=Strict
        await NextStep();
        var l2 = await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(email, SeedData.Password, Totp.Code(key, Totp.Step(DateTimeOffset.UtcNow)), TrustDevice: true)));
        Assert.Equal(HttpStatusCode.NoContent, l2.StatusCode);
        var tc = SetCookie(l2, trust);
        Assert.NotNull(tc);
        var raw = l2.Headers.GetValues("Set-Cookie").Single(x => x.StartsWith(trust + "=", StringComparison.Ordinal)).ToLowerInvariant();
        Assert.Contains("httponly", raw); Assert.Contains("secure", raw); Assert.Contains("samesite=strict", raw); Assert.Contains("path=/", raw);

        // Máy tin cậy: chỉ mật khẩu → vào được; sai mật khẩu vẫn bị chặn
        var l3 = await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(email, SeedData.Password), tc));
        Assert.Equal(HttpStatusCode.NoContent, l3.StatusCode);
        var s3 = SetCookie(l3, UserAuth.CookieName);
        Assert.Equal(HttpStatusCode.OK, (await c.SendAsync(W(HttpMethod.Get, "/api/v1/projects", null, s3))).StatusCode); // không bị chặn bởi bắt buộc MFA
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(email, "sai-mat-khau"), tc))).StatusCode);

        // Máy khác (không cookie) hoặc cookie bị sửa → vẫn hỏi mã
        Assert.Equal("MFA_REQUIRED", await Code(await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(email, SeedData.Password)))));
        var tampered = tc![..^2] + (tc[^2] == 'A' ? "B" : "A") + tc[^1];
        Assert.Equal("MFA_REQUIRED", await Code(await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(email, SeedData.Password), tampered))));

        // Bỏ tin cậy máy này → máy chủ xóa cookie
        var forget = await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/trusted-device/forget", null, tc));
        Assert.Equal(HttpStatusCode.NoContent, forget.StatusCode);
        Assert.Contains(forget.Headers.GetValues("Set-Cookie"), x => x.StartsWith(trust + "=;", StringComparison.Ordinal) || x.StartsWith(trust + "=", StringComparison.Ordinal) && x.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));

        // Đổi mật khẩu → mã tin cậy cũ hết hiệu lực
        const string newPwd = "mat-khau-moi-hu-cau-2026";
        Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(W(HttpMethod.Post, "/api/v1/me/password", new ChangePasswordRequest(SeedData.Password, newPwd), s3))).StatusCode);
        Assert.Equal("MFA_REQUIRED", await Code(await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(email, newPwd), tc))));
    }
}
