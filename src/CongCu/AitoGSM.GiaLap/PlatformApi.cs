using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace AitoMonitoring.GiaLap;

/// <summary>
/// Gọi API AitoMonitoring bằng tài khoản quản trị (đăng nhập cookie như trang web). Mật khẩu/mã xác thực nhập khi chạy, KHÔNG lưu xuống đĩa.
/// </summary>
public sealed class PlatformApi : IDisposable
{
    private readonly HttpClient _http;
    public Uri Server { get; }

    public PlatformApi(Uri server)
    {
        Server = server;
        _http = new HttpClient(new HttpClientHandler { CookieContainer = new CookieContainer(), UseCookies = true }) { BaseAddress = server, Timeout = TimeSpan.FromSeconds(60) };
        _http.DefaultRequestHeaders.Add("X-Aito-Csrf", "1");
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("aito-gia-lap/1.0");
    }

    public async Task LoginAsync(CancellationToken ct)
    {
        var email = Environment.GetEnvironmentVariable("AITO_GIA_LAP_EMAIL") ?? Ask("Email tài khoản quản trị AITOGY: ");
        var password = AskSecret("Mật khẩu: ");
        string? code = null;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var r = await _http.PostAsJsonAsync("/api/v1/auth/login", new { email, password, code }, ct);
            if (r.IsSuccessStatusCode) { Console.WriteLine("Đã đăng nhập."); return; }
            var body = await r.Content.ReadAsStringAsync(ct);
            if (body.Contains("MFA_REQUIRED", StringComparison.Ordinal) || body.Contains("MFA_CODE_INVALID", StringComparison.Ordinal))
            { code = Ask("Mã xác thực 6 số: "); continue; }
            throw new InvalidOperationException($"Đăng nhập không được ({(int)r.StatusCode}): {body}");
        }
        throw new InvalidOperationException("Mã xác thực không đúng.");
    }

    public async Task<JsonElement> GetAsync(string url, CancellationToken ct)
    {
        var r = await _http.GetAsync(url, ct);
        var body = await r.Content.ReadAsStringAsync(ct);
        if (!r.IsSuccessStatusCode) throw new InvalidOperationException($"GET {url} → {(int)r.StatusCode}: {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    public Task<JsonElement> PostAsync(string url, object payload, CancellationToken ct) => SendAsync(HttpMethod.Post, url, payload, ct);

    public async Task<JsonElement> SendAsync(HttpMethod method, string url, object payload, CancellationToken ct)
    {
        var r = await _http.SendAsync(new HttpRequestMessage(method, url) { Content = JsonContent.Create(payload) }, ct);
        var body = await r.Content.ReadAsStringAsync(ct);
        if (!r.IsSuccessStatusCode) throw new InvalidOperationException($"{method} {url} → {(int)r.StatusCode}: {body}");
        return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
    }

    public static string Ask(string prompt) { Console.Write(prompt); return (Console.ReadLine() ?? "").Trim(); }

    public static string AskSecret(string prompt)
    {
        Console.Write(prompt);
        if (Console.IsInputRedirected) return Console.ReadLine() ?? "";
        var chars = new List<char>();
        while (true)
        {
            var k = Console.ReadKey(intercept: true);
            if (k.Key == ConsoleKey.Enter) break;
            if (k.Key == ConsoleKey.Backspace) { if (chars.Count > 0) { chars.RemoveAt(chars.Count - 1); Console.Write("\b \b"); } continue; }
            if (!char.IsControl(k.KeyChar)) { chars.Add(k.KeyChar); Console.Write('*'); } // hiện * để người gõ thấy số ký tự
        }
        Console.WriteLine();
        return new string([.. chars]);
    }

    public void Dispose() => _http.Dispose();
}
