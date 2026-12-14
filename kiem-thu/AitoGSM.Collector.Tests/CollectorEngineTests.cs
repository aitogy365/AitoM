using System.Text.Json;
using AitoMonitoring.Collector.Core;
using AitoMonitoring.Collector.Core.Mapping;
using AitoMonitoring.Collector.Core.Spool;
using AitoMonitoring.Collector.Core.Upload;
using AitoMonitoring.Contracts.Ingestion;
using AitoMonitoring.Contracts.Edge;
using Microsoft.Extensions.Logging.Abstractions;

namespace AitoMonitoring.Collector.Tests;

public sealed class ManualClock(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;
    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>Nền tảng giả: ghi lại mọi lô nhận được; có thể đặt "mất mạng" hoặc mã phản hồi.</summary>
public sealed class FakePlatform(EdgeConfiguration cfg) : IPlatformClient
{
    public bool Offline { get; set; }
    public int BatchStatus { get; set; } = 202;
    public List<string> Batches { get; } = [];
    public List<DiagnosticRequest> Diagnostics { get; } = [];
    public List<RawArtifactUpload> Raws { get; } = [];
    public EdgeConfiguration Config { get; set; } = cfg;

    private void Net() { if (Offline) throw new HttpRequestException("mất mạng (giả lập)"); }
    public Task<EdgeConfiguration?> GetConfigurationAsync(CancellationToken ct) { Net(); return Task.FromResult<EdgeConfiguration?>(Config); }
    public Task<PlatformResponse> PostBatchAsync(string payload, CancellationToken ct)
    {
        Net(); Batches.Add(payload);
        var doc = JsonDocument.Parse(payload).RootElement;
        var readings = doc.GetProperty("readings").EnumerateArray().Select(r => new { sourceSampleId = r.GetProperty("sourceSampleId").GetString(), status = "ACCEPTED" });
        var body = JsonSerializer.Serialize(new { receiptId = Guid.NewGuid(), batchId = doc.GetProperty("batchId").GetGuid(), status = "DURABLE_ACCEPTED", acceptedCount = 0, rejectedCount = 0, pendingCount = 0, readings });
        return Task.FromResult(new PlatformResponse(BatchStatus, BatchStatus is 200 or 202 ? body : """{"code":"CONTRACT_INVALID"}"""));
    }
    public Task<PlatformResponse> PostRawAsync(RawArtifactUpload u, CancellationToken ct) { Net(); Raws.Add(u); return Task.FromResult(new PlatformResponse(201, JsonSerializer.Serialize(new RawArtifactReceipt(Guid.NewGuid(), u.Sha256, false)))); }
    public Task<PlatformResponse> PostHeartbeatAsync(HeartbeatRequest r, CancellationToken ct) { Net(); return Task.FromResult(new PlatformResponse(204, "")); }
    public Task<PlatformResponse> PostDiagnosticAsync(DiagnosticRequest r, CancellationToken ct) { Net(); Diagnostics.Add(r); return Task.FromResult(new PlatformResponse(204, "")); }
}

public sealed class CollectorEngineTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aito-collector-test-" + Guid.NewGuid().ToString("N"));
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 11, 23, 12, 0, 0, TimeSpan.Zero));
    private static readonly Guid Identity = Guid.NewGuid(), Project = Guid.NewGuid(), Logger = Guid.NewGuid(), Ch1 = Guid.NewGuid(),
        SigF = Guid.NewGuid(), SigT = Guid.NewGuid(), MeasF = Guid.NewGuid(), MeasT = Guid.NewGuid();
    private const string Serial = "HS-HU-CAU-01";

    public static EdgeConfiguration Cfg(string? timezone = "Asia/Ho_Chi_Minh", string approval = "APPROVED") => new(Identity, Project, new string('a', 64), DateTimeOffset.UtcNow,
        [new EdgeDevice(Logger, "Huasi", "DCT20S", Serial, "active", "HUASI_DCT20S_R02", approval, "SOURCE_CLOCK", 300, "TCP_PUSH", null, timezone,
            [new EdgeChannel(Ch1, "1", "VW")])],
        [
            new EdgeSignal(SigF, "VIA_CHANNEL", MeasF, "PZ-01.f", "frequency_vw", "frequency", "Hz", Ch1, Logger, 1, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), null),
            new EdgeSignal(SigT, "VIA_CHANNEL", MeasT, "PZ-01.t", "temperature", "temperature", "°C", Ch1, Logger, 1, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), null),
        ]);

    private SpoolStore Spool(long max = 1L << 30) => new(Path.Combine(_dir, "spool.db"), max, _clock);
    private CollectorEngine Engine(SpoolStore s, IPlatformClient p) => new(s, p, new CollectorOptions { BatchMaxReadings = 3 }, _clock, NullLogger.Instance, "test");

    private static Observation Obs(int i, double hz, string dim = "frequency", string unit = "Hz") =>
        new("Huasi", Serial, "1", dim, unit, hz, null, TimeBases.SourceClock, null, new DateTime(2026, 11, 23, 18, 0, 0).AddMinutes(5 * i), $"{Serial}|{i}");

    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    [Fact] // ICD03-T06: mất mạng → giữ nguyên trong spool; có mạng → gửi đủ, đúng thứ tự, giờ địa phương đổi UTC theo múi giờ đã xác minh
    public async Task MatMang_RoiKhoiPhuc_GuiDuDungThuTu()
    {
        using var s = Spool();
        var p = new FakePlatform(Cfg());
        var e = Engine(s, p);
        await e.RefreshConfigurationAsync(default);
        await e.RecordAsync(null, [.. Enumerable.Range(0, 7).Select(i => Obs(i, 1600 + i))], default);
        p.Offline = true;
        Assert.Equal(7, await e.MapPendingAsync(default));
        Assert.Equal(3, await e.BuildBatchesAsync(default)); // 3 + 3 + 1
        Assert.Equal(0, await e.SendBatchesAsync(default));
        Assert.Empty(p.Batches);

        _clock.Now = _clock.Now.AddHours(2);
        p.Offline = false;
        Assert.Equal(3, await e.SendBatchesAsync(default));
        var all = p.Batches.SelectMany(b => JsonDocument.Parse(b).RootElement.GetProperty("readings").EnumerateArray()).ToList();
        Assert.Equal(Enumerable.Range(0, 7).Select(i => $"{Serial}|{i}"), all.Select(r => r.GetProperty("sourceSampleId").GetString()));
        // 18:00 giờ Việt Nam = 11:00 UTC
        Assert.Equal(new DateTimeOffset(2026, 11, 23, 11, 0, 0, TimeSpan.Zero), all[0].GetProperty("measuredAt").GetDateTimeOffset());
        Assert.Equal("SOURCE_CLOCK", all[0].GetProperty("sourceTimestampQuality").GetString());
        var st = await s.StatsAsync();
        Assert.Equal(7L, st["observationsACKED"]);
    }

    [Fact] // Máy chưa gán dự án: máy chủ trả mã cấu hình ngắn "chua-gan" → không lỗi; gán dự án sau đó thì nhận cấu hình mới
    public async Task MayChuaGanDuAn_MaCauHinhNgan_KhongTuDung()
    {
        using var s = Spool();
        var p = new FakePlatform(new EdgeConfiguration(Guid.Empty, Guid.Empty, "chua-gan", DateTimeOffset.UtcNow, [], []));
        var e = Engine(s, p);
        await e.RefreshConfigurationAsync(default);                                // trước đây: ArgumentOutOfRangeException (cắt 12 ký tự)
        Assert.Equal("chua-gan", e.Configuration!.ConfigRevision);
        p.Config = Cfg();
        await e.RefreshConfigurationAsync(default);
        Assert.Single(e.Configuration!.Devices);
    }

    [Fact] // Payload đúng schema canonical ICD-R01 (dùng chính validator của nền tảng)
    public async Task Payload_DungSchemaCanonical()
    {
        using var s = Spool();
        var p = new FakePlatform(Cfg());
        var e = Engine(s, p);
        await e.RefreshConfigurationAsync(default);
        await e.RecordAsync(null, [Obs(0, 1686.5), Obs(0, 24.9, "temperature", "°C"),
            new Observation("Huasi", Serial, "1", "frequency", "Hz", null, "M", TimeBases.SourceClock, null, new DateTime(2026, 11, 23, 18, 30, 0), $"{Serial}|M", "SOURCE_ACQUISITION_FAILED")], default);
        await e.MapPendingAsync(default); await e.BuildBatchesAsync(default); await e.SendBatchesAsync(default);
        var batch = Assert.Single(p.Batches);
        var v = ContractSchemas.ValidateBatch(JsonDocument.Parse(batch).RootElement);
        Assert.True(v.IsValid, string.Join("; ", v.Violations));
        var readings = JsonDocument.Parse(batch).RootElement.GetProperty("readings").EnumerateArray().ToList();
        Assert.Equal(MeasT, readings[1].GetProperty("measurementId").GetGuid());
        Assert.Equal("M", readings[2].GetProperty("rawValue").GetProperty("text").GetString()); // "M" không thành 0
    }

    [Fact] // ICD03-T07: lỗi tạm thời → gửi lại ĐÚNG lô cũ (cùng batchId, cùng nội dung); khởi động lại collector không mất lô
    public async Task LoiTamThoi_GuiLaiCungLo_KeCaSauKhoiDongLai()
    {
        var p = new FakePlatform(Cfg()) { BatchStatus = 503 };
        using (var s = Spool())
        {
            var e = Engine(s, p);
            await e.RefreshConfigurationAsync(default);
            await e.RecordAsync(null, [Obs(0, 1600)], default);
            await e.MapPendingAsync(default); await e.BuildBatchesAsync(default);
            Assert.Equal(0, await e.SendBatchesAsync(default));
            Assert.Equal(0, await e.SendBatchesAsync(default)); // chưa đến hạn thử lại
        }
        _clock.Now = _clock.Now.AddMinutes(30);
        p.BatchStatus = 202;
        using (var s2 = Spool())
        {
            var e2 = Engine(s2, p);
            Assert.Equal(1, await e2.SendBatchesAsync(default));
            Assert.Equal(2, p.Batches.Count);
            Assert.Equal(p.Batches[0], p.Batches[1]);
        }
    }

    [Fact] // Lỗi vĩnh viễn 422 → REJECTED + chẩn đoán; không gửi lặp vô hạn
    public async Task MayChuTuChoi_KhongGuiLap()
    {
        using var s = Spool();
        var p = new FakePlatform(Cfg()) { BatchStatus = 422 };
        var e = Engine(s, p);
        await e.RefreshConfigurationAsync(default);
        await e.RecordAsync(null, [Obs(0, 1600)], default);
        await e.MapPendingAsync(default); await e.BuildBatchesAsync(default);
        await e.SendBatchesAsync(default); await e.SendBatchesAsync(default);
        Assert.Single(p.Batches);
        await e.FlushDiagnosticsAsync(default);
        Assert.Contains(p.Diagnostics, d => d.Code == EdgeDiagnosticCodes.BatchRejected);
        Assert.Equal(1L, (await s.StatsAsync())["batchesRejected"]);
    }

    [Fact] // Trùng giống hệt → bỏ; cùng định danh khác giá trị → xung đột, không ghi đè
    public async Task TrungVaXungDot()
    {
        using var s = Spool();
        var p = new FakePlatform(Cfg());
        var e = Engine(s, p);
        var r1 = await e.RecordAsync(null, [Obs(0, 1600)], default);
        var r2 = await e.RecordAsync(null, [Obs(0, 1600)], default);
        var r3 = await e.RecordAsync(null, [Obs(0, 1700)], default);
        Assert.Equal((1, 0), (r1.Inserted, r1.Duplicates));
        Assert.Equal((0, 1), (r2.Inserted, r2.Duplicates));
        Assert.Single(r3.Conflicts);
        await e.FlushDiagnosticsAsync(default);
        Assert.Contains(p.Diagnostics, d => d.Code == EdgeDiagnosticCodes.SampleConflict);
        var pending = await s.PendingAsync(10);
        Assert.Equal(1600, Assert.Single(pending).Obs.Number);
    }

    [Fact] // ICD03-T08: spool đầy → báo lỗi, không âm thầm bỏ
    public async Task SpoolDay_BaoLoi()
    {
        using var s = Spool(max: 1);
        var p = new FakePlatform(Cfg());
        var e = Engine(s, p);
        await Assert.ThrowsAsync<SpoolFullException>(() => e.RecordAsync(null, [Obs(0, 1600)], default));
        await e.FlushDiagnosticsAsync(default);
        Assert.Contains(p.Diagnostics, d => d.Code == EdgeDiagnosticCodes.SpoolFull);
    }

    [Fact] // Bản tin gốc được gửi với SHA-256 đúng; lưu trước cả khi chưa có mạng
    public async Task BanTinGoc_GuiSauKhiCoMang()
    {
        using var s = Spool();
        var p = new FakePlatform(Cfg()) { Offline = true };
        var e = Engine(s, p);
        var bytes = new byte[] { 0xFE, 0x00, 0x01, 0x0D, 0x0A };
        await e.RecordAsync(new RawFrame(bytes, "application/octet-stream", "huasi-dct20s", "0.1.0", "Huasi", Serial, _clock.Now, RawParseStatuses.Parsed), [Obs(0, 1600)], default);
        Assert.Equal(0, await e.UploadRawAsync(default));
        _clock.Now = _clock.Now.AddHours(1);
        p.Offline = false;
        Assert.Equal(1, await e.UploadRawAsync(default));
        var up = Assert.Single(p.Raws);
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)), up.Sha256);
        Assert.Equal(bytes, Convert.FromBase64String(up.ContentBase64));
    }

    [Fact] // Mất mạng khi khởi động: dùng cấu hình đã lưu
    public async Task KhoiDongKhiMatMang_DungCauHinhDaLuu()
    {
        var p = new FakePlatform(Cfg());
        using (var s = Spool()) await Engine(s, p).RefreshConfigurationAsync(default);
        p.Offline = true;
        using var s2 = Spool();
        var e2 = Engine(s2, p);
        await e2.RefreshConfigurationAsync(default);
        Assert.NotNull(e2.Configuration);
        await e2.RecordAsync(null, [Obs(1, 1600)], default);
        Assert.Equal(1, await e2.MapPendingAsync(default));
    }

    [Fact] // Purge chỉ xóa bản sao đã ACK quá hạn
    public async Task Purge_KhongXoaChuaAck()
    {
        using var s = Spool();
        var p = new FakePlatform(Cfg());
        var e = Engine(s, p);
        await e.RefreshConfigurationAsync(default);
        await e.RecordAsync(null, [Obs(0, 1600)], default);
        await e.MapPendingAsync(default); await e.BuildBatchesAsync(default); await e.SendBatchesAsync(default);
        await e.RecordAsync(null, [Obs(1, 1601)], default); // chưa gửi
        _clock.Now = _clock.Now.AddDays(8);
        await s.PurgeAsync(TimeSpan.FromDays(7));
        var st = await s.StatsAsync();
        Assert.False(st.ContainsKey("observationsACKED"));
        Assert.Equal(1L, st["observationsPENDING"]);
    }
}

public sealed class ObservationMapperTests
{
    private static Observation O(string serial = "HS-HU-CAU-01", string ch = "1", string dim = "frequency", DateTime? local = null, DateTimeOffset? utc = null, string basis = TimeBases.SourceClock) =>
        new("Huasi", serial, ch, dim, "Hz", 1600, null, basis, utc, local ?? new DateTime(2026, 11, 23, 8, 0, 0), "x");

    [Fact] public void ThietBiChuaDangKy() => Assert.Equal(EdgeDiagnosticCodes.UnregisteredDevice, ObservationMapper.Map(O(serial: "LA"), CollectorEngineTests.Cfg()).Reason);
    [Fact] public void HoSoBiKhoa() => Assert.Equal(EdgeDiagnosticCodes.ProfileBlocked, ObservationMapper.Map(O(), CollectorEngineTests.Cfg(approval: "BLOCKED_VENDOR_SPEC")).Reason);
    [Fact] public void MuiGioChuaXacMinh_KhongTuDoanUtc() => Assert.Equal(EdgeDiagnosticCodes.ClockTimezoneUnverified, ObservationMapper.Map(O(), CollectorEngineTests.Cfg(timezone: null)).Reason);
    [Fact] public void KenhChuaAnhXa() => Assert.Equal(EdgeDiagnosticCodes.UnmappedChannel, ObservationMapper.Map(O(ch: "9"), CollectorEngineTests.Cfg()).Reason);
    [Fact] public void ThuNguyenKhongCoAnhXa() => Assert.Equal(EdgeDiagnosticCodes.UnmappedChannel, ObservationMapper.Map(O(dim: "current"), CollectorEngineTests.Cfg()).Reason);
    [Fact] public void TruocHieuLucAnhXa() => Assert.Equal(EdgeDiagnosticCodes.UnmappedChannel, ObservationMapper.Map(O(local: new DateTime(2025, 6, 1)), CollectorEngineTests.Cfg()).Reason);

    [Fact]
    public void GioCollectorGan_GiuNguyen()
    {
        var t = new DateTimeOffset(2026, 11, 23, 1, 2, 3, TimeSpan.Zero);
        var m = ObservationMapper.Map(O(utc: t, basis: TimeBases.EdgeAssigned), CollectorEngineTests.Cfg(timezone: null)).Map!;
        Assert.Equal(t, m.MeasuredAt);
        Assert.Equal("EDGE_ASSIGNED", m.TimestampQuality);
    }
}
