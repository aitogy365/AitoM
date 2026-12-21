using System.Text.Json;
using AitoGSM.Contracts.Ingestion;
using AitoGSM.Domain.Ingestion;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Infrastructure.TimeSeries;

public sealed record OutboxRunResult(int Claimed, int Done, int Retried, int Failed);
public sealed record ReconcileResult(int BatchesChecked, int BatchesRepaired, long SamplesInserted);

/// <summary>
/// Chuyển mẫu ĐÃ NHẬN (ACCEPTED) từ nhật ký PostgreSQL sang ClickHouse raw_reading – ICD-02 §5–6:
/// không có giao dịch phân tán; outbox + mã chống trùng chèn + đối soát. Mẫu QUARANTINED không chuyển.
/// Job chỉ DONE khi đếm lại trong ClickHouse đủ số mẫu (RAW_PERSISTED có kiểm chứng).
/// </summary>
public sealed class RawPersistenceService(AitoDbContext db, ClickHouseClient ch, TimeProvider clock, RetryPolicy retry)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);

    /// <summary>Nhận tối đa <paramref name="max"/> job đến hạn (FOR UPDATE SKIP LOCKED – nhiều worker không giẫm nhau).</summary>
    public async Task<OutboxRunResult> RunOnceAsync(int max, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var jobs = await db.IngestOutbox.FromSqlInterpolated($@"
            UPDATE ingest.outbox SET leased_until = {now + Lease}, attempts = attempts + 1
            WHERE job_id IN (
              SELECT job_id FROM ingest.outbox
              WHERE status = 'PENDING' AND action = 'RAW_PERSIST' AND next_attempt_at <= {now}
                AND (leased_until IS NULL OR leased_until < {now})
              ORDER BY next_attempt_at LIMIT {max} FOR UPDATE SKIP LOCKED)
            RETURNING *").AsNoTracking().ToListAsync(ct);

        int done = 0, retried = 0, failed = 0;
        if (jobs.Count == 0) return new OutboxRunResult(0, 0, 0, 0);
        // QM-08 (21/12/2026): gom nhiều lô vào MỘT INSERT ClickHouse (≤ 50 000 dòng, ≤ 500 lô) thay cho một INSERT mỗi lô – gửi bù hàng chục
        // nghìn lô không còn tạo hàng chục nghìn part («Too many parts»); số lượt hỏi PostgreSQL / ClickHouse tính theo NHÓM, không theo lô.
        var byBatch = jobs.GroupBy(j => j.BatchId).ToDictionary(g => g.Key, g => g.ToList());
        var counts = await AcceptedCountsAsync(byBatch.Keys.ToList(), ct);
        var order = jobs.Select(j => j.BatchId).Distinct().Select(b => (b, counts.GetValueOrDefault(b))).ToList();
        foreach (var group in OutboxBatching.Chunk(order))
        {
            HashSet<Guid> ok;
            try { ok = await PersistGroupAsync(group, counts, ct); }
            catch (ClickHouseException) { ok = []; } // cả nhóm thử lại; lô nào thực ra đã vào sẽ được nhận ra ở lượt sau (đếm trước khi chèn)
            var okJobs = group.Where(ok.Contains).SelectMany(b => byBatch[b]).Select(j => j.JobId).ToArray();
            if (okJobs.Length > 0)
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE ingest.outbox SET status = 'DONE', leased_until = NULL WHERE job_id = ANY({okJobs})", ct);
                done += okJobs.Length;
            }
            foreach (var job in group.Where(b => !ok.Contains(b)).SelectMany(b => byBatch[b]))
            {
                var exhausted = retry.Exhausted(job.Attempts);
                var next = clock.GetUtcNow() + retry.NextDelay(job.Attempts, Random.Shared.NextDouble());
                // FAILED vẫn còn bằng chứng trong journal và có thể đưa lại PENDING qua thao tác vận hành (ICD-08 §5).
                await db.Database.ExecuteSqlInterpolatedAsync($@"
                    UPDATE ingest.outbox SET status = {(exhausted ? "FAILED" : "PENDING")}, next_attempt_at = {next}, leased_until = NULL
                    WHERE job_id = {job.JobId}", ct);
                if (exhausted) failed++; else retried++;
            }
        }
        return new OutboxRunResult(jobs.Count, done, retried, failed);
    }

    /// <summary>Số mẫu ACCEPTED theo lô – một truy vấn cho cả nhóm.</summary>
    private async Task<Dictionary<Guid, int>> AcceptedCountsAsync(IReadOnlyList<Guid> batches, CancellationToken ct)
    {
        var d = new Dictionary<Guid, int>();
        foreach (var chunk in batches.Chunk(2000))
        {
            var ids = chunk.ToList();
            foreach (var x in await db.IngestSamples.AsNoTracking().Where(s => ids.Contains(s.BatchId) && s.Status == ReadingStatuses.Accepted)
                         .GroupBy(s => s.BatchId).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct))
                d[x.Key] = x.N;
        }
        return d;
    }

    /// <summary>
    /// QM-08: đưa một nhóm lô sang ClickHouse, trả về các lô ĐÃ CHẮC CHẮN đủ mẫu (đếm lại sau khi chèn) – chỉ các lô này được đánh DONE.
    ///  - lô không có mẫu ACCEPTED → xong ngay (như cũ);
    ///  - lô đã đủ trong ClickHouse (lần trước chèn được nhưng chưa kịp DONE) → xong, không chèn lại;
    ///  - lô CHƯA có mẫu nào → gom vào MỘT INSERT, mã chống trùng theo tập lô (<see cref="OutboxBatching.Token"/>), dòng xếp tất định
    ///    (gửi lại đúng nhóm → cùng khối → ClickHouse bỏ qua);
    ///  - lô có MỘT PHẦN (vd. INSERT trước lỗi giữa chừng) → đường bổ sung từng lô như cũ (chỉ chèn đúng mẫu thiếu) – không bao giờ chèn trùng.
    /// </summary>
    private async Task<HashSet<Guid>> PersistGroupAsync(IReadOnlyList<Guid> group, IReadOnlyDictionary<Guid, int> expected, CancellationToken ct)
    {
        var ok = group.Where(b => expected.GetValueOrDefault(b) == 0).ToHashSet();
        var rest = group.Where(b => !ok.Contains(b)).ToList();
        if (rest.Count == 0) return ok;
        var present = await PresentCountsAsync(rest, ct);
        var fresh = new List<Guid>();
        foreach (var b in rest)
        {
            var have = present.GetValueOrDefault(b);
            if (have >= expected[b]) ok.Add(b);
            else if (have == 0) fresh.Add(b);
            else
            {
                try { await PersistBatchAsync(b, ct); ok.Add(b); }
                catch (Exception ex) when (ex is ClickHouseException or OutboxVerificationException) { }
            }
        }
        if (fresh.Count == 0) return ok;

        var rows = await BuildRowsAsync(fresh, ct);
        var all = fresh.OrderBy(b => b.ToString(), StringComparer.Ordinal)
            .SelectMany(b => rows.GetValueOrDefault(b, []).OrderBy(r => r.SampleId.ToString(), StringComparer.Ordinal)).ToList();
        await ch.InsertJsonEachRowAsync("raw_reading", all.Select(r => r.Json), OutboxBatching.Token(fresh), ct);
        var after = await PresentCountsAsync(fresh, ct);
        var verified = fresh.Where(b => after.GetValueOrDefault(b) >= rows.GetValueOrDefault(b, []).Count).ToList();
        ok.UnionWith(verified); // lô còn thiếu sau khi chèn → không DONE, thử lại (lượt sau đi đường bổ sung từng lô)
        // Kiến trúc R01 tầng ③: giá trị hiện thời (bảng phái sinh – lỗi không làm hỏng lô; dựng lại được từ kho gốc)
        try { await LatestValueWriter.UpsertAsync(db, verified.SelectMany(b => rows[b]).Select(r => r.Latest), clock.GetUtcNow(), ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { _ = ex; }
        return ok;
    }

    /// <summary>
    /// Đưa các mẫu ACCEPTED của một lô sang ClickHouse rồi đếm lại. Lần đầu chèn cả lô với token = batch_id
    /// (gửi lại trùng token bị ClickHouse bỏ qua); nếu vẫn thiếu, chỉ chèn ĐÚNG các mẫu còn thiếu (token riêng).
    /// </summary>
    public async Task<long> PersistBatchAsync(Guid batchId, CancellationToken ct, bool repair = false)
    {
        var rows = await BuildRowsAsync(batchId, ct);
        if (rows.Count == 0) return 0;
        var present = await PresentSampleIdsAsync(batchId, ct);
        var missing = rows.Where(r => !present.Contains(r.SampleId)).ToList();
        if (missing.Count == 0) return 0;

        // Mã chống trùng chèn:
        //  - lần đầu của lô: "batch:{id}" → gửi lại/worker trùng bị ClickHouse bỏ qua (ICD02-T05);
        //  - bổ sung khi ClickHouse thiếu một phần: theo tập mẫu thiếu;
        //  - sửa từ ĐỐI SOÁT (dữ liệu đã từng có rồi mất): mã mới cho mỗi lần sửa – nếu dùng lại "batch:{id}",
        //    ClickHouse sẽ lặng lẽ bỏ qua và dữ liệu KHÔNG được khôi phục (lỗi phát hiện trên CI 23/11/2026).
        //  Không gây trùng vì tập "missing" luôn được tính lại ngay trước khi chèn.
        var missingHash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(string.Join(',', missing.Select(m => m.SampleId).Order()))))[..32];
        var token = repair ? $"repair:{batchId}:{missingHash}:{clock.GetUtcNow().UtcTicks}"
                  : present.Count == 0 ? $"batch:{batchId}"
                  : $"batch:{batchId}:bu:{missingHash}";
        await ch.InsertJsonEachRowAsync("raw_reading", missing.Select(r => r.Json), token, ct);
        EngineeringQueries.ForgetRawCounts(ch.Database, missing.Select(r => r.Latest.ProjectId)); // QM-16: số đếm trang Dữ liệu đệm 60 s → đếm lại ngay

        var after = await PresentSampleIdsAsync(batchId, ct);
        if (rows.Any(r => !after.Contains(r.SampleId)))
            throw new OutboxVerificationException($"Lô {batchId}: ClickHouse thiếu {rows.Count(r => !after.Contains(r.SampleId))} mẫu sau khi chèn.");
        // Kiến trúc R01 tầng ③: giá trị hiện thời của số đo gốc (bảng phái sinh – lỗi không làm hỏng lô; dựng lại được từ kho gốc)
        try { await LatestValueWriter.UpsertAsync(db, rows.Select(r => r.Latest), clock.GetUtcNow(), ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { _ = ex; }
        return missing.Count;
    }

    /// <summary>Đối soát các lô DONE trong cửa sổ thời gian: số mẫu ACCEPTED (PG) ↔ số mẫu trong ClickHouse; thiếu → bổ sung.</summary>
    public async Task<ReconcileResult> ReconcileAsync(TimeSpan window, CancellationToken ct)
    {
        var since = clock.GetUtcNow() - window;
        var batches = await (from o in db.IngestOutbox.AsNoTracking()
                             join j in db.IngestBatchJournals.AsNoTracking() on o.BatchId equals j.BatchId
                             where o.Status == "DONE" && j.AcceptedAt >= since
                             select o.BatchId).Distinct().ToListAsync(ct);
        int repaired = 0; long inserted = 0;
        // GL-HN2 (20/12/2026): đếm theo NHÓM lô – một truy vấn PostgreSQL (chỉ mục batch_id) + một truy vấn ClickHouse mỗi 500 lô; trước đây 2 truy vấn MỖI lô
        // (8 600 lô sau khi nạp lịch sử → 8 600 lần quét raw_reading mỗi 10 phút). Chỉ lô thiếu mới đi đường bổ sung từng lô như cũ.
        var expected = new Dictionary<Guid, int>();
        foreach (var chunk in batches.Chunk(2000))
        {
            var ids = chunk.ToList();
            foreach (var x in await db.IngestSamples.AsNoTracking().Where(s => ids.Contains(s.BatchId) && s.Status == ReadingStatuses.Accepted)
                         .GroupBy(s => s.BatchId).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct))
                expected[x.Key] = x.N;
        }
        var present = await PresentCountsAsync(batches, ct);
        foreach (var b in batches)
        {
            if (present.GetValueOrDefault(b) >= expected.GetValueOrDefault(b)) continue;
            inserted += await PersistBatchAsync(b, ct, repair: true);
            repaired++;
        }
        db.ReconciliationRuns.Add(new ReconciliationRun
        {
            RunId = Guid.CreateVersion7(), StartedAt = since, FinishedAt = clock.GetUtcNow(),
            BatchesChecked = batches.Count, BatchesRepaired = repaired, SamplesInserted = inserted,
        });
        await db.SaveChangesAsync(ct);
        return new ReconcileResult(batches.Count, repaired, inserted);
    }

    /// <summary>
    /// Mẫu của một lô đã có trong ClickHouse. GL-HN2 (20/12/2026): batch_id có chỉ mục phụ bloom-filter (co-so-du-lieu/clickhouse/004) → chỉ đọc các khối chứa lô;
    /// lọc thêm theo phép đo không giúp được với lô nhiều thiết bị (một lô 11 DCT20S phủ đủ 306 phép đo của dự án).
    /// </summary>
    private async Task<HashSet<Guid>> PresentSampleIdsAsync(Guid batchId, CancellationToken ct) =>
        (await ch.ColumnAsync($"SELECT DISTINCT toString(sample_id) FROM {ch.Database}.raw_reading WHERE batch_id = toUUID('{batchId}')", ct))
        .Select(Guid.Parse).ToHashSet();

    /// <summary>Số mẫu (khác nhau) đã có trong ClickHouse theo lô – một truy vấn cho cả nhóm lô (đối soát), thay vì một truy vấn mỗi lô.</summary>
    private async Task<Dictionary<Guid, long>> PresentCountsAsync(IReadOnlyList<Guid> batches, CancellationToken ct)
    {
        var d = new Dictionary<Guid, long>();
        foreach (var chunk in batches.Chunk(500))
        {
            var ids = string.Join(",", chunk.Select(b => $"toUUID('{b}')"));
            foreach (var line in await ch.ColumnAsync($"SELECT concat(toString(batch_id), ',', toString(uniqExact(sample_id))) FROM {ch.Database}.raw_reading WHERE batch_id IN ({ids}) GROUP BY batch_id", ct))
            {
                var parts = line.Split(',');
                d[Guid.Parse(parts[0])] = long.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        return d;
    }

    private sealed record Row(Guid SampleId, object Json, LatestPoint Latest);

    private async Task<List<Row>> BuildRowsAsync(Guid batchId, CancellationToken ct) =>
        (await BuildRowsAsync([batchId], ct)).GetValueOrDefault(batchId, []);

    /// <summary>QM-08: dựng dòng ClickHouse cho nhiều lô – 2 truy vấn PostgreSQL cho cả nhóm (journal + sổ mẫu) thay cho 2 truy vấn mỗi lô.</summary>
    private async Task<Dictionary<Guid, List<Row>>> BuildRowsAsync(IReadOnlyList<Guid> batchIds, CancellationToken ct)
    {
        var ids = batchIds.ToList();
        var journals = await db.IngestBatchJournals.AsNoTracking().Where(j => ids.Contains(j.BatchId)).ToDictionaryAsync(j => j.BatchId, ct);
        var samples = (await db.IngestSamples.AsNoTracking().Where(s => ids.Contains(s.BatchId) && s.Status == ReadingStatuses.Accepted).ToListAsync(ct))
            .GroupBy(s => s.BatchId).ToDictionary(g => g.Key, g => g.ToList());
        var result = new Dictionary<Guid, List<Row>>();
        foreach (var (id, list) in samples)
        {
            if (!journals.TryGetValue(id, out var journal)) throw new InvalidOperationException($"Lô {id}: có mẫu ACCEPTED nhưng không có journal.");
            result[id] = Rows(id, journal, list);
        }
        return result;
    }

    private static List<Row> Rows(Guid batchId, IngestBatchJournal journal, List<IngestSample> samples)
    {
        var batch = journal.Payload.Deserialize<CanonicalReadingBatch>(Web)!;
        var byKey = batch.Readings.GroupBy(r => (r.SourceSampleId, r.SignalSourceId, r.MeasurementId)).ToDictionary(g => g.Key, g => g.First());

        return samples.Select(s =>
        {
            var r = byKey[(s.SourceSampleId, s.SignalSourceId, s.MeasurementId)];
            return new Row(s.SampleId, new Dictionary<string, object?>
            {
                ["project_id"] = s.ProjectId, ["sample_id"] = s.SampleId, ["source_identity_id"] = s.SourceIdentityId,
                ["signal_source_id"] = s.SignalSourceId, ["measurement_id"] = s.MeasurementId, ["source_sample_id"] = s.SourceSampleId,
                ["measured_at"] = s.MeasuredAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture),
                ["raw_kind"] = r.RawValue.Kind, ["raw_number"] = r.RawValue.Number, ["raw_text"] = r.RawValue.Text, ["raw_bool"] = r.RawValue.Boolean,
                ["source_unit"] = r.SourceUnit, ["source_timestamp_quality"] = r.SourceTimestampQuality, ["quality_source"] = r.QualitySource,
                ["payload_hash"] = s.PayloadHash.Trim(), ["batch_id"] = batchId, ["schema_version"] = journal.SchemaVersion,
                ["mapping_revision"] = s.MappingRevision,
                ["server_received_at"] = s.ServerReceivedAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture),
            }, new LatestPoint(s.MeasurementId, s.ProjectId, "RAW", r.RawValue.Number, r.RawValue.Text ?? (r.RawValue.Boolean is { } bo ? (bo ? "true" : "false") : null),
                r.SourceUnit, r.QualitySource, s.MeasuredAt));
        }).ToList();
    }
}

public sealed class OutboxVerificationException(string message) : Exception(message);
