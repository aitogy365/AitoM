using System.Net;
using System.Text.Json;
using AitoMonitoring.Contracts.Edge;
using Microsoft.Extensions.Logging;

namespace AitoMonitoring.Collector.Core.Adapters;

/// <summary>
/// B2 (chủ dự án duyệt 26/11/2026): tự mở cổng nhận TCP cho thiết bị tự gửi (Geositer VW-RTU, Huasi DCT20S) THEO CẤU HÌNH TỪ WEBSITE –
/// không còn sửa tay appsettings.json tại công trường. Mỗi (loại, cổng) một bộ nghe; nhiều thiết bị cùng loại dùng chung một cổng.
/// Website đổi/bỏ cổng → đóng bộ nghe cũ, mở bộ nghe mới. Cổng đã khai tay trong appsettings (cách cũ) thì bỏ qua để không mở trùng.
/// Hai loại khác nhau cùng một cổng → lỗi cấu hình (không đoán).
/// </summary>
public sealed class AutoPushAdapter(IReadOnlySet<int>? manualPorts = null, Func<string, IPEndPoint, IDeviceAdapter>? factory = null) : IDeviceAdapter
{
    public string Name => "tu-mo-cong-nhan";
    public static readonly TimeSpan Refresh = TimeSpan.FromSeconds(5);

    /// <summary>Loại datalogger tự gửi TCP mà máy thu thập có bộ đọc.</summary>
    public static readonly IReadOnlyDictionary<string, string> Profiles = new Dictionary<string, string>
    {
        [Geositer.VwRtuAdapter.ProfileCode] = "geositer-vwrtu",
        [Huasi.Dct20sAdapter.ProfileCode] = "huasi-dct20s",
    };

    private static IDeviceAdapter Create(string profile, IPEndPoint ep) => profile == Huasi.Dct20sAdapter.ProfileCode
        ? new Huasi.Dct20sAdapter(ep) : new Geositer.VwRtuAdapter(ep);

    /// <summary>Cổng nhận mong muốn theo cấu hình: (loại, cổng) → thiết bị; cùng cổng khác loại → lỗi.</summary>
    public static (Dictionary<(string Profile, int Port), List<string>> Want, List<string> Errors) Desired(EdgeConfiguration? cfg, IReadOnlySet<int>? manual)
    {
        var want = new Dictionary<(string, int), List<string>>();
        var errors = new List<string>();
        foreach (var d in cfg?.Devices ?? [])
        {
            if (d.ProfileCode is not { } p || !Profiles.ContainsKey(p) || d.Transport != Transports.TcpPush) continue;
            if (d.ConnectionConfig is not { ValueKind: JsonValueKind.Object } c || !c.TryGetProperty("listenPort", out var v) || !v.TryGetInt32(out var port)) continue;
            if (port is < 1024 or > 65535) { errors.Add($"{d.SerialNumber}: cổng nhận {port} ngoài 1024–65535"); continue; }
            if (manual?.Contains(port) == true) continue;
            if (want.Keys.FirstOrDefault(k => k.Item2 == port && k.Item1 != p) is { Item1: not null } other)
            { errors.Add($"{d.SerialNumber}: cổng {port} đang dùng cho loại {other.Item1}"); continue; }
            (want.TryGetValue((p, port), out var list) ? list : want[(p, port)] = []).Add(d.SerialNumber);
        }
        return (want, errors);
    }

    public async Task RunAsync(AdapterContext ctx, CancellationToken ct)
    {
        var running = new Dictionary<(string Profile, int Port), (CancellationTokenSource Cts, Task Task)>();
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var (want, errors) = Desired(ctx.Configuration, manualPorts);
                foreach (var e in errors) ctx.Report(EdgeDiagnosticCodes.ConfigInvalid, null, null, new { error = e }, throttleKey: e);
                foreach (var k in running.Keys.Where(k => !want.ContainsKey(k) || running[k].Task.IsCompleted).ToList())
                {
                    await running[k].Cts.CancelAsync();
                    try { await running[k].Task; } catch (Exception ex) when (ex is OperationCanceledException or System.Net.Sockets.SocketException) { }
                    running.Remove(k);
                }
                foreach (var k in want.Keys.Where(k => !running.ContainsKey(k)))
                {
                    var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    var ep = new IPEndPoint(IPAddress.Any, k.Port);
                    var adapter = factory?.Invoke(k.Profile, ep) ?? Create(k.Profile, ep);
                    var child = ctx.Child($"{Profiles[k.Profile]}:{k.Port}");
                    running[k] = (cts, Task.Run(async () =>
                    {
                        try { await adapter.RunAsync(child, cts.Token); }
                        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
                        catch (System.Net.Sockets.SocketException ex)
                        {
                            // cổng bị phần mềm khác giữ / không có quyền → báo, thử lại ở vòng sau
                            ctx.Report(EdgeDiagnosticCodes.ConfigInvalid, null, null, new { listen = ep.ToString(), error = ex.Message }, throttleKey: "listen" + k.Port);
                            child.SetStatus("lastError", ex.Message);
                        }
                        catch (Exception ex) { ctx.Log.LogError(ex, "Bộ nghe {Profile} cổng {Port} dừng bất thường", k.Profile, k.Port); }
                    }, cts.Token));
                }
                ctx.SetStatus("listeners", want.Select(kv => new { profile = kv.Key.Profile, port = kv.Key.Port, devices = kv.Value,
                    running = running.TryGetValue(kv.Key, out var r) && !r.Task.IsCompleted }).ToList());
                try { await Task.Delay(Refresh, ctx.Clock, ct); } catch (OperationCanceledException) { break; }
            }
        }
        finally
        {
            foreach (var r in running.Values) await r.Cts.CancelAsync();
            try { await Task.WhenAll(running.Values.Select(r => r.Task)); } catch (Exception ex) when (ex is OperationCanceledException or System.Net.Sockets.SocketException) { }
        }
    }
}
