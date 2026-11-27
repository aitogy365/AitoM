using System.Globalization;
using System.Net.Sockets;
using System.Text;

namespace AitoMonitoring.GiaLap;

/// <summary>
/// Mã hóa bản tin SL651 ASCII chiều lên của Geositer VW-RTU (đúng khung máy thu thập tách: SOH | trung tâm 2 | trạm 10 | mật khẩu 4 | mã hàm 2 |
/// "0"+độ dài 3 HEX | STX | thân | ETX | CRC16 4 HEX) và giải lệnh chiều xuống 4AH (đặt giờ) / 42H (sửa tham số). Tự cài CRC – không dùng mã máy thu thập.
/// </summary>
public static class Sl651
{
    public const byte Soh = 0x01, Stx = 0x02, Etx = 0x03, Enq = 0x05;
    public const string Central = "01", Password = "0451";

    public static ushort Crc16(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;
        foreach (var b in data)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++) crc = (crc & 1) != 0 ? (ushort)((crc >> 1) ^ 0xA001) : (ushort)(crc >> 1);
        }
        return crc;
    }

    public static byte[] Uplink(string station, string function, string body, bool corruptCrc = false)
    {
        var head = Central + station + Password + function + "0" + body.Length.ToString("X3", CultureInfo.InvariantCulture);
        var b = new List<byte> { Soh };
        b.AddRange(Encoding.ASCII.GetBytes(head));
        b.Add(Stx);
        b.AddRange(Encoding.ASCII.GetBytes(body));
        b.Add(Etx);
        var crc = Crc16(b.ToArray());
        if (corruptCrc) crc ^= 0x5A5A;
        b.AddRange(Encoding.ASCII.GetBytes(crc.ToString("X4", CultureInfo.InvariantCulture)));
        return [.. b];
    }

    /// <summary>Báo cáo định thời 32H: số thứ tự, giờ gửi, ST trạm, TT giờ quan trắc (phút), ZXn Hz / WDn °C ("M" = lỗi đo), VT, SIG.</summary>
    public static byte[] Report(string station, int serial, DateTime sendLocal, DateTime observedLocal, IEnumerable<VwModel.Reading> rows, bool corruptCrc = false)
    {
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"{serial & 0xFFFF:X4}{sendLocal:yyMMddHHmmss}ST {station} X TT {observedLocal:yyMMddHHmm}");
        foreach (var r in rows)
            sb.Append(CultureInfo.InvariantCulture, $" ZX{r.Signal.Channel} {(r.Hz is { } f ? f.ToString("0.0", CultureInfo.InvariantCulture) : "M")}" +
                $" WD{r.Signal.Channel} {(r.Celsius is { } c ? c.ToString("0.0", CultureInfo.InvariantCulture) : "M")}");
        sb.Append(" VT 12.10 SIG 28 ");
        return Uplink(station, "32", sb.ToString(), corruptCrc);
    }

    public sealed record Downlink(string Station, string Function, int Serial, DateTime SendLocal, string Parameters);

    /// <summary>Tách lệnh chiều xuống trong bộ đệm (SOH | trạm | trung tâm | mật khẩu | mã hàm | "8"+độ dài | STX | thân | ENQ | CRC). Lệnh hỏng CRC bị bỏ.</summary>
    public static List<Downlink> Parse(List<byte> buf)
    {
        var list = new List<Downlink>();
        while (true)
        {
            var s = buf.IndexOf(Soh);
            if (s < 0) { buf.Clear(); break; }
            if (s > 0) buf.RemoveRange(0, s);
            if (buf.Count < 24) break;
            var head = Encoding.ASCII.GetString(buf.GetRange(1, 22).ToArray());
            if (buf[23] != Stx || !int.TryParse(head[19..22], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var len)) { buf.RemoveAt(0); continue; }
            var total = 24 + len + 1 + 4;
            if (buf.Count < total) break;
            var bytes = buf.GetRange(0, total).ToArray();
            buf.RemoveRange(0, total);
            var crc = Encoding.ASCII.GetString(bytes, total - 4, 4);
            if (!string.Equals(Crc16(bytes.AsSpan(0, total - 4)).ToString("X4", CultureInfo.InvariantCulture), crc, StringComparison.OrdinalIgnoreCase)) continue;
            var body = Encoding.ASCII.GetString(bytes, 24, len);
            if (body.Length < 16) continue;
            var ok = DateTime.TryParseExact(body[4..16], "yyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t);
            list.Add(new(head[..10], head[16..18], int.Parse(body[..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture), ok ? t : default, body[16..]));
        }
        return list;
    }
}

/// <summary>
/// Khung Huasi DCT20S V2.3.2: FE | seq u16BE | product u16BE (0400 = datalogger) | TLV… | XOR (seq → hết dữ liệu) | 0D 0A.
/// E0 SN 14 ASCII · E2 giờ (năm 2 số, tháng, ngày, giờ, phút, giây, ms u16) · 02 pin u16/100 V · 03 trạng thái · 20 Hz (kênh + u32/10) · 21 °C (kênh + u16/100) · EF định danh tương tác.
/// </summary>
public static class Dct20s
{
    public sealed record Field(byte Type, byte[] Data);

    public static byte[] Frame(ushort seq, IEnumerable<Field> fields)
    {
        var b = new List<byte> { 0xFE, (byte)(seq >> 8), (byte)seq, 0x04, 0x00 };
        foreach (var f in fields) { b.Add(f.Type); b.Add((byte)f.Data.Length); b.AddRange(f.Data); }
        byte x = 0;
        for (var i = 1; i < b.Count; i++) x ^= b[i];
        b.Add(x); b.Add(0x0D); b.Add(0x0A);
        return [.. b];
    }

    public static Field Serial(string sn) => new(0xE0, Encoding.ASCII.GetBytes(sn));
    public static Field Time(DateTime local) =>
        new(0xE2, [(byte)(local.Year - 2000), (byte)local.Month, (byte)local.Day, (byte)local.Hour, (byte)local.Minute, (byte)local.Second,
            (byte)(local.Millisecond >> 8), (byte)(local.Millisecond & 0xFF)]);
    public static Field Ident(uint id) => new(0xEF, [(byte)(id >> 24), (byte)(id >> 16), (byte)(id >> 8), (byte)id]);

    public static byte[] Report(ushort seq, string sn, DateTime observedLocal, IReadOnlyList<VwModel.Reading> rows)
    {
        var hz = new List<byte>(); var tc = new List<byte>();
        foreach (var r in rows)
        {
            var v = (uint)Math.Round((r.Hz ?? 0) * 10, MidpointRounding.AwayFromZero);
            hz.AddRange([(byte)r.Signal.Channel, (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v]);
            var t = (ushort)Math.Round((r.Celsius ?? 99.99) * 100, MidpointRounding.AwayFromZero);
            tc.AddRange([(byte)r.Signal.Channel, (byte)(t >> 8), (byte)t]);
        }
        return Frame(seq, [Serial(sn), Time(observedLocal), new(0x02, [0x04, 0xB0]), new(0x03, [0x00]), new(0x20, [.. hz]), new(0x21, [.. tc])]);
    }

    public sealed record Downlink(ushort Seq, ushort Product, IReadOnlyList<Field> Fields)
    {
        public uint? Ident => Fields.FirstOrDefault(f => f.Type == 0xEF && f.Data.Length == 4) is { } e
            ? (uint)((e.Data[0] << 24) | (e.Data[1] << 16) | (e.Data[2] << 8) | e.Data[3]) : null;
        public DateTime? TimeValue => Fields.FirstOrDefault(f => f.Type == 0xE2 && f.Data.Length == 8) is { } t
            ? new DateTime(2000 + t.Data[0], t.Data[1], t.Data[2], t.Data[3], t.Data[4], t.Data[5], (t.Data[6] << 8) | t.Data[7]) : null;
        public bool HasTimeField => Fields.Any(f => f.Type == 0xE2);
    }

    /// <summary>Tách lệnh chiều xuống (luôn có đuôi 0D 0A từ máy thu thập); khung sai XOR bị bỏ.</summary>
    public static List<Downlink> Parse(List<byte> buf)
    {
        var list = new List<Downlink>();
        while (true)
        {
            var s = buf.IndexOf(0xFE);
            if (s < 0) { buf.Clear(); break; }
            if (s > 0) buf.RemoveRange(0, s);
            var end = -1;
            for (var i = 6; i + 1 < buf.Count; i++) if (buf[i] == 0x0D && buf[i + 1] == 0x0A) { end = i; break; }
            if (end < 0) break;
            var bytes = buf.GetRange(0, end + 2).ToArray();
            buf.RemoveRange(0, end + 2);
            byte x = 0;
            for (var i = 1; i < end - 1; i++) x ^= bytes[i];
            if (x != bytes[end - 1]) continue;
            var fields = new List<Field>();
            for (var i = 5; i + 1 < end - 1;)
            {
                var len = bytes[i + 1];
                if (i + 2 + len > end - 1) break;
                fields.Add(new(bytes[i], bytes[(i + 2)..(i + 2 + len)]));
                i += 2 + len;
            }
            list.Add(new((ushort)((bytes[1] << 8) | bytes[2]), (ushort)((bytes[3] << 8) | bytes[4]), fields));
        }
        return list;
    }
}

/// <summary>
/// Một datalogger dây rung ảo tự gửi qua TCP tới máy thu thập (như thiết bị 4G thật): đo khi ĐỒNG HỒ THIẾT BỊ tới mốc 5 phút, gửi báo cáo,
/// nhận lệnh chỉnh giờ / đặt chu kỳ của máy thu thập và trả lời như thiết bị. Mất kết nối → giữ bản tin, nối lại thì gửi bù theo thứ tự.
/// </summary>
public sealed class VwDevice(int logger, VwScenario sc, string host, int port, TimeProvider clock, VwAnswers answers, TextWriter log) : IAsyncDisposable
{
    public const int IntervalSeconds = 300;
    private readonly TimeZoneInfo _zone = TimeZoneInfo.FindSystemTimeZoneById(VwModel.IsRtu(logger) ? VwModel.RtuZone : VwModel.DctZone);
    private readonly Queue<(byte[] Bytes, DateTimeOffset Mark)> _backlog = new();
    private readonly SemaphoreSlim _write = new(1, 1);
    private readonly List<byte> _rx = [];
    private TcpClient? _tcp;
    private Task? _reader;
    private TimeSpan _offset;          // giờ thiết bị = giờ thật + _offset
    private DateTimeOffset _nextMark;
    private bool _skewApplied, _faultFrameDone;
    private int _serial;
    private ushort _seq;
    public int Sent, Frames;
    public string Serial { get; } = VwModel.LoggerSerial(logger);
    public int Logger => logger;
    public TimeSpan Offset => _offset;
    public int Pending => _backlog.Count;

    public DateTimeOffset DeviceNow => clock.GetUtcNow() + _offset;
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(2);
    private DateTime Local(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, _zone).DateTime;
    private DateTimeOffset Utc(DateTime local) => new DateTimeOffset(local, _zone.GetUtcOffset(local)).ToUniversalTime();

    public void Init()
    {
        var p = TimeSpan.FromSeconds(IntervalSeconds).Ticks;
        var now = DeviceNow;
        _nextMark = new DateTimeOffset((now.UtcTicks / p + 1) * p, TimeSpan.Zero);
    }

    /// <summary>Một nhịp (gọi mỗi giây): áp kịch bản lệch giờ, đo khi tới mốc, gửi bản tin chờ.</summary>
    public async Task TickAsync(CancellationToken ct)
    {
        var real = clock.GetUtcNow();
        if (logger == VwScenario.SkewLogger && !_skewApplied && real >= sc.SkewAt)
        {
            _skewApplied = true;
            _offset += VwScenario.SkewAmount;
            answers.Command(real, Serial, "KICH_BAN_LECH_GIO", $"đồng hồ thiết bị nhảy {VwScenario.SkewAmount.TotalSeconds:+0} s");
            log.WriteLine($"{real.ToLocalTime():HH:mm:ss} {VwModel.LoggerName(logger)}: kịch bản – đồng hồ thiết bị nhảy +{VwScenario.SkewAmount.TotalMinutes:0} phút");
        }
        while (DeviceNow >= _nextMark + Delay && _nextMark < sc.End + _offset)
        {
            Measure(real, _nextMark);
            _nextMark += TimeSpan.FromSeconds(IntervalSeconds);
        }
        await FlushAsync(real, ct);
    }

    private void Measure(DateTimeOffset real, DateTimeOffset mark)
    {
        var rows = VwModel.OnLogger(logger).Select(s => VwModel.Read(sc, s, real)).ToList();
        var fault = !_faultFrameDone && mark >= sc.FaultFramesAt && logger is VwScenario.CrcLogger or VwScenario.DupLogger;
        if (fault) _faultFrameDone = true;
        var crc = fault && logger == VwScenario.CrcLogger;
        var dup = fault && logger == VwScenario.DupLogger;
        var note = new List<string>();
        if (crc) note.Add("CRC_HONG");
        if (dup) note.Add("GUI_LAP");
        if (sc.InOutage(logger, real)) note.Add("GUI_BU");
        if (Math.Abs(_offset.TotalSeconds) > 5) note.Add($"LECH_GIO_{_offset.TotalSeconds:+0;-0}s");
        byte[] bytes = VwModel.IsRtu(logger)
            ? Sl651.Report(Serial, ++_serial, Local(DeviceNow), Local(mark), rows, crc)
            : Dct20s.Report(++_seq, Serial, Local(mark), rows);
        Frames++;
        answers.Rows(mark, real, Serial, rows, string.Join(";", note));
        _backlog.Enqueue((bytes, mark));
        if (dup) _backlog.Enqueue((bytes, mark));
        log.WriteLine($"{real.ToLocalTime():HH:mm:ss} {VwModel.LoggerName(logger)} đo mốc {mark.ToLocalTime():HH:mm}: {rows.Count} kênh" +
            (note.Count > 0 ? " – " + string.Join(", ", note) : ""));
    }

    private async Task FlushAsync(DateTimeOffset real, CancellationToken ct)
    {
        if (sc.InOutage(logger, real)) { Drop(); return; }
        if (_backlog.Count == 0) return;
        if (!await EnsureConnectedAsync(ct)) return;
        while (_backlog.TryPeek(out var f))
        {
            try
            {
                await _write.WaitAsync(ct);
                try { await _tcp!.GetStream().WriteAsync(f.Bytes, ct); } finally { _write.Release(); }
            }
            catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or InvalidOperationException) { Drop(); return; }
            _backlog.Dequeue();
            Sent++;
            await Task.Delay(50, ct); // khung kế cách nhau một chút như thiết bị thật (máy thu thập cũng tách được khi dính liền)
        }
    }

    private DateTimeOffset _lastTry = DateTimeOffset.MinValue;

    private async Task<bool> EnsureConnectedAsync(CancellationToken ct)
    {
        if (_tcp is { Connected: true }) return true;
        var now = clock.GetUtcNow();
        if (now - _lastTry < TimeSpan.FromSeconds(10)) return false;
        _lastTry = now;
        Drop();
        var c = new TcpClient { NoDelay = true };
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(5));
            await c.ConnectAsync(host, port, cts.Token);
        }
        catch (Exception e) when (e is SocketException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            c.Dispose();
            log.WriteLine($"{now.ToLocalTime():HH:mm:ss} {VwModel.LoggerName(logger)}: chưa nối được máy thu thập {host}:{port} ({_backlog.Count} bản tin chờ) – thử lại sau 10 giây");
            return false;
        }
        _tcp = c;
        _reader = ReadLoopAsync(c, ct);
        return true;
    }

    private void Drop()
    {
        try { _tcp?.Dispose(); } catch (ObjectDisposedException) { }
        _tcp = null;
    }

    private async Task ReadLoopAsync(TcpClient c, CancellationToken ct)
    {
        var buf = new byte[1024];
        try
        {
            var s = c.GetStream();
            while (!ct.IsCancellationRequested)
            {
                var n = await s.ReadAsync(buf, ct);
                if (n == 0) break;
                _rx.AddRange(buf.AsSpan(0, n).ToArray());
                if (VwModel.IsRtu(logger)) foreach (var d in Sl651.Parse(_rx)) await OnRtuCommandAsync(c, d, ct);
                else foreach (var d in Dct20s.Parse(_rx)) await OnDctCommandAsync(c, d, ct);
            }
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or OperationCanceledException) { }
    }

    private async Task ReplyAsync(TcpClient c, byte[] bytes, CancellationToken ct)
    {
        await _write.WaitAsync(ct);
        try { await c.GetStream().WriteAsync(bytes, ct); }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or InvalidOperationException) { }
        finally { _write.Release(); }
    }

    /// <summary>4AH: đặt giờ thiết bị = giờ trong lệnh (giờ địa phương thiết bị), trả 4AH. 42H: nhận tham số 23H (chu kỳ), trả 42H kèm bảng tham số.</summary>
    private async Task OnRtuCommandAsync(TcpClient c, Sl651.Downlink d, CancellationToken ct)
    {
        var real = clock.GetUtcNow();
        if (d.Station != Serial) return;
        if (d.Function == "4A" && d.SendLocal != default)
        {
            var before = _offset;
            _offset = Utc(d.SendLocal) - real;
            answers.Command(real, Serial, "SET_TIME_4AH", $"lệch trước {before.TotalSeconds:0.#} s → sau {_offset.TotalSeconds:0.#} s");
            log.WriteLine($"{real.ToLocalTime():HH:mm:ss} {VwModel.LoggerName(logger)}: nhận lệnh 4AH chỉnh giờ → {d.SendLocal:yyyy-MM-dd HH:mm:ss} (lệch trước {before.TotalSeconds:0} s)");
            await ReplyAsync(c, Sl651.Uplink(Serial, "4A", $"{d.Serial & 0xFFFF:X4}{Local(DeviceNow):yyMMddHHmmss}ST {Serial} "), ct);
        }
        else if (d.Function == "42")
        {
            var tok = d.Parameters.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var i = Array.IndexOf(tok, "23");
            var sec = i >= 0 && i + 1 < tok.Length ? tok[i + 1] : "?";
            answers.Command(real, Serial, "SET_INTERVAL_42H", $"23H = {sec} s");
            log.WriteLine($"{real.ToLocalTime():HH:mm:ss} {VwModel.LoggerName(logger)}: nhận lệnh 42H đặt chu kỳ {sec} s");
            await ReplyAsync(c, Sl651.Uplink(Serial, "42", $"{d.Serial & 0xFFFF:X4}{Local(DeviceNow):yyMMddHHmmss}ST {Serial} 20 02 23 {sec} "), ct);
        }
    }

    /// <summary>GET 0xE2 (product 0000): trả giờ thiết bị. SET 0xE2 (product 0001): đặt giờ, trả trạng thái 0x17 (đã đặt). Kèm SN + định danh tương tác 0xEF.</summary>
    private async Task OnDctCommandAsync(TcpClient c, Dct20s.Downlink d, CancellationToken ct)
    {
        var real = clock.GetUtcNow();
        if (d.Ident is not { } id || !d.HasTimeField) return;
        if (d.Product == 0x0000)
        {
            answers.Command(real, Serial, "GET_TIME_E2", $"giờ thiết bị {Local(DeviceNow):yyyy-MM-dd HH:mm:ss.fff}");
            await ReplyAsync(c, Dct20s.Frame(++_seq, [Dct20s.Serial(Serial), Dct20s.Time(Local(DeviceNow)), Dct20s.Ident(id)]), ct);
        }
        else if (d.Product == 0x0001 && d.TimeValue is { } t)
        {
            var before = _offset;
            _offset = Utc(t) - real;
            answers.Command(real, Serial, "SET_TIME_E2", $"lệch trước {before.TotalSeconds:0.###} s → sau {_offset.TotalSeconds:0.###} s");
            log.WriteLine($"{real.ToLocalTime():HH:mm:ss} {VwModel.LoggerName(logger)}: nhận lệnh SET 0xE2 chỉnh giờ → {t:yyyy-MM-dd HH:mm:ss.fff}");
            await ReplyAsync(c, Dct20s.Frame(++_seq, [Dct20s.Serial(Serial), new(0x03, [0x17]), Dct20s.Ident(id)]), ct);
        }
    }

    public async ValueTask DisposeAsync()
    {
        Drop();
        if (_reader is not null) try { await _reader; } catch (OperationCanceledException) { }
        _write.Dispose();
    }
}

/// <summary>Tệp đáp án Phase 2: dap-an.csv (mỗi kênh mỗi lần đo) + lenh.csv (lệnh máy thu thập gửi xuống, sự kiện kịch bản).</summary>
public sealed class VwAnswers(string dir)
{
    private readonly Lock _gate = new();
    public string AnswerFile { get; } = Path.Combine(dir, "dap-an.csv");
    public string CommandFile { get; } = Path.Combine(dir, "lenh.csv");
    public const string AnswerHeader = "thoi_diem_utc,thoi_diem_that_utc,bo,kenh,cam_bien,tin_hieu,hz,nhiet_c,gia_tri_muc_tieu,ghi_chu";

    public void Init()
    {
        if (!File.Exists(AnswerFile)) File.WriteAllText(AnswerFile, AnswerHeader + "\n", Encoding.UTF8);
        if (!File.Exists(CommandFile)) File.WriteAllText(CommandFile, "thoi_diem_utc,bo,lenh,chi_tiet\n", Encoding.UTF8);
    }

    public void Rows(DateTimeOffset mark, DateTimeOffset real, string logger, IEnumerable<VwModel.Reading> rows, string note)
    {
        var sb = new StringBuilder();
        foreach (var r in rows)
            sb.Append(CultureInfo.InvariantCulture, $"{Z8AiModel.Iso(mark)},{Z8AiModel.Iso(real)},{logger},{r.Signal.Channel},{r.Signal.Sensor},{r.Signal.Code}," +
                $"{(r.Hz is { } f ? VwModel.F(f, "0.0") : "M")},{(r.Celsius is { } c ? VwModel.F(c, "0.00") : "M")},{VwModel.F(r.Target)},{note}\n");
        lock (_gate) File.AppendAllText(AnswerFile, sb.ToString(), Encoding.UTF8);
    }

    public void Command(DateTimeOffset at, string logger, string kind, string detail)
    {
        lock (_gate) File.AppendAllText(CommandFile, $"{Z8AiModel.Iso(at)},{logger},{kind},\"{detail.Replace("\"", "'", StringComparison.Ordinal)}\"\n", Encoding.UTF8);
    }

    public sealed record Truth(DateTimeOffset T, DateTimeOffset Real, string Logger, int Channel, string Sensor, string Code, double? Hz, double? Celsius, double Target, string Note)
    {
        public string Output => Code.Length == 0 ? Sensor : $"{Sensor}-{Code}";
        public bool Crc => Note.Contains("CRC_HONG", StringComparison.Ordinal);
    }

    public static List<Truth> Read(string file) => File.ReadLines(file).Skip(1).Where(l => l.Length > 0).Select(l =>
    {
        var p = l.Split(',');
        static double? N(string s) => s == "M" ? null : double.Parse(s, CultureInfo.InvariantCulture);
        return new Truth(DateTimeOffset.Parse(p[0], CultureInfo.InvariantCulture), DateTimeOffset.Parse(p[1], CultureInfo.InvariantCulture), p[2],
            int.Parse(p[3], CultureInfo.InvariantCulture), p[4], p[5], N(p[6]), N(p[7]), double.Parse(p[8], CultureInfo.InvariantCulture), p.Length > 9 ? p[9] : "");
    }).ToList();

    public sealed record Cmd(DateTimeOffset T, string Logger, string Kind, string Detail);

    public static List<Cmd> ReadCommands(string file) => !File.Exists(file) ? [] : File.ReadLines(file).Skip(1).Where(l => l.Length > 0).Select(l =>
    {
        var p = l.Split(',', 4);
        return new Cmd(DateTimeOffset.Parse(p[0], CultureInfo.InvariantCulture), p[1], p[2], p.Length > 3 ? p[3].Trim('"') : "");
    }).ToList();
}
