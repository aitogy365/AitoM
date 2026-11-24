using System.IO.Ports;
using System.Text.Json;
using AitoMonitoring.Collector.Core.Adapters.Seneca;
using AitoMonitoring.Collector.Core.Comm;
using AitoMonitoring.Collector.Core.Modbus;
using AitoMonitoring.Contracts.Edge;

namespace AitoMonitoring.Collector.Tests;

/// <summary>COMM-RS485-R01: tầng cổng nối tiếp dùng chung, mã lỗi phân loại, phân loại kênh Z-8AI. Không cần phần cứng.</summary>
public sealed class Rs485CommTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static byte[] Frame(params byte[] body)
    {
        var crc = ModbusFrames.Crc16(body);
        return [.. body, (byte)crc, (byte)(crc >> 8)];
    }

    [Fact] // mã lỗi phân loại cho từng tình huống khung RTU
    public void KhungRtu_MaLoiPhanLoai()
    {
        Assert.Equal(CommCodes.Timeout, ModbusFrames.ParseRtuCoded([], 1, 2).Code);
        Assert.Equal(CommCodes.PartialFrame, ModbusFrames.ParseRtuCoded([0x01, 0x03], 1, 2).Code);
        var ok = Frame(0x01, 0x03, 0x04, 0x13, 0x88, 0xFF, 0xFF);
        Assert.Null(ModbusFrames.ParseRtuCoded(ok, 1, 2).Code);
        var bad = ok.ToArray(); bad[^1] ^= 0xFF;
        Assert.Equal(CommCodes.CrcError, ModbusFrames.ParseRtuCoded(bad, 1, 2).Code);
        Assert.Equal(CommCodes.PartialFrame, ModbusFrames.ParseRtuCoded(ok[..6], 1, 2).Code); // thiếu byte cuối
        Assert.Equal(CommCodes.WrongSlave, ModbusFrames.ParseRtuCoded(ok, 2, 2).Code);
        var ex = ModbusFrames.ParseRtuCoded(Frame(0x01, 0x83, 0x02), 1, 2);
        Assert.Equal((CommCodes.ModbusException, (byte?)2), (ex.Code, ex.Exception));
        Assert.Equal(CommCodes.BadFrame, ModbusFrames.ParseRtuCoded(Frame(0x01, 0x04, 0x04, 0, 0, 0, 0), 1, 2).Code);
    }

    [Theory] // khoảng lặng t3.5: 9600 → 4,01 ms → 5 ms; > 19200 → 1,75 ms → 2 ms
    [InlineData(9600, 5)]
    [InlineData(19200, 3)]
    [InlineData(38400, 2)]
    [InlineData(115200, 2)]
    public void KhoangLang_T35(int baud, int ms) => Assert.Equal(ms, ModbusRtuTransport.SilenceMs(baud));

    private static ChannelScale Ch(bool enabled, bool current, short ess = 4000, short ees = 20000) =>
        new(1, ess, ees, 0, 10000, (ushort)((enabled ? 0x80 : 0) | (current ? 0x01 : 0)));

    [Fact] // kênh không dùng ≠ mất tín hiệu ≠ lỗi
    public void PhanLoaiKenh()
    {
        Assert.Equal(ChannelStates.DisabledInDevice, ChannelStates.Classify(Ch(false, true), 5000, 12000, true));
        Assert.Equal(ChannelStates.NotUsed, ChannelStates.Classify(Ch(true, true), 0, 4000, false));          // chưa gán cảm biến
        Assert.Equal(ChannelStates.SignalLoss, ChannelStates.Classify(Ch(true, true), -2400, 160, true));      // 0,16 mA trên thang 4–20 mA
        Assert.Equal(ChannelStates.Ok, ChannelStates.Classify(Ch(true, true), 5000, 12000, true));
        Assert.Equal(ChannelStates.OutOfRange, ChannelStates.Classify(Ch(true, true), 32500, 56000, true));
        Assert.Equal(ChannelStates.InvalidScale, ChannelStates.Classify(Ch(true, true), 5000, null, true));
        Assert.Equal(ChannelStates.Ok, ChannelStates.Classify(Ch(true, false, 0, 10000), 0, 0, true));         // 0 V hợp lệ trên thang áp – không phải mất tín hiệu
        Assert.Equal(ChannelStates.UnknownMapping, ChannelStates.Classify(Ch(true, true), 5000, 12000, null)); // chưa có cấu hình máy chủ
    }

    [Fact] // kênh "đang dùng" = có ánh xạ tín hiệu hiệu lực tại thời điểm đọc
    public void KenhDangDung_TheoAnhXa()
    {
        var at = new DateTimeOffset(2026, 11, 24, 0, 0, 0, TimeSpan.Zero);
        var dl = Guid.NewGuid(); var c1 = Guid.NewGuid(); var c2 = Guid.NewGuid(); var c3 = Guid.NewGuid();
        var dev = new EdgeDevice(dl, "Seneca", "Z-8AI", "SN1", "active", SenecaZ8AiAdapter.ProfileCode, null, null, null, Transports.Rs485, null, null,
            [new(c1, "1", null), new(c2, "2", null), new(c3, "3", null)]);
        EdgeSignal Sig(Guid ch, DateTimeOffset from, DateTimeOffset? to) => new(Guid.NewGuid(), "CHANNEL", Guid.NewGuid(), "M", "q", "current", "mA", ch, dl, 1, from, to);
        var cfg = new EdgeConfiguration(Guid.NewGuid(), Guid.NewGuid(), "r1", at, [dev], [Sig(c1, at.AddDays(-1), null), Sig(c2, at.AddDays(-2), at.AddDays(-1))]);
        Assert.Equal(["1"], SenecaZ8AiAdapter.MappedChannels(cfg, dev, at)!);   // kênh 2 hết hiệu lực, kênh 3 chưa gán
        Assert.Null(SenecaZ8AiAdapter.MappedChannels(null, dev, at));
    }

    private static EdgeDevice Device(string json) => new(Guid.NewGuid(), "Seneca", "Z-8AI", "SN1", "active", SenecaZ8AiAdapter.ProfileCode, null, null, null, Transports.Rs485,
        JsonDocument.Parse(json).RootElement, null, []);

    [Fact] // Modbus RTU bắt buộc 8 bit dữ liệu; parity/stop đọc được cả dạng chữ tắt
    public void CauHinh_DataBits_VaParity()
    {
        var ok = SenecaZ8AiAdapter.Settings.From(Device("""{"port":"COM4","baudRate":38400,"parity":"N","stopBits":"1","unitId":1,"pollSeconds":60,"timeoutMs":500}"""));
        Assert.Null(ok.Error);
        Assert.Equal(new SerialSettings("COM4", 38400, 8, Parity.None, StopBits.One), ok.Serial);
        var seven = SenecaZ8AiAdapter.Settings.From(Device("""{"port":"COM4","baudRate":38400,"dataBits":7,"parity":"Even","stopBits":1,"unitId":1,"pollSeconds":60,"timeoutMs":500}"""));
        Assert.Contains("dataBits = 8", seven.Error);
        Assert.NotNull(SenecaZ8AiAdapter.Settings.From(Device("""{"port":"COM4","baudRate":38400,"parity":"Mark","stopBits":1,"unitId":1,"pollSeconds":60,"timeoutMs":500}""")).Error);
    }

    [Fact] // không mở trùng cổng: cùng cổng khác tham số → SETTINGS_CONFLICT; cùng tham số → dùng chung
    public async Task CongDungChung_XungDotThamSo()
    {
        var m = new SerialPortManager(TimeProvider.System);
        await using var a = m.Acquire(new SerialSettings("COMX1", 9600, 8, Parity.None, StopBits.One));
        await using var b = m.Acquire(new SerialSettings("comx1", 9600, 8, Parity.None, StopBits.One)); // không phân biệt hoa thường
        Assert.Equal(2, Assert.Single(m.Snapshot()).Users);
        var ex = Assert.Throws<SerialCommException>(() => m.Acquire(new SerialSettings("COMX1", 38400, 8, Parity.None, StopBits.One)));
        Assert.Equal(CommCodes.SettingsConflict, ex.Code);
        await a.DisposeAsync(); await b.DisposeAsync();
        Assert.Empty(m.Snapshot()); // không còn ai dùng → trả cổng
    }

    [Fact] // mở cổng lỗi → không thử lại liên tục: trong thời gian chờ trả RECONNECT_WAIT; hết chờ mới thử mở lại
    public async Task MoCongLoi_ThuLaiCoKiemSoat()
    {
        var clock = new Clock(new DateTimeOffset(2026, 11, 24, 0, 0, 0, TimeSpan.Zero));
        var m = new SerialPortManager(clock);
        var port = OperatingSystem.IsWindows() ? "COM250" : "/dev/aito-khong-co-cong";
        await using var t = new ModbusRtuTransport(new SerialSettings(port, 9600, 8, Parity.None, StopBits.One), 100, m);
        var r1 = await t.ReadHoldingAsync(1, 0, 2, CancellationToken.None);
        Assert.Contains(r1.Code, new[] { CommCodes.PortNotFound, CommCodes.IoError });
        var r2 = await t.ReadHoldingAsync(1, 0, 2, CancellationToken.None);
        Assert.Equal(CommCodes.ReconnectWait, r2.Code);
        clock.Now = clock.Now.AddSeconds(2);
        var r3 = await t.ReadHoldingAsync(1, 0, 2, CancellationToken.None);
        Assert.NotEqual(CommCodes.ReconnectWait, r3.Code);   // đã thử mở lại
        var st = Assert.Single(m.Snapshot());
        Assert.Equal(2, st.ConsecutiveFailures);
        Assert.Equal(clock.Now.AddSeconds(2), st.NextRetryAt); // backoff tăng 1 s → 2 s
    }
}
