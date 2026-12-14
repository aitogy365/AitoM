using System.Net;
using System.Net.Http.Json;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Contracts.Camera;
using Microsoft.Extensions.Logging;

namespace AitoMonitoring.Collector.Core.Camera;

/// <summary>
/// Bộ kết nối camera tại công trường (AitoCamera R04, collector ≥ 1.3) – chạy TÁCH khỏi luồng thu cảm biến (lỗi camera không làm dừng quan trắc – SRS-VID-04).
/// · Chỉ kết nối RA: hỏi việc dài tới máy chủ (HTTPS), mở đường hầm bằng WebSocket (WSS). Không mở cổng nào tại công trường (SRS-NET-03).
/// · Tự tìm: WS-Discovery ONVIF trên các mạng LAN riêng máy đang nối, chỉ khi máy chủ giao (người dùng bấm Tự tìm) – không quét Internet.
/// · Đường hầm: chỉ tới IP riêng trong mạng con máy đang nối, chỉ cổng camera (NetScope); giới hạn số đường hầm + băng thông (QĐ Q8).
/// · Không giữ mật khẩu camera: máy chủ tự xác thực qua đường hầm.
/// </summary>
public sealed class CameraConnector(HttpClient http, Func<string> token, string machineHeader, ILogger log)
{
    private static volatile object? _snapshot;
    private static int _open;
    private SemaphoreSlim _slots = new(6, 6);
    private int _maxTunnels = 6;
    private TokenBucket _bucket = new(4_000_000 / 8);

    /// <summary>Trạng thái đưa vào nhịp tim (snapshot.camera): mạng con được phép + số đường hầm đang mở.</summary>
    public static object Snapshot() => _snapshot ?? new { enabled = true, networks = LocalNetworks(), tunnels = _open };

    public static IReadOnlyList<string> LocalNetworks()
    {
        var list = new List<string>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork || !NetScope.IsPrivate(ua.Address)) continue;
                    var prefix = ua.PrefixLength; if (prefix is < 16 or > 30) continue; // mạng quá rộng → không tự quét
                    var b = ua.Address.GetAddressBytes(); var mask = uint.MaxValue << (32 - prefix);
                    var n = (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]) & mask;
                    list.Add($"{n >> 24}.{(n >> 16) & 255}.{(n >> 8) & 255}.{n & 255}/{prefix}");
                }
            }
        }
        catch (NetworkInformationException) { }
        return [.. list.Distinct()];
    }

    private HttpRequestMessage Req(HttpMethod m, string path, HttpContent? body = null)
    {
        var r = new HttpRequestMessage(m, path) { Content = body };
        r.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token());
        return r;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        var fail = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                _snapshot = new { enabled = true, networks = LocalNetworks(), tunnels = _open };
                using var res = await http.SendAsync(Req(HttpMethod.Get, "api/v1/edge/camera/poll"), ct);
                if (res.StatusCode == HttpStatusCode.NotFound) { await Task.Delay(TimeSpan.FromMinutes(5), ct); continue; } // máy chủ cũ chưa có camera
                if (!res.IsSuccessStatusCode) throw new HttpRequestException($"HTTP {(int)res.StatusCode}");
                var p = await res.Content.ReadFromJsonAsync<CameraPollResponse>(Json, ct);
                fail = 0;
                if (p is null) continue;
                if (p.MaxTunnels > 0 && p.MaxTunnels != _maxTunnels) { _maxTunnels = Math.Clamp(p.MaxTunnels, 1, 16); _slots = new SemaphoreSlim(_maxTunnels, _maxTunnels); }
                if (p.MaxBitsPerSecond > 0) _bucket.SetRate(p.MaxBitsPerSecond / 8);
                foreach (var t in p.Tasks)
                {
                    if (t.Kind == "DISCOVER") _ = Task.Run(() => DiscoverAsync(t, ct), ct);
                    else if (t.Kind == "TUNNEL") _ = Task.Run(() => TunnelAsync(t, ct), ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or IOException)
            {
                fail++;
                var wait = TimeSpan.FromSeconds(Math.Min(60, 2 * Math.Pow(2, Math.Min(fail, 5))) * (0.5 + Random.Shared.NextDouble() / 2)); // lùi + nhiễu
                if (fail == 1 || fail % 20 == 0) log.LogInformation("Camera: chưa hỏi được việc máy chủ ({Msg}); thử lại sau {S:0} s", ex.Message, wait.TotalSeconds);
                try { await Task.Delay(wait, ct); } catch (OperationCanceledException) { return; }
            }
        }
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ---------------------------------------------------------------- WS-Discovery
    private async Task DiscoverAsync(CameraTask t, CancellationToken ct)
    {
        var nets = LocalNetworks(); var found = new List<DiscoveredDevice>(); string? error = null;
        try
        {
            if (nets.Count == 0) error = "DEVICE_NOT_FOUND";
            var tasks = new List<Task<List<DiscoveredDevice>>>();
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up))
                foreach (var ua in ni.GetIPProperties().UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && NetScope.IsPrivate(a.Address)))
                    tasks.Add(ProbeAsync(ua.Address, Math.Clamp(t.TimeoutSeconds, 2, 10), ct));
            foreach (var r in await Task.WhenAll(tasks)) found.AddRange(r);
        }
        catch (Exception ex) when (ex is SocketException or NetworkInformationException) { error = "NETWORK_UNREACHABLE"; log.LogInformation("Camera: tìm ONVIF lỗi {Msg}", ex.Message); }
        // chỉ báo thiết bị trong mạng con máy đang nối (không báo địa chỉ ngoài phạm vi)
        var inScope = found.Where(d => IPAddress.TryParse(d.Address, out var ip) && nets.Any(n => NetScope.InCidr(ip, n)))
            .GroupBy(d => d.EndpointRef ?? d.Address).Select(g => g.First()).Take(256).ToList();
        try
        {
            using var res = await http.SendAsync(Req(HttpMethod.Post, "api/v1/edge/camera/discovery", JsonContent.Create(new DiscoveryReport(t.Id, nets, inScope, error), options: Json)), ct);
            log.LogInformation("Camera: tự tìm xong – {N} thiết bị ONVIF ({Net})", inScope.Count, string.Join(", ", nets));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { log.LogInformation("Camera: không gửi được kết quả tìm ({Msg})", ex.Message); }
    }

    private static async Task<List<DiscoveredDevice>> ProbeAsync(IPAddress local, int seconds, CancellationToken ct)
    {
        var list = new List<DiscoveredDevice>();
        using var udp = new UdpClient(new IPEndPoint(local, 0));
        udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 2);
        var bytes = Encoding.UTF8.GetBytes(WsDiscovery.Probe(Guid.NewGuid()));
        var target = new IPEndPoint(IPAddress.Parse(WsDiscovery.MulticastAddress), WsDiscovery.Port);
        await udp.SendAsync(bytes, target, ct);
        await Task.Delay(150, ct); await udp.SendAsync(bytes, target, ct); // gửi 2 lần (UDP có thể rơi gói)
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct); cts.CancelAfter(TimeSpan.FromSeconds(seconds));
        while (!cts.IsCancellationRequested && list.Count < 512)
        {
            try
            {
                var r = await udp.ReceiveAsync(cts.Token);
                if (r.Buffer.Length > 65000) continue;
                list.AddRange(WsDiscovery.ParseMatches(Encoding.UTF8.GetString(r.Buffer), r.RemoteEndPoint.Address.ToString()));
            }
            catch (OperationCanceledException) { break; }
            catch (SocketException) { break; }
        }
        return list;
    }

    // ---------------------------------------------------------------- đường hầm
    private async Task TunnelAsync(CameraTask t, CancellationToken ct)
    {
        var host = t.Host ?? ""; var nets = LocalNetworks();
        if (NetScope.Check(host, t.Port, nets) is { } deny) { await FailAsync(t.Id, deny, ct); return; }
        if (!await _slots.WaitAsync(0, ct)) { await FailAsync(t.Id, "RATE_LIMITED", ct); return; }
        Interlocked.Increment(ref _open);
        try
        {
            using var tcp = new TcpClient { NoDelay = true };
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                cts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(t.TimeoutSeconds, 3, 20)));
                try { await tcp.ConnectAsync(IPAddress.Parse(host), t.Port, cts.Token); } // nối đúng IP đã kiểm – không phân giải tên
                catch (Exception ex) when (ex is SocketException or OperationCanceledException) { await FailAsync(t.Id, "NETWORK_UNREACHABLE", ct); return; }
            }
            using var ws = new ClientWebSocket();
            ws.Options.SetRequestHeader("Authorization", "Bearer " + token());
            ws.Options.SetRequestHeader("X-Aito-Machine", machineHeader);
            ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
            var b = http.BaseAddress!;
            var wsUri = new UriBuilder(b) { Scheme = b.Scheme == "https" ? "wss" : "ws", Path = $"api/v1/edge/camera/tunnel/{t.Id}" }.Uri;
            await ws.ConnectAsync(wsUri, ct);
            var net = tcp.GetStream();
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var up = Task.Run(async () =>
            {
                var buf = new byte[32768];
                while (!stop.IsCancellationRequested)
                {
                    var n = await net.ReadAsync(buf, stop.Token); if (n == 0) break;
                    await _bucket.TakeAsync(n, stop.Token); // giới hạn băng thông camera → máy chủ
                    await ws.SendAsync(buf.AsMemory(0, n), WebSocketMessageType.Binary, true, stop.Token);
                }
            }, stop.Token);
            var down = Task.Run(async () =>
            {
                var buf = new byte[32768];
                while (!stop.IsCancellationRequested)
                {
                    var r = await ws.ReceiveAsync(buf.AsMemory(), stop.Token);
                    if (r.MessageType == WebSocketMessageType.Close) break;
                    await net.WriteAsync(buf.AsMemory(0, r.Count), stop.Token);
                }
            }, stop.Token);
            try { await Task.WhenAny(up, down); } finally { await stop.CancelAsync(); }
            try { if (ws.State == WebSocketState.Open) await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None); } catch (WebSocketException) { }
        }
        catch (Exception ex) when (ex is WebSocketException or IOException or SocketException or OperationCanceledException or HttpRequestException)
        { if (!ct.IsCancellationRequested) log.LogDebug("Camera: đường hầm {Id} kết thúc ({Msg})", t.Id, ex.Message); }
        finally { Interlocked.Decrement(ref _open); _slots.Release(); }
    }

    private async Task FailAsync(Guid id, string code, CancellationToken ct)
    {
        try { using var _ = await http.SendAsync(Req(HttpMethod.Post, "api/v1/edge/camera/tunnel-failure", JsonContent.Create(new TunnelFailure(id, code), options: Json)), ct); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
    }
}

/// <summary>Thùng token đơn giản (byte/giây) – chung cho mọi đường hầm của máy.</summary>
public sealed class TokenBucket(long bytesPerSecond)
{
    private long _rate = bytesPerSecond; private double _tokens = bytesPerSecond; private long _last = Environment.TickCount64;
    private readonly SemaphoreSlim _gate = new(1, 1);
    public void SetRate(long bps) => _rate = Math.Max(16_000, bps);

    public async Task TakeAsync(int n, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            while (true)
            {
                var now = Environment.TickCount64; _tokens = Math.Min(_rate, _tokens + (now - _last) * _rate / 1000.0); _last = now;
                if (_tokens >= n || n > _rate) { _tokens -= Math.Min(n, _tokens); return; }
                await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(5, (n - _tokens) * 1000.0 / _rate)), ct);
            }
        }
        finally { _gate.Release(); }
    }
}
