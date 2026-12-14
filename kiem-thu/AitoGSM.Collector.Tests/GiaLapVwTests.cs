using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using AitoMonitoring.Collector.Core;
using AitoMonitoring.Collector.Core.Adapters;
using AitoMonitoring.Collector.Core.Adapters.Geositer;
using AitoMonitoring.Collector.Core.Adapters.Huasi;
using AitoMonitoring.Collector.Core.Spool;
using AitoMonitoring.Contracts.Edge;
using AitoMonitoring.GiaLap;
using Microsoft.Extensions.Logging.Abstractions;

namespace AitoMonitoring.Collector.Tests;

/// <summary>
/// Giả lập Phase 2 (chủ dự án duyệt 27/11/2026): bộ đọc VW-RTU / DCT20S THẬT của máy thu thập đọc bản tin của datalogger dây rung ảo khớp đáp án
/// (Hz, °C, giờ thiết bị); bản tin hỏng CRC không thành số; bản tin lặp cùng mã mẫu; qua TCP thật: máy thu thập chỉnh giờ VW-RTU lệch 2 phút (4AH),
/// đặt chu kỳ (42H), đọc giờ DCT20S (GET 0xE2) – thiết bị ảo trả lời như thiết bị và ghi lenh.csv.
/// </summary>
[Collection("GiaLapTcp")]
public sealed class GiaLapVwTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aito-gialap-vw-" + Guid.NewGuid().ToString("N"));
    private static readonly DateTimeOffset T0 = new(2026, 11, 27, 1, 0, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo Bj = TimeZoneInfo.FindSystemTimeZoneById(VwModel.RtuZone), Vn = TimeZoneInfo.FindSystemTimeZoneById(VwModel.DctZone);

    public GiaLapVwTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private static EdgeDevice Dev(int logger) => new(Guid.NewGuid(), VwModel.IsRtu(logger) ? "Geositer" : "Huasi", VwModel.IsRtu(logger) ? "VW-RTU" : "DCT20S",
        VwModel.LoggerSerial(logger), "active", VwModel.ProfileCode(logger), "APPROVED", "SOURCE_CLOCK", null, Transports.TcpPush,
        JsonDocument.Parse("""{"pollSeconds":300}""").RootElement.Clone(), VwModel.IsRtu(logger) ? VwModel.RtuZone : VwModel.DctZone, []);

    private (CollectorEngine E, SpoolStore S) Engine(ManualClock clock, params int[] loggers)
    {
        foreach (var l in loggers)
            foreach (var k in new[] { "SET_TIME", "SET_INTERVAL", "GET_TIME" }) DeviceCommandPolicy.Forget(VwModel.LoggerSerial(l), k);
        var s = new SpoolStore(Path.Combine(_dir, "s.db"), 1L << 30, clock);
        var p = new FakePlatform(CollectorEngineTests.Cfg() with { Devices = [.. loggers.Select(Dev)], Signals = [] });
        return (new CollectorEngine(s, p, new CollectorOptions(), clock, NullLogger.Instance, "test"), s);
    }

    [Fact]
    public async Task BoDocThat_DocBanTinAo_KhopDapAn_CrcHongKhongThanhSo_BanLapCungMaMau()
    {
        var clock = new ManualClock(T0.AddMinutes(10).AddSeconds(2));
        var (e, s) = Engine(clock, 1, 6);
        using var _s = s;
        await e.RefreshConfigurationAsync(default);
        var sc = new VwScenario(T0, TimeSpan.FromHours(8));
        var mark = T0.AddMinutes(10);

        // VW-RTU #1: 16 kênh (SG-01…16) – Hz 0,1 và °C 0,1 đúng như đáp án, giờ TT = giờ Bắc Kinh của mốc
        var rtu = VwModel.OnLogger(1).Select(x => VwModel.Read(sc, x, mark)).ToList();
        var rs = new VwRtuSession(new AdapterContext(e, "geositer-vwrtu"), null);
        var bjMark = TimeZoneInfo.ConvertTime(mark, Bj).DateTime;
        Assert.True(await rs.FeedAsync(Sl651.Report(VwModel.LoggerSerial(1), 1, bjMark.AddSeconds(2), bjMark, rtu), default));
        var obs = (await s.PendingAsync(1000)).Select(x => x.Obs).ToList();
        Assert.Equal(32, obs.Count);
        foreach (var r in rtu)
        {
            var ch = r.Signal.Channel.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(r.Hz, obs.Single(o => o.ChannelCode == ch && o.Dimension == Dimensions.Frequency).Number);
            Assert.Equal(r.Celsius!.Value, obs.Single(o => o.ChannelCode == ch && o.Dimension == Dimensions.Temperature).Number!.Value, 6);
        }
        Assert.All(obs, o => Assert.Equal(bjMark, o.DeviceLocalTime));

        // bản tin hỏng CRC → không thêm số nào (lưu làm byte rác)
        Assert.True(await rs.FeedAsync(Sl651.Report(VwModel.LoggerSerial(1), 2, bjMark.AddMinutes(5), bjMark.AddMinutes(5), rtu, corruptCrc: true), default));
        await rs.FlushAsync(default);
        Assert.Equal(32, (await s.PendingAsync(1000)).Count);

        // DCT20S #1: 16 kênh – Hz/10, °C/100, giờ E2 = giờ Việt Nam của mốc; gửi lặp → bộ đệm máy thu thập bỏ bản trùng (cùng mã mẫu)
        var dct = VwModel.OnLogger(6).Select(x => VwModel.Read(sc, x, mark)).ToList();
        var vnMark = TimeZoneInfo.ConvertTime(mark, Vn).DateTime;
        var frame = Dct20s.Report(1, VwModel.LoggerSerial(6), vnMark, dct);
        var ds = new Dct20sSession(new AdapterContext(e, "huasi-dct20s"), null);
        Assert.True(await ds.FeedAsync(frame, default));
        Assert.True(await ds.FeedAsync(frame, default));
        var dobs = (await s.PendingAsync(1000)).Select(x => x.Obs).Where(o => o.DeviceSerial == VwModel.LoggerSerial(6)).ToList();
        Assert.Equal(32, dobs.Count);
        foreach (var r in dct)
        {
            var ch = r.Signal.Channel.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(r.Hz!.Value, dobs.First(o => o.ChannelCode == ch && o.Dimension == Dimensions.Frequency).Number!.Value, 6);
            Assert.Equal(r.Celsius!.Value, dobs.First(o => o.ChannelCode == ch && o.Dimension == Dimensions.Temperature).Number!.Value, 6);
        }
        Assert.All(dobs, o => Assert.Equal(vnMark, o.DeviceLocalTime));
    }

    [Fact]
    public async Task QuaTcpThat_LechGio_ChinhGio4AH_DatChuKy42H_DocGioDct()
    {
        var sc = new VwScenario(T0, TimeSpan.FromHours(8));
        var clock = new ManualClock(sc.SkewAt + TimeSpan.FromSeconds(1));
        var (e, s) = Engine(clock, VwScenario.SkewLogger, 6);
        using var _s = s;
        await e.RefreshConfigurationAsync(default);
        int Free() { var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); var p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p; }
        var (rtuPort, dctPort) = (Free(), Free());
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var rtuRun = new VwRtuAdapter(new IPEndPoint(IPAddress.Loopback, rtuPort)).RunAsync(new AdapterContext(e, "geositer-vwrtu"), cts.Token);
        var dctRun = new Dct20sAdapter(new IPEndPoint(IPAddress.Loopback, dctPort)).RunAsync(new AdapterContext(e, "huasi-dct20s"), cts.Token);
        var answers = new VwAnswers(_dir);
        answers.Init();
        await using var rtu = new VwDevice(VwScenario.SkewLogger, sc, "127.0.0.1", rtuPort, clock, answers, TextWriter.Null);
        await using var dct = new VwDevice(6, sc, "127.0.0.1", dctPort, clock, answers, TextWriter.Null);
        rtu.Init(); dct.Init();

        // mốc kế tiếp M; đồng hồ VW-RTU #2 nhảy +120 s → thiết bị đo lúc giờ thật M − 120 s, TT vẫn ghi M
        var mark = new DateTimeOffset((clock.Now.UtcTicks / TimeSpan.FromMinutes(5).Ticks + 1) * TimeSpan.FromMinutes(5).Ticks, TimeSpan.Zero);
        clock.Now = mark - TimeSpan.FromSeconds(110);
        await rtu.TickAsync(cts.Token);
        Assert.Equal(1, rtu.Sent);                       // (4AH có thể đã về và chỉnh giờ ngay – kiểm độ lệch lúc đo qua đáp án bên dưới)
        await Until(() => Commands().Any(c => c.Kind == "SET_TIME_4AH") && Commands().Any(c => c.Kind == "SET_INTERVAL_42H"), cts.Token);
        Assert.True(rtu.Offset.Duration() < TimeSpan.FromSeconds(1), $"sau 4AH vẫn lệch {rtu.Offset}");
        Assert.Contains(Commands(), c => c.Kind == "SET_INTERVAL_42H" && c.Detail.Contains("300", StringComparison.Ordinal));
        var obs = (await s.PendingAsync(1000)).Select(x => x.Obs).Where(o => o.DeviceSerial == VwModel.LoggerSerial(VwScenario.SkewLogger)).ToList();
        Assert.Equal(2 * VwModel.OnLogger(VwScenario.SkewLogger).Count(), obs.Count);
        Assert.All(obs, o => Assert.Equal(TimeZoneInfo.ConvertTime(mark, Bj).DateTime, o.DeviceLocalTime));
        var truth = VwAnswers.Read(answers.AnswerFile);
        Assert.All(truth, t => { Assert.Equal(mark, t.T); Assert.Equal(mark - TimeSpan.FromSeconds(110), t.Real); Assert.StartsWith("LECH_GIO_+120s", t.Note); });
        Assert.Contains(Commands(), c => c.Kind == "KICH_BAN_LECH_GIO");

        // DCT20S: bản tin đầu → máy thu thập đọc giờ (GET 0xE2) → thiết bị ảo trả giờ; không lệch nên không chỉnh
        clock.Now = mark + TimeSpan.FromSeconds(3);
        await dct.TickAsync(cts.Token);
        await Until(() => Commands().Any(c => c.Kind == "GET_TIME_E2"), cts.Token);
        await Task.Delay(300, cts.Token);
        Assert.DoesNotContain(Commands(), c => c.Kind == "SET_TIME_E2");
        Assert.Equal(TimeSpan.Zero, dct.Offset);
        var dobs = (await s.PendingAsync(1000)).Select(x => x.Obs).Where(o => o.DeviceSerial == VwModel.LoggerSerial(6)).ToList();
        Assert.Equal(32, dobs.Count);

        await cts.CancelAsync();
        try { await Task.WhenAll(rtuRun, dctRun); } catch (OperationCanceledException) { }
        List<VwAnswers.Cmd> Commands() => VwAnswers.ReadCommands(answers.CommandFile);
    }

    [Fact]
    public async Task MatKetNoi_GiuBanTin_NoiLaiGuiBuTheoThuTu()
    {
        var sc = new VwScenario(T0, TimeSpan.FromHours(8));
        var clock = new ManualClock(sc.Outage.From - TimeSpan.FromMinutes(6));
        var (e, s) = Engine(clock, VwScenario.OutageLogger);
        using var _s = s;
        await e.RefreshConfigurationAsync(default);
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); var port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = new Dct20sAdapter(new IPEndPoint(IPAddress.Loopback, port)).RunAsync(new AdapterContext(e, "huasi-dct20s"), cts.Token);
        var answers = new VwAnswers(_dir);
        answers.Init();
        await using var d = new VwDevice(VwScenario.OutageLogger, sc, "127.0.0.1", port, clock, answers, TextWriter.Null);
        d.Init();
        // đi từng 30 s qua khoảng mất kết nối (20 phút) và thêm 6 phút
        for (var t = clock.Now; t < sc.Outage.To + TimeSpan.FromMinutes(6); t += TimeSpan.FromSeconds(30))
        {
            clock.Now = t;
            await d.TickAsync(cts.Token);
            if (sc.InOutage(VwScenario.OutageLogger, t)) Assert.True(d.Pending >= 0);
        }
        Assert.Equal(0, d.Pending);
        var truth = VwAnswers.Read(answers.AnswerFile);
        var marks = truth.Select(t => t.T).Distinct().OrderBy(t => t).ToList();
        Assert.True(truth.Count(t => t.Note.Contains("GUI_BU", StringComparison.Ordinal)) > 0);
        await Until(async () => (await s.PendingAsync(5000)).Select(x => x.Obs.DeviceLocalTime).Distinct().Count() == marks.Count, cts.Token);
        Assert.Equal(d.Frames, d.Sent);
        await cts.CancelAsync();
        try { await run; } catch (OperationCanceledException) { }
    }

    private static async Task Until(Func<bool> ok, CancellationToken ct)
    {
        while (!ok()) await Task.Delay(50, ct);
    }

    private static async Task Until(Func<Task<bool>> ok, CancellationToken ct)
    {
        while (!await ok()) await Task.Delay(50, ct);
    }
}
