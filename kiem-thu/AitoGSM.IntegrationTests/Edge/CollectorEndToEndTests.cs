using AitoMonitoring.Collector.Core;
using AitoMonitoring.Collector.Core.Adapters.Huasi;
using AitoMonitoring.Collector.Core.Spool;
using AitoMonitoring.Collector.Core.Upload;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AitoMonitoring.IntegrationTests.Edge;

/// <summary>
/// Đầu-cuối: golden frame DCT20S của HÃNG → collector (spool, ánh xạ, đóng lô) → API thật → PostgreSQL.
/// Chứng minh luồng phần mềm; KHÔNG phải nghiệm thu thiết bị thật (NOT_DEVICE_TESTED).
/// </summary>
public sealed class CollectorEndToEndTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private static readonly byte[] Golden = Convert.FromHexString(
        "FE00000400E00E485333323130344C323030303031E2081502030B1202000002020188200F01000041E102000051360300005B1D230504000011CC210C0109BA0209CE0309D804270F130D0A");

    [PostgresFact]
    public async Task Dct20sGoldenFrame_DenPostgres_DungGiaTriVaGio()
    {
        // Đăng ký thiết bị + kênh 1 + ánh xạ tần số (đồng hồ thiết bị khai báo Asia/Shanghai – giá trị THỬ NGHIỆM, không phải xác minh hiện trường)
        Guid logger = Guid.CreateVersion7(), ch1 = Guid.CreateVersion7(), src = Guid.CreateVersion7();
        await using (var db = fx.CreateDb())
        {
            db.Dataloggers.Add(new Datalogger { DataloggerId = logger, Manufacturer = "Huasi", ModelCode = "DCT20S", SerialNumber = "HS32104L200001", ProfileCode = Dct20sAdapter.ProfileCode, Transport = "TCP_PUSH", ClockTimezone = "Asia/Shanghai" });
            db.PhysicalChannels.Add(new PhysicalChannel { ChannelId = ch1, DataloggerId = logger, ChannelCode = "1", SignalKind = "VW" });
            db.SignalSources.Add(new SignalSource { SignalSourceId = src, ProjectId = fx.Seed.Project, SourceIdentityId = fx.Seed.Identity, Kind = "VIA_CHANNEL" });
            await db.SaveChangesAsync();
            db.SourceMappingVersions.Add(new SourceMappingVersion
            {
                MappingVersionId = Guid.CreateVersion7(), SignalSourceId = src, MeasurementId = fx.Seed.Measurement, ChannelId = ch1,
                EffectiveFrom = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero), RecordedAt = DateTimeOffset.UtcNow, Revision = 1,
                ChangeReason = "Kiểm thử đầu-cuối G2", ChangedBy = "kiem-thu",
            });
            await db.SaveChangesAsync();
        }

        var dir = Path.Combine(Path.GetTempPath(), "aito-e2e-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var spool = new SpoolStore(Path.Combine(dir, "s.db"), 1L << 30, TimeProvider.System);
            var http = fx.Factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost/") });
            var platform = new PlatformClient(http, () => fx.Seed.Token);
            var engine = new CollectorEngine(spool, platform, new CollectorOptions(), TimeProvider.System, NullLogger.Instance, "e2e");
            await engine.RefreshConfigurationAsync(default);
            Assert.Contains(engine.Configuration!.Devices, d => d.SerialNumber == "HS32104L200001");

            var session = new Dct20sSession(new AdapterContext(engine, "huasi-dct20s"), "e2e");
            Assert.True(await session.FeedAsync(Golden, default));
            Assert.Equal(1, await engine.MapPendingAsync(default));      // chỉ kênh 1 tần số có ánh xạ
            Assert.Equal(1, await engine.BuildBatchesAsync(default));
            Assert.Equal(1, await engine.SendBatchesAsync(default));     // 202 thật từ API
            Assert.Equal(1, await engine.UploadRawAsync(default));
            await engine.SendHeartbeatAsync(default);
            await engine.FlushDiagnosticsAsync(default);
            // Gửi lại cùng khung: không tạo mẫu mới (idempotent)
            Assert.True(await session.FeedAsync(Golden, default));
            Assert.Equal(0, await engine.MapPendingAsync(default));

            await using var db2 = fx.CreateDb();
            var sample = await db2.IngestSamples.AsNoTracking().SingleAsync(s => s.SignalSourceId == src);
            Assert.Equal("ACCEPTED", sample.Status);
            // 2021-02-03 11:18:02 giờ thiết bị (Asia/Shanghai, UTC+8) = 03:18:02 UTC
            Assert.Equal(new DateTimeOffset(2021, 2, 3, 3, 18, 2, TimeSpan.Zero), sample.MeasuredAt);
            var journal = await db2.IngestBatchJournals.AsNoTracking().SingleAsync(j => j.BatchId == sample.BatchId);
            var reading = journal.Payload.RootElement.GetProperty("readings")[0];
            Assert.Equal(1686.5, reading.GetProperty("rawValue").GetProperty("number").GetDouble());
            Assert.Equal("Hz", reading.GetProperty("sourceUnit").GetString());
            Assert.Equal("SOURCE_CLOCK", reading.GetProperty("sourceTimestampQuality").GetString());
            var raw = await db2.RawArtifacts.AsNoTracking().SingleAsync(r => r.DeviceSerial == "HS32104L200001");
            Assert.Equal(Golden, raw.Content);
            Assert.Equal("PARSED", raw.ParseStatus);
            Assert.True(await db2.CollectorHealth.AnyAsync(h => h.SourceIdentityId == fx.Seed.Identity));
            // Các kênh chưa ánh xạ được báo chẩn đoán, không bị gửi đoán
            Assert.True(await db2.EdgeDiagnostics.AnyAsync(d => d.Code == "UNMAPPED_CHANNEL" && d.DeviceSerial == "HS32104L200001"));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }
}
