using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Contracts.Edge;

namespace AitoMonitoring.Collector.Core.Upload;

public sealed record PlatformResponse(int Status, string Body);

/// <summary>Kết nối HTTPS tới nền tảng bằng token máy (ICD-03 §7). Không ghi token vào log.</summary>
public interface IPlatformClient
{
    Task<EdgeConfiguration?> GetConfigurationAsync(CancellationToken ct);
    Task<PlatformResponse> PostBatchAsync(string payload, CancellationToken ct);
    Task<PlatformResponse> PostRawAsync(RawArtifactUpload upload, CancellationToken ct);
    Task<PlatformResponse> PostHeartbeatAsync(HeartbeatRequest req, CancellationToken ct);
    Task<PlatformResponse> PostDiagnosticAsync(DiagnosticRequest req, CancellationToken ct);
}

public sealed class PlatformClient(HttpClient http, Func<string> token, AitoMonitoring.Collector.Core.Clock.ServerSyncedClock? sync = null) : IPlatformClient
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<EdgeConfiguration?> GetConfigurationAsync(CancellationToken ct)
    {
        using var req = Request(HttpMethod.Get, "api/v1/edge/configuration");
        using var res = await Timed(req, ct);
        if (res.StatusCode != HttpStatusCode.OK) throw new HttpRequestException($"Cấu hình: HTTP {(int)res.StatusCode}", null, res.StatusCode);
        return await res.Content.ReadFromJsonAsync<EdgeConfiguration>(Json, ct);
    }

    public Task<PlatformResponse> PostBatchAsync(string payload, CancellationToken ct) =>
        Send("api/v1/ingestion/batches", new StringContent(payload, Encoding.UTF8, "application/json"), ct);
    public Task<PlatformResponse> PostRawAsync(RawArtifactUpload upload, CancellationToken ct) => Send("api/v1/edge/raw-artifacts", JsonContent.Create(upload, options: Json), ct);
    public Task<PlatformResponse> PostHeartbeatAsync(HeartbeatRequest r, CancellationToken ct) => Send("api/v1/edge/heartbeats", JsonContent.Create(r, options: Json), ct);
    public Task<PlatformResponse> PostDiagnosticAsync(DiagnosticRequest r, CancellationToken ct) => Send("api/v1/edge/diagnostics", JsonContent.Create(r, options: Json), ct);

    private async Task<PlatformResponse> Send(string path, HttpContent content, CancellationToken ct)
    {
        using var req = Request(HttpMethod.Post, path);
        req.Content = content;
        using var res = await Timed(req, ct);
        return new PlatformResponse((int)res.StatusCode, await res.Content.ReadAsStringAsync(ct));
    }

    /// <summary>Mỗi lần hỏi máy chủ cũng là một lần đo độ lệch đồng hồ (giờ máy chủ trong phản hồi).</summary>
    private async Task<HttpResponseMessage> Timed(HttpRequestMessage req, CancellationToken ct)
    {
        var sent = sync?.SystemUtcNow();
        var res = await http.SendAsync(req, ct);
        if (sync is not null && sent is { } s && res.Headers.TryGetValues(AitoMonitoring.Collector.Core.Clock.ServerSyncedClock.HeaderName, out var v)
            && AitoMonitoring.Collector.Core.Clock.ServerSyncedClock.TryParseHeader(v.FirstOrDefault(), out var server))
            sync.Observe(s, sync.SystemUtcNow(), server);
        return res;
    }

    private HttpRequestMessage Request(HttpMethod m, string path)
    {
        var r = new HttpRequestMessage(m, path);
        r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token());
        return r;
    }
}
