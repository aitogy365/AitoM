using System.Text.Json;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.IntegrationTests.TimeSeries;

/// <summary>
/// QM-16 (quy mô 1000 cảm biến): Tổng quan một dự án (gọi lại mỗi lần có số mới trên trang Dữ liệu) không đếm lại sổ mẫu theo cách đọc heap và không nạp mọi
/// ánh xạ của MỌI dự án.
///  • Số mẫu 24 giờ: ACCEPTED đếm trên ClickHouse (theo dự án + khoảng thời gian đo), không có ClickHouse → PostgreSQL theo chỉ mục ix_sample_ledger_measurement
///    (measurement_id, status, measured_at) thay vì ix (project_id, measured_at) + đọc heap lấy status. Kết quả GIỐNG HỆT truy vấn cũ.
///  • Ánh xạ kênh: chỉ phép đo của dự án.
/// Dữ liệu HƯ CẤU.
/// </summary>
public sealed class OverviewCountsTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 8, 0, 0, TimeSpan.Zero);
    private static EngineeringQueries NoClickHouse() => new(new ClickHouseClient(new HttpClient(), new ClickHouseOptions()));

    private sealed record Seeded(Guid Project, Guid M1, Guid M2, Guid DeletedM, Guid OtherM);

    private async Task<Seeded> SeedAsync()
    {
        await using var db = fx.CreateDb();
        var s = fx.Seed;
        // mỗi ca một cặp dự án riêng → số đếm không cộng dồn giữa các ca cùng CSDL
        var proj = new Project { ProjectId = Guid.CreateVersion7(), CustomerId = s.Customer, Code = $"QM16-{Guid.NewGuid():N}"[..16], Name = "Dự án hư cấu QM-16", Timezone = "Asia/Ho_Chi_Minh" };
        var other = new Project { ProjectId = Guid.CreateVersion7(), CustomerId = s.Customer, Code = $"QM16X-{Guid.NewGuid():N}"[..16], Name = "Dự án hư cấu QM-16 khác", Timezone = "Asia/Ho_Chi_Minh" };
        db.Projects.AddRange(proj, other);
        Measurement M(Guid project, string code) => new() { MeasurementId = Guid.CreateVersion7(), ProjectId = project, QuantityId = s.Quantity, Code = $"{code}-{Guid.NewGuid():N}"[..20] };
        var m1 = M(proj.ProjectId, "QM16A"); var m2 = M(proj.ProjectId, "QM16B"); var md = M(proj.ProjectId, "QM16D"); var mo = M(other.ProjectId, "QM16O");
        db.Measurements.AddRange(m1, m2, md, mo);
        await db.SaveChangesAsync();
        IngestBatchJournal B(Guid project) => new()
        {
            BatchId = Guid.CreateVersion7(), SourceIdentityId = s.Identity, ProjectId = project, SchemaVersion = "1.0.0", PayloadHash = new string('a', 64),
            Payload = JsonDocument.Parse("{}"), AcceptedAt = Now, SampleCount = 0, Status = "DONE", ReceiptId = Guid.CreateVersion7(), Receipt = JsonDocument.Parse("{}"),
        };
        var bp = B(proj.ProjectId); var bo = B(other.ProjectId);
        db.IngestBatchJournals.AddRange(bp, bo);
        void S(IngestBatchJournal b, Measurement m, DateTimeOffset at, string status) => db.IngestSamples.Add(new IngestSample
        {
            SampleId = Guid.CreateVersion7(), SourceIdentityId = s.Identity, SourceSampleId = Guid.NewGuid().ToString("N"), SignalSourceId = s.Source,
            MeasurementId = m.MeasurementId, ProjectId = b.ProjectId, BatchId = b.BatchId, MeasuredAt = at, ServerReceivedAt = at, PayloadHash = new string('b', 64), Status = status,
        });
        for (var h = 0; h < 30; h++) S(bp, m1, Now.AddHours(-h).AddMinutes(-1), "ACCEPTED");         // 24 trong cửa sổ, 6 cũ hơn 24 giờ
        for (var h = 0; h < 5; h++) S(bp, m2, Now.AddHours(-h * 3).AddMinutes(-2), "QUARANTINED");   // 5 trong cửa sổ
        S(bp, m2, Now, "ACCEPTED");                                                                 // đúng «bây giờ» → không tính (< now)
        S(bp, m2, Now.AddHours(-24), "ACCEPTED");                                                   // đúng mốc đầu → tính (≥ since)
        for (var h = 0; h < 3; h++) S(bp, md, Now.AddHours(-h - 1), "ACCEPTED");                    // phép đo đã xóa mềm: số liệu gốc vẫn được đếm như trước
        for (var h = 0; h < 7; h++) S(bo, mo, Now.AddHours(-h - 1), "ACCEPTED");                    // dự án khác → không tính
        await db.SaveChangesAsync();
        await db.Measurements.Where(m => m.MeasurementId == md.MeasurementId).ExecuteUpdateAsync(x => x.SetProperty(m => m.DeletedAt, Now));

        // ánh xạ kênh: một ở dự án này, một ở dự án khác
        foreach (var (m, project) in new[] { (m1, proj.ProjectId), (mo, other.ProjectId) })
        {
            var lg = new Datalogger { DataloggerId = Guid.CreateVersion7(), Manufacturer = "HANG-HU-CAU", ModelCode = "LG", SerialNumber = $"L-{Guid.NewGuid():N}" };
            var ch = new PhysicalChannel { ChannelId = Guid.CreateVersion7(), DataloggerId = lg.DataloggerId, ChannelCode = "CH1" };
            var src = new SignalSource { SignalSourceId = Guid.CreateVersion7(), ProjectId = project, SourceIdentityId = s.Identity, Kind = "VIA_CHANNEL" };
            db.AddRange(lg, ch, src);
            db.SourceMappingVersions.Add(new SourceMappingVersion
            {
                MappingVersionId = Guid.CreateVersion7(), SignalSourceId = src.SignalSourceId, MeasurementId = m.MeasurementId, ChannelId = ch.ChannelId,
                EffectiveFrom = Now.AddDays(-1), RecordedAt = Now, Revision = 1, ChangeReason = "hư cấu", ChangedBy = "kiem-thu",
            });
        }
        await db.SaveChangesAsync();
        return new Seeded(proj.ProjectId, m1.MeasurementId, m2.MeasurementId, md.MeasurementId, mo.MeasurementId);
    }

    [PostgresFact]
    public async Task SoMau24Gio_GiongHetTruyVanCu_KhongCoClickHouse()
    {
        var seeded = await SeedAsync();
        var p = seeded.Project;
        await using var db = fx.CreateDb();
        var since = Now.AddHours(-24);
        // truy vấn CŨ (trước QM-16) làm chuẩn đối chiếu
        var old = await db.IngestSamples.AsNoTracking().Where(s => s.ProjectId == p && s.MeasuredAt >= since && s.MeasuredAt < Now)
            .GroupBy(s => s.Status).Select(g => new { g.Key, N = g.LongCount() }).ToListAsync();
        var (acc, qua) = await OverviewCounts.SamplesAsync(db, NoClickHouse(), p, since, Now, CancellationToken.None);
        Assert.Equal(old.Where(g => g.Key == "ACCEPTED").Sum(g => g.N), acc);
        Assert.Equal(old.Where(g => g.Key == "QUARANTINED").Sum(g => g.N), qua);
        Assert.Equal(24 + 1 + 3, acc);
        Assert.Equal(5, qua);
    }

    [PostgresFact]
    public async Task SoMau24Gio_PostgreSQL_DungChiMucTheoPhepDo_KhongChiMucDuAn()
    {
        var seeded = await SeedAsync();
        await using var db = fx.CreateDb();
        var pmids = await OverviewCounts.ProjectMeasurementIds(db, seeded.Project).ToListAsync();
        await db.Database.ExecuteSqlRawAsync("VACUUM ANALYZE ingest.sample_ledger");
        var plan = await ExplainAsync(db, OverviewCounts.PgCountQuery(db, pmids, "ACCEPTED", Now.AddHours(-24), Now));
        Assert.Contains("ix_sample_ledger_measurement", plan);
        Assert.DoesNotContain("ix_sample_ledger_project_id_measured_at", plan);
        Assert.DoesNotContain("Seq Scan", plan);
    }

    [PostgresFact]
    public async Task AnhXaKenh_ChiPhepDoCuaDuAn()
    {
        var seeded = await SeedAsync();
        await using var db = fx.CreateDb();
        var links = await OverviewCounts.LinksQuery(db, seeded.Project, Now).ToListAsync();
        Assert.Contains(links, l => l.MeasurementId == seeded.M1 && l.ChannelCode == "CH1");
        Assert.DoesNotContain(links, l => l.MeasurementId == seeded.OtherM);
        var projectMeasurements = await db.Measurements.IgnoreQueryFilters().Where(m => m.ProjectId == seeded.Project).Select(m => m.MeasurementId).ToListAsync();
        Assert.All(links, l => Assert.Contains(l.MeasurementId, projectMeasurements));
    }

    private static async Task<string> ExplainAsync<T>(AitoDbContext db, IQueryable<T> q)
    {
        await db.Database.OpenConnectionAsync();
        // bảng kiểm thử nhỏ: tắt seq scan để thấy chỉ mục mà kế hoạch thật (bảng lớn) sẽ chọn
        await using (var s = db.Database.GetDbConnection().CreateCommand()) { s.CommandText = "SET enable_seqscan = off"; await s.ExecuteNonQueryAsync(); }
        await using var cmd = q.CreateDbCommand();
        cmd.CommandText = "EXPLAIN " + cmd.CommandText;
        var lines = new List<string>();
        await using var rd = await cmd.ExecuteReaderAsync();
        while (await rd.ReadAsync()) lines.Add(rd.GetString(0));
        return string.Join('\n', lines);
    }
}
