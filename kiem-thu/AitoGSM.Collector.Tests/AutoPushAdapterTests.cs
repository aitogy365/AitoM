using System.Net;
using System.Text.Json;
using AitoMonitoring.Collector.Core;
using AitoMonitoring.Collector.Core.Adapters;
using AitoMonitoring.Collector.Core.Spool;
using AitoMonitoring.Collector.Core.Upload;
using AitoMonitoring.Contracts.Edge;
using Microsoft.Extensions.Logging.Abstractions;

namespace AitoMonitoring.Collector.Tests;

/// <summary>B2 (duyệt 26/11/2026): cổng nhận TCP của VW-RTU / DCT20S tự mở theo cấu hình từ website. Dữ liệu HƯ CẤU.</summary>
public sealed class AutoPushAdapterTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aito-push-test-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private static EdgeDevice Dev(string profile, string serial, int? port) =>
        new(Guid.NewGuid(), "x", "x", serial, "active", profile, "APPROVED", "SOURCE_CLOCK", 300, Transports.TcpPush,
            port is null ? null : JsonDocument.Parse($$"""{"via":"COLLECTOR","listenPort":{{port}},"pollSeconds":3600}""").RootElement, "Asia/Shanghai", []);

    private static EdgeConfiguration Cfg(params EdgeDevice[] d) => new(Guid.NewGuid(), Guid.NewGuid(), new string('a', 64), DateTimeOffset.UtcNow, d, []);

    [Fact]
    public void CungLoaiChungCong_KhacLoaiCungCongLaLoi_CongKhaiTayBoQua_ChuaCoCongKhongMo()
    {
        var (want, errors) = AutoPushAdapter.Desired(Cfg(
            Dev("GEOSITER_VWRTU_R03", "0000000001", 5020), Dev("GEOSITER_VWRTU_R03", "0000000002", 5020),
            Dev("HUASI_DCT20S_R02", "HS000000000001", 5020),   // khác loại cùng cổng → lỗi
            Dev("HUASI_DCT20S_R02", "HS000000000002", 5021),
            Dev("HUASI_DCT20S_R02", "HS000000000003", 6000),   // cổng khai tay trong appsettings → bỏ qua
            Dev("GEOSITER_VWRTU_R03", "0000000009", null)), new HashSet<int> { 6000 });
        Assert.Equal(2, want.Count);
        Assert.Equal(["0000000001", "0000000002"], want[("GEOSITER_VWRTU_R03", 5020)]);
        Assert.Equal(["HS000000000002"], want[("HUASI_DCT20S_R02", 5021)]);
        Assert.Contains(errors, e => e.Contains("HS000000000001") && e.Contains("5020"));
    }

    private sealed class FakeListener(List<string> log, string name) : IDeviceAdapter
    {
        public string Name => name;
        public async Task RunAsync(AdapterContext ctx, CancellationToken ct)
        {
            lock (log) log.Add("mo " + name);
            try { await Task.Delay(Timeout.Infinite, ct); } finally { lock (log) log.Add("dong " + name); }
        }
    }

    private sealed class SwitchPlatform(Func<EdgeConfiguration> cfg) : IPlatformClient
    {
        private readonly FakePlatform _inner = new(CollectorEngineTests.Cfg());
        public Task<EdgeConfiguration?> GetConfigurationAsync(CancellationToken ct) => Task.FromResult<EdgeConfiguration?>(cfg());
        public Task<PlatformResponse> PostBatchAsync(string payload, CancellationToken ct) => _inner.PostBatchAsync(payload, ct);
        public Task<PlatformResponse> PostRawAsync(RawArtifactUpload upload, CancellationToken ct) => _inner.PostRawAsync(upload, ct);
        public Task<PlatformResponse> PostHeartbeatAsync(HeartbeatRequest req, CancellationToken ct) => _inner.PostHeartbeatAsync(req, ct);
        public Task<PlatformResponse> PostDiagnosticAsync(DiagnosticRequest req, CancellationToken ct) => _inner.PostDiagnosticAsync(req, ct);
    }

    [Fact]
    public async Task DoiCongTrenWebsite_DongCongCu_MoCongMoi()
    {
        var current = Cfg(Dev("GEOSITER_VWRTU_R03", "0000000001", 5020));
        using var spool = new SpoolStore(Path.Combine(_dir, "s.db"), 1L << 30, TimeProvider.System);
        var engine = new CollectorEngine(spool, new SwitchPlatform(() => current), new CollectorOptions(), TimeProvider.System, NullLogger.Instance, "test");
        await engine.RefreshConfigurationAsync(default);
        var log = new List<string>();
        var adapter = new AutoPushAdapter(null, (p, ep) => new FakeListener(log, $"{p}:{ep.Port}"));
        using var cts = new CancellationTokenSource();
        var run = adapter.RunAsync(new AdapterContext(engine, adapter.Name), cts.Token);
        await WaitAsync(() => log.Contains("mo GEOSITER_VWRTU_R03:5020"));

        current = Cfg(Dev("GEOSITER_VWRTU_R03", "0000000001", 5030));
        await engine.RefreshConfigurationAsync(default);
        await WaitAsync(() => log.Contains("mo GEOSITER_VWRTU_R03:5030"), TimeSpan.FromSeconds(15));
        Assert.Contains("dong GEOSITER_VWRTU_R03:5020", log);
        await cts.CancelAsync();
        await run;
        Assert.Contains("dong GEOSITER_VWRTU_R03:5030", log);
    }

    private static async Task WaitAsync(Func<bool> ok, TimeSpan? max = null)
    {
        var until = DateTime.UtcNow + (max ?? TimeSpan.FromSeconds(5));
        while (!ok()) { if (DateTime.UtcNow > until) throw new TimeoutException(); await Task.Delay(50); }
    }
}
