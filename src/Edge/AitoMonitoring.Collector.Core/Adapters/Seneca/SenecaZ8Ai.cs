using System.Globalization;
using System.IO.Ports;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Collector.Core.Modbus;
using AitoMonitoring.Contracts.Edge;

namespace AitoMonitoring.Collector.Core.Adapters.Seneca;

/// <summary>Cấu hình thang đo một kênh đọc từ thiết bị (SENECA-ICD-23/24).</summary>
public sealed record ChannelScale(int Channel, short Ess, short Ees, short Nss, short Nes, ushort Flags)
{
    public bool Enabled => (Flags & 0x80) != 0;
    public bool IsCurrent => (Flags & 0x01) != 0;
    public int SamplingBits => (Flags & 0x0C) >> 2;
}

/// <summary>
/// Quy đổi chuẩn hóa → đại lượng điện (SENECA-SRS-26; ICD D4): E = ESS + (N−NSS)×(EES−ESS)/(NES−NSS); ESS/EES tính bằng mV (áp) hoặc µA (dòng).
/// Không phải công thức kỹ thuật của cảm biến (đó là G3). NES = NSS → INVALID_SCALE (không công bố giá trị).
/// </summary>
public static class SenecaScale
{
    public const int RangeLimit = 32000;

    public static short ToInt16(ushort u) => unchecked((short)u);

    public static double? Electrical(short n, short ess, short ees, short nss, short nes) =>
        nes == nss ? null : ess + (double)(n - nss) * (ees - ess) / (nes - nss);
}

/// <summary>
/// Adapter Seneca Z-8AI R02 (OWNER-APPROVED DESIGN). Đọc theo chu kỳ mọi datalogger có hồ sơ SENECA_Z8AI_R02 và tuyến RS485/MODBUS_TCP
/// trong cấu hình máy chủ; tham số kết nối lấy từ connectionConfig đã xác minh tại hiện trường. Chỉ FC03 (đọc) – không ghi thiết bị.
/// Thời gian mẫu = lúc collector đọc thành công (EDGE_ASSIGNED; Z-8AI không có đồng hồ mẫu – SENECA-SRS-45).
/// </summary>
public sealed class SenecaZ8AiAdapter(Func<EdgeDevice, IModbusTransport?>? transportFactory = null) : IDeviceAdapter
{
    public const string ProfileCode = "SENECA_Z8AI_R02";
    public const string ParserVersion = "1.0.0";
    public string Name => "seneca-z8ai";

    // Địa chỉ PDU (40001 → 0) theo MI00259-3-EN, bảng thanh ghi chốt R02.
    private const ushort RegIdentity = 0, RegData = 2, RegComm = 11, RegScale = 13, RegFirmware = 61;
    private readonly Dictionary<Guid, (Settings Settings, IModbusTransport Transport)> _transports = [];
    private readonly Dictionary<Guid, DateTimeOffset> _nextPoll = [];

    public async Task RunAsync(AdapterContext ctx, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var devices = ctx.Configuration?.Devices.Where(d => d.ProfileCode == ProfileCode && d.Transport is Transports.Rs485 or Transports.ModbusTcp).ToList() ?? [];
                foreach (var d in devices)
                {
                    var now = ctx.Clock.GetUtcNow();
                    if (_nextPoll.TryGetValue(d.DataloggerId, out var due) && now < due) continue;
                    var settings = Settings.From(d);
                    if (settings.Error is not null)
                    {
                        ctx.Report(EdgeDiagnosticCodes.ConfigInvalid, d.Manufacturer, d.SerialNumber, new { error = settings.Error });
                        _nextPoll[d.DataloggerId] = now.AddMinutes(5);
                        continue;
                    }
                    _nextPoll[d.DataloggerId] = now.AddSeconds(settings.PollSeconds);
                    await PollOnceAsync(ctx, d, settings, ct);
                }
                await Task.Delay(TimeSpan.FromSeconds(1), ctx.Clock, ct);
            }
        }
        finally
        {
            foreach (var (_, t) in _transports.Values) await t.DisposeAsync();
        }
    }

    /// <summary>Một chu kỳ đọc: danh tính/trạng thái → thang đo 8 kênh → 8 giá trị. Lưu toàn bộ hỏi/đáp làm bản tin gốc.</summary>
    public async Task PollOnceAsync(AdapterContext ctx, EdgeDevice d, Settings s, CancellationToken ct)
    {
        // Tham số kết nối đổi trên máy chủ (vd. đổi cổng COM) → đóng kết nối cũ, mở theo tham số mới.
        if (!_transports.TryGetValue(d.DataloggerId, out var entry) || entry.Settings != s)
        {
            if (entry.Transport is not null) await entry.Transport.DisposeAsync();
            entry = (s, transportFactory?.Invoke(d) ?? s.CreateTransport());
            _transports[d.DataloggerId] = entry;
        }
        var t = entry.Transport;
        var trace = new List<object>();
        async Task<ushort[]?> Read(string what, ushort start, ushort count)
        {
            var r = await t.ReadHoldingAsync(s.UnitId, start, count, ct);
            trace.Add(new { what, request = Convert.ToHexString(r.Request), response = Convert.ToHexString(r.Response), r.ExceptionCode, r.Error });
            if (!r.Ok)
                ctx.Report(r.ExceptionCode is null ? EdgeDiagnosticCodes.DeviceTimeout : EdgeDiagnosticCodes.DeviceException, d.Manufacturer, d.SerialNumber,
                    new { what, r.ExceptionCode, r.Error });
            return r.Registers;
        }

        var ident = await Read("identity_status_40001", RegIdentity, 2);
        var fw = ident is null ? null : await Read("firmware_errors_40062", RegFirmware, 2);
        var comm = ident is null ? null : await Read("address_baud_40012", RegComm, 2);
        var scale = fw is null ? null : await Read("scale_40014_40061", RegScale, 48);
        var data = scale is null ? null : await Read("inputs_40003_40010", RegData, 8);
        var observedAt = ctx.Clock.GetUtcNow();

        ctx.SetStatus($"{d.SerialNumber}.lastPollAt", observedAt);
        if (data is null || scale is null || ident is null || fw is null)
        {
            ctx.SetStatus($"{d.SerialNumber}.lastError", "Không đọc đủ thanh ghi");
            // Vẫn lưu bản tin lỗi làm bằng chứng phiên đọc; không tạo mẫu giả (SENECA-SRS-47).
            await ctx.RecordAsync(Frame(d, observedAt, trace, null, RawParseStatuses.Rejected, "Đọc thất bại"), [], ct);
            return;
        }

        var status = ident[1]; var errors = fw[1];
        var suspect = (status & 0xE000) != 0 || errors != 0; // bit15 chung, bit14 cấu hình, bit13 EEPROM; Errors ≠ 0
        var channels = Enumerable.Range(0, 8).Select(i => new ChannelScale(i + 1,
            SenecaScale.ToInt16(scale[6 * i]), SenecaScale.ToInt16(scale[6 * i + 1]), SenecaScale.ToInt16(scale[6 * i + 2]),
            SenecaScale.ToInt16(scale[6 * i + 3]), scale[6 * i + 5])).ToList();

        var cycleId = observedAt.UtcDateTime.ToString("yyyyMMdd'T'HHmmss.fff'Z'", CultureInfo.InvariantCulture);
        var obs = new List<Observation>();
        foreach (var c in channels)
        {
            if (!c.Enabled) continue; // kênh tắt: không có số liệu, không tạo 0
            var n = SenecaScale.ToInt16(data[c.Channel - 1]);
            var e = SenecaScale.Electrical(n, c.Ess, c.Ees, c.Nss, c.Nes);
            if (e is null)
            {
                ctx.Report(EdgeDiagnosticCodes.ConfigInvalid, d.Manufacturer, d.SerialNumber, new { channel = c.Channel, error = "INVALID_SCALE NES=NSS" });
                continue; // thang bất hợp lệ → không công bố giá trị điện (SENECA-SRS-50)
            }
            var notes = new List<string>();
            if (suspect) notes.Add($"DEV_STATUS_{status:X4}_ERR_{errors:X4}");
            if (Math.Abs((int)n) > SenecaScale.RangeLimit) notes.Add("N_OUT_OF_RANGE");
            obs.Add(new Observation(d.Manufacturer, d.SerialNumber, c.Channel.ToString(CultureInfo.InvariantCulture),
                c.IsCurrent ? Dimensions.Current : Dimensions.Voltage, c.IsCurrent ? "mA" : "V", e.Value / 1000.0, null,
                TimeBases.EdgeAssigned, observedAt, null, $"{d.SerialNumber}|{cycleId}|ch{c.Channel}", notes.Count == 0 ? null : string.Join(";", notes)));
        }

        var summary = new
        {
            machineId = ident[0], status, firmware = fw[0], errors, address_parity = comm?[0], baud_delay = comm?[1],
            channels = channels.Select(c => new { c.Channel, c.Enabled, type = c.IsCurrent ? "current_uA" : "voltage_mV", c.Ess, c.Ees, c.Nss, c.Nes, c.Flags, n = SenecaScale.ToInt16(data[c.Channel - 1]) }),
        };
        await ctx.RecordAsync(Frame(d, observedAt, trace, summary, RawParseStatuses.Parsed, null), obs, ct);
        ctx.SetStatus($"{d.SerialNumber}.lastSampleAt", observedAt);
        ctx.SetStatus($"{d.SerialNumber}.lastError", null);
    }

    private RawFrame Frame(EdgeDevice d, DateTimeOffset at, List<object> trace, object? decoded, string status, string? note) =>
        new(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { adapter = Name, parserVersion = ParserVersion, device = d.SerialNumber, observedAt = at, transport = d.Transport, frames = trace, decoded })),
            "application/json", Name, ParserVersion, d.Manufacturer, d.SerialNumber, at, status, note);

    /// <summary>Tham số kết nối từ connectionConfig – KHÔNG có giá trị mặc định cho baud/parity/slave/host (ICD-03 §4).</summary>
    public sealed record Settings(string Transport, byte UnitId, int PollSeconds, int TimeoutMs, string? Port, int Baud, Parity Parity, StopBits StopBits, string? Host, int TcpPort, string? Error)
    {
        public IModbusTransport CreateTransport() => Transport == Transports.Rs485
            ? new ModbusRtuTransport(Port!, Baud, Parity, StopBits, TimeoutMs)
            : new ModbusTcpTransport(Host!, TcpPort, TimeoutMs);

        public static Settings From(EdgeDevice d)
        {
            static Settings Bad(string e) => new("", 0, 0, 0, null, 0, Parity.None, StopBits.One, null, 0, e);
            if (d.ConnectionConfig is not { ValueKind: JsonValueKind.Object } c) return Bad("Thiếu connectionConfig");
            int? I(string k) => c.TryGetProperty(k, out var v) && v.TryGetInt32(out var x) ? x : null;
            string? S(string k) => c.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            var unit = I("unitId"); var poll = I("pollSeconds"); var timeout = I("timeoutMs");
            if (unit is null or < 1 or > 247) return Bad("unitId (1–247) chưa khai báo");
            if (poll is null or < 1) return Bad("pollSeconds chưa khai báo");
            if (timeout is null or < 50 or > 10000) return Bad("timeoutMs (50–10000) chưa khai báo");
            if (d.Transport == Transports.Rs485)
            {
                var port = S("port"); var baud = I("baudRate");
                var parity = S("parity") switch { "None" => (Parity?)Parity.None, "Even" => Parity.Even, "Odd" => Parity.Odd, _ => null };
                var stop = I("stopBits") switch { 1 => (StopBits?)StopBits.One, 2 => StopBits.Two, _ => null };
                if (string.IsNullOrWhiteSpace(port) || baud is null || parity is null || stop is null)
                    return Bad("RS485 cần port, baudRate, parity (None/Even/Odd), stopBits (1/2) đã xác minh tại hiện trường");
                return new(d.Transport, (byte)unit, poll.Value, timeout.Value, port, baud.Value, parity.Value, stop.Value, null, 0, null);
            }
            var host = S("host"); var tcpPort = I("tcpPort");
            if (string.IsNullOrWhiteSpace(host) || tcpPort is null or < 1 or > 65535) return Bad("MODBUS_TCP cần host và tcpPort của Z-KEY (LAN/VPN)");
            return new(d.Transport!, (byte)unit, poll.Value, timeout.Value, null, 0, Parity.None, StopBits.One, host, tcpPort.Value, null);
        }
    }
}
