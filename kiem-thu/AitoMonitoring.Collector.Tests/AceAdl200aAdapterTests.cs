using System.Text.Json;
using AitoMonitoring.Collector.Core;
using AitoMonitoring.Collector.Core.Adapters.Ace;
using AitoMonitoring.Collector.Core.Comm;
using AitoMonitoring.Collector.Core.Spool;
using AitoMonitoring.Contracts.Edge;
using Microsoft.Extensions.Logging.Abstractions;

namespace AitoMonitoring.Collector.Tests;

/// <summary>Đường RS-485 giả: ghi lại lệnh gửi, trả phản hồi theo kịch bản. Dữ liệu HƯ CẤU, không phải thiết bị thật.</summary>
public sealed class FakeAceLink(Func<string, int, AceExchange> reply) : IAceLink
{
    public List<string> Sent { get; } = [];
    public Task<AceExchange> ExchangeAsync(string command, int timeoutMs, int gapMs, CancellationToken ct)
    {
        Sent.Add(command.TrimEnd('\r'));
        return Task.FromResult(reply(command.TrimEnd('\r'), Sent.Count));
    }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>B1 (duyệt 26/11/2026): ACE ADL-200A đọc thẳng RS-485 trên máy thu thập – cùng giao thức/quy đổi với đường USR-M100 phía máy chủ.</summary>
public sealed class AceAdl200aAdapterTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aito-ace-test-" + Guid.NewGuid().ToString("N"));
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero)); // 16:00 giờ VN
    private static readonly TimeZoneInfo Vn = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private static EdgeDevice Device(string conn = """{"via":"COLLECTOR","port":"COM7","baudRate":38400,"parity":"None","stopBits":1,"unitId":2,"pollSeconds":3600}""") =>
        new(Guid.NewGuid(), "ACE Instrument", "ADL-200A", "ADL-T2", "active", "ACE_ADL200A_R01", "APPROVED", "SOURCE_CLOCK", null, Transports.Rs485,
            JsonDocument.Parse(conn).RootElement, null, []);

    private (CollectorEngine Engine, SpoolStore Spool, FakePlatform Platform) Engine()
    {
        var s = new SpoolStore(Path.Combine(_dir, "s.db"), 1L << 30, _clock);
        var p = new FakePlatform(CollectorEngineTests.Cfg());
        return (new CollectorEngine(s, p, new CollectorOptions(), _clock, NullLogger.Instance, "test"), s, p);
    }

    private const string Mes = "<<!01,02,MES:1,1,26/11/26,16:00:00,245010;\r\n<<!01,02,MES:1,5,26/11/26,16:00:00,3000;\r\n<<!01,02,MES:2,1,26/11/26,16:00:00,0;\r\n<<!01,05,MES:3,1,26/11/26,16:00:00,111;";
    private static AceExchange Lines(string text) => new(text.Split("\r\n"), 900, text.Length);

    [Fact]
    public void ThamSo_TuWebsite_ThieuCong_IdSai_MacDinh()
    {
        Assert.Contains("cổng COM", AceAdl200aAdapter.Settings.From(Device("""{"unitId":2,"pollSeconds":3600}""")).Error);
        Assert.Contains("1–7", AceAdl200aAdapter.Settings.From(Device("""{"port":"COM7","baudRate":38400,"parity":"None","stopBits":1,"unitId":8,"pollSeconds":3600}""")).Error);
        var s = AceAdl200aAdapter.Settings.From(Device());
        Assert.Null(s.Error);
        Assert.Equal(("COM7", 38400, 2, 3600), (s.Serial.Port, s.Serial.BaudRate, s.Logger, s.PollSeconds));
        Assert.Equal(["frequency", "temperature"], s.Dimensions); // mặc định chỉ tần số + nhiệt độ (25/11)
        Assert.True(s.ClockSync);
        Assert.Equal(300, AceAdl200a(Device("""{"port":"COM7","baudRate":38400,"parity":"None","stopBits":1,"unitId":2,"pollSeconds":60}""")).PollSeconds); // ≥ 5 phút
    }
    private static AceAdl200aAdapter.Settings AceAdl200a(EdgeDevice d) => AceAdl200aAdapter.Settings.From(d);

    [Fact]
    public async Task MotMoc_QuyDoiNhuMayChu_TanSo0KhongCongBo_SaiLoggerBoQua_LuuDongGoc()
    {
        var (e, s, p) = Engine();
        using var _ = s;
        var link = new FakeAceLink((_, _) => Lines(Mes));
        var adapter = new AceAdl200aAdapter(_ => link);
        var d = Device();
        var mark = _clock.GetUtcNow();
        await adapter.PortAsync(new AdapterContext(e, adapter.Name), [(d, AceAdl200a(d))], mark, null, default);

        Assert.Equal([">>?1,2,MEA;"], link.Sent); // một lệnh đo, không lệnh ghi nào (zone null → không đồng bộ giờ)
        var obs = (await s.PendingAsync(100)).Select(x => x.Obs).OrderBy(o => o.Dimension).ToList();
        Assert.Equal(2, obs.Count); // kênh 2 tần số 0 = NO_SIGNAL; dòng của logger 5 không nhận
        Assert.Equal(("1", "frequency", "Hz", 2450.1), (obs[0].ChannelCode, obs[0].Dimension, obs[0].Unit, Math.Round(obs[0].Number!.Value, 6)));
        Assert.Equal(("1", "temperature", "°C"), (obs[1].ChannelCode, obs[1].Dimension, obs[1].Unit));
        Assert.Equal(AitoMonitoring.Contracts.Devices.AceAdl200a.Convert(new(1, 5, default, 3000, "")).Value!.Value, obs[1].Number!.Value, 9); // cùng công thức với máy chủ
        Assert.All(obs, o => Assert.Equal((TimeBases.EdgeAssigned, mark), (o.TimeBasis, o.MeasuredAtUtc!.Value)));
        Assert.Equal(new DateTime(2026, 11, 26, 16, 0, 0), obs[0].DeviceLocalTime);

        await e.UploadRawAsync(default);
        var raw = Assert.Single(p.Raws);
        Assert.Equal("PARSED", raw.ParseStatus);
        var content = JsonDocument.Parse(Convert.FromBase64String(raw.ContentBase64)).RootElement.GetProperty("content");
        Assert.Equal(4, content.GetProperty("lines").GetArrayLength());
        Assert.Contains("NO_SIGNAL", content.GetProperty("decoded").GetRawText());
    }

    [Fact]
    public async Task KhongTraLoi_HoiLaiMotLan_RoiBaoLoi_KhongTaoSo()
    {
        var (e, s, p) = Engine();
        using var _ = s;
        var link = new FakeAceLink((_, _) => new AceExchange([], 120_000, 0));
        var adapter = new AceAdl200aAdapter(_ => link);
        var d = Device();
        await adapter.PortAsync(new AdapterContext(e, adapter.Name), [(d, AceAdl200a(d))], _clock.GetUtcNow(), null, default);
        Assert.Equal(2, link.Sent.Count);
        Assert.Empty(await s.PendingAsync(100));
        await e.FlushDiagnosticsAsync(default);
        Assert.Contains(p.Diagnostics, x => x.Code == EdgeDiagnosticCodes.DeviceTimeout);
        await e.UploadRawAsync(default);
        Assert.Equal("REJECTED", Assert.Single(p.Raws).ParseStatus);
    }

    [Fact]
    public async Task LanDauKhongTraLoi_LanHaiCoSo()
    {
        var (e, s, _) = Engine();
        using var _s = s;
        var link = new FakeAceLink((_, n) => n == 1 ? new AceExchange([], 120_000, 0) : Lines(Mes));
        var adapter = new AceAdl200aAdapter(_ => link);
        var d = Device();
        await adapter.PortAsync(new AdapterContext(e, adapter.Name), [(d, AceAdl200a(d))], _clock.GetUtcNow(), null, default);
        Assert.Equal(2, link.Sent.Count);
        Assert.Equal(2, (await s.PendingAsync(100)).Count);
    }

    [Fact]
    public async Task ChiLayDaiLuongDaKhai_DienAp_KhiCoCamBienAnalog()
    {
        var (e, s, _) = Engine();
        using var _s = s;
        var link = new FakeAceLink((_, _) => Lines("<<!01,02,MES:1,1,26/11/26,16:00:00,245010;\r\n<<!01,02,MES:1,2,26/11/26,16:00:00,12345;"));
        var adapter = new AceAdl200aAdapter(_ => link);
        var only = Device("""{"port":"COM7","baudRate":38400,"parity":"None","stopBits":1,"unitId":2,"pollSeconds":3600,"dimensions":["frequency"]}""");
        await adapter.PortAsync(new AdapterContext(e, adapter.Name), [(only, AceAdl200a(only))], _clock.GetUtcNow(), null, default);
        Assert.Equal(["frequency"], (await s.PendingAsync(100)).Select(x => x.Obs.Dimension));
        var withV = Device("""{"port":"COM7","baudRate":38400,"parity":"None","stopBits":1,"unitId":2,"pollSeconds":3600,"dimensions":["frequency","temperature","voltage"]}""");
        await adapter.PortAsync(new AdapterContext(e, adapter.Name), [(withV, AceAdl200a(withV))], _clock.GetUtcNow().AddHours(1), null, default);
        var v = (await s.PendingAsync(100)).Select(x => x.Obs).Single(o => o.Dimension == "voltage");
        Assert.Equal(1.2345, v.Number!.Value, 9); // ×0,1 mV → V
    }

    [Fact]
    public async Task DongBoGio_LechQua2Giay_GuiSddSttSve_GhiChanDoan_MoiNgayMotLan()
    {
        var (e, s, p) = Engine();
        using var _s = s;
        var link = new FakeAceLink((cmd, _) => cmd switch
        {
            ">>?1,2,GDD;" => Lines("<<!01,02,GDD:26/11/26;"),
            ">>?1,2,GTT;" => Lines("<<!01,02,GTT:16:00:10;"), // thiết bị nhanh 10 s so với giờ dự án 16:00:00
            ">>?1,2,MEA;" => Lines(Mes),
            _ => Lines("<<!01,02,ACK;"),
        });
        var adapter = new AceAdl200aAdapter(_ => link);
        var d = Device();
        await adapter.PortAsync(new AdapterContext(e, adapter.Name), [(d, AceAdl200a(d))], _clock.GetUtcNow(), Vn, default);
        Assert.Equal([">>?1,2,GDD;", ">>?1,2,GTT;", ">>?1,2,SDD:26,11,26;", ">>?1,2,STT:16,00,00;", ">>?1,2,SVE;", ">>?1,2,MEA;"], link.Sent);
        await e.FlushDiagnosticsAsync(default);
        var cmd = Assert.Single(p.Diagnostics, x => x.Code == EdgeDiagnosticCodes.DeviceCommand);
        Assert.Contains("SET_CLOCK", cmd.Detail!.Value.GetRawText());
        Assert.Contains("\"skewSeconds\":10", cmd.Detail!.Value.GetRawText());

        // cùng ngày: không đọc/chỉnh giờ lại
        link.Sent.Clear();
        _clock.Now = _clock.Now.AddHours(1);
        await adapter.PortAsync(new AdapterContext(e, adapter.Name), [(d, AceAdl200a(d))], _clock.GetUtcNow(), Vn, default);
        Assert.Equal([">>?1,2,MEA;"], link.Sent);
    }

    [Fact]
    public async Task DongBoGio_TatBangClockSync()
    {
        var (e, s, _) = Engine();
        using var _s = s;
        var link = new FakeAceLink((_, _) => Lines(Mes));
        var adapter = new AceAdl200aAdapter(_ => link);
        var d = Device("""{"port":"COM7","baudRate":38400,"parity":"None","stopBits":1,"unitId":2,"pollSeconds":3600,"clockSync":false}""");
        await adapter.PortAsync(new AdapterContext(e, adapter.Name), [(d, AceAdl200a(d))], _clock.GetUtcNow(), Vn, default);
        Assert.Equal([">>?1,2,MEA;"], link.Sent);
    }
}
