using System.Globalization;
using System.Net;
using System.Text;
using AitoMonitoring.Contracts.Edge;

namespace AitoMonitoring.Collector.Core.Adapters.Huasi;

/// <summary>Một trường TLV của khung DCT20S V2.3.2.</summary>
public sealed record Dct20sField(byte Type, byte[] Data);

/// <summary>Khung đã tách: byte nguyên văn + trường. Chưa giải nghĩa.</summary>
public sealed record Dct20sFrame(byte[] Bytes, ushort Sequence, ushort Product, IReadOnlyList<Dct20sField> Fields, bool HasTrailer);

/// <summary>
/// Tách khung từ luồng TCP (A2/A3; DCT20S-ICD R02): FE | seq u16BE | product u16BE | [type u8, len u8, data]… | XOR u8 | [0D 0A].
/// XOR tính trên seq→hết vùng dữ liệu. Ranh giới hợp lệ = duyệt TLV khớp + XOR đúng, ưu tiên có đuôi 0D0A; không có đuôi chỉ nhận khi
/// ngay sau là FE (khung kế) hoặc luồng nhàn rỗi (Flush). Byte không thuộc khung nào được trả ra làm "rác" để lưu – không bỏ âm thầm.
/// </summary>
public sealed class Dct20sFramer(int maxFrameBytes = 4096)
{
    private readonly List<byte> _buf = [];

    public int Buffered => _buf.Count;

    public (List<Dct20sFrame> Frames, List<byte[]> Junk) Feed(ReadOnlySpan<byte> data, bool idle = false)
    {
        foreach (var b in data) _buf.Add(b);
        var frames = new List<Dct20sFrame>(); var junk = new List<byte[]>();
        while (_buf.Count > 0)
        {
            var start = _buf.IndexOf(0xFE);
            if (start < 0) { junk.Add([.. _buf]); _buf.Clear(); break; }
            if (start > 0) { junk.Add(_buf.GetRange(0, start).ToArray()); _buf.RemoveRange(0, start); }
            var r = TryFrame(idle);
            if (r is { } f) { frames.Add(f.Frame); _buf.RemoveRange(0, f.Consumed); continue; }
            if (r is null && (_buf.Count > maxFrameBytes || (idle && _buf.Count > 0)))
            {
                // Không thể là khung hợp lệ: bỏ byte FE đầu (lưu làm rác) và đồng bộ lại.
                var end = _buf.IndexOf(0xFE, 1); if (end < 0) end = _buf.Count;
                junk.Add(_buf.GetRange(0, end).ToArray()); _buf.RemoveRange(0, end);
                continue;
            }
            break; // chờ thêm byte
        }
        return (frames, junk);
    }

    /// <summary>Thử tách một khung ở đầu bộ đệm (đã bắt đầu bằng FE). null = chưa đủ byte hoặc không thể hợp lệ.</summary>
    private (Dct20sFrame Frame, int Consumed)? TryFrame(bool idle)
    {
        var n = _buf.Count;
        if (n < 6) return null;
        byte xor = 0;
        for (var i = 1; i < 5; i++) xor ^= _buf[i];
        var idx = 5;
        var fields = new List<Dct20sField>();
        while (true)
        {
            // Ứng viên kết thúc: byte tại idx bằng XOR đã tích lũy (cần ít nhất một trường).
            if (fields.Count > 0 && idx < n && _buf[idx] == xor)
            {
                var hasTrailer = n >= idx + 3 && _buf[idx + 1] == 0x0D && _buf[idx + 2] == 0x0A;
                var nextIsFrame = n > idx + 1 && _buf[idx + 1] == 0xFE;
                var endsHere = n == idx + 1;
                if (hasTrailer || nextIsFrame || (endsHere && idle))
                {
                    var len = idx + 1 + (hasTrailer ? 2 : 0);
                    var bytes = _buf.GetRange(0, len).ToArray();
                    return (new Dct20sFrame(bytes, (ushort)((bytes[1] << 8) | bytes[2]), (ushort)((bytes[3] << 8) | bytes[4]), fields, hasTrailer), len);
                }
                if (endsHere || (n == idx + 2 && _buf[idx + 1] == 0x0D)) return null; // chưa đủ bằng chứng – chờ thêm byte
                // Không có bằng chứng kết thúc: coi byte này là kiểu của trường TLV kế tiếp.
            }
            if (idx + 2 > n) return null;
            var type = _buf[idx]; var flen = _buf[idx + 1];
            if (idx + 2 + flen > n) return null;
            xor ^= type; xor ^= flen;
            var d = new byte[flen];
            for (var i = 0; i < flen; i++) { d[i] = _buf[idx + 2 + i]; xor ^= d[i]; }
            fields.Add(new Dct20sField(type, d));
            idx += 2 + flen;
            if (idx >= maxFrameBytes) return null;
        }
    }
}

/// <summary>Kết quả giải nghĩa khung theo R02 (A4–A7).</summary>
public sealed record Dct20sDecoded(string? Serial, DateTime? LocalTime, double? BatteryV, byte? Status,
    IReadOnlyDictionary<int, double> FrequencyHz, IReadOnlyDictionary<int, double> TemperatureC, IReadOnlyDictionary<int, double> CurrentMa,
    IReadOnlyList<string> Issues);

public static class Dct20sDecoder
{
    public const ushort ProductDataLogger = 0x0400;

    /// <summary>Giải mã đúng tỷ lệ R02: 0x20 u32BE/10 Hz (5 B/kênh); 0x21 u16BE/100 °C (3 B/kênh); 0x23 u32BE/1000 mA (5 B/kênh); 0x02 u16BE/100 V. Không dùng tỷ lệ khác.</summary>
    public static Dct20sDecoded Decode(Dct20sFrame f)
    {
        var issues = new List<string>();
        if (f.Product != ProductDataLogger) issues.Add($"PRODUCT_{f.Product:X4}");
        string? serial = null; DateTime? time = null; double? bat = null; byte? status = null;
        var hz = new Dictionary<int, double>(); var tc = new Dictionary<int, double>(); var ma = new Dictionary<int, double>();
        foreach (var fld in f.Fields)
        {
            var d = fld.Data;
            switch (fld.Type)
            {
                case 0xE0:
                    if (d.Length == 14 && d.All(b => b is >= 0x20 and < 0x7F)) serial = Encoding.ASCII.GetString(d);
                    else issues.Add("SN_INVALID");
                    break;
                case 0xE2:
                    time = ParseTime(d);
                    if (time is null) issues.Add("TIME_INVALID");
                    break;
                case 0x02 when d.Length == 2: bat = ((d[0] << 8) | d[1]) / 100.0; break;
                case 0x03 when d.Length == 1: status = d[0]; break;
                case 0x20: PerChannel(d, 5, hz, 10.0, issues, "FREQ"); break;
                case 0x21: PerChannel(d, 3, tc, 100.0, issues, "TEMP"); break;
                case 0x23: PerChannel(d, 5, ma, 1000.0, issues, "CURR"); break;
                default: issues.Add($"FIELD_{fld.Type:X2}_NOT_DECODED"); break; // giữ trong bản tin gốc, không suy diễn (vd. 0x2A chưa có tỷ lệ trong R02)
            }
        }
        return new(serial, time, bat, status, hz, tc, ma, issues);
    }

    private static void PerChannel(byte[] d, int size, Dictionary<int, double> into, double div, List<string> issues, string what)
    {
        if (d.Length % size != 0) { issues.Add($"{what}_LENGTH"); return; }
        for (var i = 0; i < d.Length; i += size)
        {
            ulong v = 0;
            for (var j = 1; j < size; j++) v = (v << 8) | d[i + j];
            if (!into.TryAdd(d[i], v / div)) issues.Add($"{what}_DUP_CH{d[i]}");
        }
    }

    /// <summary>E2: năm(2 chữ số), tháng, ngày, giờ, phút, giây, ms u16BE. Giờ địa phương thiết bị – KHÔNG phải UTC (DCT-M05).</summary>
    public static DateTime? ParseTime(byte[] d)
    {
        if (d.Length != 8) return null;
        var ms = (d[6] << 8) | d[7];
        if (ms > 999 || d[1] is < 1 or > 12 || d[2] is < 1 or > 31 || d[3] > 23 || d[4] > 59 || d[5] > 59) return null;
        try { return new DateTime(2000 + d[0], d[1], d[2], d[3], d[4], d[5], ms, DateTimeKind.Unspecified); }
        catch (ArgumentOutOfRangeException) { return null; }
    }
}

/// <summary>
/// Bộ thu TCP cô lập cho Huasi DCT20S (HUASI_DCT20S_R02). Không gửi ACK; D0/D2/D3 và mọi SET khác khóa (DCT-M02). Ngoại lệ QĐ 25/11/2026:
/// GET 0xE2 (đọc giờ) + SET 0xE2 (chỉnh giờ) có kiểm soát. Kết nối chỉ được giữ khi khung đầu tiên mang SN đã đăng ký trong cấu hình máy chủ.
/// </summary>
public sealed class Dct20sAdapter(IPEndPoint listen, int maxConnections = 200, int firstFrameTimeoutSeconds = 120, int idleTimeoutSeconds = 1800) : IDeviceAdapter
{
    public const string ProfileCode = "HUASI_DCT20S_R02";
    public const string ParserVersion = "1.0.0";
    public const string Manufacturer = "Huasi";
    public string Name => "huasi-dct20s";

    public Task RunAsync(AdapterContext ctx, CancellationToken ct) =>
        new TcpPushListener(listen, remote => new Dct20sSession(ctx, remote), maxConnections, firstFrameTimeoutSeconds, idleTimeoutSeconds).RunAsync(ctx, ct);
}

/// <summary>Trạng thái một phiên TCP: WAITING_SN → AUTHORIZED; ghi bền mọi khung + rác; tạo mẫu khi thiết bị đã đăng ký.</summary>
public sealed class Dct20sSession(AdapterContext ctx, string? remote) : IPushSession, IReplySession
{
    private readonly Dct20sFramer _framer = new();
    private ushort _seq;
    private uint _ident = (uint)Random.Shared.Next(1, int.MaxValue);
    private uint? _getIdent, _setIdent;
    public string? Serial { get; private set; }
    public Func<byte[], CancellationToken, Task>? Send { get; set; }

    public Task<bool> FeedAsync(ReadOnlyMemory<byte> data, CancellationToken ct) => ProcessAsync(_framer.Feed(data.Span), ct);
    public Task<bool> FlushAsync(CancellationToken ct) => ProcessAsync(_framer.Feed([], idle: true), ct);

    private async Task<bool> ProcessAsync((List<Dct20sFrame> Frames, List<byte[]> Junk) r, CancellationToken ct)
    {
        var now = ctx.Clock.GetUtcNow();
        foreach (var j in r.Junk.Where(j => j.Length > 0))
        {
            await ctx.RecordAsync(new RawFrame(j, "application/octet-stream", "huasi-dct20s", Dct20sAdapter.ParserVersion, Dct20sAdapter.Manufacturer,
                Serial, now, RawParseStatuses.Rejected, $"Byte ngoài khung hợp lệ từ {remote}"), [], ct);
            ctx.Report(EdgeDiagnosticCodes.FrameInvalid, Dct20sAdapter.Manufacturer, Serial, new { remote, bytes = j.Length });
        }
        foreach (var f in r.Frames)
        {
            var dec = Dct20sDecoder.Decode(f);
            var serial = dec.Serial ?? Serial;
            var dev = serial is null ? null : ctx.Configuration?.Devices.FirstOrDefault(d =>
                d.ProfileCode == Dct20sAdapter.ProfileCode && string.Equals(d.SerialNumber, serial, StringComparison.Ordinal));
            if (dev is null)
            {
                // Chưa đăng ký: lưu bản tin vào vùng cách ly, KHÔNG tạo số liệu dự án, đóng kết nối (A4).
                await ctx.RecordAsync(Raw(f, serial, now, RawParseStatuses.Quarantined, serial is null ? "Khung không có SN (E0)" : "Thiết bị chưa đăng ký"), [], ct);
                ctx.Report(EdgeDiagnosticCodes.UnregisteredDevice, Dct20sAdapter.Manufacturer, serial ?? "(không có SN)", new { remote });
                return false;
            }
            Serial = serial;
            var obs = Observations(dev, dec);
            var note = dec.Issues.Count == 0 ? null : string.Join(";", dec.Issues);
            if (dec.LocalTime is null && (dec.FrequencyHz.Count + dec.TemperatureC.Count + dec.CurrentMa.Count) > 0)
                note = (note is null ? "" : note + ";") + "NO_SOURCE_TIME_E2"; // không thay giờ nguồn bằng giờ nhận
            await ctx.RecordAsync(Raw(f, serial, now, RawParseStatuses.Parsed, note), obs, ct);
            ctx.SetStatus($"{serial}.lastFrameAt", now);
            if (dec.BatteryV is { } v) ctx.SetStatus($"{serial}.batteryV", v);
            if (dec.Status is { } st) ctx.SetStatus($"{serial}.status", $"0x{st:X2}");
            if (obs.Count > 0) ctx.SetStatus($"{serial}.lastSampleAt", now);
            await MaintainAsync(dev, f, dec, now, ct);
        }
        return true;
    }

    /// <summary>
    /// QĐ 25/11: đo lệch giờ bằng GET 0xE2 (chỉ đọc, ≤ 1 lần/giờ – không dùng giờ trong bản tin số liệu vì bản gửi bù sẽ cho lệch giả);
    /// lệch &gt; 5 s → SET 0xE2 (≤ 1 lần/giờ); phản hồi nhận ra bằng định danh tương tác 0xEF. SET 0xE5 (chu kỳ) KHÔNG gửi – chờ hãng xác nhận định dạng.
    /// </summary>
    private async Task MaintainAsync(EdgeDevice dev, Dct20sFrame f, Dct20sDecoded dec, DateTimeOffset now, CancellationToken ct)
    {
        var sn = dev.SerialNumber;
        var zone = DeviceCommandPolicy.Zone(dev);
        if (zone is null) { ctx.SetStatus($"{sn}.clock", new { code = EdgeDiagnosticCodes.ClockTimezoneUnverified }); return; }
        if (DeviceCommandPolicy.DesiredInterval(dev) is { } want)
            ctx.SetStatus($"{sn}.interval", new { wanted = want, sent = false, reason = "DCT20S 0xE5: tài liệu hãng mâu thuẫn (32-bit mili giây ↔ ví dụ 2 byte phút) – chờ hãng xác nhận; tối thiểu 5 phút với dây rung" });
        var ident = Dct20sCommands.Ident(f);
        if (ident is { } id && id == _getIdent && dec.LocalTime is { } devLocal)
        {
            _getIdent = null;
            var skew = DeviceCommandPolicy.Utc(devLocal, zone) - now;
            ctx.SetStatus($"{sn}.clock", new { skewMs = Math.Round(skew.TotalMilliseconds), checkedAt = now, zone = zone.Id, basis = "DCT20S_GET_E2" });
            if (skew.Duration() <= DeviceCommandPolicy.SkewThreshold) return;
            ctx.Report(EdgeDiagnosticCodes.ClockSkew, Dct20sAdapter.Manufacturer, sn, new { skewMs = Math.Round(skew.TotalMilliseconds), zone = zone.Id });
            if (Send is null || !DeviceCommandPolicy.ClockSyncEnabled(dev) || !DeviceCommandPolicy.TryClaim(sn, "SET_TIME", now)) return;
            var local = DeviceCommandPolicy.Local(now, zone);
            _setIdent = ++_ident;
            await CommandAsync(Dct20sCommands.SetTime(++_seq, local, _setIdent.Value), sn, now, "SET_TIME",
                $"SET 0xE2 chỉnh giờ: thiết bị lệch {skew.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture)} s → đặt {local:yyyy-MM-dd HH:mm:ss.fff} ({zone.Id})",
                new { skewMs = Math.Round(skew.TotalMilliseconds), set = local.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture), zone = zone.Id }, ct);
            return;
        }
        if (ident is { } sid && sid == _setIdent)
        {
            _setIdent = null;
            var ok = dec.Status == 0x17;
            if (ok) ctx.SetStatus($"{sn}.clockSetConfirmedAt", now);
            ctx.Report(EdgeDiagnosticCodes.DeviceCommand, Dct20sAdapter.Manufacturer, sn,
                new { ack = "SET_TIME", ok, status = dec.Status is { } b ? $"0x{b:X2}" : null }, throttleKey: "ACK|" + now.UtcTicks);
            return;
        }
        if (Send is not null && _getIdent is null && DeviceCommandPolicy.TryClaim(sn, "GET_TIME", now))
        {
            _getIdent = ++_ident;
            await CommandAsync(Dct20sCommands.GetTime(++_seq, _getIdent.Value), sn, now, "GET_TIME", "GET 0xE2 đọc giờ thiết bị (chỉ đọc)", new { }, ct, report: false);
        }
    }

    private async Task CommandAsync(byte[] bytes, string sn, DateTimeOffset now, string kind, string note, object detail, CancellationToken ct, bool report = true)
    {
        await Send!(bytes, ct);
        await ctx.RecordAsync(new RawFrame(bytes, "application/octet-stream", "huasi-dct20s", Dct20sAdapter.ParserVersion, Dct20sAdapter.Manufacturer, sn, now,
            RawParseStatuses.Parsed, "DOWNLINK " + note), [], ct);
        if (report) ctx.Report(EdgeDiagnosticCodes.DeviceCommand, Dct20sAdapter.Manufacturer, sn, new { command = kind, note, detail }, throttleKey: kind + "|" + now.UtcTicks);
        ctx.SetStatus($"{sn}.lastCommand", new { command = kind, at = now, note });
    }

    private static List<Observation> Observations(Contracts.Edge.EdgeDevice dev, Dct20sDecoded d)
    {
        var list = new List<Observation>();
        if (d.LocalTime is not { } t) return list;
        var sid = $"{dev.SerialNumber}|{t.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture)}";
        foreach (var (ch, v) in d.FrequencyHz)
            list.Add(new(Dct20sAdapter.Manufacturer, dev.SerialNumber, ch.ToString(CultureInfo.InvariantCulture), Dimensions.Frequency, "Hz", v, null, TimeBases.SourceClock, null, t, sid));
        foreach (var (ch, v) in d.TemperatureC)
            list.Add(new(Dct20sAdapter.Manufacturer, dev.SerialNumber, ch.ToString(CultureInfo.InvariantCulture), Dimensions.Temperature, "°C", v, null, TimeBases.SourceClock, null, t, sid,
                v >= 99.99 ? "TEMP_SENTINEL_UNVERIFIED" : null)); // 99.99 °C trong vector hãng có thể là giá trị lỗi (DCT-M04)
        foreach (var (ch, v) in d.CurrentMa)
            list.Add(new(Dct20sAdapter.Manufacturer, dev.SerialNumber, ch.ToString(CultureInfo.InvariantCulture), Dimensions.Current, "mA", v, null, TimeBases.SourceClock, null, t, sid));
        return list;
    }

    private static RawFrame Raw(Dct20sFrame f, string? serial, DateTimeOffset at, string status, string? note) =>
        new(f.Bytes, "application/octet-stream", "huasi-dct20s", Dct20sAdapter.ParserVersion, Dct20sAdapter.Manufacturer, serial, at, status, note);
}
