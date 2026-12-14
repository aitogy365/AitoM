using System.Text.Json;
using AitoMonitoring.Collector.Core;
using AitoMonitoring.Collector.Core.Adapters.Seneca;
using AitoMonitoring.Collector.Core.Modbus;
using AitoMonitoring.Collector.Core.Spool;
using AitoMonitoring.Contracts.Edge;
using Microsoft.Extensions.Logging.Abstractions;

namespace AitoMonitoring.Collector.Tests;

/// <summary>Thiết bị Z-8AI giả trong bộ nhớ: 64 holding register (40001 → chỉ số 0). Dữ liệu HƯ CẤU, không phải thiết bị thật.</summary>
public sealed class FakeZ8Ai : IModbusTransport
{
    public ushort[] Regs { get; } = new ushort[64];
    public byte? ExceptionOn { get; set; }
    public bool Timeout { get; set; }
    public int Reads { get; private set; }

    public Task<ModbusRead> ReadHoldingAsync(byte unit, ushort start, ushort count, CancellationToken ct)
    {
        Reads++;
        var req = ModbusFrames.RtuReadHolding(unit, start, count);
        if (Timeout) return Task.FromResult(new ModbusRead(null, req, [], null, "Hết thời gian chờ (timeout)"));
        if (ExceptionOn is { } ex && start == 2) return Task.FromResult(new ModbusRead(null, req, [unit, 0x83, ex], ex, $"Modbus exception {ex}"));
        // Như Z-8AI thật (kiểm 24/11/2026): đọc quá 12 thanh ghi một lần → exception 2
        if (count > 12) return Task.FromResult(new ModbusRead(null, req, [unit, 0x83, 2], 2, "Modbus exception 2"));
        return Task.FromResult(new ModbusRead(Regs.AsSpan(start, count).ToArray(), req, [unit, 3], null, null));
    }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>Đặt thang đo kênh i (1..8): ESS, EES, NSS, NES, FLAGS.</summary>
    public void Scale(int ch, short ess, short ees, short nss, short nes, ushort flags)
    {
        var b = 13 + 6 * (ch - 1);
        Regs[b] = (ushort)ess; Regs[b + 1] = (ushort)ees; Regs[b + 2] = (ushort)nss; Regs[b + 3] = (ushort)nes; Regs[b + 5] = flags;
    }
}

public sealed class SenecaZ8AiTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aito-seneca-test-" + Guid.NewGuid().ToString("N"));
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 11, 23, 9, 0, 0, TimeSpan.Zero));
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    // ---------- Vector chính thức SENECA_R02_Test_Vectors.json
    [Theory]
    [InlineData(5000, 0, 10000, 0, 10000, 5000.0)]        // ap_mV
    [InlineData(5000, 4000, 20000, 0, 10000, 12000.0)]    // dong_uA
    [InlineData(-1, -10000, 10000, -10000, 10000, -1.0)]  // signed_word
    public void QuyDoi_TheoVectorR02(short n, short ess, short ees, short nss, short nes, double expected) =>
        Assert.Equal(expected, SenecaScale.Electrical(n, ess, ees, nss, nes));

    [Fact] public void QuyDoi_NesBangNss_InvalidScale() => Assert.Null(SenecaScale.Electrical(5000, 0, 10000, 10000, 10000));
    [Fact] public void Signed_FFFF_8000() { Assert.Equal(-1, SenecaScale.ToInt16(0xFFFF)); Assert.Equal(-32768, SenecaScale.ToInt16(0x8000)); }

    // ---------- Vector SENECA_R02_TCP_Modbus_Frames.json
    [Fact] public void KhungRtu_DocTamKenh() => Assert.Equal("010300020008E5CC", Convert.ToHexString(ModbusFrames.RtuReadHolding(1, 2, 8)));
    [Fact] public void KhungTcp_DocTamKenh() => Assert.Equal("000100000006010300020008", Convert.ToHexString(ModbusFrames.TcpReadHolding(1, 1, 2, 8)));

    [Fact]
    public void PhanHoiRtu_CrcVaException()
    {
        var ok = new List<byte> { 1, 3, 4, 0x13, 0x88, 0xFF, 0xFF };
        var crc = ModbusFrames.Crc16(ok.ToArray()); ok.Add((byte)crc); ok.Add((byte)(crc >> 8));
        var (regs, _, err) = ModbusFrames.ParseRtu(ok.ToArray(), 1, 2);
        Assert.Null(err);
        Assert.Equal(new ushort[] { 5000, 0xFFFF }, regs);
        var bad = ok.ToArray(); bad[3] ^= 1;
        Assert.Equal("Sai CRC16", ModbusFrames.ParseRtu(bad, 1, 2).Error);
        var ex = new List<byte> { 1, 0x83, 2 }; var c2 = ModbusFrames.Crc16(ex.ToArray()); ex.Add((byte)c2); ex.Add((byte)(c2 >> 8));
        var pex = ModbusFrames.ParseRtu(ex.ToArray(), 1, 8);
        Assert.Equal((byte)2, pex.Exception);
        Assert.Null(pex.Regs);
        Assert.Equal("Sai địa chỉ slave 1", ModbusFrames.ParseRtu(ok.ToArray(), 2, 2).Error);
    }

    [Fact]
    public void PhanHoiTcp_KhongNhamVoiRtu()
    {
        byte[] ok = [0, 7, 0, 0, 0, 7, 1, 3, 4, 0x13, 0x88, 0, 1];
        Assert.Equal(new ushort[] { 5000, 1 }, ModbusFrames.ParseTcp(ok, 7, 1, 2).Regs);
        Assert.Equal("Sai transaction id", ModbusFrames.ParseTcp(ok, 8, 1, 2).Error);
        byte[] lenBad = [0, 7, 0, 0, 0, 9, 1, 3, 4, 0x13, 0x88, 0, 1];
        Assert.Equal("Sai độ dài MBAP", ModbusFrames.ParseTcp(lenBad, 7, 1, 2).Error);
    }

    // ---------- Một chu kỳ đọc đầy đủ qua engine
    private static EdgeDevice Device(string? conn = """{"port":"COM3","baudRate":38400,"parity":"None","stopBits":1,"unitId":1,"pollSeconds":60,"timeoutMs":500}""") =>
        new(Guid.NewGuid(), "Seneca", "Z-8AI", "Z8-HU-CAU-01", "active", SenecaZ8AiAdapter.ProfileCode, "APPROVED", "EDGE_ASSIGNED", null, Transports.Rs485,
            conn is null ? null : JsonDocument.Parse(conn).RootElement, null, []);

    private (CollectorEngine Engine, SpoolStore Spool, FakePlatform Platform) Engine()
    {
        var s = new SpoolStore(Path.Combine(_dir, "s.db"), 1L << 30, _clock);
        var p = new FakePlatform(CollectorEngineTests.Cfg());
        return (new CollectorEngine(s, p, new CollectorOptions(), _clock, NullLogger.Instance, "test"), s, p);
    }

    [Fact]
    public async Task ChuKyDoc_DongApDung_KenhTatBoQua_ThangLoiKhongCongBo()
    {
        var (e, s, p) = Engine();
        using var _ = s;
        var dev = new FakeZ8Ai();
        dev.Scale(1, 4000, 20000, 0, 10000, 0x81);   // dòng 4–20 mA, bật
        dev.Scale(2, 0, 10000, 0, 10000, 0x80);      // áp 0–10 V, bật
        dev.Scale(3, 0, 10000, 0, 10000, 0x00);      // tắt
        dev.Scale(4, 0, 10000, 5000, 5000, 0x80);    // NES = NSS → INVALID_SCALE
        dev.Regs[2] = 5000; dev.Regs[3] = 2500; dev.Regs[4] = 7000; dev.Regs[5] = 100;
        var adapter = new SenecaZ8AiAdapter(_ => dev);
        var d = Device();
        await adapter.PollOnceAsync(new AdapterContext(e, adapter.Name), d, SenecaZ8AiAdapter.Settings.From(d), default);

        var obs = (await s.PendingAsync(100)).Select(x => x.Obs).OrderBy(o => o.ChannelCode).ToList();
        Assert.Equal(2, obs.Count);
        Assert.Equal(("1", "current", "mA", 12.0), (obs[0].ChannelCode, obs[0].Dimension, obs[0].Unit, obs[0].Number!.Value));
        Assert.Equal(("2", "voltage", "V", 2.5), (obs[1].ChannelCode, obs[1].Dimension, obs[1].Unit, obs[1].Number!.Value));
        Assert.All(obs, o => Assert.Equal(TimeBases.EdgeAssigned, o.TimeBasis));
        Assert.All(obs, o => Assert.Equal(_clock.Now, o.MeasuredAtUtc));
        await e.FlushDiagnosticsAsync(default);
        Assert.Contains(p.Diagnostics, x => x.Code == EdgeDiagnosticCodes.ConfigInvalid);

        await e.UploadRawAsync(default);
        var raw = JsonDocument.Parse(Convert.FromBase64String(Assert.Single(p.Raws).ContentBase64)).RootElement;
        Assert.Equal(12, raw.GetProperty("frames").GetArrayLength()); // danh tính, FW, truyền thông, 8 khối thang đo (6 thanh ghi/kênh), dữ liệu
        Assert.Equal("PARSED", Assert.Single(p.Raws).ParseStatus);
    }

    [Fact]
    public async Task LoiTrangThai_GanCoNghiNgo_KhongTraVe0()
    {
        var (e, s, _) = Engine();
        using var __ = s;
        var dev = new FakeZ8Ai();
        dev.Scale(1, 0, 10000, 0, 10000, 0x80);
        dev.Regs[1] = 0x2000; // bit13 EEPROM
        dev.Regs[2] = 1234;
        var adapter = new SenecaZ8AiAdapter(_ => dev);
        var d = Device();
        await adapter.PollOnceAsync(new AdapterContext(e, adapter.Name), d, SenecaZ8AiAdapter.Settings.From(d), default);
        var o = Assert.Single(await s.PendingAsync(10)).Obs;
        Assert.Equal(1.234, o.Number);
        Assert.StartsWith("DEV_STATUS_2000", o.QualityNote);
    }

    [Fact] // Sự cố 25/11 16:06: cổng CH340 "treo" – chỉ hết giờ; 3 lần liên tiếp → đóng cổng (trả kết nối) và mở lại ở lần sau, đọc lại được
    public async Task HetGio3Lan_DongVaMoLaiCong()
    {
        var (e, s, _) = Engine();
        using var __ = s;
        var hung = new FakeZ8Ai { Timeout = true };
        var good = new FakeZ8Ai();
        good.Scale(1, 0, 10000, 0, 10000, 0x80); good.Regs[2] = 1000;
        var opened = 0;
        var adapter = new SenecaZ8AiAdapter(_ => ++opened == 1 ? hung : good);
        var d = Device();
        for (var i = 0; i < 3; i++)
        {
            await adapter.PollOnceAsync(new AdapterContext(e, adapter.Name), d, SenecaZ8AiAdapter.Settings.From(d), default);
            _clock.Now = _clock.Now.AddMinutes(1);
        }
        Assert.Equal(1, opened);                                     // 3 lần hết giờ trên cùng một cổng
        Assert.Empty(await s.PendingAsync(10));
        await adapter.PollOnceAsync(new AdapterContext(e, adapter.Name), d, SenecaZ8AiAdapter.Settings.From(d), default);
        Assert.Equal(2, opened);                                     // lần thứ 4 mở cổng mới
        Assert.Equal(1.0, Assert.Single(await s.PendingAsync(10)).Obs.Number);
    }

    [Fact] // Mất kết nối / exception: không tạo mẫu giả, lưu bản tin lỗi, báo chẩn đoán đúng loại
    public async Task Timeout_Exception_KhongTaoMauGia()
    {
        var (e, s, p) = Engine();
        using var __ = s;
        var dev = new FakeZ8Ai { Timeout = true };
        var adapter = new SenecaZ8AiAdapter(_ => dev);
        var d = Device();
        await adapter.PollOnceAsync(new AdapterContext(e, adapter.Name), d, SenecaZ8AiAdapter.Settings.From(d), default);
        dev.Timeout = false; dev.ExceptionOn = 2;
        _clock.Now = _clock.Now.AddMinutes(1);
        await adapter.PollOnceAsync(new AdapterContext(e, adapter.Name), d, SenecaZ8AiAdapter.Settings.From(d), default);
        Assert.Empty(await s.PendingAsync(10));
        await e.FlushDiagnosticsAsync(default);
        Assert.Contains(p.Diagnostics, x => x.Code == EdgeDiagnosticCodes.DeviceTimeout);
        Assert.Contains(p.Diagnostics, x => x.Code == EdgeDiagnosticCodes.DeviceException);
        await e.UploadRawAsync(default);
        Assert.All(p.Raws, r => Assert.Equal("REJECTED", r.ParseStatus));
    }

    [Theory] // Không tự đề xuất baud/parity/slave/host (ICD-03 §4)
    [InlineData(null)]
    [InlineData("""{"port":"COM3","unitId":1,"pollSeconds":60,"timeoutMs":500}""")]
    [InlineData("""{"port":"COM3","baudRate":38400,"parity":"Mark","stopBits":1,"unitId":1,"pollSeconds":60,"timeoutMs":500}""")]
    [InlineData("""{"port":"COM3","baudRate":38400,"parity":"None","stopBits":1,"unitId":0,"pollSeconds":60,"timeoutMs":500}""")]
    public void ThieuThamSo_KhongChay(string? conn) => Assert.NotNull(SenecaZ8AiAdapter.Settings.From(Device(conn)).Error);

    [Fact]
    public void ModbusTcp_CanHostVaPort()
    {
        var d = Device("""{"host":"192.168.1.50","tcpPort":502,"unitId":1,"pollSeconds":60,"timeoutMs":1000}""") with { Transport = Transports.ModbusTcp };
        var st = SenecaZ8AiAdapter.Settings.From(d);
        Assert.Null(st.Error);
        Assert.Equal(("192.168.1.50", 502), (st.Host, st.TcpPort));
    }
}
