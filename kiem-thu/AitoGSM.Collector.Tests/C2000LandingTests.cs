using AitoMonitoring.Collector.Core;
using AitoMonitoring.Collector.Core.Adapters.Huasi;
using AitoMonitoring.Collector.Core.Spool;
using AitoMonitoring.Contracts.Edge;
using Microsoft.Extensions.Logging.Abstractions;

namespace AitoMonitoring.Collector.Tests;

/// <summary>Vùng nhận tệp C2000: chỉ lưu nguyên, không phân tích (hồ sơ bị khóa – chưa có CSV thật). Tệp HƯ CẤU.</summary>
public sealed class C2000LandingTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aito-c2k-test-" + Guid.NewGuid().ToString("N"));
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 11, 23, 9, 0, 0, TimeSpan.Zero));
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    [Fact]
    public async Task NiemPhong_LuuNguyen_ChuyenThuMuc_CachLyThuMucLa()
    {
        var root = Path.Combine(_dir, "landing");
        Directory.CreateDirectory(Path.Combine(root, "C2K-HU-CAU", "2026", "11"));
        Directory.CreateDirectory(Path.Combine(root, "LA-KHONG-DK"));
        using var s = new SpoolStore(Path.Combine(_dir, "s.db"), 1L << 30, _clock);
        var dev = new EdgeDevice(Guid.NewGuid(), "Huasi", "C2000", "C2K-HU-CAU", "active", C2000LandingAdapter.ProfileCode, "BLOCKED_VENDOR_SPEC", "SOURCE_CLOCK", null, Transports.SftpFile, null, null, []);
        var p = new FakePlatform(CollectorEngineTests.Cfg() with { Devices = [dev], Signals = [] });
        var e = new CollectorEngine(s, p, new CollectorOptions(), _clock, NullLogger.Instance, "test");
        await e.RefreshConfigurationAsync(default);
        var ctx = new AdapterContext(e, "c2k");
        var a = new C2000LandingAdapter(root);

        var f1 = Path.Combine(root, "C2K-HU-CAU", "2026", "11", "du-lieu-hu-cau.csv");
        await File.WriteAllTextAsync(f1, "cot1,cot2\n1,2\n");
        await File.WriteAllTextAsync(Path.Combine(root, "C2K-HU-CAU", "dang-tai.part"), "x");
        await File.WriteAllTextAsync(Path.Combine(root, "LA-KHONG-DK", "a.csv"), "y");

        Assert.Equal(0, await a.ScanOnceAsync(ctx, default));           // lượt 1: chưa niêm phong
        await File.AppendAllTextAsync(f1, "3,4\n");                       // còn đang ghi
        Assert.Equal(1, await a.ScanOnceAsync(ctx, default));            // chỉ tệp thư mục lạ đã ổn định
        Assert.Equal(1, await a.ScanOnceAsync(ctx, default));            // f1 ổn định → nhận
        Assert.False(File.Exists(f1));
        Assert.True(File.Exists(Path.Combine(root, ".da-nhan", "C2K-HU-CAU", "2026", "11", "du-lieu-hu-cau.csv")));
        Assert.True(File.Exists(Path.Combine(root, "C2K-HU-CAU", "dang-tai.part")));
        Assert.Empty(await s.PendingAsync(10));                          // không tạo số liệu

        await e.UploadRawAsync(default); await e.FlushDiagnosticsAsync(default);
        Assert.Equal(2, p.Raws.Count);
        var ok = p.Raws.Single(r => r.DeviceSerial == "C2K-HU-CAU");
        Assert.Equal("PENDING_PROFILE", ok.ParseStatus);
        Assert.Equal("cot1,cot2\n1,2\n3,4\n", System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(ok.ContentBase64)));
        Assert.Equal("QUARANTINED", p.Raws.Single(r => r.DeviceSerial == "LA-KHONG-DK").ParseStatus);
        Assert.Contains(p.Diagnostics, d => d.Code == EdgeDiagnosticCodes.UnregisteredDevice && d.DeviceSerial == "LA-KHONG-DK");
    }
}
