using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Domain.Camera;

namespace AitoMonitoring.Infrastructure.Camera;

/// <summary>
/// Nhánh đám mây Imou (AC-IMO-01 nhánh 2) – CHỈ qua Imou Open Platform chính thức bằng tài khoản nhà phát triển CỦA DỰ ÁN (QĐ Q3); không dùng
/// cơ chế không chính thức, không lấy token ứng dụng người dùng. Luồng: accessToken → bindDeviceLive → getLiveStreamInfo → địa chỉ HLS do hãng cấp.
/// TRẠNG THÁI: CHƯA KIỂM CHỨNG với tài khoản thật (30/11/2026 chưa có tài khoản) – cách ký và tên trường lấy theo tài liệu công khai của hãng,
/// phải đối chiếu lại open.imou.com khi có tài khoản. Lỗi/thiếu trường → CLOUD_PROVIDER_UNSUPPORTED (không đoán).
/// </summary>
public sealed class ImouCloud(IHttpClientFactory httpFactory, TimeProvider clock)
{
    public const string DefaultEndpoint = "https://openapi.easy4ip.com/openapi";

    /// <summary>sign = MD5("time:{t},nonce:{n},appSecret:{s}") – 32 ký tự thường.</summary>
    public static string Sign(long time, string nonce, string appSecret) =>
        Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes($"time:{time},nonce:{nonce},appSecret:{appSecret}")));

    private async Task<JsonElement> CallAsync(string endpoint, string appId, string appSecret, string method, object prms, CancellationToken ct)
    {
        var time = clock.GetUtcNow().ToUnixTimeSeconds(); var nonce = Guid.NewGuid().ToString("N");
        var body = new { system = new { ver = "1.0", sign = Sign(time, nonce, appSecret), appId, time, nonce }, @params = prms, id = Guid.NewGuid().ToString("N") };
        using var http = httpFactory.CreateClient("imou"); http.Timeout = TimeSpan.FromSeconds(15);
        HttpResponseMessage res;
        try { res = await http.PostAsJsonAsync($"{endpoint.TrimEnd('/')}/{method}", body, ct); }
        catch (HttpRequestException) { throw new CameraException(CamError.Unreachable, "Không nối được nền tảng Imou."); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new CameraException(CamError.Timeout, "Nền tảng Imou không trả lời kịp thời."); }
        using (res)
        {
            if (!res.IsSuccessStatusCode) throw new CameraException(CamError.CloudUnsupported, $"Nền tảng Imou trả HTTP {(int)res.StatusCode}.");
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
            if (!doc.RootElement.TryGetProperty("result", out var r) || !r.TryGetProperty("code", out var code))
                throw new CameraException(CamError.CloudUnsupported, "Phản hồi Imou không đúng định dạng đã biết.");
            var c = code.ToString();
            if (c != "0")
            {
                var auth = c.StartsWith("TK", StringComparison.Ordinal) || c.StartsWith("SN", StringComparison.Ordinal) || c is "OP1008" or "OP1009";
                throw new CameraException(auth ? CamError.CloudAuthRequired : CamError.CloudUnsupported, $"Imou: mã {c}.");
            }
            return r.TryGetProperty("data", out var d) ? d.Clone() : default;
        }
    }

    /// <summary>Địa chỉ HLS (HTTPS) của thiết bị/kênh theo luồng chính (0) / phụ (1) – địa chỉ do hãng cấp, phát trực tiếp trên trình duyệt.</summary>
    public async Task<string> LiveHlsAsync(string? endpoint, string appId, string appSecret, string deviceId, int channel, bool sub, CancellationToken ct)
    {
        var ep = string.IsNullOrWhiteSpace(endpoint) ? DefaultEndpoint : endpoint!;
        var tok = await CallAsync(ep, appId, appSecret, "accessToken", new { }, ct);
        var token = tok.ValueKind == JsonValueKind.Object && tok.TryGetProperty("accessToken", out var t) ? t.GetString() : null;
        if (string.IsNullOrEmpty(token)) throw new CameraException(CamError.CloudAuthRequired, "Không lấy được mã truy cập Imou.");
        var sid = sub ? 1 : 0;
        try { await CallAsync(ep, appId, appSecret, "bindDeviceLive", new { token, deviceId, channelId = channel.ToString(), streamId = sid }, ct); }
        catch (CameraException ex) when (ex.Code == CamError.CloudUnsupported) { /* đã có địa chỉ phát – lấy lại ở bước sau */ }
        var info = await CallAsync(ep, appId, appSecret, "getLiveStreamInfo", new { token, deviceId, channelId = channel.ToString() }, ct);
        if (info.ValueKind == JsonValueKind.Object && info.TryGetProperty("streams", out var ss) && ss.ValueKind == JsonValueKind.Array)
        {
            var urls = ss.EnumerateArray().Where(s => !s.TryGetProperty("streamId", out var x) || x.ToString() == sid.ToString())
                .Select(s => s.TryGetProperty("hls", out var h) ? h.GetString() : null).Where(u => u is not null && u.StartsWith("https://", StringComparison.Ordinal)).ToList();
            if (urls.Count > 0) return urls[0]!;
        }
        throw new CameraException(CamError.CloudUnsupported, "Thiết bị không có địa chỉ phát HTTPS từ nền tảng Imou (mẫu / quyền chưa hỗ trợ).");
    }
}
