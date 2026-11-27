using System.Globalization;
using System.Text;
using AitoMonitoring.Collector.Core;
using AitoMonitoring.Collector.Core.Adapters;
using AitoMonitoring.Collector.Core.Adapters.Geositer;
using AitoMonitoring.Collector.Core.Adapters.Huasi;
using AitoMonitoring.Collector.Core.Modbus;
using AitoMonitoring.Collector.Core.Spool;
using AitoMonitoring.Contracts.Edge;
using Microsoft.Extensions.Logging.Abstractions;

namespace AitoMonitoring.Collector.Tests;

/// <summary>
/// QĐ 25/11/2026 – 2 lệnh xuống datalogger được mở có kiểm soát: CHỈNH GIỜ và ĐẶT CHU KỲ. Bản tin dựng theo ví dụ của hãng
/// (SL651 4AH có CRC thật 1F9D; DCT20S V2.3.2 E2/EF). Kiểm thử ngoại tuyến – chưa phải thiết bị thật.
/// </summary>
[Collection("LenhThietBi")]
public sealed class DeviceCommandTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aito-cmd-test-" + Guid.NewGuid().ToString("N"));
    // 23/11/2026 09:00:00 UTC = 17:00:00 giờ Bắc Kinh
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 11, 23, 9, 0, 0, TimeSpan.Zero));
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private static readonly TimeZoneInfo Bj = TimeZoneInfo.FindSystemTimeZoneById("Asia/Shanghai");

    [Fact] // Khớp TỪNG BYTE với ví dụ 4AH in trong tài liệu hãng (gồm CRC 1F9D)
    public void Sl651_4AH_KhopViDuHang()
    {
        var b = Sl651Commands.SetTime("0000000001", "01", "0451", 0, new DateTime(2015, 10, 27, 16, 8, 49));
        Assert.Equal("01" + "30303030303030303031" + "3031" + "30343531" + "3441" + "38303130" + "02" + "30303030313531303237313630383439" + "05" + "31463944",
            Convert.ToHexString(b));
    }

    [Fact] // 42H: thân = số thứ tự + giờ gửi + "23 <giây> " (đúng dạng ví dụ hãng "…12501220 02 23 3600 "); ngoài 60–59940 bị từ chối
    public void Sl651_42H_DatChuKy()
    {
        var b = Sl651Commands.SetSamplingInterval("0000000001", "01", "0451", 0, new DateTime(2016, 3, 29, 12, 50, 12), 3600);
        var s = Encoding.ASCII.GetString(b);
        Assert.Equal("\u0001" + "0000000001010451" + "42" + "8018" + "\u0002" + "0000160329125012" + "23 3600 " + "\u0005", s[..^4]);
        Assert.Equal(ModbusFrames.Crc16(b.AsSpan(0, b.Length - 4)).ToString("X4", CultureInfo.InvariantCulture), s[^4..]);
        Assert.Throws<ArgumentOutOfRangeException>(() => Sl651Commands.SetSamplingInterval("0000000001", "01", "0451", 0, DateTime.Now, 30));
        Assert.Equal("3600", Sl651Commands.Param("001E160329162021ST 0000000001 20 02 23 3600 ", "23"));
        Assert.Equal("02", Sl651Commands.Param("001E160329162021ST 0000000001 20 02 23 3600 ", "20"));
        Assert.Null(Sl651Commands.Param("001E160329162021ST 0000000001 20 02", "23"));
    }

    [Fact] // DCT20S: GET/SET E2 có định danh EF; XOR từ số thứ tự tới hết dữ liệu; bộ tách khung của chính hệ thống đọc lại được
    public void Dct20s_E2_GetSet()
    {
        var get = Dct20sCommands.GetTime(7, 0x000004D2);
        Assert.Equal("FE00070000E200EF04000004D2", Convert.ToHexString(get)[..26]);
        var set = Dct20sCommands.SetTime(8, new DateTime(2020, 5, 26, 11, 36, 7, 320), 0x000004D2);
        var f = Assert.Single(new Dct20sFramer().Feed(set).Frames);
        Assert.Equal((ushort)1, f.Product);
        Assert.Equal(new byte[] { 0x14, 0x05, 0x1A, 0x0B, 0x24, 0x07, 0x01, 0x40 }, f.Fields[0].Data); // = ví dụ "E2 08 14 05 1A 0B 24 07 01 40" của hãng
        Assert.Equal(0x000004D2u, Dct20sCommands.Ident(f));
    }

    private (CollectorEngine E, SpoolStore S, FakePlatform P) Engine(EdgeDevice dev)
    {
        var s = new SpoolStore(Path.Combine(_dir, "s.db"), 1L << 30, _clock);
        var p = new FakePlatform(CollectorEngineTests.Cfg() with { Devices = [dev], Signals = [] });
        return (new CollectorEngine(s, p, new CollectorOptions(), _clock, NullLogger.Instance, "test"), s, p);
    }

    private static System.Text.Json.JsonElement Conn(string json) => System.Text.Json.JsonDocument.Parse(json).RootElement.Clone();

    /// <summary>Bản tin chiều LÊN SL651 hợp lệ (CRC thật) – dùng cho báo cáo có giờ gửi tùy ý và phản hồi 42H/4AH.</summary>
    private static byte[] Up(string station, string func, string body, byte end = Sl651Framer.Etx)
    {
        var head = "01" + station + "0451" + func + "0" + body.Length.ToString("X3", CultureInfo.InvariantCulture);
        var b = new List<byte> { Sl651Framer.Soh }; b.AddRange(Encoding.ASCII.GetBytes(head)); b.Add(Sl651Framer.Stx); b.AddRange(Encoding.ASCII.GetBytes(body)); b.Add(end);
        b.AddRange(Encoding.ASCII.GetBytes(ModbusFrames.Crc16(b.ToArray()).ToString("X4", CultureInfo.InvariantCulture)));
        return [.. b];
    }

    [Fact] // Geositer lệch +2 phút → 4AH đặt đúng giờ Bắc Kinh; chu kỳ 600 s → 42H; phản hồi 42H xác nhận → không gửi lại; báo cáo kế trong 1 giờ không gửi lặp
    public async Task Geositer_LechGio_ChinhGio_DatChuKy_XacNhan()
    {
        const string st = "0000000777";
        DeviceCommandPolicy.Forget(st, "SET_TIME"); DeviceCommandPolicy.Forget(st, "SET_INTERVAL");
        var dev = new EdgeDevice(Guid.NewGuid(), "Geositer", "VW-RTU", st, "active", VwRtuAdapter.ProfileCode, "APPROVED", "SOURCE_CLOCK", null, Transports.TcpPush,
            Conn("""{"pollSeconds":600}"""), "Asia/Shanghai", []);
        var (e, s, p) = Engine(dev);
        using var _s = s;
        await e.RefreshConfigurationAsync(default);
        var sent = new List<byte[]>();
        var session = new VwRtuSession(new AdapterContext(e, "geositer-vwrtu"), null) { Send = (b, _) => { sent.Add(b); return Task.CompletedTask; } };
        // giờ gửi của trạm 17:02:00 (Bắc Kinh) trong khi giờ chuẩn 17:00:00 → lệch +120 s
        var report = Up(st, "32", "0001261123170200ST " + st + " X TT 2611231700 ZX1 1234.5 WD1 21.0 VT 4.04 SIG 29 ");
        Assert.True(await session.FeedAsync(report, default));
        Assert.Equal(2, sent.Count);
        var t = Assert.Single(new Sl651FramerDown().Parse(sent[0]));
        Assert.Equal(("4A", "261123170000"), (t.Func, t.Body[4..16]));                       // đặt đúng 17:00:00 giờ Bắc Kinh
        var i = Assert.Single(new Sl651FramerDown().Parse(sent[1]));
        Assert.Equal(("42", "23 600 "), (i.Func, i.Body[16..]));
        var clock = (dynamic)e.AdapterStatus[$"geositer-vwrtu.{st}.clock"]!;
        Assert.Equal(120000d, (double)clock.GetType().GetProperty("skewMs")!.GetValue(clock));

        // trạm xác nhận chu kỳ; báo cáo kế (vẫn lệch) trong vòng 1 giờ → không gửi lại lệnh nào
        Assert.True(await session.FeedAsync(Up(st, "42", "0002261123170005ST " + st + " 20 02 23 600 "), default));
        Assert.True(await session.FeedAsync(Up(st, "32", "0003261123170300ST " + st + " X TT 2611231701 ZX1 1234.6 WD1 21.0 VT 4.04 SIG 29 "), default));
        Assert.Equal(2, sent.Count);

        await e.FlushDiagnosticsAsync(default);
        Assert.Contains(p.Diagnostics, d => d.Code == EdgeDiagnosticCodes.DeviceCommand && d.Detail!.Value.GetRawText().Contains("SET_TIME"));
        Assert.Contains(p.Diagnostics, d => d.Code == EdgeDiagnosticCodes.DeviceCommand && d.Detail!.Value.GetRawText().Contains("SET_INTERVAL"));
        Assert.Contains(p.Diagnostics, d => d.Code == EdgeDiagnosticCodes.DeviceCommand && d.Detail!.Value.GetRawText().Contains("ACK"));
    }

    [Fact] // Chưa khai múi giờ đồng hồ thiết bị → không gửi lệnh nào (không đoán); clockSync=false → chỉ đo lệch, không chỉnh
    public async Task Geositer_ThieuMuiGio_HoacTatChinhGio_KhongGui()
    {
        foreach (var (tz, conn, st) in new[] { ((string?)null, """{"pollSeconds":600}""", "0000000778"), ("Asia/Shanghai", """{"clockSync":false}""", "0000000779") })
        {
            DeviceCommandPolicy.Forget(st, "SET_TIME"); DeviceCommandPolicy.Forget(st, "SET_INTERVAL");
            var dev = new EdgeDevice(Guid.NewGuid(), "Geositer", "VW-RTU", st, "active", VwRtuAdapter.ProfileCode, "APPROVED", "SOURCE_CLOCK", null, Transports.TcpPush, Conn(conn), tz, []);
            var (e, s, _) = Engine(dev);
            using var _s = s;
            await e.RefreshConfigurationAsync(default);
            var sent = new List<byte[]>();
            var session = new VwRtuSession(new AdapterContext(e, "geositer-vwrtu"), null) { Send = (b, _) => { sent.Add(b); return Task.CompletedTask; } };
            Assert.True(await session.FeedAsync(Up(st, "32", "0001261123170200ST " + st + " X TT 2611231700 ZX1 1234.5 WD1 21.0 VT 4.04 SIG 29 "), default));
            Assert.Empty(sent);
        }
    }

    [Fact] // DCT20S: bản tin số liệu → GET E2 (chỉ đọc); phản hồi lệch −90 s → SET E2 đúng giờ; phản hồi 0x17 → xác nhận; không gửi E5
    public async Task Dct20s_DocGio_ChinhGio_XacNhan()
    {
        const string sn = "HS32104L200001";
        DeviceCommandPolicy.Forget(sn, "GET_TIME"); DeviceCommandPolicy.Forget(sn, "SET_TIME");
        var dev = new EdgeDevice(Guid.NewGuid(), "Huasi", "DCT20S", sn, "active", Dct20sAdapter.ProfileCode, "APPROVED", "SOURCE_CLOCK", 300, Transports.TcpPush,
            Conn("""{"pollSeconds":600}"""), "Asia/Shanghai", []);
        var (e, s, p) = Engine(dev);
        using var _s = s;
        await e.RefreshConfigurationAsync(default);
        var sent = new List<byte[]>();
        var session = new Dct20sSession(new AdapterContext(e, "huasi-dct20s"), null) { Send = (b, _) => { sent.Add(b); return Task.CompletedTask; } };
        Assert.True(await session.FeedAsync(Dct20sTests.Golden, default));
        var get = Assert.Single(new Dct20sFramer().Feed(Assert.Single(sent)).Frames);
        Assert.Equal((ushort)0, get.Product);
        Assert.Equal(0xE2, get.Fields[0].Type);
        var ident = Dct20sCommands.Ident(get)!.Value;

        // phản hồi GET: SN + giờ thiết bị 16:58:30.000 (Bắc Kinh) – chậm 90 s so với 17:00:00
        var snf = new Dct20sField(0xE0, Encoding.ASCII.GetBytes(sn));
        var resp = Dct20sCommands.Frame(1, 0x0400, [snf, new(0xE2, [26, 11, 23, 16, 58, 30, 0, 0])], ident);
        Assert.True(await session.FeedAsync(resp, default));
        Assert.Equal(2, sent.Count);
        var set = Assert.Single(new Dct20sFramer().Feed(sent[1]).Frames);
        Assert.Equal((ushort)1, set.Product);
        Assert.Equal(new byte[] { 26, 11, 23, 17, 0, 0, 0, 0 }, set.Fields[0].Data);
        Assert.DoesNotContain(sent, b => b.Length > 5 && b[5] == 0xE5); // chu kỳ chưa gửi – tài liệu hãng mâu thuẫn

        // phản hồi SET thành công (03 01 17)
        Assert.True(await session.FeedAsync(Dct20sCommands.Frame(2, 0x0400, [snf, new(0x03, [0x17])], Dct20sCommands.Ident(set)!.Value), default));
        Assert.True(e.AdapterStatus.ContainsKey($"huasi-dct20s.{sn}.clockSetConfirmedAt"));
        Assert.Equal(2, sent.Count);
        await e.FlushDiagnosticsAsync(default);
        Assert.Contains(p.Diagnostics, d => d.Code == EdgeDiagnosticCodes.DeviceCommand && d.Detail!.Value.GetRawText().Contains("\"ok\":true"));
    }

    /// <summary>Đọc lại bản tin chiều XUỐNG SL651 (để kiểm nội dung lệnh đã gửi).</summary>
    private sealed class Sl651FramerDown
    {
        public IEnumerable<(string Func, string Body)> Parse(byte[] b)
        {
            var head = Encoding.ASCII.GetString(b, 1, 22);
            Assert.Equal(Sl651Framer.Stx, b[23]);
            var len = int.Parse(head[19..22], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            Assert.Equal('8', head[18]);
            Assert.Equal(Sl651Commands.Enq, b[24 + len]);
            Assert.Equal(ModbusFrames.Crc16(b.AsSpan(0, b.Length - 4)).ToString("X4", CultureInfo.InvariantCulture), Encoding.ASCII.GetString(b, b.Length - 4, 4));
            yield return (head[16..18], Encoding.ASCII.GetString(b, 24, len));
        }
    }
}
