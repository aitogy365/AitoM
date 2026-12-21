using System.Net.Http.Headers;
using System.Text;
using AitoGSM.Domain.Ingestion;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.IntegrationTests.TimeSeries;

/// <summary>Cần PostgreSQL THẬT và ClickHouse THẬT (AITO_TEST_PG + AITO_TEST_CH). Không có → bỏ qua (không tính đạt).</summary>
public sealed class ClickHouseFactAttribute : FactAttribute
{
    public ClickHouseFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PostgresFixture.EnvVar))
            || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("AITO_TEST_CH")))
            Skip = "Bỏ qua: cần AITO_TEST_PG và AITO_TEST_CH (PostgreSQL + ClickHouse thật – chạy trên CI).";
    }
}

/// <summary>
/// G1-6: outbox → ClickHouse raw_reading và đối soát – ICD-02 §5–6, ICD-04 §7. Dữ liệu HƯ CẤU.
/// Mỗi lớp kiểm thử dùng CSDL ClickHouse riêng, xóa khi kết thúc.
/// </summary>
public sealed class RawPersistenceTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private ClickHouseOptions _opts = null!;
    private ClickHouseClient _ch = null!;

    public async Task InitializeAsync()
    {
        var url = Environment.GetEnvironmentVariable("AITO_TEST_CH");
        if (string.IsNullOrWhiteSpace(url)) return;
        _opts = new ClickHouseOptions
        {
            Url = url, Database = $"aito_it_{Guid.NewGuid():N}"[..24],
            User = Environment.GetEnvironmentVariable("AITO_TEST_CH_USER") ?? "default",
            Password = Environment.GetEnvironmentVariable("AITO_TEST_CH_PASSWORD"),
        };
        _ch = new ClickHouseClient(new HttpClient(), _opts);
        await new ClickHouseSchema(_ch).EnsureAsync(CancellationToken.None);
    }

    public async Task DisposeAsync()
    {
        if (_ch is not null) await _ch.ExecuteServerAsync($"DROP DATABASE IF EXISTS {_opts.Database}", CancellationToken.None);
    }

    private RawPersistenceService Svc(ClickHouseClient? ch = null) =>
        new(fx.CreateDb(), ch ?? _ch, TimeProvider.System, RetryPolicy.Default);

    private async Task<Guid> IngestAsync(string sampleA, string sampleB)
    {
        var c = fx.Factory.CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fx.Seed.Token);
        var batch = Guid.NewGuid();
        // Mẫu A hợp lệ; mẫu B sai đơn vị → QUARANTINED, KHÔNG được chuyển sang raw.
        var body = $$"""
        {"schemaVersion":"1.0.0","batchId":"{{batch}}","sourceIdentityId":"{{fx.Seed.Identity}}","projectId":"{{fx.Seed.Project}}",
         "sentAt":"2026-11-23T07:00:00Z","readings":[
          {"sourceSampleId":"{{sampleA}}","signalSourceId":"{{fx.Seed.Source}}","measurementId":"{{fx.Seed.Measurement}}",
           "measuredAt":"2026-11-23T06:59:00.123Z","rawValue":{"kind":"number","number":1824.6},"sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK"},
          {"sourceSampleId":"{{sampleB}}","signalSourceId":"{{fx.Seed.Source}}","measurementId":"{{fx.Seed.Measurement}}",
           "measuredAt":"2026-11-23T06:59:00.123Z","rawValue":{"kind":"number","number":1},"sourceUnit":"kPa","sourceTimestampQuality":"SOURCE_CLOCK"}]}
        """;
        var r = await c.PostAsync("/api/v1/ingestion/batches", new StringContent(body, Encoding.UTF8, "application/json"));
        Assert.Equal(System.Net.HttpStatusCode.Accepted, r.StatusCode);
        return batch;
    }

    private Task<long> CountAsync(Guid batch) =>
        _ch.ScalarLongAsync($"SELECT count() FROM {_opts.Database}.raw_reading WHERE batch_id = toUUID('{batch}')", CancellationToken.None);

    [ClickHouseFact] // ICD02-T01: sau journal commit, worker đưa mẫu ACCEPTED sang ClickHouse; QUARANTINED không đi
    public async Task OutboxDuaMauDaNhanSangClickHouse_KiemChungSoLuong()
    {
        var batch = await IngestAsync($"a-{Guid.NewGuid():N}", $"b-{Guid.NewGuid():N}");
        var r = await Svc().RunOnceAsync(100, CancellationToken.None);
        Assert.True(r.Done >= 1);
        Assert.Equal(1, await CountAsync(batch));

        var row = await _ch.ColumnAsync($"SELECT concat(toString(project_id),'|',toString(raw_number),'|',source_unit,'|',toString(measured_at)) FROM {_opts.Database}.raw_reading WHERE batch_id = toUUID('{batch}')", CancellationToken.None);
        Assert.Equal($"{fx.Seed.Project}|1824.6|Hz|2026-11-23 06:59:00.123", row.Single());

        await using var db = fx.CreateDb();
        Assert.Equal("DONE", (await db.IngestOutbox.SingleAsync(o => o.BatchId == batch)).Status);
    }

    [ClickHouseFact] // ICD02-T05: replay 3 lần không nhân bản raw
    public async Task Replay3Lan_KhongNhanBan()
    {
        var batch = await IngestAsync($"a-{Guid.NewGuid():N}", $"b-{Guid.NewGuid():N}");
        await Svc().RunOnceAsync(100, CancellationToken.None);
        for (var i = 0; i < 3; i++)
        {
            await using var db = fx.CreateDb();
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE ingest.outbox SET status='PENDING', next_attempt_at=now() WHERE batch_id={batch}");
            await Svc().RunOnceAsync(100, CancellationToken.None);
            await Svc().PersistBatchAsync(batch, CancellationToken.None); // gọi thẳng cũng không nhân bản
        }
        Assert.Equal(1, await CountAsync(batch));
    }

    [ClickHouseFact] // ICD02-T02: ClickHouse không sẵn sàng → lô chờ, thử lại sau, không mất
    public async Task ClickHouseKhongSanSang_JobCho_ThuLaiThanhCong()
    {
        var batch = await IngestAsync($"a-{Guid.NewGuid():N}", $"b-{Guid.NewGuid():N}");
        var broken = new ClickHouseClient(new HttpClient { Timeout = TimeSpan.FromSeconds(3) },
            new ClickHouseOptions { Url = "http://127.0.0.1:1", Database = _opts.Database });
        var r = await Svc(broken).RunOnceAsync(100, CancellationToken.None);
        Assert.True(r.Retried >= 1);

        await using (var db = fx.CreateDb())
        {
            var job = await db.IngestOutbox.SingleAsync(o => o.BatchId == batch);
            Assert.Equal("PENDING", job.Status);
            Assert.True(job.NextAttemptAt > DateTimeOffset.UtcNow);
            Assert.Equal(1, job.Attempts);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE ingest.outbox SET next_attempt_at=now() WHERE batch_id={batch}");
        }
        await Svc().RunOnceAsync(100, CancellationToken.None);
        Assert.Equal(1, await CountAsync(batch));
    }

    [ClickHouseFact] // ICD02-T04, ICD04 §7: ClickHouse thiếu mẫu → đối soát chỉ bổ sung mẫu thiếu
    public async Task DoiSoat_BoSungMauThieu()
    {
        var batch = await IngestAsync($"a-{Guid.NewGuid():N}", $"b-{Guid.NewGuid():N}");
        await Svc().RunOnceAsync(100, CancellationToken.None);
        await _ch.ExecuteAsync($"ALTER TABLE {_opts.Database}.raw_reading DELETE WHERE batch_id = toUUID('{batch}') SETTINGS mutations_sync = 2", CancellationToken.None);
        Assert.Equal(0, await CountAsync(batch));

        var rc = await Svc().ReconcileAsync(TimeSpan.FromHours(1), CancellationToken.None);
        Assert.True(rc.BatchesRepaired >= 1);
        Assert.Equal(1, await CountAsync(batch));
        await using var db = fx.CreateDb();
        Assert.True(await db.ReconciliationRuns.AnyAsync(x => x.BatchesRepaired >= 1));
    }

    /// <summary>
    /// GL-HN2 (website đơ 20/12/2026): đối soát 24 giờ kiểm TỪNG lô một bằng truy vấn batch_id (cột ngoài khóa sắp xếp → quét cả bảng) – ~8 600 lô sau khi nạp
    /// lịch sử = 8 600 lần quét ~1 triệu dòng mỗi 10 phút. Yêu cầu: đếm theo NHÓM lô (một truy vấn PG + vài truy vấn ClickHouse), chỉ bổ sung đúng lô thiếu;
    /// raw_reading có chỉ mục phụ bloom-filter trên batch_id.
    /// </summary>
    [ClickHouseFact]
    public async Task DoiSoat_NhieuLo_DemTheoNhom_ChiBoSungLoThieu_CoChiMucBatch()
    {
        var b1 = await IngestAsync($"a-{Guid.NewGuid():N}", $"b-{Guid.NewGuid():N}");
        var b2 = await IngestAsync($"a-{Guid.NewGuid():N}", $"b-{Guid.NewGuid():N}");
        var b3 = await IngestAsync($"a-{Guid.NewGuid():N}", $"b-{Guid.NewGuid():N}");
        await Svc().RunOnceAsync(100, CancellationToken.None);
        var before = (await CountAsync(b1), await CountAsync(b2), await CountAsync(b3));
        Assert.True(before.Item2 > 0);
        await _ch.ExecuteAsync($"ALTER TABLE {_opts.Database}.raw_reading DELETE WHERE batch_id = toUUID('{b2}') SETTINGS mutations_sync = 2", CancellationToken.None);
        Assert.Equal(0L, await CountAsync(b2));
        var rc = await Svc().ReconcileAsync(TimeSpan.FromHours(1), CancellationToken.None);
        Assert.Equal(1, rc.BatchesRepaired);
        Assert.True(rc.BatchesChecked >= 3);
        Assert.Equal(before, (await CountAsync(b1), await CountAsync(b2), await CountAsync(b3)));
        var ix = await _ch.ColumnAsync($"SELECT name FROM system.data_skipping_indices WHERE database = '{_opts.Database}' AND table = 'raw_reading' AND expr = 'batch_id'", CancellationToken.None);
        Assert.Single(ix);
    }

    private async Task IngestAtAsync(string measuredAt, double hz)
    {
        var c = fx.Factory.CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fx.Seed.Token);
        var body = $$"""
        {"schemaVersion":"1.0.0","batchId":"{{Guid.NewGuid()}}","sourceIdentityId":"{{fx.Seed.Identity}}","projectId":"{{fx.Seed.Project}}",
         "sentAt":"2026-11-25T07:00:00Z","readings":[
          {"sourceSampleId":"lv-{{Guid.NewGuid():N}}","signalSourceId":"{{fx.Seed.Source}}","measurementId":"{{fx.Seed.Measurement}}",
           "measuredAt":"{{measuredAt}}","rawValue":{"kind":"number","number":{{hz.ToString(System.Globalization.CultureInfo.InvariantCulture)}}},"sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK"}]}
        """;
        var r = await c.PostAsync("/api/v1/ingestion/batches", new StringContent(body, Encoding.UTF8, "application/json"));
        Assert.Equal(System.Net.HttpStatusCode.Accepted, r.StatusCode);
        await Svc().RunOnceAsync(100, CancellationToken.None);
    }

    [ClickHouseFact] // Kiến trúc R01 tầng ③ (15/12/2026): giá trị hiện thời theo số mới nhất; gửi bù số cũ không làm lùi
    public async Task GiaTriHienThoi_CapNhatSoMoi_KhongLuiKhiGuiBuSoCu()
    {
        await IngestAtAsync("2026-12-10T01:00:00.000Z", 2222.5); // mới nhất trong lớp kiểm thử (các ca khác ≤ 26/11/2026; tương lai bị từ chối)
        await IngestAtAsync("2026-12-09T01:00:00.000Z", 1111.5); // gửi bù số cũ hơn
        await using var db = fx.CreateDb();
        var lv = await db.LatestValues.AsNoTracking().SingleAsync(x => x.MeasurementId == fx.Seed.Measurement);
        Assert.Equal("RAW", lv.Source);
        Assert.Equal(2222.5, lv.Value);
        Assert.Equal("Hz", lv.Unit);
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 1, 0, 0, TimeSpan.Zero), lv.MeasuredAt);
    }

    [ClickHouseFact] // bảng phái sinh: xóa sạch rồi dựng lại từ kho gốc ClickHouse – ra đúng số mới nhất CÓ TRONG kho gốc
    public async Task GiaTriHienThoi_DungLaiTuKhoGoc()
    {
        // Lưu ý: mỗi ca thử có CSDL ClickHouse RIÊNG (IAsyncLifetime theo ca) nhưng PostgreSQL dùng chung cả lớp → giá trị hiện thời trong PG có thể
        // đến từ ca khác (kho ClickHouse của ca đó đã xóa). Dựng lại chỉ từ kho của ca này → phải ra đúng số 26/11 vừa nhập.
        await IngestAtAsync("2026-11-26T02:00:00.000Z", 3333.25);
        await using (var db = fx.CreateDb()) await db.LatestValues.ExecuteDeleteAsync();
        await using (var db = fx.CreateDb())
        {
            var n = await new LatestValueRebuild(db, _ch, TimeProvider.System).RebuildAsync(CancellationToken.None); // gọi thẳng: worker nền của máy chủ thử có thể ghi lại bảng ngay sau khi xóa
            Assert.True(n >= 1);
        }
        await using var db2 = fx.CreateDb();
        var lv = await db2.LatestValues.AsNoTracking().SingleAsync(x => x.MeasurementId == fx.Seed.Measurement);
        Assert.Equal("RAW", lv.Source);
        Assert.Equal(3333.25, lv.Value);
        Assert.Equal("Hz", lv.Unit);
        Assert.Equal(new DateTimeOffset(2026, 11, 26, 2, 0, 0, TimeSpan.Zero), lv.MeasuredAt);
    }

    // ======================================================================= QM-08 – gộp INSERT
    private ClickHouseClient Broken() => new(new HttpClient { Timeout = TimeSpan.FromSeconds(3) },
        new ClickHouseOptions { Url = "http://127.0.0.1:1", Database = _opts?.Database ?? "khong_co" });

    private async Task<Guid> IngestQuarantinedOnlyAsync()
    {
        var c = fx.Factory.CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fx.Seed.Token);
        var batch = Guid.NewGuid();
        var body = $$"""
        {"schemaVersion":"1.0.0","batchId":"{{batch}}","sourceIdentityId":"{{fx.Seed.Identity}}","projectId":"{{fx.Seed.Project}}",
         "sentAt":"2026-11-23T07:00:00Z","readings":[
          {"sourceSampleId":"q-{{Guid.NewGuid():N}}","signalSourceId":"{{fx.Seed.Source}}","measurementId":"{{fx.Seed.Measurement}}",
           "measuredAt":"2026-11-23T06:59:00.123Z","rawValue":{"kind":"number","number":1},"sourceUnit":"kPa","sourceTimestampQuality":"SOURCE_CLOCK"}]}
        """;
        var r = await c.PostAsync("/api/v1/ingestion/batches", new StringContent(body, Encoding.UTF8, "application/json"));
        Assert.Equal(System.Net.HttpStatusCode.Accepted, r.StatusCode);
        return batch;
    }

    /// <summary>
    /// QM-08 (chỉ cần PostgreSQL): ClickHouse lỗi giữa nhóm → KHÔNG lô nào có mẫu bị đánh DONE (thử lại sau); lô chỉ có mẫu cách ly vẫn DONE ngay
    /// (không cần ClickHouse) như trước khi gộp.
    /// </summary>
    [PostgresFact]
    public async Task GopInsert_ClickHouseLoi_KhongDanhDauDoneLoChuaVao_LoKhongCoMauVanXong()
    {
        var b1 = await IngestAsync($"a-{Guid.NewGuid():N}", $"b-{Guid.NewGuid():N}");
        var b2 = await IngestAsync($"a-{Guid.NewGuid():N}", $"b-{Guid.NewGuid():N}");
        var q = await IngestQuarantinedOnlyAsync();
        var r = await Svc(Broken()).RunOnceAsync(1000, CancellationToken.None);
        Assert.True(r.Retried >= 2);
        await using var db = fx.CreateDb();
        var jobs = await db.IngestOutbox.AsNoTracking().Where(o => o.BatchId == b1 || o.BatchId == b2 || o.BatchId == q).ToListAsync();
        Assert.All(jobs.Where(j => j.BatchId == q), j => Assert.Equal("DONE", j.Status)); // lô chỉ có mẫu cách ly: tiếp nhận không tạo job, có thì DONE
        Assert.Equal(2, jobs.Count(j => j.BatchId != q));
        Assert.All(jobs.Where(j => j.BatchId != q), j => { Assert.Equal("PENDING", j.Status); Assert.True(j.NextAttemptAt > DateTimeOffset.UtcNow); Assert.Null(j.LeasedUntil); });
    }

    /// <summary>
    /// QM-08: nhiều lô trong một lượt → MỘT INSERT (số part hoạt động tăng tối đa 1), mọi lô DONE và đủ mẫu; chạy lại cả nhóm (PENDING) không nhân bản.
    /// </summary>
    [ClickHouseFact]
    public async Task GopInsert_NhieuLo_MotPart_KhongNhanBan()
    {
        var batches = new List<Guid>();
        for (var i = 0; i < 12; i++) batches.Add(await IngestAsync($"a-{Guid.NewGuid():N}", $"b-{Guid.NewGuid():N}"));
        var parts = $"SELECT count() FROM system.parts WHERE database = '{_opts.Database}' AND table = 'raw_reading' AND active";
        var before = await _ch.ScalarLongAsync(parts, CancellationToken.None);
        var r = await Svc().RunOnceAsync(1000, CancellationToken.None);
        Assert.True(r.Done >= 12);
        Assert.True(await _ch.ScalarLongAsync(parts, CancellationToken.None) - before <= 1, "Nhiều lô phải vào MỘT lệnh INSERT (một part)");
        foreach (var b in batches) Assert.Equal(1, await CountAsync(b));
        await using (var db = fx.CreateDb())
        {
            Assert.All(await db.IngestOutbox.AsNoTracking().Where(o => batches.Contains(o.BatchId)).ToListAsync(), j => Assert.Equal("DONE", j.Status));
            var ids = batches.ToArray();
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE ingest.outbox SET status='PENDING', next_attempt_at=now() WHERE batch_id = ANY({ids})");
        }
        await Svc().RunOnceAsync(1000, CancellationToken.None);
        foreach (var b in batches) Assert.Equal(1, await CountAsync(b));
    }
}
