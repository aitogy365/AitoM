using AitoMonitoring.Collector.Core.Comm;
using Microsoft.Extensions.Logging;

namespace AitoMonitoring.Collector.Core.Discovery;

/// <summary>
/// Tự dò thiết bị (QĐ đơn giản hóa 24/11 điểm 4): định kỳ liệt kê cổng COM, dò cổng MỚI xuất hiện ngay và dò lại toàn bộ mỗi
/// <see cref="RescanEvery"/>. Bỏ qua cổng đã khai trong cấu hình máy chủ / đang mở. Kết quả đưa vào heartbeat ("discovery.found")
/// để website hiện "Phát hiện … – Thêm?". Chỉ đọc (FC03), không ghi thiết bị, không tạo số liệu.
/// </summary>
public sealed class DiscoveryAdapter(ModbusDiscovery? discovery = null, Func<IReadOnlyList<string>>? listPorts = null,
    Func<IReadOnlyList<SerialPortState>>? openPorts = null) : IDeviceAdapter
{
    public string Name => "discovery";
    public TimeSpan PortCheckEvery { get; init; } = TimeSpan.FromSeconds(15);
    public TimeSpan RescanEvery { get; init; } = TimeSpan.FromMinutes(10);
    /// <summary>Chờ sau khởi động để dịch vụ đọc mở cổng của mình trước (không dò nhầm cổng sắp dùng).</summary>
    public TimeSpan StartDelay { get; init; } = TimeSpan.FromSeconds(20);

    private readonly ModbusDiscovery _discovery = discovery ?? new ModbusDiscovery();
    private readonly Func<IReadOnlyList<string>> _listPorts = listPorts ?? (() => System.IO.Ports.SerialPort.GetPortNames());
    private readonly Func<IReadOnlyList<SerialPortState>> _openPorts = openPorts ?? (() => SerialPortManager.Shared.Snapshot());
    private readonly Dictionary<string, PortScanResult> _results = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _scannedAt = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<DiscoveredDevice> Found => _results.Values.SelectMany(r => r.Devices).OrderBy(d => d.Port).ThenBy(d => d.UnitId).ToList();

    public async Task RunAsync(AdapterContext ctx, CancellationToken ct)
    {
        await Task.Delay(StartDelay, ctx.Clock, ct);
        while (!ct.IsCancellationRequested)
        {
            await CheckOnceAsync(ctx, ct);
            await Task.Delay(PortCheckEvery, ctx.Clock, ct);
        }
    }

    /// <summary>Một vòng: cổng biến mất → bỏ kết quả; cổng mới hoặc đến hạn → dò. Cổng đã dành cho thiết bị đã khai → không dò, bỏ kết quả cũ.</summary>
    public async Task CheckOnceAsync(AdapterContext ctx, CancellationToken ct)
    {
        var now = ctx.Clock.GetUtcNow();
        var present = _listPorts().Distinct(StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var changed = false;
        foreach (var gone in _results.Keys.Where(p => !present.Contains(p)).ToList()) { _results.Remove(gone); _scannedAt.Remove(gone); changed = true; }

        foreach (var port in present.Order(StringComparer.OrdinalIgnoreCase))
        {
            // Tính lại trước MỖI cổng: cấu hình có thể vừa đổi (vd. người dùng bấm "Thêm" trên website).
            if (ModbusDiscovery.ReservedPorts(ctx.Configuration, _openPorts()).Contains(port))
            {
                if (_results.Remove(port)) changed = true;
                _scannedAt.Remove(port);
                continue;
            }
            if (_scannedAt.TryGetValue(port, out var at) && now - at < RescanEvery) continue;
            var r = await _discovery.ScanPortAsync(port, ct);
            _scannedAt[port] = now;
            if (r.Outcome == PortScanResult.Busy && _results.ContainsKey(port)) continue; // bận tạm thời: giữ kết quả lần trước
            _results[port] = r;
            changed = true;
            if (r.Devices.Count > 0)
                ctx.Log.LogInformation("Phát hiện {Count} thiết bị trên {Port}: {Devices}", r.Devices.Count, port,
                    string.Join("; ", r.Devices.Select(d => $"{d.Kind} {d.BaudRate} {d.Parity} slave {d.UnitId}")));
        }

        if (changed || !_published)
        {
            ctx.SetStatus("found", Found);
            ctx.SetStatus("ports", _results.Values.OrderBy(r => r.Port).Select(r => new { port = r.Port, outcome = r.Outcome }).ToList());
            _published = true;
        }
        ctx.SetStatus("lastCheckAt", now);
    }

    private bool _published;
}
