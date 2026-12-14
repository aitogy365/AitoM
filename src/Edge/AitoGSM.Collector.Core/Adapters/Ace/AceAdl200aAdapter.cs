using System.Globalization;
using System.IO.Ports;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Collector.Core.Adapters.Seneca;
using AitoMonitoring.Collector.Core.Clock;
using AitoMonitoring.Collector.Core.Comm;
using AitoMonitoring.Contracts.Devices;
using AitoMonitoring.Contracts.Edge;
using Microsoft.Extensions.Logging;

namespace AitoMonitoring.Collector.Core.Adapters.Ace;

/// <summary>Kết quả một lần gửi lệnh ASCII và gom phản hồi trên một đường RS-485.</summary>
public sealed record AceExchange(IReadOnlyList<string> Lines, int Ms, int Bytes, string? ErrorCode = null, string? Error = null);

/// <summary>Đường truyền tới các ADL-200A trên MỘT cổng (một đường RS-485 – hỏi tuần tự). Tách ra để kiểm thử không cần cổng COM thật.</summary>
public interface IAceLink : IAsyncDisposable
{
    /// <summary>Gửi lệnh, gom phản hồi: dừng khi đã có dữ liệu và im lặng ≥ gapMs, khi có NAK, hoặc hết timeoutMs.</summary>
    Task<AceExchange> ExchangeAsync(string command, int timeoutMs, int gapMs, CancellationToken ct);
}

/// <summary>Cổng COM thật qua tầng cổng nối tiếp dùng chung (một cổng mở một lần, tự mở lại khi rút USB – COMM-RS485-R01).</summary>
public sealed class SerialAceLink(SerialSettings settings) : IAceLink
{
    private readonly SerialLease _lease = SerialPortManager.Shared.Acquire(settings);

    public async Task<AceExchange> ExchangeAsync(string command, int timeoutMs, int gapMs, CancellationToken ct)
    {
        try
        {
            return await _lease.ExecuteAsync(async (sp, c) =>
            {
                var buf = new AceAdl200a.LineAssembler();
                var start = Environment.TickCount64; long last = 0;
                sp.DiscardInBuffer();
                var cmd = Encoding.ASCII.GetBytes(command);
                await Task.Run(() => sp.Write(cmd, 0, cmd.Length), c);
                var chunk = new byte[4096];
                while (true)
                {
                    await Task.Delay(50, c);
                    var n = sp.BytesToRead;
                    if (n > 0)
                    {
                        var r = sp.Read(chunk, 0, Math.Min(n, chunk.Length));
                        buf.Add(chunk.AsSpan(0, r)); last = Environment.TickCount64;
                    }
                    var now = Environment.TickCount64;
                    if ((buf.Bytes > 0 && now - last >= gapMs) || buf.HasNak || now - start >= timeoutMs)
                        return new AceExchange(buf.Lines(), (int)(now - start), buf.Bytes);
                }
            }, ct);
        }
        catch (SerialCommException ex) { return new AceExchange([], 0, 0, ex.Code, ex.Message); }
    }

    public ValueTask DisposeAsync() => _lease.DisposeAsync();
}

/// <summary>
/// ACE Instrument ADL-200A đọc THẲNG qua RS-485 trên máy thu thập (B1 – chủ dự án duyệt 26/11/2026; cùng cách hỏi với chương trình Node-RED của USR-M300):
/// · đo đúng mốc chu kỳ của dự án (giờ dự án); các cổng COM chạy SONG SONG, trên một cổng hỏi LẦN LƯỢT từng logger (ID 1–7) bằng <c>&gt;&gt;?1,ID,MEA;</c>;
///   không trả lời / NAK → hỏi lại 1 lần nếu còn thời gian trong chu kỳ;
/// · phân tích dòng MES bằng <see cref="AceAdl200a"/> dùng chung với máy chủ; chỉ gửi đại lượng đã khai (mặc định tần số + nhiệt độ) của kênh đã gắn cảm biến;
///   tần số 0 / điện trở hỏng → không gửi số (không bao giờ thay bằng 0); dòng gốc luôn lưu làm bằng chứng;
/// · mỗi ngày đọc giờ logger (GDD/GTT), lệch &gt; 2 s thì chỉnh (SDD/STT + SVE) theo giờ dự án đã đồng bộ máy chủ – lệnh chỉnh giờ được mở có kiểm soát (QĐ 25/11,
///   duyệt cho máy thu thập 26/11); mỗi lệnh ghi chẩn đoán DEVICE_COMMAND (cũ/mới/xác nhận). Mọi lệnh ghi khác không gửi.
/// </summary>
public sealed class AceAdl200aAdapter(Func<SerialSettings, IAceLink>? linkFactory = null) : IDeviceAdapter
{
    public const string ParserVersion = "1.0.0";
    public string Name => "ace-adl200a";
    public const int DefaultTimeoutMs = 120_000, DefaultGapMs = 3_000;
    public static readonly TimeSpan ClockEvery = TimeSpan.FromHours(24), ClockRetry = TimeSpan.FromHours(1);
    private const int ClockTimeoutMs = 10_000, ClockGapMs = 1_000;

    private readonly Dictionary<string, (SerialSettings Settings, IAceLink Link)> _links = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Guid, DateTimeOffset> _next = [];
    private readonly Dictionary<string, DateTimeOffset> _clockOk = [], _clockTried = [];

    public async Task RunAsync(AdapterContext ctx, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var all = ctx.Configuration?.Devices.Where(d => d.ProfileCode == AceAdl200a.ProfileCode && d.Transport == Transports.Rs485).ToList() ?? [];
                var zone = MarkSchedule.Zone(ctx.Configuration?.Timezone);
                var now = ctx.Clock.GetUtcNow();
                var due = new List<(EdgeDevice Device, Settings Settings)>();
                DateTimeOffset? mark = null;
                foreach (var d in all)
                {
                    var s = Settings.From(d);
                    if (s.Error is not null)
                    {
                        if (!_next.TryGetValue(d.DataloggerId, out var retry) || now >= retry)
                        {
                            ctx.Report(EdgeDiagnosticCodes.ConfigInvalid, d.Manufacturer, d.SerialNumber, new { error = s.Error });
                            ctx.SetStatus($"{d.SerialNumber}.comm", new { code = "CONFIG_INVALID", error = s.Error });
                            _next[d.DataloggerId] = now.AddMinutes(5);
                        }
                        continue;
                    }
                    var dz = MarkSchedule.Zone(d.ProjectTimezone) ?? zone; // giờ dự án của thiết bị (máy phục vụ nhiều dự án – 28/11/2026)
                    if (!_next.TryGetValue(d.DataloggerId, out var at)) { _next[d.DataloggerId] = MarkSchedule.Next(now, s.PollSeconds, dz); continue; } // lần đầu: chờ mốc tròn
                    if (now < at) continue;
                    mark ??= at;
                    _next[d.DataloggerId] = MarkSchedule.Next(now, s.PollSeconds, dz);
                    ctx.SetStatus($"{d.SerialNumber}.nextPollAt", _next[d.DataloggerId]);
                    due.Add((d, s));
                }
                if (due.Count > 0)
                    await Task.WhenAll(due.GroupBy(x => x.Settings.Serial.Port, StringComparer.OrdinalIgnoreCase)
                        .Select(g => PortAsync(ctx, [.. g.OrderBy(x => x.Settings.Logger)], mark!.Value, MarkSchedule.Zone(g.First().Device.ProjectTimezone) ?? zone, ct)));
                ctx.SetStatus("serialPorts", SerialPortManager.Shared.Snapshot());
                var wait = TimeSpan.FromSeconds(1);
                var ids = all.Select(x => x.DataloggerId).ToHashSet();
                var dues = _next.Where(kv => ids.Contains(kv.Key)).Select(kv => kv.Value).ToList();
                if (dues.Count > 0) { var d0 = dues.Min() - ctx.Clock.GetUtcNow(); if (d0 < wait) wait = d0 < TimeSpan.FromMilliseconds(20) ? TimeSpan.FromMilliseconds(20) : d0; }
                await Task.Delay(wait, ctx.Clock, ct);
            }
        }
        finally
        {
            foreach (var (_, l) in _links.Values) await l.DisposeAsync();
        }
    }

    private async Task<IAceLink?> LinkAsync(AdapterContext ctx, EdgeDevice d, Settings s)
    {
        if (_links.TryGetValue(s.Serial.Port, out var e))
        {
            if (e.Settings == s.Serial) return e.Link;
            await e.Link.DisposeAsync(); _links.Remove(s.Serial.Port); // đổi baud/parity trên website → mở lại theo tham số mới
        }
        try
        {
            var link = linkFactory?.Invoke(s.Serial) ?? new SerialAceLink(s.Serial);
            _links[s.Serial.Port] = (s.Serial, link);
            return link;
        }
        catch (SerialCommException ex)
        {
            ctx.Report(EdgeDiagnosticCodes.ConfigInvalid, d.Manufacturer, d.SerialNumber, new { ex.Code, ex.Message });
            ctx.SetStatus($"{d.SerialNumber}.comm", new { code = ex.Code, error = ex.Message });
            return null;
        }
    }

    /// <summary>Một cổng tại một mốc: hỏi lần lượt các logger (public để kiểm thử).</summary>
    public async Task PortAsync(AdapterContext ctx, IReadOnlyList<(EdgeDevice Device, Settings Settings)> list, DateTimeOffset mark, TimeZoneInfo? zone, CancellationToken ct)
    {
        foreach (var (d, s) in list)
        {
            var link = await LinkAsync(ctx, d, s);
            if (link is null) continue;
            if (zone is not null && s.ClockSync) await ClockAsync(ctx, link, d, s, zone, ct);
            await MeasureAsync(ctx, link, d, s, mark, ct);
        }
    }

    private async Task MeasureAsync(AdapterContext ctx, IAceLink link, EdgeDevice d, Settings s, DateTimeOffset mark, CancellationToken ct)
    {
        var deadline = mark.AddSeconds(Math.Max(30, s.PollSeconds - 10));
        AceExchange ex = new([], 0, 0);
        AceParsed parsed = new([], null, []);
        var attempts = 0;
        for (var attempt = 0; attempt <= 1; attempt++) // hỏi lại 1 lần nếu còn thời gian trong chu kỳ
        {
            if (attempt > 0 && ctx.Clock.GetUtcNow().AddMilliseconds(s.TimeoutMs) > deadline) break;
            attempts++;
            ex = await link.ExchangeAsync(AceAdl200a.Command(s.Logger), s.TimeoutMs, s.GapMs, ct);
            parsed = AceAdl200a.Parse(ex.Lines, s.Logger);
            if (parsed.Readings.Count > 0 && parsed.Nak is null) break;
        }
        var code = ex.ErrorCode ?? (parsed.Nak is { } nak ? "NAK_" + nak : parsed.Readings.Count == 0 ? (ex.Bytes == 0 ? CommCodes.Timeout : "NO_READINGS") : null);
        var mapped = SenecaZ8AiAdapter.MappedChannels(ctx.Configuration, d, mark);
        var markId = mark.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var obs = new List<Observation>();
        var decoded = new List<object>();
        foreach (var r in parsed.Readings)
        {
            var (v, note) = AceAdl200a.Convert(r, s.TemperatureSensor);
            var ch = r.Channel.ToString(CultureInfo.InvariantCulture);
            var used = mapped?.Contains(ch);
            var state = v is null ? note : !s.Dimensions.Contains(v.Dimension) ? "NOT_SELECTED" : used is false ? "NOT_USED" : "OK";
            decoded.Add(new { channel = r.Channel, type = r.Type, raw = r.Raw, deviceTime = r.DeviceLocal, dimension = v?.Dimension, value = v?.Value, unit = v?.Unit, state });
            if (state != "OK") continue;
            obs.Add(new Observation(d.Manufacturer, d.SerialNumber, ch, v!.Dimension, v.Unit, v.Value, null, TimeBases.EdgeAssigned, mark, r.DeviceLocal,
                $"{d.SerialNumber}|{markId}|ch{ch}|{v.Dimension}"));
        }
        ctx.SetStatus($"{d.SerialNumber}.lastPollAt", mark);
        ctx.SetStatus($"{d.SerialNumber}.comm", new { transport = d.Transport, settings = s.Serial.ToString(), logger = s.Logger, code, error = ex.Error, measureMs = ex.Ms, elapsedMs = ex.Ms, lines = ex.Lines.Count, readings = obs.Count, attempts });
        if (code is not null && obs.Count == 0)
            ctx.Report(ex.ErrorCode is not null || ex.Bytes == 0 ? EdgeDiagnosticCodes.DeviceTimeout : EdgeDiagnosticCodes.DeviceException, d.Manufacturer, d.SerialNumber,
                new { code, ex.Error, port = s.Serial.Port, logger = s.Logger });
        else ctx.SetStatus($"{d.SerialNumber}.lastSampleAt", mark);
        await ctx.RecordAsync(Frame(d, mark, new { command = AceAdl200a.Command(s.Logger).TrimEnd('\r'), port = s.Serial.ToString(), logger = s.Logger, attempts, ms = ex.Ms,
            lines = ex.Lines.Take(200), nak = parsed.Nak, unknown = parsed.Unknown.Take(50), decoded },
            obs.Count > 0 ? RawParseStatuses.Parsed : RawParseStatuses.Rejected, code), obs, ct);
    }

    // ------------------------------------------------------------------ đồng bộ giờ ADL-200A (mỗi ngày; lệch > 2 s → SDD/STT + SVE)
    private async Task ClockAsync(AdapterContext ctx, IAceLink link, EdgeDevice d, Settings s, TimeZoneInfo zone, CancellationToken ct)
    {
        var now = ctx.Clock.GetUtcNow();
        var key = d.SerialNumber;
        if (_clockOk.TryGetValue(key, out var ok) && now - ok < ClockEvery) return;
        if (_clockTried.TryGetValue(key, out var tried) && now - tried < ClockRetry) return;
        _clockTried[key] = now;
        var gdd = await link.ExchangeAsync(AceAdl200a.Command(s.Logger, "GDD"), ClockTimeoutMs, ClockGapMs, ct);
        var gtt = await link.ExchangeAsync(AceAdl200a.Command(s.Logger, "GTT"), ClockTimeoutMs, ClockGapMs, ct);
        var serverLocal = DeviceCommandPolicy.Local(ctx.Clock.GetUtcNow(), zone);
        var dev = AceAdl200a.DeviceClock([.. gdd.Lines, .. gtt.Lines]);
        if (dev is not { } dt)
        {
            ctx.SetStatus($"{d.SerialNumber}.clock", new { state = "READ_FAILED", checkedAt = now, lines = gdd.Lines.Concat(gtt.Lines).Take(5) });
            return;
        }
        var skew = Math.Round((dt - serverLocal).TotalSeconds, 1);
        if (Math.Abs(skew) <= AceAdl200a.ClockSyncThresholdSeconds)
        {
            ctx.SetStatus($"{d.SerialNumber}.clock", new { state = "OK", deviceTime = dt, serverTime = serverLocal, skewSeconds = skew, checkedAt = now });
            _clockOk[key] = now;
            return;
        }
        var local = DeviceCommandPolicy.Local(ctx.Clock.GetUtcNow(), zone);
        var sddCmd = AceAdl200a.SetDate(s.Logger, local);
        var sdd = await link.ExchangeAsync(sddCmd, ClockTimeoutMs, ClockGapMs, ct);
        var local2 = DeviceCommandPolicy.Local(ctx.Clock.GetUtcNow(), zone);
        var sttCmd = AceAdl200a.SetTime(s.Logger, local2);
        var stt = await link.ExchangeAsync(sttCmd, ClockTimeoutMs, ClockGapMs, ct);
        // Tài liệu ACE: "Always save the parameters after setting the time and date" → SVE
        var sve = await link.ExchangeAsync(AceAdl200a.Command(s.Logger, "SVE"), ClockTimeoutMs, ClockGapMs, ct);
        var acks = new { date = AceAdl200a.IsAck(sdd.Lines, s.Logger), time = AceAdl200a.IsAck(stt.Lines, s.Logger), save = AceAdl200a.IsAck(sve.Lines, s.Logger) };
        var detail = new { command = "SET_CLOCK", by = "collector", port = s.Serial.Port, logger = s.Logger, old = dt, @new = local2, skewSeconds = skew, acks,
            sent = new[] { sddCmd.TrimEnd('\r'), sttCmd.TrimEnd('\r'), AceAdl200a.Command(s.Logger, "SVE").TrimEnd('\r') },
            replies = sdd.Lines.Concat(stt.Lines).Concat(sve.Lines).Take(20) };
        ctx.Report(EdgeDiagnosticCodes.DeviceCommand, d.Manufacturer, d.SerialNumber, detail, throttleKey: "clock|" + now.ToUnixTimeSeconds());
        await ctx.RecordAsync(Frame(d, now, detail, RawParseStatuses.Parsed, "DEVICE_COMMAND SET_CLOCK"), [], ct); // bằng chứng: lệnh gửi + phản hồi
        ctx.SetStatus($"{d.SerialNumber}.clock", new { state = acks.date && acks.time ? "SET" : "SET_NO_ACK", old = dt, @new = local2, skewSeconds = skew, acks, checkedAt = now });
        if (acks.date && acks.time) _clockOk[key] = now;
        else ctx.Log.LogWarning("ADL-200A {Serial}: chỉnh giờ chưa được xác nhận (ACK ngày {D}, giờ {T})", d.SerialNumber, acks.date, acks.time);
    }

    private RawFrame Frame(EdgeDevice d, DateTimeOffset at, object content, string status, string? note) =>
        new(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { adapter = Name, parserVersion = ParserVersion, device = d.SerialNumber, at, content })),
            "application/json", Name, ParserVersion, d.Manufacturer, d.SerialNumber, at, status, note);

    /// <summary>
    /// Tham số từ connectionConfig do website ghi (máy thu thập – RS-485): port, baudRate, parity, stopBits, unitId (ID logger 1–7 – DIP 3–5), pollSeconds
    /// (theo dự án); tùy chọn aceMeasureTimeoutMs, aceGapMs, dimensions, temperatureSensor, clockSync. Thiếu tham số cổng → lỗi cấu hình, không đoán.
    /// </summary>
    public sealed record Settings(SerialSettings Serial, int Logger, int PollSeconds, int TimeoutMs, int GapMs, IReadOnlyList<string> Dimensions, string TemperatureSensor,
        bool ClockSync, string? Error)
    {
        public static Settings From(EdgeDevice d)
        {
            static Settings Bad(string e) => new(new SerialSettings("", 0, 8, Parity.None, StopBits.One), 0, 0, 0, 0, [], "", false, e);
            if (d.ConnectionConfig is not { ValueKind: JsonValueKind.Object } c) return Bad("Thiếu cấu hình kết nối (cổng COM, ID logger) – khai ở bước Truyền tin của dự án");
            int? I(string k) => c.TryGetProperty(k, out var v) && v.TryGetInt32(out var x) ? x : null;
            string? S(string k) => c.TryGetProperty(k, out var v) ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null } : null;
            var port = S("port"); var baud = I("baudRate");
            var parity = SerialSettings.ParseParity(S("parity")); var stop = SerialSettings.ParseStopBits(S("stopBits"));
            var logger = I("unitId") ?? I("slaveId"); var poll = I("pollSeconds");
            if (string.IsNullOrWhiteSpace(port) || baud is null || parity is null || stop is null) return Bad("RS-485 cần cổng COM, baud (ACE: 38 400), parity, stop bits");
            if (logger is not (>= 1 and <= AceAdl200a.MaxLogger)) return Bad("ID logger ADL-200A 1–7 (công tắc DIP 3–5)");
            if (poll is null or < 1) return Bad("Chưa có chu kỳ đo (tần suất quan trắc của dự án)");
            var serial = new SerialSettings(port.Trim(), baud.Value, 8, parity.Value, stop.Value);
            if (serial.Validate() is { } err) return Bad(err);
            var dims = c.TryGetProperty("dimensions", out var dv) && dv.ValueKind == JsonValueKind.Array
                ? dv.EnumerateArray().Select(x => x.GetString()).OfType<string>().Where(AceAdl200a.AllDimensions.Contains).ToList() : [];
            var clockSync = !(c.TryGetProperty("clockSync", out var cs) && (cs.ValueKind == JsonValueKind.False
                || (cs.ValueKind == JsonValueKind.String && string.Equals(cs.GetString(), "false", StringComparison.OrdinalIgnoreCase))));
            return new(serial, logger.Value, Math.Max(AceAdl200a.MinPollSeconds, poll.Value), Math.Clamp(I("aceMeasureTimeoutMs") ?? DefaultTimeoutMs, 5_000, 600_000),
                Math.Clamp(I("aceGapMs") ?? DefaultGapMs, 500, 30_000), dims.Count > 0 ? dims : AceAdl200a.DefaultDimensions, S("temperatureSensor") ?? "THERMISTOR_3K",
                clockSync, null);
        }
    }
}
