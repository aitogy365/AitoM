using System.Globalization;
using System.Net.Sockets;
using System.Text.Json;

namespace AitoGSM.GiaLap;

/// <summary>
/// Một Huasi DCT20S ảo của dự án mẫu: mỗi giờ tròn đo các kênh của mình và gửi bản tin TCP tới máy thu thập (giờ trong bản tin = giờ Việt Nam).
/// Còn mốc chưa gửi (nạp lịch sử, sau khi mất kết nối) thì gửi bù tối đa <see cref="FramesPerSecond"/> bản tin/giây. Trả lời GET 0xE2 (đọc giờ) như thiết bị thật.
/// </summary>
public sealed class DemoDevice(IDemoSite site, int logger, string host, int port, TimeProvider clock, TextWriter log, DateTimeOffset nextMark) : IAsyncDisposable
{
    /// <summary>DCT20S ảo của bộ thử nghiệm Thác Bạc (giữ chữ ký cũ cho kiểm thử).</summary>
    public DemoDevice(int logger, DemoModel.Scenario sc, string host, int port, TimeProvider clock, TextWriter log, DateTimeOffset nextMark)
        : this(new ThacBacSite(sc), logger, host, port, clock, log, nextMark) { }

    public double FramesPerSecond { get; init; } = 2;
    private readonly SemaphoreSlim _write = new(1, 1);
    private readonly List<byte> _rx = [];
    private TcpClient? _tcp;
    private Task? _reader;
    private ushort _seq;
    private double _budget;
    private DateTimeOffset _lastTry = DateTimeOffset.MinValue;
    private bool _wasOut;
    private int _fails;
    private volatile bool _lost;
    /// <summary>(lúc ghi vào TCP, mốc) các bản tin gần đây – mất kết nối thì gửi lại những bản tin ghi trong <see cref="ResendWindow"/> cuối.</summary>
    private readonly Queue<(DateTimeOffset At, DateTimeOffset Mark)> _recent = new();
    /// <summary>
    /// Ghi vào TCP thành công KHÔNG có nghĩa máy thu thập đã lưu: phần còn trong vùng đệm TCP mất khi máy thu thập khởi động lại (27/11/2026 mất 25/8→27/11
    /// khi cập nhật máy thu thập lúc đang nạp lịch sử). Gửi lại 15 phút cuối là an toàn – máy thu thập và máy chủ bỏ bản trùng theo mã mẫu.
    /// </summary>
    public static readonly TimeSpan ResendWindow = TimeSpan.FromMinutes(15);
    /// <summary>Mốc an toàn để lưu trạng thái: chạy lại từ đây không bỏ sót (bản tin của 15 phút gửi cuối được gửi lại).</summary>
    public DateTimeOffset SafeMark => _recent.Count > 0 ? _recent.Peek().Mark : NextMark;
    public string Serial { get; } = site.LoggerSerial(logger);
    public int Logger => logger;
    /// <summary>Mốc kế tiếp chưa gửi (UTC, giờ tròn). Lưu vào trạng thái để chạy lại không gửi trùng/thiếu.</summary>
    public DateTimeOffset NextMark { get; private set; } = nextMark;
    public long Sent;
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(2);

    /// <summary>Bản tin của một mốc (null = không đo: bảo trì datalogger).</summary>
    public byte[]? FrameFor(DateTimeOffset mark)
    {
        var rows = site.Rows(logger, mark);
        return rows is null ? null : Dct20s.Report(++_seq, Serial, site.Local(mark), rows);
    }

    /// <summary>Một nhịp (mỗi giây): gửi các mốc đã tới hạn, giới hạn tốc độ gửi bù.</summary>
    public async Task TickAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (site.InOutage(logger, now))
        {
            if (!_wasOut) log.WriteLine($"{Stamp(now)} {site.LoggerName(logger)}: kịch bản – mất kết nối ({site.OutageNote}), sẽ gửi bù");
            _wasOut = true; Drop(); return;
        }
        if (_wasOut) { _wasOut = false; log.WriteLine($"{Stamp(now)} {site.LoggerName(logger)}: có kết nối lại – gửi bù từ mốc {site.Local(NextMark):dd/MM HH:mm}"); }
        _budget = Math.Min(_budget + FramesPerSecond, Math.Max(FramesPerSecond, 1));
        while (true)
        {
            // kết nối vừa đứt (phát hiện ở luồng đọc) → quay lại TRƯỚC khi gửi tiếp, để bản gửi lại đi trước
            if (_lost) Rewind(now, "mất kết nối");
            if (NextMark + Delay > now || _budget < 1) break;
            var bytes = FrameFor(NextMark);
            if (bytes is not null)
            {
                if (!await EnsureConnectedAsync(ct)) return;
                if (_lost || _tcp is not { } tcp) continue;
                try
                {
                    await _write.WaitAsync(ct);
                    try { await tcp.GetStream().WriteAsync(bytes, ct); } finally { _write.Release(); }
                }
                catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or InvalidOperationException) { Drop(); Rewind(now, "lỗi ghi TCP"); return; }
                Sent++;
                _recent.Enqueue((now, NextMark));
                _budget -= 1;
            }
            NextMark += TimeSpan.FromSeconds(site.IntervalSeconds);
        }
        while (_recent.TryPeek(out var r) && now - r.At > ResendWindow) _recent.Dequeue();
    }

    /// <summary>Quay lại mốc đầu tiên của các bản tin ghi trong 15 phút cuối (chúng có thể còn trong vùng đệm TCP lúc kết nối đứt).</summary>
    private void Rewind(DateTimeOffset now, string why)
    {
        _lost = false;
        while (_recent.TryPeek(out var r) && now - r.At > ResendWindow) _recent.Dequeue();
        if (_recent.Count == 0) return;
        var from = _recent.Peek().Mark;
        log.WriteLine($"{Stamp(now)} {site.LoggerName(logger)}: {why} – gửi lại {_recent.Count} bản tin từ mốc {site.Local(from):dd/MM/yyyy HH:mm} (bản trùng được bỏ)");
        _recent.Clear();
        NextMark = from;
    }

    private string Stamp(DateTimeOffset t) => site.Local(t).ToString("dd/MM HH:mm:ss", CultureInfo.InvariantCulture);

    private async Task<bool> EnsureConnectedAsync(CancellationToken ct)
    {
        if (_tcp is { Connected: true }) return true;
        if (_tcp is not null) { _lost = true; Drop(); return false; } // kết nối cũ đã chết → nhịp sau gửi lại 15 phút cuối rồi mới nối lại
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
            if (_fails++ % 60 == 0) // lần đầu rồi 10 phút một lần (máy thu thập chỉ mở cổng khi đã có dự án mẫu)
                log.WriteLine($"{Stamp(now)} {site.LoggerName(logger)}: chưa nối được máy thu thập {host}:{port} – thử lại mỗi 10 giây (chưa tạo dự án mẫu?)");
            return false;
        }
        if (_fails > 0) log.WriteLine($"{Stamp(now)} {site.LoggerName(logger)}: đã nối máy thu thập {host}:{port}");
        _fails = 0;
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
                foreach (var d in Dct20s.Parse(_rx)) await OnCommandAsync(c, d, ct);
            }
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or OperationCanceledException) { }
        if (!ct.IsCancellationRequested && ReferenceEquals(c, _tcp)) { _lost = true; Drop(); } // máy thu thập đóng kết nối (khởi động lại…)
    }

    /// <summary>GET 0xE2 → trả giờ thiết bị (= giờ thật, đồng hồ đúng); SET 0xE2 → xác nhận 0x17 (đồng hồ vốn đúng nên máy thu thập không gửi).</summary>
    private async Task OnCommandAsync(TcpClient c, Dct20s.Downlink d, CancellationToken ct)
    {
        if (d.Ident is not { } id || !d.HasTimeField) return;
        byte[] reply = d.Product == 0x0000
            ? Dct20s.Frame(++_seq, [Dct20s.Serial(Serial), Dct20s.Time(site.Local(clock.GetUtcNow())), Dct20s.Ident(id)])
            : Dct20s.Frame(++_seq, [Dct20s.Serial(Serial), new(0x03, [0x17]), Dct20s.Ident(id)]);
        await _write.WaitAsync(ct);
        try { await c.GetStream().WriteAsync(reply, ct); }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or InvalidOperationException) { }
        finally { _write.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        Drop();
        if (_reader is not null) try { await _reader; } catch (OperationCanceledException) { }
        _write.Dispose();
    }
}

/// <summary>
/// demo-thiet-bi: chạy 7 DCT20S ảo của dự án mẫu MÃI MÃI (trên VPS, cạnh máy thu thập riêng). Trạng thái (mốc kế tiếp mỗi bộ) lưu ở trang-thai.json
/// sau mỗi phút → khởi động lại tiếp tục đúng chỗ (máy thu thập bỏ bản tin trùng nếu có).
/// </summary>
public static class DemoThietBi
{
    public sealed record State(DateTimeOffset Start, DateTimeOffset LiveFrom, Dictionary<string, DateTimeOffset> Next);

    public static async Task<int> RunAsync(Options o, CancellationToken ct)
    {
        var clock = TimeProvider.System;
        Directory.CreateDirectory(o.Dir);
        var file = Path.Combine(o.Dir, "trang-thai.json");
        var state = File.Exists(file) ? JsonSerializer.Deserialize<State>(await File.ReadAllTextAsync(file, ct))! : null;
        var kind = o.Site;
        if (state is null)
        {
            var now = clock.GetUtcNow();
            var start = o.DemoStart ?? throw new InvalidOperationException("Lần chạy đầu cần --bat-dau yyyy-MM-dd (ngày bắt đầu lịch sử, giờ Việt Nam).");
            var s0 = IDemoSite.Create(kind, start, now);
            state = new State(start, now, Enumerable.Range(1, s0.Loggers).ToDictionary(s0.LoggerSerial, _ => s0.Marks(start, start.AddHours(1)).First()));
            await Save(file, state, ct);
        }
        var site = IDemoSite.Create(kind, state.Start, state.LiveFrom);
        var log = Console.Out;
        var devices = Enumerable.Range(1, site.Loggers).Select(l => new DemoDevice(site, l, o.ModbusHost, o.ModbusPort, clock, log, state.Next[site.LoggerSerial(l)])
            { FramesPerSecond = o.Pace }).ToList();
        string L(DateTimeOffset t) => site.Local(t).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
        log.WriteLine($"{site.Title}: {site.SensorCount} cảm biến, {site.SignalCount} kênh trên {site.Loggers} DCT20S ảo → máy thu thập {o.ModbusHost}:{o.ModbusPort}. " +
            $"Lịch sử từ {L(state.Start)}, chạy thật từ {L(state.LiveFrom)}; gửi bù tối đa {o.Pace:0.##} bản tin/giây/bộ.");
        var nextSave = clock.GetUtcNow() + TimeSpan.FromMinutes(1);
        var nextLog = clock.GetUtcNow();
        try
        {
            while (!ct.IsCancellationRequested)
            {
                foreach (var d in devices) await d.TickAsync(ct);
                var now = clock.GetUtcNow();
                if (now >= nextSave)
                {
                    nextSave = now + TimeSpan.FromMinutes(1);
                    await Save(file, state with { Next = devices.ToDictionary(d => d.Serial, d => d.SafeMark) }, ct);
                }
                if (now >= nextLog)
                {
                    nextLog = now + TimeSpan.FromMinutes(5);
                    var behind = devices.Max(d => (now - d.NextMark).TotalHours);
                    log.WriteLine($"{site.Local(now):dd/MM HH:mm}: đã gửi {devices.Sum(d => d.Sent)} bản tin; mốc kế tiếp chậm nhất {L(devices.Min(d => d.NextMark))}" +
                        (behind > 1.5 ? $" (còn khoảng {behind:0} giờ số liệu chờ gửi bù)" : site.IntervalSeconds >= 3600 ? " – đã theo kịp, đo mỗi giờ tròn" : $" – đã theo kịp, đo mỗi {site.IntervalSeconds / 60} phút"));
                }
                await Task.Delay(1000, ct);
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            await Save(file, state with { Next = devices.ToDictionary(d => d.Serial, d => d.SafeMark) }, CancellationToken.None);
            foreach (var d in devices) await d.DisposeAsync();
        }
        return 0;
    }

    private static async Task Save(string file, State s, CancellationToken ct)
    {
        var tmp = file + ".tmp";
        await File.WriteAllTextAsync(tmp, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }), ct);
        File.Move(tmp, file, overwrite: true);
    }
}
