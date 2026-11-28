using Microsoft.Extensions.Logging;
using AitoMonitoring.Collector.Core.Clock;
using System.Globalization;
using System.IO.Ports;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Collector.Core.Comm;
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

/// <summary>Trạng thái kênh (COMM-RS485-R01 §III): phân biệt kênh không dùng với kênh mất tín hiệu/lỗi.</summary>
public static class ChannelStates
{
    public const string Ok = "OK";
    /// <summary>Kênh tắt trong cấu hình thiết bị (FLAGS bit7 = 0).</summary>
    public const string DisabledInDevice = "DISABLED_IN_DEVICE";
    /// <summary>Kênh chưa gán cảm biến/phép đo trong AitoMonitoring (không có ánh xạ hiệu lực) – không phải lỗi.</summary>
    public const string NotUsed = "NOT_USED";
    /// <summary>Thang đo không hợp lệ (NES = NSS).</summary>
    public const string InvalidScale = "INVALID_SCALE";
    /// <summary>|N| &gt; 32000 – vượt dải đo của thiết bị.</summary>
    public const string OutOfRange = "OUT_OF_RANGE";
    /// <summary>Đầu vào dòng có mức sống (ESS &gt; 0) mà dòng đo &lt; 90 % ESS – nghi đứt vòng/mất cảm biến.</summary>
    public const string SignalLoss = "SIGNAL_LOSS";
    /// <summary>Chưa biết kênh có được dùng không (chạy kiểm tra không có cấu hình máy chủ).</summary>
    public const string UnknownMapping = "UNKNOWN_MAPPING";

    /// <summary>Phân loại thuần, tất định. mapped: true = có ánh xạ hiệu lực, false = không, null = không biết.</summary>
    public static string Classify(ChannelScale c, short n, double? electrical, bool? mapped)
    {
        if (!c.Enabled) return DisabledInDevice;
        if (mapped is false) return NotUsed;
        if (electrical is null) return InvalidScale;
        if (Math.Abs((int)n) > SenecaScale.RangeLimit) return OutOfRange;
        if (c.IsCurrent && c.Ess > 0 && electrical.Value < 0.9 * c.Ess) return SignalLoss;
        return mapped is null ? UnknownMapping : Ok;
    }
}

/// <summary>Kết quả một phiên đọc Z-8AI (dùng chung cho dịch vụ thu và công cụ kiểm tra tại chỗ).</summary>
public sealed record Z8AiSession(List<object> Trace, ushort[]? Identity, ushort[]? Firmware, ushort[]? Comm, ushort[]? Scale, ushort[]? Data,
    string? ErrorCode, string? Error, int? LastElapsedMs)
{
    public bool Complete => Identity is not null && Firmware is not null && Scale is not null && Data is not null;

    public IReadOnlyList<ChannelScale> Channels() => Scale is null ? [] : Enumerable.Range(0, 8).Select(i => new ChannelScale(i + 1,
        SenecaScale.ToInt16(Scale[6 * i]), SenecaScale.ToInt16(Scale[6 * i + 1]), SenecaScale.ToInt16(Scale[6 * i + 2]),
        SenecaScale.ToInt16(Scale[6 * i + 3]), Scale[6 * i + 5])).ToList();
}

/// <summary>
/// Adapter Seneca Z-8AI R02 (OWNER-APPROVED DESIGN). Đọc theo chu kỳ mọi datalogger có hồ sơ SENECA_Z8AI_R02 và tuyến RS485/MODBUS_TCP
/// trong cấu hình máy chủ; tham số kết nối lấy từ connectionConfig đã xác minh tại hiện trường. Chỉ FC03 (đọc) – KHÔNG ghi thiết bị.
/// Thời gian mẫu = lúc collector đọc thành công (EDGE_ASSIGNED; Z-8AI không có đồng hồ mẫu – SENECA-SRS-45).
/// </summary>
public sealed class SenecaZ8AiAdapter(Func<EdgeDevice, IModbusTransport?>? transportFactory = null) : IDeviceAdapter
{
    public const string ProfileCode = "SENECA_Z8AI_R02";
    public const string ParserVersion = "1.2.0";
    public string Name => "seneca-z8ai";

    // Địa chỉ PDU (40001 → 0) theo MI00259-3-EN, bảng thanh ghi chốt R02.
    public const ushort RegIdentity = 0, RegData = 2, RegComm = 11, RegScale = 13, RegFirmware = 61;
    private readonly Dictionary<Guid, (Settings Settings, IModbusTransport Transport)> _transports = [];
    private readonly Dictionary<Guid, DateTimeOffset> _nextPoll = [];
    private readonly Dictionary<Guid, int> _failures = [];
    /// <summary>
    /// Số lần đọc lỗi liên tiếp thì đóng hẳn cổng rồi mở lại. Sự cố 25/11 16:06: bộ chuyển USB–RS485 CH340 "treo" – cổng vẫn mở, Z-8AI vẫn sống
    /// (mở lại cổng đọc được ngay) nhưng phiên cũ chỉ còn hết thời gian chờ; trước đây chỉ mở lại khi lỗi vào/ra.
    /// </summary>
    public const int ReopenAfterFailures = 3;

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
                    // mốc đo theo giờ dự án CỦA THIẾT BỊ (máy phục vụ nhiều dự án – 28/11/2026)
                    var zone = MarkSchedule.Zone(d.ProjectTimezone ?? ctx.Configuration?.Timezone) ?? MarkSchedule.Zone(d.ClockTimezone);
                    if (due == default && settings.Error is null)
                    {
                        // lần đầu: chờ tới mốc tròn kế tiếp (QĐ 25/11 – đo đúng mốc theo giờ dự án), không đo lệch mốc
                        _nextPoll[d.DataloggerId] = MarkSchedule.Next(now, settings.PollSeconds, zone);
                        ctx.SetStatus($"{d.SerialNumber}.nextPollAt", _nextPoll[d.DataloggerId]);
                        continue;
                    }
                    if (settings.Error is not null)
                    {
                        ctx.Report(EdgeDiagnosticCodes.ConfigInvalid, d.Manufacturer, d.SerialNumber, new { error = settings.Error });
                        ctx.SetStatus($"{d.SerialNumber}.comm", new { code = "CONFIG_INVALID", error = settings.Error });
                        _nextPoll[d.DataloggerId] = now.AddMinutes(5);
                        continue;
                    }
                    _nextPoll[d.DataloggerId] = MarkSchedule.Next(now, settings.PollSeconds, zone); // mốc tròn kế tiếp – không trôi theo thời gian đọc
                    ctx.SetStatus($"{d.SerialNumber}.pollSeconds", settings.PollSeconds);
                    await PollOnceAsync(ctx, d, settings, ct);
                }
                ctx.SetStatus("serialPorts", SerialPortManager.Shared.Snapshot());
                // ngủ ĐÚNG tới mốc gần nhất (tối đa 1 s để còn nhận cấu hình mới) → đo sát mốc tròn, không trễ tới 1 s
                var wait = TimeSpan.FromSeconds(1);
                var dues = devices.Where(x => _nextPoll.ContainsKey(x.DataloggerId)).Select(x => _nextPoll[x.DataloggerId]).ToList(); // chỉ thiết bị còn trong cấu hình
                if (dues.Count > 0) { var d0 = dues.Min() - ctx.Clock.GetUtcNow(); if (d0 < wait) wait = d0 < TimeSpan.FromMilliseconds(20) ? TimeSpan.FromMilliseconds(20) : d0; }
                await Task.Delay(wait, ctx.Clock, ct);
            }
        }
        finally
        {
            foreach (var (_, t) in _transports.Values) await t.DisposeAsync();
        }
    }

    /// <summary>
    /// Một phiên đọc chỉ-FC03: 40001–40002 (MachineID, Status) → 40062–40063 (FW, Errors) → 40012–40013 (Address/Parity, Baud/Delay)
    /// → 40014–40061 (thang 8 kênh, từng kênh 6 thanh ghi) → 40003–40010 (8 giá trị). Dừng ở lần đọc lỗi đầu tiên; lưu toàn bộ hỏi/đáp.
    /// </summary>
    public static async Task<Z8AiSession> ReadSessionAsync(IModbusTransport t, byte unitId, CancellationToken ct)
    {
        var trace = new List<object>();
        string? code = null, error = null; int? elapsed = null;
        async Task<ushort[]?> Read(string what, ushort start, ushort count)
        {
            if (code is not null) return null;
            var r = await t.ReadHoldingAsync(unitId, start, count, ct);
            trace.Add(new { what, request = Convert.ToHexString(r.Request), response = Convert.ToHexString(r.Response), r.ExceptionCode, r.Code, r.Error, r.ElapsedMs });
            elapsed = r.ElapsedMs ?? elapsed;
            if (!r.Ok) { code = r.Code ?? (r.ExceptionCode is null ? CommCodes.Timeout : CommCodes.ModbusException); error = $"{what}: {r.Error}"; }
            return r.Registers;
        }
        var ident = await Read("identity_status_40001", RegIdentity, 2);
        var fw = await Read("firmware_errors_40062", RegFirmware, 2);
        var comm = await Read("address_baud_40012", RegComm, 2);
        // Thang đo đọc THEO KÊNH (6 thanh ghi/lần): Z-8AI thật từ chối đọc 48 thanh ghi một lần (exception 2) – kiểm trên thiết bị 24/11/2026,
        // giới hạn quan sát được 12 thanh ghi/lần đạt, 16 lỗi.
        ushort[]? scale = new ushort[48];
        for (var ch = 0; ch < 8 && scale is not null; ch++)
        {
            var part = await Read($"scale_ch{ch + 1}_{40014 + 6 * ch}", (ushort)(RegScale + 6 * ch), 6);
            if (part is null) scale = null; else Array.Copy(part, 0, scale, 6 * ch, 6);
        }
        var data = await Read("inputs_40003_40010", RegData, 8);
        return new(trace, ident, fw, comm, scale, data, code, error, elapsed);
    }

    /// <summary>Một chu kỳ đọc của dịch vụ: phiên đọc → phân loại kênh → quan sát cho kênh đang dùng. Lưu bản tin gốc cả khi lỗi.</summary>
    public async Task PollOnceAsync(AdapterContext ctx, EdgeDevice d, Settings s, CancellationToken ct)
    {
        // Tham số kết nối đổi trên máy chủ (vd. đổi cổng COM) → đóng kết nối cũ, mở theo tham số mới.
        if (!_transports.TryGetValue(d.DataloggerId, out var entry) || entry.Settings != s)
        {
            if (entry.Transport is not null) await entry.Transport.DisposeAsync();
            entry = (s, transportFactory?.Invoke(d) ?? s.CreateTransport());
            _transports[d.DataloggerId] = entry;
        }
        var session = await ReadSessionAsync(entry.Transport, s.UnitId, ct);
        var observedAt = ctx.Clock.GetUtcNow();
        ctx.SetStatus($"{d.SerialNumber}.lastPollAt", observedAt);
        ctx.SetStatus($"{d.SerialNumber}.comm", new { transport = d.Transport, settings = s.Describe(), unitId = s.UnitId, code = session.ErrorCode, error = session.Error, elapsedMs = session.LastElapsedMs });

        if (!session.Complete)
        {
            _failures[d.DataloggerId] = _failures.GetValueOrDefault(d.DataloggerId) + 1;
            if (_failures[d.DataloggerId] >= ReopenAfterFailures && _transports.Remove(d.DataloggerId, out var stale))
            {
                await stale.Transport.DisposeAsync(); // trả cổng → lần đọc sau mở lại cổng mới
                _failures[d.DataloggerId] = 0;
                ctx.SetStatus($"{d.SerialNumber}.reopenedAt", observedAt);
                ctx.Log.LogWarning("Z-8AI {Serial}: {N} lần đọc lỗi liên tiếp – đóng và mở lại cổng {Port}", d.SerialNumber, ReopenAfterFailures, s.Describe());
            }
            ctx.Report(session.ErrorCode == CommCodes.ModbusException ? EdgeDiagnosticCodes.DeviceException : EdgeDiagnosticCodes.DeviceTimeout,
                d.Manufacturer, d.SerialNumber, new { session.ErrorCode, session.Error });
            ctx.SetStatus($"{d.SerialNumber}.lastError", session.Error);
            // Vẫn lưu bản tin lỗi làm bằng chứng phiên đọc; không tạo mẫu giả (SENECA-SRS-47).
            await ctx.RecordAsync(Frame(d, observedAt, session.Trace, null, RawParseStatuses.Rejected, $"{session.ErrorCode}: {session.Error}"), [], ct);
            return;
        }

        _failures[d.DataloggerId] = 0;
        var ident = session.Identity!; var fw = session.Firmware!; var data = session.Data!;
        var status = ident[1]; var errors = fw[1];
        var suspect = (status & 0xE000) != 0 || errors != 0; // bit15 chung, bit14 cấu hình, bit13 EEPROM; Errors ≠ 0
        var mapped = MappedChannels(ctx.Configuration, d, observedAt);

        var cycleId = observedAt.UtcDateTime.ToString("yyyyMMdd'T'HHmmss.fff'Z'", CultureInfo.InvariantCulture);
        var obs = new List<Observation>();
        var channelStates = new List<object>();
        foreach (var c in session.Channels())
        {
            var n = SenecaScale.ToInt16(data[c.Channel - 1]);
            var e = SenecaScale.Electrical(n, c.Ess, c.Ees, c.Nss, c.Nes);
            var state = ChannelStates.Classify(c, n, e, mapped?.Contains(c.Channel.ToString(CultureInfo.InvariantCulture)));
            channelStates.Add(new { channel = c.Channel, state, type = c.IsCurrent ? "current" : "voltage", n, electrical = e, unit = c.IsCurrent ? "µA" : "mV" });
            if (state == ChannelStates.InvalidScale)
                ctx.Report(EdgeDiagnosticCodes.ConfigInvalid, d.Manufacturer, d.SerialNumber, new { channel = c.Channel, error = "INVALID_SCALE NES=NSS" });
            // Kênh tắt / chưa dùng / thang lỗi: không gửi số (không tạo 0); bản tin gốc vẫn giữ đủ 8 giá trị.
            if (state is ChannelStates.DisabledInDevice or ChannelStates.NotUsed or ChannelStates.InvalidScale) continue;
            var notes = new List<string>();
            if (suspect) notes.Add($"DEV_STATUS_{status:X4}_ERR_{errors:X4}");
            if (state == ChannelStates.OutOfRange) notes.Add("N_OUT_OF_RANGE");
            if (state == ChannelStates.SignalLoss) notes.Add("SIGNAL_LOSS_SUSPECT");
            obs.Add(new Observation(d.Manufacturer, d.SerialNumber, c.Channel.ToString(CultureInfo.InvariantCulture),
                c.IsCurrent ? Dimensions.Current : Dimensions.Voltage, c.IsCurrent ? "mA" : "V", e!.Value / 1000.0, null,
                TimeBases.EdgeAssigned, observedAt, null, $"{d.SerialNumber}|{cycleId}|ch{c.Channel}", notes.Count == 0 ? null : string.Join(";", notes)));
        }

        var summary = new
        {
            machineId = ident[0], status, firmware = fw[0], errors, address_parity = session.Comm?[0], baud_delay = session.Comm?[1],
            channels = session.Channels().Select(c => new { c.Channel, c.Enabled, type = c.IsCurrent ? "current_uA" : "voltage_mV", c.Ess, c.Ees, c.Nss, c.Nes, c.Flags, n = SenecaScale.ToInt16(data[c.Channel - 1]) }),
            channelStates,
        };
        await ctx.RecordAsync(Frame(d, observedAt, session.Trace, summary, RawParseStatuses.Parsed, null), obs, ct);
        ctx.SetStatus($"{d.SerialNumber}.channels", channelStates);
        ctx.SetStatus($"{d.SerialNumber}.lastSampleAt", observedAt);
        ctx.SetStatus($"{d.SerialNumber}.lastError", null);
    }

    /// <summary>Mã kênh có ánh xạ tín hiệu → phép đo đang hiệu lực (kênh "đang dùng"). Không có ánh xạ = chưa gán cảm biến. null = chưa có cấu hình máy chủ (chưa biết).</summary>
    public static HashSet<string>? MappedChannels(EdgeConfiguration? cfg, EdgeDevice d, DateTimeOffset at)
    {
        if (cfg is null) return null;
        var ids = cfg.Signals.Where(s => s.DataloggerId == d.DataloggerId && s.ChannelId is not null && s.EffectiveFrom <= at && (s.EffectiveTo is null || at < s.EffectiveTo))
            .Select(s => s.ChannelId!.Value).ToHashSet();
        return d.Channels.Where(c => ids.Contains(c.ChannelId)).Select(c => c.ChannelCode).ToHashSet(StringComparer.Ordinal);
    }

    private RawFrame Frame(EdgeDevice d, DateTimeOffset at, List<object> trace, object? decoded, string status, string? note) =>
        new(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { adapter = Name, parserVersion = ParserVersion, device = d.SerialNumber, observedAt = at, transport = d.Transport, frames = trace, decoded })),
            "application/json", Name, ParserVersion, d.Manufacturer, d.SerialNumber, at, status, note);

    /// <summary>
    /// Tham số kết nối từ connectionConfig – KHÔNG có giá trị mặc định cho cổng/baud/parity/stop bits/slave/host (ICD-03 §4).
    /// dataBits: Modbus RTU cố định 8 theo chuẩn (Modbus over Serial Line §2.5.1); nếu khai báo khác 8 → lỗi cấu hình.
    /// </summary>
    public sealed record Settings(string Transport, byte UnitId, int PollSeconds, int TimeoutMs, string? Port, int Baud, Parity Parity, StopBits StopBits, string? Host, int TcpPort, string? Error,
        int DataBits = 8)
    {
        public SerialSettings Serial => new(Port ?? "", Baud, DataBits, Parity, StopBits);

        public IModbusTransport CreateTransport() => Transport == Transports.Rs485
            ? new ModbusRtuTransport(Serial, TimeoutMs)
            : new ModbusTcpTransport(Host!, TcpPort, TimeoutMs);

        public string Describe() => Transport == Transports.Rs485 ? Serial.ToString() : $"{Host}:{TcpPort}";

        public static Settings From(EdgeDevice d)
        {
            static Settings Bad(string e) => new("", 0, 0, 0, null, 0, Parity.None, StopBits.One, null, 0, e);
            if (d.ConnectionConfig is not { ValueKind: JsonValueKind.Object } c) return Bad("Thiếu connectionConfig");
            int? I(string k) => c.TryGetProperty(k, out var v) && v.TryGetInt32(out var x) ? x : null;
            string? S(string k) => c.TryGetProperty(k, out var v) ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null } : null;
            var unit = I("unitId"); var poll = I("pollSeconds"); var timeout = I("timeoutMs");
            if (unit is null or < 1 or > 247) return Bad("unitId (1–247) chưa khai báo");
            if (poll is null or < 1) return Bad("pollSeconds chưa khai báo");
            if (timeout is null or < 50 or > 10000) return Bad("timeoutMs (50–10000) chưa khai báo");
            if (d.Transport == Transports.Rs485)
            {
                var port = S("port"); var baud = I("baudRate");
                var parity = SerialSettings.ParseParity(S("parity"));
                var stop = SerialSettings.ParseStopBits(S("stopBits"));
                var dataBits = I("dataBits") ?? 8;
                if (string.IsNullOrWhiteSpace(port) || baud is null || parity is null || stop is null)
                    return Bad("RS485 cần port, baudRate, parity (None/Even/Odd), stopBits (1/2) đã xác minh tại hiện trường");
                if (dataBits != 8) return Bad("Modbus RTU yêu cầu dataBits = 8 (Modbus over Serial Line §2.5.1)");
                var st = new Settings(d.Transport, (byte)unit, poll.Value, timeout.Value, port.Trim(), baud.Value, parity.Value, stop.Value, null, 0, null, dataBits);
                return st.Serial.Validate() is { } err ? Bad(err) : st;
            }
            var host = S("host"); var tcpPort = I("tcpPort");
            if (string.IsNullOrWhiteSpace(host) || tcpPort is null or < 1 or > 65535) return Bad("MODBUS_TCP cần host và tcpPort của Z-KEY (LAN/VPN)");
            return new(d.Transport!, (byte)unit, poll.Value, timeout.Value, null, 0, Parity.None, StopBits.One, host, tcpPort.Value, null);
        }
    }
}
