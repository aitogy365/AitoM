using System.Globalization;
using System.Net;
using System.Text;
using AitoMonitoring.Collector.Core.Modbus;
using AitoMonitoring.Contracts.Edge;

namespace AitoMonitoring.Collector.Core.Adapters.Geositer;

/// <summary>Bản tin SL651 ASCII đã tách và kiểm CRC (GEO-R03-ICD-01…03).</summary>
public sealed record Sl651Frame(byte[] Bytes, string CentralAddress, string StationAddress, string Password, string FunctionCode, bool Uplink,
    string Body, byte EndChar);

/// <summary>Báo cáo đã giải nghĩa: TT (giờ đồng hồ thiết bị), ZXn Hz, WDn °C – mỗi giá trị là số hoặc "M" (lỗi đo).</summary>
public sealed record Sl651Report(string StationAddress, string FunctionCode, int MessageSerial, DateTime? SendTime, DateTime? ObservationTime,
    IReadOnlyDictionary<int, string> Frequency, IReadOnlyDictionary<int, string> Temperature, double? BatteryV, int? Signal, IReadOnlyList<string> Issues);

/// <summary>
/// Tách khung SL651 ASCII từ luồng TCP: SOH | header 22 ký tự (trung tâm 2, trạm 10, mật khẩu 4, mã hàm 2, cờ+độ dài 4) | STX | body | ETX/ETB | CRC 4 ký tự HEX.
/// CRC16 khởi tạo FFFF, đa thức A001 trên mọi byte trước CRC, ghi HEX byte cao trước (đã kiểm với 4 bản tin mẫu của hãng).
/// </summary>
public sealed class Sl651Framer
{
    public const byte Soh = 0x01, Stx = 0x02, Etx = 0x03, Etb = 0x17;
    private readonly List<byte> _buf = [];
    public int Buffered => _buf.Count;

    public (List<Sl651Frame> Frames, List<byte[]> Junk) Feed(ReadOnlySpan<byte> data, bool idle = false)
    {
        foreach (var b in data) _buf.Add(b);
        var frames = new List<Sl651Frame>(); var junk = new List<byte[]>();
        while (_buf.Count > 0)
        {
            var start = _buf.IndexOf(Soh);
            if (start < 0) { junk.Add([.. _buf]); _buf.Clear(); break; }
            if (start > 0) { junk.Add(_buf.GetRange(0, start).ToArray()); _buf.RemoveRange(0, start); }
            var (frame, need, invalid) = Try();
            if (frame is not null) { frames.Add(frame); _buf.RemoveRange(0, frame.Bytes.Length); continue; }
            if (invalid || (idle && need > 0))
            {
                var next = _buf.IndexOf(Soh, 1); if (next < 0) next = _buf.Count;
                junk.Add(_buf.GetRange(0, next).ToArray()); _buf.RemoveRange(0, next);
                continue;
            }
            break;
        }
        return (frames, junk);
    }

    private (Sl651Frame? Frame, int Need, bool Invalid) Try()
    {
        if (_buf.Count < 24) return (null, 24 - _buf.Count, false);
        var header = Encoding.ASCII.GetString(_buf.GetRange(1, 22).ToArray());
        if (_buf[23] != Stx || !header.All(Uri.IsHexDigit)) return (null, 0, true);
        var flagLen = header[18..22];
        var len = int.Parse(flagLen[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var total = 1 + 22 + 1 + len + 1 + 4;
        if (_buf.Count < total) return (null, total - _buf.Count, false);
        var end = _buf[24 + len];
        if (end != Etx && end != Etb) return (null, 0, true);
        var bytes = _buf.GetRange(0, total).ToArray();
        var crcText = Encoding.ASCII.GetString(bytes, total - 4, 4);
        var crc = ModbusFrames.Crc16(bytes.AsSpan(0, total - 4));
        if (!string.Equals(crc.ToString("X4", CultureInfo.InvariantCulture), crcText, StringComparison.OrdinalIgnoreCase)) return (null, 0, true);
        var body = Encoding.ASCII.GetString(bytes, 24, len);
        return (new Sl651Frame(bytes, header[..2], header[2..12], header[12..16], header[16..18], flagLen[0] == '0', body, end), 0, false);
    }
}

public static class Sl651Decoder
{
    /// <summary>Mã hàm báo cáo đơn mẫu (GEO-R03-SRS-14). 38H (lịch sử) có cấu trúc khác – KHÔNG dùng parser này (GEO-R03-SRS-15).</summary>
    public static readonly string[] ReportCodes = ["30", "32", "33", "37"];

    public static Sl651Report Decode(Sl651Frame f)
    {
        var issues = new List<string>();
        var b = f.Body;
        int serial = 0; DateTime? send = null, tt = null;
        if (b.Length >= 16 && int.TryParse(b[..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var sn)) serial = sn; else issues.Add("SERIAL_INVALID");
        if (b.Length >= 16) send = Time(b[4..16], "yyMMddHHmmss");
        var tokens = b[Math.Min(16, b.Length)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var hz = new Dictionary<int, string>(); var tc = new Dictionary<int, string>();
        double? vt = null; int? sig = null; string? st = null;
        for (var i = 0; i < tokens.Length; i++)
        {
            var k = tokens[i];
            string? Next() => i + 1 < tokens.Length ? tokens[++i] : null;
            switch (k.ToUpperInvariant())
            {
                case "ST": st = Next(); if (i + 1 < tokens.Length && tokens[i + 1].Length == 1) i++; break; // địa chỉ + mã loại trạm (vd. "X")
                case "TT": tt = Time(Next() ?? "", "yyMMddHHmm"); if (tt is null) issues.Add("TT_INVALID"); break;
                case "VT": vt = double.TryParse(Next(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null; break;
                case "SIG": sig = int.TryParse(Next(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) ? s : null; break;
                default:
                    var up = k.ToUpperInvariant();
                    if ((up.StartsWith("ZX", StringComparison.Ordinal) || up.StartsWith("WD", StringComparison.Ordinal))
                        && int.TryParse(up[2..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var ch) && Next() is { } val)
                    {
                        if (val != "M" && !double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) { issues.Add($"VALUE_INVALID_{up}"); break; }
                        if (!(up[0] == 'Z' ? hz : tc).TryAdd(ch, val)) issues.Add($"DUP_{up}");
                    }
                    else { issues.Add($"KEY_NOT_DECODED_{up}"); if (i + 1 < tokens.Length && !char.IsLetter(tokens[i + 1][0])) i++; }
                    break;
            }
        }
        if (st is null) issues.Add("ST_MISSING");
        else if (st != f.StationAddress) issues.Add("ST_HEADER_MISMATCH"); // GEO-R03-ICD-04
        return new(f.StationAddress, f.FunctionCode, serial, send, tt, hz, tc, vt, sig, issues);
    }

    private static DateTime? Time(string s, string fmt) =>
        DateTime.TryParseExact(s, fmt, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? DateTime.SpecifyKind(t, DateTimeKind.Unspecified) : null;
}

/// <summary>Bộ thu SL651 cho Geositer VW RTU (GEOSITER_VWRTU_R03). Báo cáo 30/32/33 chỉ có chiều lên; chỉ gửi 2 lệnh đã duyệt 4AH (giờ) / 42H-23H (chu kỳ) – QĐ 25/11.</summary>
public sealed class VwRtuAdapter(IPEndPoint listen, int maxConnections = 200) : IDeviceAdapter
{
    public const string ProfileCode = "GEOSITER_VWRTU_R03";
    public const string ParserVersion = "1.0.0";
    public const string Manufacturer = "Geositer";
    public string Name => "geositer-vwrtu";

    public Task RunAsync(AdapterContext ctx, CancellationToken ct) =>
        new TcpPushListener(listen, remote => new VwRtuSession(ctx, remote), maxConnections).RunAsync(ctx, ct);
}

public sealed class VwRtuSession(AdapterContext ctx, string? remote) : IPushSession, IReplySession
{
    /// <summary>Chu kỳ lấy mẫu thiết bị đã XÁC NHẬN (phản hồi 42H) theo địa chỉ trạm – dùng chung các phiên trong tiến trình.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> Applied = new();
    private readonly Sl651Framer _framer = new();
    private int _seq;
    public string? Serial { get; private set; }
    public Func<byte[], CancellationToken, Task>? Send { get; set; }

    public Task<bool> FeedAsync(ReadOnlyMemory<byte> data, CancellationToken ct) => ProcessAsync(_framer.Feed(data.Span), ct);
    public Task<bool> FlushAsync(CancellationToken ct) => ProcessAsync(_framer.Feed([], idle: true), ct);

    private async Task<bool> ProcessAsync((List<Sl651Frame> Frames, List<byte[]> Junk) r, CancellationToken ct)
    {
        var now = ctx.Clock.GetUtcNow();
        foreach (var j in r.Junk.Where(j => j.Length > 0))
        {
            await ctx.RecordAsync(new RawFrame(j, "application/octet-stream", "geositer-vwrtu", VwRtuAdapter.ParserVersion, VwRtuAdapter.Manufacturer, Serial, now,
                RawParseStatuses.Rejected, $"Byte ngoài khung SL651 hợp lệ (CRC/độ dài) từ {remote}"), [], ct);
            ctx.Report(EdgeDiagnosticCodes.FrameInvalid, VwRtuAdapter.Manufacturer, Serial, new { remote, bytes = j.Length });
        }
        foreach (var f in r.Frames)
        {
            var dev = ctx.Configuration?.Devices.FirstOrDefault(d => d.ProfileCode == VwRtuAdapter.ProfileCode && d.SerialNumber == f.StationAddress);
            if (dev is null)
            {
                await ctx.RecordAsync(Raw(f, now, RawParseStatuses.Quarantined, "Trạm chưa đăng ký"), [], ct);
                ctx.Report(EdgeDiagnosticCodes.UnregisteredDevice, VwRtuAdapter.Manufacturer, f.StationAddress, new { remote });
                return false;
            }
            Serial = f.StationAddress;
            if (!f.Uplink)
            {
                await ctx.RecordAsync(Raw(f, now, RawParseStatuses.Rejected, "Không phải bản tin chiều lên"), [], ct);
                continue;
            }
            if (f.FunctionCode is "4A" or "42")
            {
                await AckAsync(f, now, ct); // phản hồi cho lệnh chỉnh giờ / đặt chu kỳ
                continue;
            }
            if (!Sl651Decoder.ReportCodes.Contains(f.FunctionCode))
            {
                // 38H lịch sử và các mã cấu hình: lưu nguyên, chưa giải (parser riêng sau khi có quy trình lấy bù được duyệt).
                await ctx.RecordAsync(Raw(f, now, RawParseStatuses.Quarantined, $"Mã hàm {f.FunctionCode}H chưa bật bộ giải"), [], ct);
                continue;
            }
            var rep = Sl651Decoder.Decode(f);
            var obs = new List<Observation>();
            if (rep.ObservationTime is { } tt && !rep.Issues.Contains("ST_HEADER_MISMATCH"))
            {
                var sid = $"{f.StationAddress}|{tt:yyMMddHHmm}";
                var tag = f.FunctionCode == "30" ? "TEST_REPORT_30H" : null;
                foreach (var (ch, v) in rep.Frequency) obs.Add(Obs(dev.SerialNumber, ch, Dimensions.Frequency, "Hz", v, tt, sid, tag, zeroIsSuspect: true));
                foreach (var (ch, v) in rep.Temperature) obs.Add(Obs(dev.SerialNumber, ch, Dimensions.Temperature, "°C", v, tt, sid, tag, zeroIsSuspect: false));
            }
            var note = rep.Issues.Count == 0 ? null : string.Join(";", rep.Issues);
            await ctx.RecordAsync(Raw(f, now, rep.Issues.Contains("ST_HEADER_MISMATCH") ? RawParseStatuses.Rejected : RawParseStatuses.Parsed, note), obs, ct);
            ctx.SetStatus($"{f.StationAddress}.lastFrameAt", now);
            if (rep.BatteryV is { } vt) ctx.SetStatus($"{f.StationAddress}.batteryV", vt);
            if (rep.Signal is { } sig) ctx.SetStatus($"{f.StationAddress}.signal", sig);
            if (obs.Count > 0) ctx.SetStatus($"{f.StationAddress}.lastSampleAt", now);
            if (rep.SendTime is { } sendLocal && !rep.Issues.Contains("ST_HEADER_MISMATCH")) await MaintainAsync(dev, f, sendLocal, now, ct);
        }
        return true;
    }

    /// <summary>
    /// QĐ 25/11: đo lệch giờ từ "giờ gửi" của bản tin (độ phân giải 1 s); lệch &gt; 5 s → 4AH chỉnh giờ (≤ 1 lần/giờ).
    /// Chu kỳ đo khai trên website khác chu kỳ thiết bị đã xác nhận → 42H tham số 23H (≤ 1 lần/giờ tới khi xác nhận).
    /// </summary>
    private async Task MaintainAsync(EdgeDevice dev, Sl651Frame f, DateTime sendLocal, DateTimeOffset now, CancellationToken ct)
    {
        var st = f.StationAddress;
        var zone = DeviceCommandPolicy.Zone(dev);
        if (zone is null) { ctx.SetStatus($"{st}.clock", new { code = EdgeDiagnosticCodes.ClockTimezoneUnverified }); return; }
        var skew = DeviceCommandPolicy.Utc(sendLocal, zone) - now;
        ctx.SetStatus($"{st}.clock", new { skewMs = Math.Round(skew.TotalMilliseconds), checkedAt = now, zone = zone.Id, basis = "SL651_SEND_TIME" });
        if (skew.Duration() > DeviceCommandPolicy.SkewThreshold)
            ctx.Report(EdgeDiagnosticCodes.ClockSkew, VwRtuAdapter.Manufacturer, st, new { skewMs = Math.Round(skew.TotalMilliseconds), zone = zone.Id });
        if (Send is null) return;
        if (DeviceCommandPolicy.ClockSyncEnabled(dev) && skew.Duration() > DeviceCommandPolicy.SkewThreshold && DeviceCommandPolicy.TryClaim(st, "SET_TIME", now))
        {
            var local = DeviceCommandPolicy.Local(now, zone);
            await CommandAsync(Sl651Commands.SetTime(st, f.CentralAddress, f.Password, ++_seq, local), st, now, "SET_TIME",
                $"4AH chỉnh giờ: thiết bị lệch {skew.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture)} s → đặt {local:yyyy-MM-dd HH:mm:ss} ({zone.Id})",
                new { skewMs = Math.Round(skew.TotalMilliseconds), set = local.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture), zone = zone.Id }, ct);
        }
        if (DeviceCommandPolicy.DesiredInterval(dev) is { } want && (!Applied.TryGetValue(st, out var have) || have != want))
        {
            if (want is < 60 or > 59940) { ctx.SetStatus($"{st}.interval", new { wanted = want, error = "Geositer: chu kỳ 60–59940 giây" }); return; }
            if (!DeviceCommandPolicy.TryClaim(st, "SET_INTERVAL", now)) return;
            var local = DeviceCommandPolicy.Local(now, zone);
            await CommandAsync(Sl651Commands.SetSamplingInterval(st, f.CentralAddress, f.Password, ++_seq, local, want), st, now, "SET_INTERVAL",
                $"42H đặt chu kỳ lấy mẫu (23H) = {want} s (đã xác nhận trước đó: {(Applied.TryGetValue(st, out var h0) ? h0 + " s" : "chưa rõ")})",
                new { wanted = want, before = Applied.TryGetValue(st, out var h1) ? h1 : (int?)null }, ct);
            ctx.SetStatus($"{st}.interval", new { wanted = want, confirmed = Applied.TryGetValue(st, out var h2) ? h2 : (int?)null, sentAt = now });
        }
    }

    private async Task CommandAsync(byte[] bytes, string st, DateTimeOffset now, string kind, string note, object detail, CancellationToken ct)
    {
        await Send!(bytes, ct);
        await ctx.RecordAsync(new RawFrame(bytes, "text/plain; charset=us-ascii", "geositer-vwrtu", VwRtuAdapter.ParserVersion, VwRtuAdapter.Manufacturer, st, now,
            RawParseStatuses.Parsed, "DOWNLINK " + note), [], ct);
        ctx.Report(EdgeDiagnosticCodes.DeviceCommand, VwRtuAdapter.Manufacturer, st, new { command = kind, note, detail }, throttleKey: kind + "|" + now.UtcTicks);
        ctx.SetStatus($"{st}.lastCommand", new { command = kind, at = now, note });
    }

    /// <summary>Phản hồi của trạm: 4AH = đã đặt giờ; 42H = bảng tham số sau khi sửa (đọc 23H để xác nhận chu kỳ). Lưu nguyên bản tin.</summary>
    private async Task AckAsync(Sl651Frame f, DateTimeOffset now, CancellationToken ct)
    {
        var st = f.StationAddress;
        string note;
        if (f.FunctionCode == "42" && Sl651Commands.Param(f.Body, "23") is { } v && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var sec))
        {
            Applied[st] = sec;
            DeviceCommandPolicy.Forget(st, "SET_INTERVAL");
            ctx.SetStatus($"{st}.interval", new { confirmed = sec, confirmedAt = now });
            note = $"ACK 42H: thiết bị xác nhận chu kỳ lấy mẫu {sec} s";
        }
        else if (f.FunctionCode == "4A")
        {
            ctx.SetStatus($"{st}.clockSetConfirmedAt", now);
            note = "ACK 4AH: thiết bị xác nhận đã đặt giờ";
        }
        else note = $"Phản hồi {f.FunctionCode}H không có tham số 23H";
        await ctx.RecordAsync(Raw(f, now, RawParseStatuses.Parsed, note), [], ct);
        ctx.Report(EdgeDiagnosticCodes.DeviceCommand, VwRtuAdapter.Manufacturer, st, new { ack = f.FunctionCode, note }, throttleKey: "ACK" + f.FunctionCode + "|" + now.UtcTicks);
    }

    /// <summary>"M" = lỗi thu nhận → giá trị chữ "M" + cờ, KHÔNG thành 0 (GEO-R03-SRS-07). Tần số 0.0 giữ nguyên nhưng cần xem xét (ICD-06).</summary>
    private static Observation Obs(string serial, int ch, string dim, string unit, string v, DateTime tt, string sid, string? tag, bool zeroIsSuspect)
    {
        var notes = new List<string>();
        if (tag is not null) notes.Add(tag);
        double? num = null; string? text = null;
        if (v == "M") { text = "M"; notes.Add("SOURCE_ACQUISITION_FAILED"); }
        else
        {
            num = double.Parse(v, NumberStyles.Float, CultureInfo.InvariantCulture);
            if (zeroIsSuspect && num == 0) notes.Add("ZERO_FREQUENCY_REVIEW");
        }
        return new(VwRtuAdapter.Manufacturer, serial, ch.ToString(CultureInfo.InvariantCulture), dim, unit, num, text, TimeBases.SourceClock, null, tt, sid,
            notes.Count == 0 ? null : string.Join(";", notes));
    }

    private static RawFrame Raw(Sl651Frame f, DateTimeOffset at, string status, string? note) =>
        new(f.Bytes, "text/plain; charset=us-ascii", "geositer-vwrtu", VwRtuAdapter.ParserVersion, VwRtuAdapter.Manufacturer, f.StationAddress, at, status, note);
}
