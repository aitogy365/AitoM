using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using AitoMonitoring.Collector.Core;
using AitoMonitoring.Collector.Core.Adapters;
using AitoMonitoring.Collector.Core.Adapters.Huasi;
using AitoMonitoring.Collector.Core.Spool;
using AitoMonitoring.Contracts.Edge;
using AitoMonitoring.GiaLap;
using Microsoft.Extensions.Logging.Abstractions;

namespace AitoMonitoring.Collector.Tests;

/// <summary>
/// Dự án MẪU (chủ dự án duyệt 27/11/2026): bộ đọc DCT20S THẬT của máy thu thập đọc bản tin của DCT20S ảo khớp đáp án (Hz, °C, giờ Việt Nam của mốc giờ);
/// đứt dây → kênh vắng mặt (không thành số 0); bảo trì → không có bản tin; qua TCP thật: nạp lịch sử đúng tốc độ, mốc kế tiếp tăng đúng giờ tròn.
/// </summary>
[Collection("GiaLapTcp")]
public sealed class GiaLapMauTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aito-gialap-mau-" + Guid.NewGuid().ToString("N"));
    private static readonly DemoModel.Scenario Sc = new(TaoDuAnMau.DefaultStart, new DateTimeOffset(2026, 11, 27, 3, 0, 0, TimeSpan.Zero));

    public GiaLapMauTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private static EdgeDevice Dev(int logger) => new(Guid.NewGuid(), "Huasi", "DCT20S", DemoModel.LoggerSerial(logger), "active", DemoModel.ProfileCode, "APPROVED", "SOURCE_CLOCK", null,
        Transports.TcpPush, JsonDocument.Parse("""{"pollSeconds":3600}""").RootElement.Clone(), DemoModel.Zone, []);

    private (CollectorEngine E, SpoolStore S) Engine(ManualClock clock, params int[] loggers)
    {
        var s = new SpoolStore(Path.Combine(_dir, "s.db"), 1L << 30, clock);
        var p = new FakePlatform(CollectorEngineTests.Cfg() with { Devices = [.. loggers.Select(Dev)], Signals = [] });
        return (new CollectorEngine(s, p, new CollectorOptions(), clock, NullLogger.Instance, "test"), s);
    }

    [Fact]
    public async Task BoDocThat_DocBanTinMau_KhopDapAn_DutDayVangKenh_BaoTriKhongCoBanTin()
    {
        var clock = new ManualClock(new DateTimeOffset(2026, 5, 13, 0, 0, 0, TimeSpan.Zero));
        var wl = DemoModel.Signals.Single(x => x.Sensor == DemoModel.WireBreakSensor).Logger;
        var (e, s) = Engine(clock, wl);
        using var _s = s;
        await e.RefreshConfigurationAsync(default);
        var ds = new Dct20sSession(new AdapterContext(e, "huasi-dct20s"), null);
        var dev = new DemoDevice(wl, Sc, "127.0.0.1", 1, clock, TextWriter.Null, Sc.Start);

        // 13/5 07:00 giờ VN: PZ-17 đang đứt dây → bản tin của datalogger chứa nó thiếu đúng kênh đó
        var mark = new DateTimeOffset(2026, 5, 13, 7, 0, 0, TimeSpan.FromHours(7));
        Assert.True(await ds.FeedAsync(dev.FrameFor(mark)!, default));
        var obs = (await s.PendingAsync(1000)).Select(x => x.Obs).ToList();
        var signals = DemoModel.OnLogger(wl).ToList();
        var pz17 = signals.Single(x => x.Sensor == DemoModel.WireBreakSensor);
        Assert.Equal((signals.Count - 1) * 2, obs.Count);
        Assert.DoesNotContain(obs, o => o.ChannelCode == pz17.Channel.ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach (var x in signals.Where(x => x != pz17))
        {
            var r = DemoModel.Read(Sc, x, mark);
            var ch = x.Channel.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(r.Hz!.Value, obs.Single(o => o.ChannelCode == ch && o.Dimension == Dimensions.Frequency).Number!.Value, 6);
            Assert.Equal(r.Celsius!.Value, obs.Single(o => o.ChannelCode == ch && o.Dimension == Dimensions.Temperature).Number!.Value, 6);
        }
        Assert.All(obs, o => Assert.Equal(new DateTime(2026, 5, 13, 7, 0, 0), o.DeviceLocalTime));
        Assert.All(obs, o => Assert.Null(o.QualityNote));                                  // không có °C 99,99 giả
        // 8/7 09:00: bảo trì datalogger #3 → không có bản tin; các datalogger khác vẫn đo
        var d3 = new DemoDevice(DemoModel.MaintenanceLogger, Sc, "127.0.0.1", 1, clock, TextWriter.Null, Sc.Start);
        Assert.Null(d3.FrameFor(new DateTimeOffset(2026, 7, 8, 9, 0, 0, TimeSpan.FromHours(7))));
        Assert.NotNull(d3.FrameFor(new DateTimeOffset(2026, 7, 8, 11, 0, 0, TimeSpan.FromHours(7))));
        Assert.NotNull(dev.FrameFor(new DateTimeOffset(2026, 7, 8, 9, 0, 0, TimeSpan.FromHours(7))));
        await d3.DisposeAsync(); await dev.DisposeAsync();
    }

    [Fact]
    public async Task QuaTcp_NapLichSu_DungTocDo_MocTangTronGio_TraLoiDocGio()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var start = new DateTimeOffset(2026, 7, 8, 5, 0, 0, TimeSpan.FromHours(7));
        var clock = new ManualClock(start.AddHours(10).AddMinutes(1));                      // 10 mốc tới hạn (05…14 giờ), 3 mốc bảo trì (08, 09, 10)
        await using var dev = new DemoDevice(3, Sc, "127.0.0.1", port, clock, TextWriter.Null, start) { FramesPerSecond = 3 };
        var accept = listener.AcceptTcpClientAsync();
        await dev.TickAsync(default);
        using var c = await accept;
        Assert.Equal(start.AddHours(3), dev.NextMark);                                        // đúng 3 bản tin/nhịp: 05, 06, 07 giờ
        await dev.TickAsync(default);
        Assert.Equal(start.AddHours(9), dev.NextMark);                                        // 3 mốc bảo trì bỏ qua không tốn lượt: 08, 09, 10 + 11, 12, 13
        await dev.TickAsync(default);
        Assert.Equal(start.AddHours(11), dev.NextMark);                                       // 14, 15 giờ; 16 giờ chưa tới hạn
        Assert.Equal(8, dev.Sent);
        await dev.TickAsync(default);
        Assert.Equal((start.AddHours(11), 8L), (dev.NextMark, dev.Sent));

        // đọc 8 khung DCT20S từ dòng TCP
        var buf = new List<byte>();
        var s = c.GetStream();
        var tmp = new byte[8192];
        while (Dct20sCount(buf) < 8) { var n = await s.ReadAsync(tmp); Assert.True(n > 0); buf.AddRange(tmp.AsSpan(0, n).ToArray()); }

        // máy thu thập hỏi giờ (GET 0xE2, định danh 0x11) → thiết bị trả giờ hiện tại kèm định danh
        await s.WriteAsync(Dct20sCommands.GetTime(1, 0x11));
        var reply = new List<byte>();
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline && Dct20s.Parse([.. reply]).Count == 0)
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var n = await s.ReadAsync(tmp, cts.Token); if (n == 0) break; reply.AddRange(tmp.AsSpan(0, n).ToArray());
        }
        var d = Assert.Single(Dct20s.Parse(reply));
        Assert.Equal(0x11u, d.Ident);
        Assert.Equal(DemoModel.Local(clock.GetUtcNow()), d.TimeValue);
        listener.Stop();
    }

    [Fact]
    public async Task MayThuThapNgatKetNoi_GuiLaiBanTin15PhutCuoi_TrangThaiLuuMocAnToan()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var start = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var clock = new ManualClock(start.AddHours(10));
        await using var dev = new DemoDevice(1, Sc, "127.0.0.1", port, clock, TextWriter.Null, start) { FramesPerSecond = 4 };
        var accept = listener.AcceptTcpClientAsync();
        await dev.TickAsync(default);                                                // 4 bản tin: 00…03 giờ
        var c1 = await accept;
        Assert.Equal((start.AddHours(4), start), (dev.NextMark, dev.SafeMark));         // chưa chắc đã lưu → mốc an toàn vẫn là 00 giờ
        // máy thu thập khởi động lại: đóng kết nối (phần còn trong vùng đệm TCP coi như mất)
        accept = listener.AcceptTcpClientAsync();
        c1.Client.LingerState = new LingerOption(true, 0);
        c1.Close();
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            clock.Now = clock.Now.AddSeconds(11);                                     // cho phép nối lại (10 s)
            await dev.TickAsync(default);
            if (accept.IsCompleted) break;
            await Task.Delay(50);
        }
        using var c2 = await accept;
        Assert.True(dev.Sent >= 8, $"đã gửi {dev.Sent}");                              // gửi lại 00…03 rồi tiếp
        // bản tin gửi lại trên kết nối mới bắt đầu từ mốc 00 giờ (giờ VN 07:00 ngày 1/3)
        var buf = new List<byte>(); var tmp = new byte[8192]; var s = c2.GetStream();
        while (Dct20s.Parse([.. buf]).Count == 0) { var n = await s.ReadAsync(tmp); Assert.True(n > 0); buf.AddRange(tmp.AsSpan(0, n).ToArray()); }
        var first = Dct20sDecoder.Decode(new Dct20sFramer().Feed(buf.ToArray()).Frames[0]);
        Assert.Equal(DemoModel.Local(start), first.LocalTime);
        // sau 15 phút không lỗi: mốc an toàn tiến theo
        clock.Now = clock.Now.AddMinutes(16);
        await dev.TickAsync(default);
        Assert.True(dev.SafeMark > start);
        listener.Stop();
    }

    private static int Dct20sCount(List<byte> b)
    {
        var n = 0;
        for (var i = 0; i + 1 < b.Count; i++) if (b[i] == 0x0D && b[i + 1] == 0x0A) n++;
        return n;
    }
}
