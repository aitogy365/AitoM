using System.Text.Json;
using AitoMonitoring.Collector.Core;
using AitoMonitoring.Collector.Core.Spool;
using AitoMonitoring.Contracts.Edge;
using AitoMonitoring.Contracts.Ingestion;
using Microsoft.Extensions.Logging.Abstractions;

namespace AitoMonitoring.Collector.Tests;

/// <summary>
/// Một máy – nhiều dự án (chủ dự án 28/11/2026): cấu hình gộp hai dự án; mỗi lô chỉ chứa số đo của MỘT dự án, ghi đúng sourceIdentityId + projectId
/// của dự án đó; bản tin gốc và chẩn đoán mang dự án của thiết bị. Máy chủ bản cũ (không có danh tính từng mục) → mọi thứ về dự án chính.
/// </summary>
public sealed class MultiProjectTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aito-multi-" + Guid.NewGuid().ToString("N"));
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 11, 28, 1, 0, 0, TimeSpan.Zero));
    private static readonly Guid IdA = Guid.NewGuid(), IdB = Guid.NewGuid(), PrA = Guid.NewGuid(), PrB = Guid.NewGuid();
    private static readonly DateTimeOffset From = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static (EdgeDevice Dev, EdgeSignal Sig) Dev(string serial, Guid? identity)
    {
        Guid logger = Guid.NewGuid(), ch = Guid.NewGuid();
        return (new EdgeDevice(logger, "Seneca", "Z-8AI", serial, "active", "SENECA_Z8AI_R02", "APPROVED", "EDGE_ASSIGNED", 60, "RS485", null, null,
                [new EdgeChannel(ch, "1", "MA")], identity, "Asia/Ho_Chi_Minh"),
            new EdgeSignal(Guid.NewGuid(), "VIA_CHANNEL", Guid.NewGuid(), serial + ".mA", "current", "current", "mA", ch, logger, 1, From, null, identity));
    }

    private static Observation Obs(string serial, int i) =>
        new("Seneca", serial, "1", "current", "mA", 4 + i, null, TimeBases.EdgeAssigned, new DateTimeOffset(2026, 11, 28, 0, i, 0, TimeSpan.Zero), null, $"{serial}|{i}");

    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    [Fact]
    public async Task HaiDuAn_MoiLoMotDuAn_DungDanhTinh()
    {
        var a = Dev("Z8-A", IdA); var b = Dev("Z8-B", IdB);
        var cfg = new EdgeConfiguration(IdA, PrA, "r-multi", _clock.GetUtcNow(), [a.Dev, b.Dev], [a.Sig, b.Sig], "Asia/Ho_Chi_Minh",
            [new EdgeProject(IdA, PrA, "A", "Asia/Ho_Chi_Minh"), new EdgeProject(IdB, PrB, "B", "Asia/Ho_Chi_Minh")]);
        using var s = new SpoolStore(Path.Combine(_dir, "spool.db"), 1L << 30, _clock);
        var p = new FakePlatform(cfg);
        var e = new CollectorEngine(s, p, new CollectorOptions { BatchMaxReadings = 50 }, _clock, NullLogger.Instance, "test");
        await e.RefreshConfigurationAsync(default);
        // số đo hai dự án xen kẽ (cùng cổng COM4, cùng chu kỳ)
        for (var i = 0; i < 4; i++) await e.RecordAsync(null, [Obs("Z8-A", i), Obs("Z8-B", i)], default);
        Assert.Equal(8, await e.MapPendingAsync(default));
        Assert.Equal(2, await e.BuildBatchesAsync(default));
        Assert.Equal(2, await e.SendBatchesAsync(default));

        var batches = p.Batches.Select(x => JsonDocument.Parse(x).RootElement).ToList();
        var byId = batches.ToDictionary(x => x.GetProperty("sourceIdentityId").GetGuid());
        Assert.Equal(PrA, byId[IdA].GetProperty("projectId").GetGuid());
        Assert.Equal(PrB, byId[IdB].GetProperty("projectId").GetGuid());
        Assert.All(byId[IdA].GetProperty("readings").EnumerateArray(), r => Assert.Equal(a.Sig.SignalSourceId, r.GetProperty("signalSourceId").GetGuid()));
        Assert.All(byId[IdB].GetProperty("readings").EnumerateArray(), r => Assert.Equal(b.Sig.SignalSourceId, r.GetProperty("signalSourceId").GetGuid()));
        Assert.Equal(4, byId[IdB].GetProperty("readings").GetArrayLength());

        // chẩn đoán của thiết bị dự án B mang danh tính B; thiết bị lạ → không ghi (dự án chính ở máy chủ)
        e.Report(EdgeDiagnosticCodes.DeviceTimeout, "Seneca", "Z8-B");
        e.Report(EdgeDiagnosticCodes.UnregisteredDevice, "Seneca", "LA-01");
        await e.FlushDiagnosticsAsync(default);
        Assert.Equal(IdB, p.Diagnostics.Single(d => d.DeviceSerial == "Z8-B").SourceIdentityId);
        Assert.Null(p.Diagnostics.Single(d => d.DeviceSerial == "LA-01").SourceIdentityId);

        // bản tin gốc của thiết bị dự án A
        await e.RecordAsync(new RawFrame([1, 2, 3], "application/octet-stream", "seneca-z8ai", "1", "Seneca", "Z8-A", _clock.GetUtcNow(), "PARSED", null), [], default);
        await e.UploadRawAsync(default);
        Assert.Equal(IdA, p.Raws.Single().SourceIdentityId);
    }

    [Fact]
    public async Task MayChuBanCu_KhongCoDanhTinhTungMuc_VeDuAnChinh()
    {
        var a = Dev("Z8-OLD", null);
        var cfg = new EdgeConfiguration(IdA, PrA, "r-old", _clock.GetUtcNow(), [a.Dev], [a.Sig]);
        using var s = new SpoolStore(Path.Combine(_dir, "spool.db"), 1L << 30, _clock);
        var p = new FakePlatform(cfg);
        var e = new CollectorEngine(s, p, new CollectorOptions { BatchMaxReadings = 50 }, _clock, NullLogger.Instance, "test");
        await e.RefreshConfigurationAsync(default);
        await e.RecordAsync(null, [Obs("Z8-OLD", 0), Obs("Z8-OLD", 1)], default);
        await e.MapPendingAsync(default);
        Assert.Equal(1, await e.BuildBatchesAsync(default));
        await e.SendBatchesAsync(default);
        var b = JsonDocument.Parse(p.Batches.Single()).RootElement;
        Assert.Equal((IdA, PrA), (b.GetProperty("sourceIdentityId").GetGuid(), b.GetProperty("projectId").GetGuid()));
    }
}
