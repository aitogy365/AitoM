using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using AitoMonitoring.Contracts.Ingestion;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.IntegrationTests.Devices;

/// <summary>
/// G1-3: bất biến thực thể và lịch sử theo ICD-R01-01 §5, kiểm chứng ở MỨC CSDL thật (không chỉ ở mã C#).
/// Toàn bộ hãng/model/serial là HƯ CẤU.
/// </summary>
public sealed class DeviceModelTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset T1 = new(2026, 6, 15, 0, 0, 0, TimeSpan.Zero);

    private static PhysicalSensor Sensor(string serial) =>
        new() { SensorId = Guid.CreateVersion7(), Manufacturer = "HANG-HU-CAU", ModelCode = "VW-HC", SerialNumber = serial };

    private MonitoringPoint Point(string code) =>
        new() { PointId = Guid.CreateVersion7(), ProjectId = fx.Seed.Project, Code = code, Name = code, PointType = "piezometer" };

    private static InstallationVersion Install(Guid point, Guid sensor, DateTimeOffset from, DateTimeOffset? to) => new()
    {
        InstallationVersionId = Guid.CreateVersion7(), PointId = point, SensorId = sensor,
        EffectiveFrom = from, EffectiveTo = to, RecordedAt = DateTimeOffset.UtcNow, ChangeReason = "kiểm thử", ChangedBy = "kiem-thu",
    };

    private static async Task<string> Reject(AitoDbContext db) =>
        (await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync())).InnerException?.Message ?? "";

    [PostgresFact] // ICD01-T01: thay cảm biến tại cùng điểm – giữ point_id, cảm biến mới có sensor_id mới
    public async Task ThayCamBienTaiCungDiem_HopLe_GiuPointId()
    {
        await using var db = fx.CreateDb();
        var p = Point($"PZ-{Guid.NewGuid():N}"[..12]); var a = Sensor($"A-{Guid.NewGuid():N}"); var b = Sensor($"B-{Guid.NewGuid():N}");
        db.AddRange(p, a, b, Install(p.PointId, a.SensorId, T0, T1), Install(p.PointId, b.SensorId, T1, null));
        await db.SaveChangesAsync();
        Assert.Equal(2, await db.InstallationVersions.CountAsync(i => i.PointId == p.PointId));
        Assert.NotEqual(a.SensorId, b.SensorId);
    }

    [PostgresFact] // ICD-01 §5: một cảm biến không thể lắp ở hai điểm cùng lúc
    public async Task MotCamBienHaiDiemChongThoiGian_BiTuChoi()
    {
        await using var db = fx.CreateDb();
        var p1 = Point($"P1-{Guid.NewGuid():N}"[..12]); var p2 = Point($"P2-{Guid.NewGuid():N}"[..12]); var s = Sensor($"S-{Guid.NewGuid():N}");
        db.AddRange(p1, p2, s, Install(p1.PointId, s.SensorId, T0, null));
        await db.SaveChangesAsync();
        db.Add(Install(p2.PointId, s.SensorId, T1, null));
        Assert.Contains("ex_installation_sensor_no_overlap", await Reject(db), StringComparison.Ordinal);
    }

    [PostgresFact] // ICD01-T02: chuyển datalogger giữa trạm – tuần tự hợp lệ, chồng lấn bị chặn
    public async Task ChuyenDataloggerGiuaTram_TuanTuHopLe_ChongLanBiChan()
    {
        await using var db = fx.CreateDb();
        var st1 = new Station { StationId = Guid.CreateVersion7(), ProjectId = fx.Seed.Project, Code = $"T1-{Guid.NewGuid():N}"[..12], Name = "Trạm 1" };
        var st2 = new Station { StationId = Guid.CreateVersion7(), ProjectId = fx.Seed.Project, Code = $"T2-{Guid.NewGuid():N}"[..12], Name = "Trạm 2" };
        var lg = new Datalogger { DataloggerId = Guid.CreateVersion7(), Manufacturer = "HANG-HU-CAU", ModelCode = "LG", SerialNumber = $"L-{Guid.NewGuid():N}" };
        StationDeviceAssignment A(Guid st, DateTimeOffset f, DateTimeOffset? t) => new()
        {
            AssignmentId = Guid.CreateVersion7(), StationId = st, DeviceKind = "DATALOGGER", DeviceId = lg.DataloggerId,
            EffectiveFrom = f, EffectiveTo = t, RecordedAt = DateTimeOffset.UtcNow, ChangeReason = "kiểm thử", ChangedBy = "kiem-thu",
        };
        db.AddRange(st1, st2, lg, A(st1.StationId, T0, T1), A(st2.StationId, T1, null));
        await db.SaveChangesAsync();
        db.Add(A(st1.StationId, T1.AddDays(5), null));
        Assert.Contains("ex_station_device_no_overlap", await Reject(db), StringComparison.Ordinal);
    }

    [PostgresFact] // ICD01-T04: hai hồ sơ cùng serial cùng hãng/model không âm thầm hợp nhất
    public async Task TrungSerialCungHangModel_BiTuChoi()
    {
        await using var db = fx.CreateDb();
        var serial = $"DUP-{Guid.NewGuid():N}";
        db.AddRange(Sensor(serial), Sensor(serial));
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(Npgsql.PostgresErrorCodes.UniqueViolation, Assert.IsType<Npgsql.PostgresException>(ex.InnerException).SqlState);
    }

    private SourceMappingVersion Mapping(Guid source, Guid measurement, Guid? channel) => new()
    {
        MappingVersionId = Guid.CreateVersion7(), SignalSourceId = source, MeasurementId = measurement, ChannelId = channel,
        EffectiveFrom = T0, RecordedAt = DateTimeOffset.UtcNow, Revision = 1, ChangeReason = "kiểm thử", ChangedBy = "kiem-thu",
    };

    private async Task<(Guid ViaChannel, Guid Direct, Guid Channel, Guid Measurement)> NguonVaKenhAsync(AitoDbContext db)
    {
        var lg = new Datalogger { DataloggerId = Guid.CreateVersion7(), Manufacturer = "HANG-HU-CAU", ModelCode = "LG", SerialNumber = $"L-{Guid.NewGuid():N}" };
        var ch = new PhysicalChannel { ChannelId = Guid.CreateVersion7(), DataloggerId = lg.DataloggerId, ChannelCode = "CH1" };
        var via = new SignalSource { SignalSourceId = Guid.CreateVersion7(), ProjectId = fx.Seed.Project, SourceIdentityId = fx.Seed.Identity, Kind = "VIA_CHANNEL" };
        var dir = new SignalSource { SignalSourceId = Guid.CreateVersion7(), ProjectId = fx.Seed.Project, SourceIdentityId = fx.Seed.Identity, Kind = "DIRECT" };
        var meas = new Measurement { MeasurementId = Guid.CreateVersion7(), ProjectId = fx.Seed.Project, QuantityId = fx.Seed.Quantity, Code = $"M-{Guid.NewGuid():N}"[..12] };
        db.AddRange(lg, ch, via, dir, meas);
        await db.SaveChangesAsync();
        return (via.SignalSourceId, dir.SignalSourceId, ch.ChannelId, meas.MeasurementId);
    }

    [PostgresFact] // ICD01-T03 / QA-02: nguồn DIRECT không cần kênh; VIA_CHANNEL bắt buộc kênh
    public async Task KenhCoDieuKienTheoLoaiNguon()
    {
        await using var db = fx.CreateDb();
        var (via, direct, ch, meas) = await NguonVaKenhAsync(db);

        db.Add(Mapping(direct, meas, null));
        await db.SaveChangesAsync(); // DIRECT không kênh: hợp lệ

        db.Add(Mapping(via, meas, null));
        Assert.Contains("VIA_CHANNEL", await Reject(db), StringComparison.Ordinal);
        db.ChangeTracker.Clear();

        var m2 = new Measurement { MeasurementId = Guid.CreateVersion7(), ProjectId = fx.Seed.Project, QuantityId = fx.Seed.Quantity, Code = $"M2-{Guid.NewGuid():N}"[..12] };
        db.Add(m2); await db.SaveChangesAsync();
        db.Add(Mapping(direct, m2.MeasurementId, ch));
        Assert.Contains("DIRECT", await Reject(db), StringComparison.Ordinal);
    }

    [PostgresFact] // QA-12 / E-05: ánh xạ chéo dự án bị cấm ở CSDL
    public async Task AnhXaCheoDuAn_BiTuChoi()
    {
        await using var db = fx.CreateDb();
        var (_, direct, _, _) = await NguonVaKenhAsync(db);
        var other = new Measurement { MeasurementId = Guid.CreateVersion7(), ProjectId = fx.Seed.OtherProject, QuantityId = fx.Seed.Quantity, Code = $"X-{Guid.NewGuid():N}"[..12] };
        db.Add(other); await db.SaveChangesAsync();
        db.Add(Mapping(direct, other.MeasurementId, null));
        Assert.Contains("cheo du an", await Reject(db), StringComparison.Ordinal);
    }

    [PostgresFact] // REQ-ORG-004: đại lượng không gắn được điểm của dự án khác
    public async Task DaiLuongGanDiemDuAnKhac_BiTuChoi()
    {
        await using var db = fx.CreateDb();
        var p = Point($"PX-{Guid.NewGuid():N}"[..12]);
        db.Add(p); await db.SaveChangesAsync();
        db.Add(new Measurement { MeasurementId = Guid.CreateVersion7(), ProjectId = fx.Seed.OtherProject, PointId = p.PointId, QuantityId = fx.Seed.Quantity, Code = $"Y-{Guid.NewGuid():N}"[..12] });
        Assert.Contains("cung du an", await Reject(db), StringComparison.Ordinal);
    }

    [PostgresFact] // Danh mục đơn vị gốc đã được gieo, phân biệt hoa/thường
    public async Task DanhMucDonVi_DaGieo_PhanBietHoaThuong()
    {
        await using var db = fx.CreateDb();
        Assert.True(await db.Units.AnyAsync(u => u.Code == "kPa" && u.Dimension == "pressure" && u.ToSiFactor == 1000));
        Assert.False(await db.Units.AnyAsync(u => u.Code == "KPA"));
    }

    [PostgresFact] // ICD04-T07 đầu-cuối: đơn vị lạ qua API → QUARANTINED, vẫn lưu bền
    public async Task DonViLaQuaApi_BiCachLy()
    {
        var c = fx.Factory.CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fx.Seed.Token);
        var id = Guid.NewGuid();
        var body = $$"""
        {"schemaVersion":"1.0.0","batchId":"{{id}}","sourceIdentityId":"{{fx.Seed.Identity}}","projectId":"{{fx.Seed.Project}}",
         "sentAt":"2026-11-23T07:00:00Z","readings":[{"sourceSampleId":"u-{{id:N}}","signalSourceId":"{{fx.Seed.Source}}",
         "measurementId":"{{fx.Seed.Measurement}}","measuredAt":"2026-11-23T06:59:00Z","rawValue":{"kind":"number","number":1},
         "sourceUnit":"hz","sourceTimestampQuality":"SOURCE_CLOCK"}]}
        """;
        var r = await c.PostAsync("/api/v1/ingestion/batches", new StringContent(body, Encoding.UTF8, "application/json"));
        var receipt = await r.Content.ReadFromJsonAsync<BatchReceipt>();
        Assert.Equal(ReadingStatuses.Quarantined, receipt!.Readings.Single().Status);
        Assert.Equal(IngestionErrorCodes.UnitNotRegistered, receipt.Readings.Single().Code);
    }
}
