using System.IO.Ports;
using System.Text.Json;
using AitoMonitoring.Collector.Core;
using AitoMonitoring.Collector.Core.Comm;
using AitoMonitoring.Collector.Core.Discovery;
using AitoMonitoring.Collector.Core.Modbus;
using AitoMonitoring.Collector.Core.Spool;
using AitoMonitoring.Contracts.Edge;
using Microsoft.Extensions.Logging.Abstractions;

namespace AitoMonitoring.Collector.Tests;

/// <summary>
/// Đường RS485 giả: các thiết bị trả lời ở đúng (cổng, baud, parity, slave). Ghi lại mọi lần đọc để kiểm "chỉ đọc FC03".
/// Dữ liệu HƯ CẤU.
/// </summary>
public sealed class FakeBus
{
    public Dictionary<(string Port, int Baud, Parity Parity, int Unit), ushort[]> Devices { get; } = [];
    public HashSet<string> BusyPorts { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> MissingPorts { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<(string Port, int Baud, Parity Parity, byte Unit, ushort Start, ushort Count)> Reads { get; } = [];

    public IModbusTransport Open(SerialSettings s, int timeoutMs) => new Transport(this, s);

    private sealed class Transport(FakeBus bus, SerialSettings s) : IModbusTransport
    {
        public Task<ModbusRead> ReadHoldingAsync(byte unit, ushort start, ushort count, CancellationToken ct)
        {
            var req = ModbusFrames.RtuReadHolding(unit, start, count);
            bus.Reads.Add((s.Port, s.BaudRate, s.Parity, unit, start, count));
            if (bus.MissingPorts.Contains(s.Port)) return Task.FromResult(new ModbusRead(null, req, [], null, "không có cổng", CommCodes.PortNotFound));
            if (bus.BusyPorts.Contains(s.Port)) return Task.FromResult(new ModbusRead(null, req, [], null, "cổng bận", CommCodes.PortInUse));
            if (!bus.Devices.TryGetValue((s.Port, s.BaudRate, s.Parity, unit), out var regs))
                return Task.FromResult(new ModbusRead(null, req, [], null, "timeout", CommCodes.Timeout));
            return Task.FromResult(new ModbusRead(regs.AsSpan(start, count).ToArray(), req, [unit, 3], null, null));
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    public static ushort[] Z8Ai(ushort machineId = 0x0E02, ushort fw = 0x02F4)
    {
        var r = new ushort[64]; r[0] = machineId; r[61] = fw; return r;
    }
}

public sealed class DiscoveryTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aito-discovery-test-" + Guid.NewGuid().ToString("N"));
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 11, 25, 2, 0, 0, TimeSpan.Zero));
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private ModbusDiscovery Disc(FakeBus bus) => new(bus.Open, _clock) { MaxUnit = 4 };

    [Fact]
    public async Task DoCong_TimThayZ8Ai_DungThamSo_ChiDocFc03()
    {
        var bus = new FakeBus();
        bus.Devices[("COM4", 19200, Parity.Even, 3)] = FakeBus.Z8Ai();
        var r = await Disc(bus).ScanPortAsync("COM4", default);

        Assert.Equal(PortScanResult.Found, r.Outcome);
        var d = Assert.Single(r.Devices);
        Assert.Equal(("COM4", 19200, "Even", 1, 3), (d.Port, d.BaudRate, d.Parity, d.StopBits, d.UnitId));
        Assert.Equal(DiscoveredKinds.SenecaZ8Ai, d.Kind);
        Assert.Equal("SENECA_Z8AI_R02", d.ProfileCode);
        Assert.Equal(0x0E02, d.MachineId);
        Assert.Equal(0x02F4, d.Firmware);
        // Chỉ đọc 40001–40002 (và 40062 khi là Z-8AI); dừng ở tham số tìm thấy (không thử 57600/115200/4800).
        Assert.All(bus.Reads, x => Assert.True((x.Start, x.Count) is (0, 2) or (61, 1)));
        Assert.DoesNotContain(bus.Reads, x => x.Baud is 57600 or 115200 or 4800);
    }

    [Fact]
    public async Task DoCong_NhieuSlaveCungDuong_ThietBiLa()
    {
        var bus = new FakeBus();
        bus.Devices[("COM5", 38400, Parity.None, 1)] = FakeBus.Z8Ai();
        bus.Devices[("COM5", 38400, Parity.None, 2)] = FakeBus.Z8Ai(machineId: 0x2201);
        var r = await Disc(bus).ScanPortAsync("COM5", default);

        Assert.Equal(2, r.Devices.Count);
        Assert.Equal(DiscoveredKinds.UnknownModbus, r.Devices[1].Kind);
        Assert.Null(r.Devices[1].ProfileCode);
        Assert.Null(r.Devices[1].Firmware);
        Assert.Equal(1 * 4 + 1, bus.Reads.Count); // một tham số × 4 slave + 1 lần đọc firmware Z-8AI
    }

    [Fact]
    public async Task DoCong_BanHoacMat_DungNgay()
    {
        var bus = new FakeBus();
        bus.BusyPorts.Add("COM1"); bus.MissingPorts.Add("COM2");
        var busy = await Disc(bus).ScanPortAsync("COM1", default);
        var missing = await Disc(bus).ScanPortAsync("COM2", default);
        Assert.Equal(PortScanResult.Busy, busy.Outcome);
        Assert.Equal(PortScanResult.Missing, missing.Outcome);
        Assert.Equal(2, bus.Reads.Count); // không tranh cổng: một lần thử rồi thôi
        var none = await Disc(bus).ScanPortAsync("COM9", default);
        Assert.Equal(PortScanResult.NothingFound, none.Outcome);
        Assert.Equal(2 + ModbusDiscovery.Bauds.Length * ModbusDiscovery.Parities.Length * 4, bus.Reads.Count);
    }

    [Fact]
    public void CongDaKhai_KhongDo()
    {
        var conn = JsonDocument.Parse("""{"port":"COM3","baudRate":38400,"parity":"None","stopBits":1,"unitId":1,"pollSeconds":60,"timeoutMs":500}""").RootElement;
        var cfg = Cfg(new EdgeDevice(Guid.NewGuid(), "Seneca", "Z-8AI", "123", "active", "SENECA_Z8AI_R02", "APPROVED", null, null, Transports.Rs485, conn, null, []));
        var open = new[] { new SerialPortState("COM7", "COM7 9600 8N1", true, 1, null, null, null, null, 0) };
        var set = ModbusDiscovery.ReservedPorts(cfg, open);
        Assert.Equal(["COM3", "COM7"], set.Order().ToArray());
        Assert.Empty(ModbusDiscovery.ReservedPorts(null, []));
    }

    [Fact]
    public async Task VongDo_CongMoi_DoNgay_CongDaKhai_BoKetQua_GuiKemHeartbeat()
    {
        var bus = new FakeBus();
        bus.Devices[("COM4", 38400, Parity.None, 1)] = FakeBus.Z8Ai();
        var ports = new List<string> { "COM4" };
        var (engine, spool, platform) = Engine();
        using var _ = spool;
        var adapter = new DiscoveryAdapter(Disc(bus), () => ports, () => []);
        var ctx = new AdapterContext(engine, adapter.Name);

        await adapter.CheckOnceAsync(ctx, default);
        var found = Assert.IsAssignableFrom<IReadOnlyList<DiscoveredDevice>>(engine.AdapterStatus["discovery.found"]);
        Assert.Equal("COM4", Assert.Single(found).Port);

        // Chưa đến hạn dò lại → không đọc thêm.
        var reads = bus.Reads.Count;
        await adapter.CheckOnceAsync(ctx, default);
        Assert.Equal(reads, bus.Reads.Count);

        // Cắm thêm bộ chuyển (COM6, không có thiết bị) → dò ngay cổng mới, giữ kết quả COM4.
        ports.Add("COM6");
        await adapter.CheckOnceAsync(ctx, default);
        Assert.Contains(bus.Reads, x => x.Port == "COM6");
        Assert.Single((IReadOnlyList<DiscoveredDevice>)engine.AdapterStatus["discovery.found"]!);

        // Người dùng bấm "Thêm" → cấu hình máy chủ khai COM4 → bỏ kết quả, không dò COM4 nữa.
        var conn = JsonDocument.Parse("""{"port":"COM4","baudRate":38400,"parity":"None","stopBits":1,"unitId":1,"pollSeconds":60,"timeoutMs":500}""").RootElement;
        platform.Config = Cfg(new EdgeDevice(Guid.NewGuid(), "Seneca", "Z-8AI", "123", "active", "SENECA_Z8AI_R02", "APPROVED", null, null, Transports.Rs485, conn, null, []));
        await engine.RefreshConfigurationAsync(default);
        _clock.Now += TimeSpan.FromMinutes(11);
        reads = bus.Reads.Count;
        await adapter.CheckOnceAsync(ctx, default);
        Assert.Empty((IReadOnlyList<DiscoveredDevice>)engine.AdapterStatus["discovery.found"]!);
        Assert.DoesNotContain(bus.Reads.Skip(reads), x => x.Port == "COM4");

        // Rút bộ chuyển COM6 → bỏ cổng khỏi danh sách.
        ports.Remove("COM6");
        await adapter.CheckOnceAsync(ctx, default);
        var heartbeat = JsonSerializer.Serialize(engine.AdapterStatus["discovery.ports"]);
        Assert.DoesNotContain("COM6", heartbeat);
    }

    [Fact]
    public async Task VongDo_CongBanTamThoi_GiuKetQuaCu()
    {
        var bus = new FakeBus();
        bus.Devices[("COM4", 38400, Parity.None, 1)] = FakeBus.Z8Ai();
        var (engine, spool, _) = Engine();
        using var __ = spool;
        var adapter = new DiscoveryAdapter(Disc(bus), () => ["COM4"], () => []);
        var ctx = new AdapterContext(engine, adapter.Name);
        await adapter.CheckOnceAsync(ctx, default);
        bus.BusyPorts.Add("COM4");
        _clock.Now += TimeSpan.FromMinutes(11);
        await adapter.CheckOnceAsync(ctx, default);
        Assert.Single((IReadOnlyList<DiscoveredDevice>)engine.AdapterStatus["discovery.found"]!);
    }

    private static EdgeConfiguration Cfg(params EdgeDevice[] devices) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow, devices, []);

    private (CollectorEngine Engine, SpoolStore Spool, FakePlatform Platform) Engine()
    {
        var s = new SpoolStore(Path.Combine(_dir, "s.db"), 1L << 30, _clock);
        var p = new FakePlatform(Cfg());
        return (new CollectorEngine(s, p, new CollectorOptions(), _clock, NullLogger.Instance, "test"), s, p);
    }
}
