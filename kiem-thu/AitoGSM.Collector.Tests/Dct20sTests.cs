using System.Net;
using System.Net.Sockets;
using AitoMonitoring.Collector.Core;
using AitoMonitoring.Collector.Core.Adapters;
using AitoMonitoring.Collector.Core.Adapters.Huasi;
using AitoMonitoring.Collector.Core.Spool;
using AitoMonitoring.Contracts.Edge;
using Microsoft.Extensions.Logging.Abstractions;

namespace AitoMonitoring.Collector.Tests;

/// <summary>
/// Huasi DCT20S V2.3.2 – golden frame Table 3.2 của HÃNG (HUASI_DCT20S_Manufacturer_Golden_Frame.json, MANUFACTURER_EXAMPLE_OFFLINE_ONLY).
/// Kiểm thử ngoại tuyến; chưa phải kiểm thử thiết bị thật (NOT_DEVICE_TESTED).
/// </summary>
[Collection("LenhThietBi")] // giới hạn lệnh 1 lần/giờ là trạng thái tĩnh dùng chung với DeviceCommandTests – không chạy song song
public sealed class Dct20sTests : IDisposable
{
    public static readonly byte[] Golden = Convert.FromHexString(
        "FE00000400E00E485333323130344C323030303031E2081502030B1202000002020188200F01000041E102000051360300005B1D230504000011CC210C0109BA0209CE0309D804270F130D0A");
    private const string GoldenSerial = "HS32104L200001";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aito-dct-test-" + Guid.NewGuid().ToString("N"));
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 11, 23, 9, 0, 0, TimeSpan.Zero));
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    [Fact] // Toàn bộ khẳng định của test_dct20s_golden.py trong gói R02
    public void GoldenFrame_GiaiMaDungHang()
    {
        var (frames, junk) = new Dct20sFramer().Feed(Golden);
        var f = Assert.Single(frames);
        Assert.Empty(junk);
        Assert.True(f.HasTrailer);
        Assert.Equal(0x0400, f.Product);
        Assert.Equal(0x13, Golden[^3]);
        var d = Dct20sDecoder.Decode(f);
        Assert.Equal(GoldenSerial, d.Serial);
        Assert.Equal(new DateTime(2021, 2, 3, 11, 18, 2, 0), d.LocalTime);
        Assert.Equal(new Dictionary<int, double> { [1] = 1686.5, [2] = 2079.0, [3] = 2332.5 }, d.FrequencyHz);
        Assert.Equal(new Dictionary<int, double> { [1] = 24.9, [2] = 25.1, [3] = 25.2, [4] = 99.99 }, d.TemperatureC);
        Assert.Equal(new Dictionary<int, double> { [4] = 4.556 }, d.CurrentMa);
        Assert.Equal(3.92, d.BatteryV);
        Assert.Empty(d.Issues);
    }

    [Fact] // Một bit sai → XOR sai → không có khung; khi nhàn rỗi trả toàn bộ thành "rác" để lưu, không bỏ âm thầm
    public void SaiXor_KhongNhanKhung_LuuRac()
    {
        var bad = (byte[])Golden.Clone(); bad[30] ^= 1;
        var fr = new Dct20sFramer();
        Assert.Empty(fr.Feed(bad).Frames);
        var (frames, junk) = fr.Feed([], idle: true);
        Assert.Empty(frames);
        Assert.Equal(bad.Length, junk.Sum(j => j.Length));
    }

    [Fact] // TCP phân mảnh từng byte; hai khung dính nhau; rác phía trước
    public void PhanManh_GhepGoi_RacDauLuong()
    {
        var fr = new Dct20sFramer();
        var frames = new List<Dct20sFrame>();
        var junk = new List<byte[]>();
        byte[] stream = [0x00, 0x11, .. Golden, .. Golden];
        foreach (var b in stream) { var r = fr.Feed([b]); frames.AddRange(r.Frames); junk.AddRange(r.Junk); }
        Assert.Equal(2, frames.Count);
        Assert.All(frames, f => Assert.Equal(Golden, f.Bytes));
        Assert.Equal(new byte[] { 0x00, 0x11 }, junk.SelectMany(j => j).ToArray());
        Assert.Equal(0, fr.Buffered);
    }

    [Fact] // Không có đuôi 0D0A: nhận khi khung kế bắt đầu bằng FE, hoặc khi luồng nhàn rỗi
    public void KhongDuoi_NhanKhiCoBangChung()
    {
        var noTail = Golden[..^2];
        var fr = new Dct20sFramer();
        Assert.Empty(fr.Feed(noTail).Frames); // chưa đủ bằng chứng kết thúc
        var r = fr.Feed([], idle: true);
        Assert.False(Assert.Single(r.Frames).HasTrailer);
        var fr2 = new Dct20sFramer();
        var r2 = fr2.Feed([.. noTail, .. Golden]);
        Assert.Equal(2, r2.Frames.Count);
    }

    [Theory]
    [InlineData(new byte[] { 21, 2, 3, 11, 18, 2, 3, 0xE8 }, false)] // ms = 1000
    [InlineData(new byte[] { 21, 13, 3, 11, 18, 2, 0, 0 }, false)]   // tháng 13
    [InlineData(new byte[] { 21, 2, 30, 11, 18, 2, 0, 0 }, false)]   // 30/02
    [InlineData(new byte[] { 21, 2, 3, 11, 18, 2, 0, 0 }, true)]
    public void ThoiGianE2_KiemTra(byte[] d, bool valid) => Assert.Equal(valid, Dct20sDecoder.ParseTime(d) is not null);

    private (CollectorEngine, SpoolStore, FakePlatform) Engine(string? timezone, string serial = GoldenSerial)
    {
        var s = new SpoolStore(Path.Combine(_dir, "s.db"), 1L << 30, _clock);
        var dev = new EdgeDevice(Guid.NewGuid(), "Huasi", "DCT20S", serial, "active", Dct20sAdapter.ProfileCode, "APPROVED", "SOURCE_CLOCK", 300, Transports.TcpPush, null, timezone, []);
        var p = new FakePlatform(CollectorEngineTests.Cfg() with { Devices = [dev], Signals = [] });
        var e = new CollectorEngine(s, p, new CollectorOptions(), _clock, NullLogger.Instance, "test");
        return (e, s, p);
    }

    [Fact] // Thiết bị đã đăng ký: lưu khung gốc + 8 giá trị (3 Hz, 4 °C, 1 mA) giữ giờ địa phương; 99.99 °C gắn cờ nghi ngờ
    public async Task PhienDaDangKy_TaoMau()
    {
        var (e, s, p) = Engine("Asia/Shanghai");
        using var _ = s;
        await e.RefreshConfigurationAsync(default);
        var session = new Dct20sSession(new AdapterContext(e, "huasi-dct20s"), "127.0.0.1:1");
        Assert.True(await session.FeedAsync(Golden, default));
        var obs = (await s.PendingAsync(100)).Select(x => x.Obs).ToList();
        Assert.Equal(8, obs.Count);
        Assert.All(obs, o => Assert.Equal(new DateTime(2021, 2, 3, 11, 18, 2), o.DeviceLocalTime));
        Assert.All(obs, o => Assert.Null(o.MeasuredAtUtc)); // không tự đổi sang UTC tại adapter
        Assert.Equal("TEMP_SENTINEL_UNVERIFIED", obs.Single(o => o.Dimension == "temperature" && o.ChannelCode == "4").QualityNote);
        await e.UploadRawAsync(default);
        Assert.Equal(Golden, Convert.FromBase64String(Assert.Single(p.Raws).ContentBase64));
    }

    [Fact] // A4: SN chưa đăng ký → bản tin vào vùng cách ly, không tạo số liệu, đóng phiên
    public async Task ChuaDangKy_CachLy_DongPhien()
    {
        var (e, s, p) = Engine("Asia/Shanghai", serial: "HS-KHAC-000001");
        using var _ = s;
        await e.RefreshConfigurationAsync(default);
        var session = new Dct20sSession(new AdapterContext(e, "huasi-dct20s"), "127.0.0.1:1");
        Assert.False(await session.FeedAsync(Golden, default));
        Assert.Empty(await s.PendingAsync(10));
        await e.UploadRawAsync(default); await e.FlushDiagnosticsAsync(default);
        Assert.Equal("QUARANTINED", Assert.Single(p.Raws).ParseStatus);
        Assert.Contains(p.Diagnostics, d => d.Code == EdgeDiagnosticCodes.UnregisteredDevice && d.DeviceSerial == GoldenSerial);
    }

    [Fact] // Đầu-cuối qua socket TCP thật (loopback): gửi khung bị chia nhỏ → lưu bền; adapter không gửi byte nào về thiết bị
    public async Task DauCuoi_QuaTcpThat_KhongGuiGiVeThietBi()
    {
        var (e, s, _) = Engine("Asia/Shanghai");
        using var __ = s;
        await e.RefreshConfigurationAsync(default);
        DeviceCommandPolicy.Forget(GoldenSerial, "GET_TIME"); // giới hạn 1 lần/giờ là trạng thái tĩnh – không phụ thuộc thứ tự chạy kiểm thử
        var probe = new TcpListener(IPAddress.Loopback, 0); probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
        var adapter = new Dct20sAdapter(new IPEndPoint(IPAddress.Loopback, port));
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var run = adapter.RunAsync(new AdapterContext(e, adapter.Name), cts.Token);
        await Task.Delay(200);
        using (var c = new TcpClient())
        {
            await c.ConnectAsync(IPAddress.Loopback, port);
            var st = c.GetStream();
            await st.WriteAsync(Golden.AsMemory(0, 20)); await st.FlushAsync(); await Task.Delay(50);
            await st.WriteAsync(Golden.AsMemory(20)); await st.FlushAsync();
            for (var i = 0; i < 50 && (await s.PendingAsync(10)).Count < 8; i++) await Task.Delay(100);
            await Task.Delay(200);
            // QĐ 25/11: chiều xuống chỉ được đúng MỘT lệnh đọc giờ GET 0xE2 (không kèm dữ liệu) – không phản hồi/lệnh nào khác.
            var down = new byte[c.Available];
            if (down.Length > 0) await st.ReadExactlyAsync(down);
            var f = Assert.Single(new Dct20sFramer().Feed(down).Frames);
            Assert.Equal((ushort)0, f.Product);
            Assert.Equal(0xE2, f.Fields[0].Type);
            Assert.Empty(f.Fields[0].Data);
        }
        Assert.Equal(8, (await s.PendingAsync(100)).Count);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
    }
}
