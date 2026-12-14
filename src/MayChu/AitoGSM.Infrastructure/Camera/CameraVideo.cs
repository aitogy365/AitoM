using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Domain.Camera;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AitoMonitoring.Infrastructure.Camera;

/// <summary>Luồng cần phát: camera + chất lượng (sub = luồng phụ cho ô nhỏ, main = luồng chính khi toàn màn hình – AC-STREAM-01).</summary>
public sealed record StreamSource(Guid CameraId, Guid ProjectId, bool Sub, CameraTarget Target, string PathAndQuery);

public sealed record ViewTicket(string Token, string Path, Guid ProjectId, Guid CameraId, Guid AccountId, Guid MachineId, bool Sub, DateTimeOffset ExpiresAt);

/// <summary>
/// Máy chủ video (QĐ Q1: MediaMTX; Q4: chỉ HLS qua cổng 443). Không chuyển mã, không lưu video (SRS-PERF-03). MediaMTX kéo RTSP KHI CÓ NGƯỜI XEM
/// từ cổng chuyển tiếp nội bộ của API (mạng docker, không công bố) → đường hầm máy thu thập → camera. Mỗi lần đọc luồng, MediaMTX hỏi API
/// (xác thực HTTP) – chỉ vé xem còn hạn, đúng luồng mới được phát (SRS-SEC-03). Giới hạn (QĐ Q8): 16 ô toàn hệ thống; mỗi công trường 4 đơn vị
/// (luồng phụ = 1, luồng chính = 4).
/// </summary>
public sealed class CameraVideo(IConfiguration config, CameraTunnelBroker broker, TimeProvider clock, ILogger<CameraVideo> log, IHttpClientFactory httpFactory) : IDisposable
{
    public const int MaxViewsTotal = 16, MaxUnitsPerMachine = 4;
    public static readonly TimeSpan TicketLife = TimeSpan.FromMinutes(5), IdleClose = TimeSpan.FromMinutes(10);

    private readonly string _api = (config["Camera:MediaMtxApi"] ?? "http://mediamtx:9997").TrimEnd('/');
    private readonly string _relayHost = config["Camera:RelayHost"] ?? "api";
    private readonly int _portFrom = config.GetValue("Camera:RelayPortFrom", 20000), _portTo = config.GetValue("Camera:RelayPortTo", 20063);
    public string Secret { get; } = config["Camera:InternalSecret"] ?? "";
    public bool Enabled => Secret.Length >= 16;

    private sealed class Relay
    {
        public required StreamSource Source; public required TcpListener Listener; public required int Port; public required CancellationTokenSource Stop;
        public DateTimeOffset LastUsed;
    }
    private readonly ConcurrentDictionary<string, Relay> _relays = new();
    private readonly ConcurrentDictionary<string, ViewTicket> _tickets = new();
    private readonly SemaphoreSlim _lock = new(1, 1);

    public static string PathName(Guid cameraId, bool sub) => $"c{cameraId:N}{(sub ? "s" : "m")}";

    private HttpClient Api()
    {
        var h = httpFactory.CreateClient("mediamtx");
        h.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"aito-api:{Secret}")));
        h.Timeout = TimeSpan.FromSeconds(8);
        return h;
    }

    private int Units(Guid machineId) => _tickets.Values.Where(t => t.MachineId == machineId && t.ExpiresAt > clock.GetUtcNow()).Sum(t => t.Sub ? 1 : 4);

    /// <summary>Cấp vé xem (5 phút, gia hạn khi đang xem). Vượt giới hạn → RATE_LIMITED (giao diện tự chuyển luồng phụ).</summary>
    public async Task<ViewTicket> OpenViewAsync(StreamSource src, Guid accountId, CancellationToken ct)
    {
        if (!Enabled) throw new CameraException(CamError.VideoUnavailable, "Máy chủ video chưa được cấu hình.");
        var now = clock.GetUtcNow();
        foreach (var k in _tickets.Where(x => x.Value.ExpiresAt <= now).Select(x => x.Key).ToList()) _tickets.TryRemove(k, out _);
        if (_tickets.Count >= MaxViewsTotal) throw new CameraException(CamError.RateLimited, "Đã đủ 16 ô xem trên toàn hệ thống.");
        if (Units(src.Target.MachineId) + (src.Sub ? 1 : 4) > MaxUnitsPerMachine)
            throw new CameraException(CamError.RateLimited, "Đường truyền công trường đã đủ số luồng xem (4 luồng phụ hoặc 1 luồng chính).");
        var path = await EnsurePathAsync(src, ct);
        var t = new ViewTicket(Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24)), path, src.ProjectId, src.CameraId, accountId, src.Target.MachineId, src.Sub, now + TicketLife);
        _tickets[t.Token] = t;
        return t;
    }

    public ViewTicket? Keepalive(string token, Guid accountId)
    {
        if (!_tickets.TryGetValue(token, out var t) || t.AccountId != accountId || t.ExpiresAt <= clock.GetUtcNow()) return null;
        var n = t with { ExpiresAt = clock.GetUtcNow() + TicketLife }; _tickets[token] = n;
        if (_relays.TryGetValue(t.Path, out var r)) r.LastUsed = clock.GetUtcNow();
        return n;
    }

    public void Close(string token, Guid accountId) { if (_tickets.TryGetValue(token, out var t) && t.AccountId == accountId) _tickets.TryRemove(token, out _); }

    /// <summary>Xác thực từ MediaMTX: đọc luồng (HLS) cần vé còn hạn đúng đường dẫn; gọi API điều khiển cần mật khẩu nội bộ. Còn lại từ chối.</summary>
    public bool Authorize(string? action, string? path, string? user, string? password, string? query)
    {
        if (action is "api" or "metrics") return user == "aito-api" && password is not null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(password), Encoding.UTF8.GetBytes(Secret));
        if (action != "read" || path is null) return false;
        var token = System.Web.HttpUtility.ParseQueryString(query ?? "")["t"];
        if (token is null || !_tickets.TryGetValue(token, out var t) || t.ExpiresAt <= clock.GetUtcNow() || t.Path != path) return false;
        if (_relays.TryGetValue(path, out var r)) r.LastUsed = clock.GetUtcNow();
        return true;
    }

    /// <summary>Đăng ký luồng trên MediaMTX (theo yêu cầu – chỉ kéo khi có người đọc) và mở cổng chuyển tiếp tương ứng.</summary>
    public async Task<string> EnsurePathAsync(StreamSource src, CancellationToken ct)
    {
        var name = PathName(src.CameraId, src.Sub);
        await _lock.WaitAsync(ct);
        try
        {
            if (_relays.TryGetValue(name, out var have) && have.Source.Target == src.Target && have.Source.PathAndQuery == src.PathAndQuery) { have.LastUsed = clock.GetUtcNow(); return name; }
            if (have is not null) await DropAsync(name, have);
            var used = _relays.Values.Select(r => r.Port).ToHashSet();
            var port = Enumerable.Range(_portFrom, _portTo - _portFrom + 1).FirstOrDefault(p => !used.Contains(p));
            if (port == 0) throw new CameraException(CamError.RateLimited, "Hết cổng chuyển tiếp video.");
            var l = new TcpListener(IPAddress.Any, port); l.Start(4);
            var relay = new Relay { Source = src, Listener = l, Port = port, Stop = new CancellationTokenSource(), LastUsed = clock.GetUtcNow() };
            _relays[name] = relay;
            _ = Task.Run(() => AcceptLoop(relay));
            var url = Rtsp.WithCredentials($"rtsp://{_relayHost}:{port}{src.PathAndQuery}", src.Target.User, src.Target.Password);
            var body = new { source = url, sourceOnDemand = true, sourceOnDemandStartTimeout = "20s", sourceOnDemandCloseAfter = "20s", rtspTransport = "tcp" };
            using var api = Api();
            var res = await api.PostAsJsonAsync($"{_api}/v3/config/paths/add/{name}", body, ct);
            if (res.StatusCode == HttpStatusCode.BadRequest) res = await api.PatchAsJsonAsync($"{_api}/v3/config/paths/patch/{name}", body, ct);
            if (!res.IsSuccessStatusCode) { await DropAsync(name, relay); throw new CameraException(CamError.VideoUnavailable, $"Máy chủ video từ chối luồng ({(int)res.StatusCode})."); }
            return name;
        }
        catch (HttpRequestException) { throw new CameraException(CamError.VideoUnavailable, "Máy chủ video không trả lời."); }
        finally { _lock.Release(); }
    }

    private async Task AcceptLoop(Relay r)
    {
        while (!r.Stop.IsCancellationRequested)
        {
            TcpClient c;
            try { c = await r.Listener.AcceptTcpClientAsync(r.Stop.Token); } catch { return; }
            r.LastUsed = clock.GetUtcNow();
            _ = Task.Run(async () =>
            {
                using (c)
                {
                    try
                    {
                        var t = r.Source.Target;
                        await using var tunnel = await broker.OpenAsync(t.MachineId, t.Host, t.RtspPort, t.Networks, r.Stop.Token, 15);
                        var ns = c.GetStream();
                        using var cts = CancellationTokenSource.CreateLinkedTokenSource(r.Stop.Token);
                        var a = ns.CopyToAsync(tunnel, 32768, cts.Token); var b = tunnel.CopyToAsync(ns, 32768, cts.Token);
                        await Task.WhenAny(a, b); await cts.CancelAsync();
                    }
                    catch (Exception ex) when (ex is CameraException or IOException or OperationCanceledException or SocketException)
                    { log.LogInformation("Camera {Cam}: chuyển tiếp RTSP kết thúc ({Msg})", r.Source.CameraId, ex.Message); }
                }
            });
        }
    }

    /// <summary>Trạng thái luồng trên MediaMTX: đã có track video và đang nhận byte → có dữ liệu thật (một phần của kiểm chứng khung hình).</summary>
    public async Task<(bool Ready, long Bytes, IReadOnlyList<string> Tracks)> StatusAsync(string name, CancellationToken ct)
    {
        try
        {
            using var api = Api();
            var res = await api.GetAsync($"{_api}/v3/paths/get/{name}", ct);
            if (!res.IsSuccessStatusCode) return (false, 0, []);
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
            var r = doc.RootElement;
            var ready = r.TryGetProperty("ready", out var rd) && rd.ValueKind == JsonValueKind.True;
            var bytes = r.TryGetProperty("bytesReceived", out var br) && br.TryGetInt64(out var x) ? x : 0;
            var tracks = r.TryGetProperty("tracks", out var tr) && tr.ValueKind == JsonValueKind.Array ? tr.EnumerateArray().Select(e => e.ToString()).ToList() : [];
            return (ready, bytes, tracks);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { return (false, 0, []); }
    }

    /// <summary>Dọn luồng không còn ai xem (mặc định 10 phút) + vé hết hạn.</summary>
    public async Task CleanupAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        foreach (var k in _tickets.Where(x => x.Value.ExpiresAt <= now).Select(x => x.Key).ToList()) _tickets.TryRemove(k, out _);
        foreach (var (name, r) in _relays.ToList())
            if (now - r.LastUsed > IdleClose && !_tickets.Values.Any(t => t.Path == name)) await DropAsync(name, r);
    }

    /// <summary>Gỡ luồng của camera (khi xóa / đổi kết nối camera).</summary>
    public async Task ForgetAsync(Guid cameraId)
    {
        foreach (var sub in new[] { true, false })
        {
            var name = PathName(cameraId, sub);
            foreach (var k in _tickets.Where(x => x.Value.Path == name).Select(x => x.Key).ToList()) _tickets.TryRemove(k, out _);
            if (_relays.TryGetValue(name, out var r)) await DropAsync(name, r);
        }
    }

    private async Task DropAsync(string name, Relay r)
    {
        _relays.TryRemove(name, out _);
        try { await r.Stop.CancelAsync(); r.Listener.Stop(); } catch (ObjectDisposedException) { }
        try { using var api = Api(); await api.DeleteAsync($"{_api}/v3/config/paths/delete/{name}"); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { log.LogWarning("Không gỡ được luồng {Name} trên máy chủ video", name); }
    }

    public int ActiveViews => _tickets.Count(t => t.Value.ExpiresAt > clock.GetUtcNow());

    public void Dispose()
    {
        foreach (var r in _relays.Values) { try { r.Stop.Cancel(); r.Listener.Stop(); } catch (ObjectDisposedException) { } }
    }
}
