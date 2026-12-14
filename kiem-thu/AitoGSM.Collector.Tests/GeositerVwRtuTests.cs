using System.Text;
using AitoMonitoring.Collector.Core;
using AitoMonitoring.Collector.Core.Adapters.Geositer;
using AitoMonitoring.Collector.Core.Modbus;
using AitoMonitoring.Collector.Core.Spool;
using AitoMonitoring.Contracts.Edge;
using Microsoft.Extensions.Logging.Abstractions;

namespace AitoMonitoring.Collector.Tests;

/// <summary>
/// Geositer VW RTU – SL651 ASCII. Bản tin mẫu lấy NGUYÊN VĂN từ "Vibrating Wire RTU Parsing (EN).docx" của hãng (có CRC thật);
/// kiểm thử ngoại tuyến, chưa phải thiết bị thật.
/// </summary>
public sealed class GeositerVwRtuTests : IDisposable
{
    /// <summary>Dựng byte từ dòng ASCII in trong tài liệu: SOH + header 22 + STX + body + ETX/ETB + CRC 4.</summary>
    public static byte[] FromDoc(string line, byte end = Sl651Framer.Etx)
    {
        var head = line[..22]; var rest = line[23..]; var body = rest[..^5]; var crc = rest[^4..];
        return [Sl651Framer.Soh, .. Encoding.ASCII.GetBytes(head), Sl651Framer.Stx, .. Encoding.ASCII.GetBytes(body), end, .. Encoding.ASCII.GetBytes(crc)];
    }

    public static readonly byte[] R33 = FromDoc("010000000001045133009D 0078170407083046ST 0000000001 X TT 1704062230 ZX1 0.0 WD1 0.0 ZX2 0.0 WD2 0.0 ZX3 0.0 WD3 0.0 ZX4 0.0 WD4 0.0 ZX5 0.0 WD5 0.0 ZX6 0.0 WD6 0.0 VT 4.04 SIG 31  8083");
    public static readonly byte[] R32M = FromDoc("0100000000010451320085 0083170407083134ST 0000000001 X TT 1704070000 ZX1 M WD1 M ZX2 M WD2 M ZX3 M WD3 M ZX4 M WD4 M ZX5 M WD5 M ZX6 M WD6 M VT 4.04 SIG 29  F36E");
    public static readonly byte[] R37 = FromDoc("010000000001045137009D 0142170407094419ST 0000000001 X TT 1704070944 ZX1 5.1 WD1 5.1 ZX2 0.0 WD2 0.0 ZX3 5.1 WD3 5.1 ZX4 0.0 WD4 0.0 ZX5 0.0 WD5 0.0 ZX6 5.1 WD6 5.1 VT 3.99 SIG 31  778D");
    public static readonly byte[] R38P1 = FromDoc("0100000000010451380066 00D0170407090103ST 0000000001 X TT 1704062210 DRN10 ZX1 0.0 0.0 0.0 0.0 0.0 0.0 0.0 0.0 0.0 0.0 0.0 M  A9AC", Sl651Framer.Etb);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aito-geo-test-" + Guid.NewGuid().ToString("N"));
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 11, 23, 9, 0, 0, TimeSpan.Zero));
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    [Fact] // Bản tin 33H khớp từng byte với dạng HEX in trong tài liệu hãng
    public void Ban33H_KhopHexTaiLieu() => Assert.StartsWith("0130313030303030303030303130343531333330303944023030373831373034", Convert.ToHexString(R33));

    [Theory]
    [MemberData(nameof(Vectors))]
    public void BanTinHang_CrcVaDoDaiHopLe(byte[] v, string func, byte end)
    {
        var f = Assert.Single(new Sl651Framer().Feed(v).Frames);
        Assert.Equal(func, f.FunctionCode);
        Assert.Equal(end, f.EndChar);
        Assert.True(f.Uplink);
        Assert.Equal("0000000001", f.StationAddress);
    }
    public static TheoryData<byte[], string, byte> Vectors() => new()
        { { R33, "33", 0x03 }, { R32M, "32", 0x03 }, { R37, "37", 0x03 }, { R38P1, "38", 0x17 } };

    [Fact]
    public void GiaiMa37H_HzNhietDoThoiGian()
    {
        var r = Sl651Decoder.Decode(new Sl651Framer().Feed(R37).Frames[0]);
        Assert.Equal(new DateTime(2017, 4, 7, 9, 44, 0), r.ObservationTime);
        Assert.Equal(new DateTime(2017, 4, 7, 9, 44, 19), r.SendTime);
        Assert.Equal(0x142, r.MessageSerial);
        Assert.Equal("5.1", r.Frequency[1]); Assert.Equal("5.1", r.Temperature[6]); Assert.Equal("0.0", r.Frequency[2]);
        Assert.Equal(6, r.Frequency.Count); Assert.Equal(6, r.Temperature.Count);
        Assert.Equal(3.99, r.BatteryV); Assert.Equal(31, r.Signal);
        Assert.Empty(r.Issues);
    }

    [Fact] // CRC sai → không nhận; nhàn rỗi → lưu làm rác
    public void SaiCrc_KhongNhan()
    {
        var bad = (byte[])R33.Clone(); bad[60] = (byte)'9';
        var fr = new Sl651Framer();
        var r = fr.Feed(bad);
        Assert.Empty(r.Frames);
        Assert.Equal(bad.Length, r.Junk.Sum(j => j.Length) + fr.Feed([], idle: true).Junk.Sum(j => j.Length));
    }

    [Fact] // Phân mảnh từng byte, ghép 3 bản tin, rác ở giữa
    public void PhanManh_GhepGoi()
    {
        var fr = new Sl651Framer(); var frames = new List<Sl651Frame>(); var junk = new List<byte>();
        foreach (var b in (byte[])[.. R33, 0x20, 0x20, .. R32M, .. R37]) { var r = fr.Feed([b]); frames.AddRange(r.Frames); junk.AddRange(r.Junk.SelectMany(x => x)); }
        Assert.Equal(["33", "32", "37"], frames.Select(f => f.FunctionCode));
        Assert.Equal(new byte[] { 0x20, 0x20 }, junk.ToArray());
    }

    private (CollectorEngine, SpoolStore, FakePlatform) Engine(string serial = "0000000001")
    {
        var s = new SpoolStore(Path.Combine(_dir, "s.db"), 1L << 30, _clock);
        var dev = new EdgeDevice(Guid.NewGuid(), "Geositer", "VW-RTU", serial, "active", VwRtuAdapter.ProfileCode, "APPROVED", "SOURCE_CLOCK", null, Transports.TcpPush, null, "Asia/Ho_Chi_Minh", []);
        var p = new FakePlatform(CollectorEngineTests.Cfg() with { Devices = [dev], Signals = [] });
        return (new CollectorEngine(s, p, new CollectorOptions(), _clock, NullLogger.Instance, "test"), s, p);
    }

    [Fact] // "M" → chữ M + cờ lỗi đo, không thành 0; 0.0 Hz giữ nguyên + cờ cần xem xét; giờ TT giữ là giờ thiết bị
    public async Task Phien_M_Va_0Hz()
    {
        var (e, s, _) = Engine();
        using var _s = s;
        await e.RefreshConfigurationAsync(default);
        var session = new VwRtuSession(new AdapterContext(e, "geositer-vwrtu"), "127.0.0.1:1");
        Assert.True(await session.FeedAsync(R32M, default));
        Assert.True(await session.FeedAsync(R33, default));
        var obs = (await s.PendingAsync(100)).Select(x => x.Obs).ToList();
        Assert.Equal(24, obs.Count);
        var m = obs.Where(o => o.DeviceLocalTime == new DateTime(2017, 4, 7, 0, 0, 0)).ToList();
        Assert.All(m, o => { Assert.Null(o.Number); Assert.Equal("M", o.Text); Assert.Equal("SOURCE_ACQUISITION_FAILED", o.QualityNote); });
        var z = obs.Where(o => o.DeviceLocalTime == new DateTime(2017, 4, 6, 22, 30, 0)).ToList();
        Assert.All(z.Where(o => o.Dimension == "frequency"), o => { Assert.Equal(0.0, o.Number); Assert.Equal("ZERO_FREQUENCY_REVIEW", o.QualityNote); });
        Assert.All(z.Where(o => o.Dimension == "temperature"), o => Assert.Null(o.QualityNote));
    }

    [Fact] // 38H lịch sử: lưu nguyên, không dùng parser báo cáo đơn mẫu (GEO-R03-SRS-15)
    public async Task Ban38H_KhongGiaiBangParserBaoCao()
    {
        var (e, s, p) = Engine();
        using var _s = s;
        await e.RefreshConfigurationAsync(default);
        var session = new VwRtuSession(new AdapterContext(e, "geositer-vwrtu"), null);
        Assert.True(await session.FeedAsync(R38P1, default));
        Assert.Empty(await s.PendingAsync(10));
        await e.UploadRawAsync(default);
        Assert.Equal("QUARANTINED", Assert.Single(p.Raws).ParseStatus);
    }

    [Fact] // ST trong body khác địa chỉ header → từ chối, không tạo số liệu (GEO-R03-ICD-04). Khung TỔNG HỢP cho ca âm, có CRC tự tính.
    public async Task StKhacHeader_TuChoi()
    {
        var body = "0078170407083046ST 0000000002 X TT 1704062230 ZX1 2123.2 WD1 22.5 VT 4.04 SIG 31 ";
        var head = $"0100000000010451330{body.Length:X3}";
        byte[] pre = [Sl651Framer.Soh, .. Encoding.ASCII.GetBytes(head), Sl651Framer.Stx, .. Encoding.ASCII.GetBytes(body), Sl651Framer.Etx];
        byte[] frame = [.. pre, .. Encoding.ASCII.GetBytes(ModbusFrames.Crc16(pre).ToString("X4"))];
        var (e, s, p) = Engine();
        using var _s = s;
        await e.RefreshConfigurationAsync(default);
        Assert.True(await new VwRtuSession(new AdapterContext(e, "x"), null).FeedAsync(frame, default));
        Assert.Empty(await s.PendingAsync(10));
        await e.UploadRawAsync(default);
        Assert.Equal("REJECTED", Assert.Single(p.Raws).ParseStatus);
        Assert.Contains("ST_HEADER_MISMATCH", p.Raws[0].ParseNote);
    }

    [Fact]
    public async Task TramChuaDangKy_CachLy()
    {
        var (e, s, p) = Engine(serial: "0000000099");
        using var _s = s;
        await e.RefreshConfigurationAsync(default);
        Assert.False(await new VwRtuSession(new AdapterContext(e, "x"), null).FeedAsync(R37, default));
        Assert.Empty(await s.PendingAsync(10));
        await e.UploadRawAsync(default); await e.FlushDiagnosticsAsync(default);
        Assert.Equal("QUARANTINED", Assert.Single(p.Raws).ParseStatus);
        Assert.Contains(p.Diagnostics, d => d.Code == EdgeDiagnosticCodes.UnregisteredDevice && d.DeviceSerial == "0000000001");
    }
}
