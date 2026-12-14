using System.IO.Ports;
using AitoMonitoring.Collector.Core.Adapters.Seneca;
using AitoMonitoring.Collector.Core.Comm;
using AitoMonitoring.Collector.Core.Modbus;
using AitoMonitoring.Contracts.Edge;

namespace AitoMonitoring.Collector.Core.Discovery;

/// <summary>Một thiết bị Modbus RTU tìm thấy khi dò (chỉ đọc 40001–40002, và 40062 nếu là Z-8AI).</summary>
public sealed record DiscoveredDevice(
    string Port, int BaudRate, string Parity, int StopBits, int UnitId,
    string Kind, string? ProfileCode, int MachineId, int? Firmware, DateTimeOffset SeenAt);

/// <summary>Loại thiết bị nhận dạng được từ MachineID (40001).</summary>
public static class DiscoveredKinds
{
    public const string SenecaZ8Ai = "SENECA_Z8AI";
    public const string UnknownModbus = "UNKNOWN_MODBUS";

    /// <summary>Byte cao của MachineID = 0x0E → Seneca Z-8AI (MI00259; thiết bị thật 0x0E02 = Z-8AI phiên bản 2).</summary>
    public static (string Kind, string? Profile) FromMachineId(ushort id) =>
        (id >> 8) == 0x0E ? (SenecaZ8Ai, SenecaZ8AiAdapter.ProfileCode) : (UnknownModbus, null);
}

/// <summary>Kết quả dò một cổng.</summary>
public sealed record PortScanResult(string Port, string Outcome, IReadOnlyList<DiscoveredDevice> Devices, string? Error = null)
{
    public const string Found = "FOUND", NothingFound = "NOTHING", Busy = "BUSY", Missing = "MISSING";
}

/// <summary>
/// Dò thiết bị Modbus RTU trên một cổng COM (QĐ đơn giản hóa 24/11 điểm 4: "collector tự dò COM + thiết bị Modbus, chỉ đọc").
/// CHỈ FC03 đọc 40001–40002 (MachineID/Status) – không ghi thanh ghi nào. Thử các tốc độ/parity phổ biến, slave 1…<see cref="MaxUnit"/>;
/// gặp phản hồi ở tham số nào thì dò hết các slave ở đúng tham số đó rồi dừng (cùng một đường RS485 dùng chung tham số).
/// Cổng bị phần mềm khác giữ / không còn → dừng ngay (không tranh cổng).
/// </summary>
public sealed class ModbusDiscovery(Func<SerialSettings, int, IModbusTransport>? transportFactory = null, TimeProvider? clock = null)
{
    public static readonly int[] Bauds = [38400, 9600, 19200, 57600, 115200, 4800];
    public static readonly Parity[] Parities = [Parity.None, Parity.Even, Parity.Odd];
    public int MaxUnit { get; init; } = 10;
    public int TimeoutMs { get; init; } = 150;
    /// <summary>
    /// Bộ quản lý cổng RIÊNG cho việc dò (không dùng chung <see cref="SerialPortManager.Shared"/>): nếu dịch vụ đọc cần đúng cổng đang dò,
    /// nó chỉ gặp lỗi "cổng bận" tạm thời rồi tự mở lại theo backoff – không bị kẹt lỗi xung đột tham số.
    /// </summary>
    private static readonly SerialPortManager DiscoveryPorts = new(TimeProvider.System);
    private readonly Func<SerialSettings, int, IModbusTransport> _factory = transportFactory ?? ((s, t) => new ModbusRtuTransport(s, t, DiscoveryPorts));
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public async Task<PortScanResult> ScanPortAsync(string port, CancellationToken ct)
    {
        foreach (var baud in Bauds)
        foreach (var parity in Parities)
        {
            var settings = new SerialSettings(port, baud, 8, parity, StopBits.One);
            var found = new List<DiscoveredDevice>();
            await using (var t = _factory(settings, TimeoutMs))
            {
                for (var unit = 1; unit <= MaxUnit; unit++)
                {
                    ct.ThrowIfCancellationRequested();
                    var r = await t.ReadHoldingAsync((byte)unit, SenecaZ8AiAdapter.RegIdentity, 2, ct);
                    if (r.Code is CommCodes.PortNotFound or CommCodes.PortDisconnected) return new(port, PortScanResult.Missing, [], r.Error);
                    if (r.Code is CommCodes.PortInUse or CommCodes.SettingsConflict or CommCodes.ReconnectWait or CommCodes.IoError)
                        return new(port, PortScanResult.Busy, [], r.Error);
                    if (!r.Ok) continue;
                    var id = r.Registers![0];
                    var (kind, profile) = DiscoveredKinds.FromMachineId(id);
                    int? fw = null;
                    if (kind == DiscoveredKinds.SenecaZ8Ai)
                    {
                        var f = await t.ReadHoldingAsync((byte)unit, SenecaZ8AiAdapter.RegFirmware, 1, ct);
                        if (f.Ok) fw = f.Registers![0];
                    }
                    found.Add(new(port, baud, ParityText(parity), 1, unit, kind, profile, id, fw, _clock.GetUtcNow()));
                }
            }
            if (found.Count > 0) return new(port, PortScanResult.Found, found);
        }
        return new(port, PortScanResult.NothingFound, []);
    }

    public static string ParityText(Parity p) => p switch { Parity.Even => "Even", Parity.Odd => "Odd", _ => "None" };

    /// <summary>
    /// Cổng KHÔNG được dò: cổng đã khai cho thiết bị RS485 trong cấu hình máy chủ (collector đang/ sẽ đọc), cổng collector đang mở.
    /// </summary>
    public static HashSet<string> ReservedPorts(EdgeConfiguration? cfg, IEnumerable<SerialPortState> open)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in cfg?.Devices ?? [])
            if (d.Transport == Transports.Rs485 && d.ConnectionConfig is { ValueKind: System.Text.Json.JsonValueKind.Object } c
                && c.TryGetProperty("port", out var p) && p.ValueKind == System.Text.Json.JsonValueKind.String && p.GetString() is { Length: > 0 } name)
                set.Add(name.Trim());
        foreach (var s in open) if (s.IsOpen || s.Users > 0) set.Add(s.Port);
        return set;
    }
}
