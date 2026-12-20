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
        foreach (var job in jobs)
        {
            try
            {
                await PersistBatchAsync(job.BatchId, ct);
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE ingest.outbox SET status = 'DONE', leased_until = NULL WHERE job_id = {job.JobId}", ct);
                done++;
            }
            catch (Exception ex) when (ex is ClickHouseException or OutboxVerificationException)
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
        foreach (var b in batches)
        {
            var expected = await db.IngestSamples.CountAsync(s => s.BatchId == b && s.Status == ReadingStatuses.Accepted, ct);
            var actual = (await PresentSampleIdsAsync(b, ct)).Count;
            if (actual >= expected) continue;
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
    /// Mẫu của một lô đã có trong ClickHouse. GL-HN (20/12/2026): lọc thêm dự án + phép đo + khoảng thời gian đo của chính lô (lấy từ sổ mẫu theo chỉ mục batch_id)
    /// → ClickHouse đọc theo khóa sắp xếp thay vì quét cả bảng (45 ms × 38 000 lần / 90 phút, đọc 0,9 triệu dòng mỗi lần và tăng theo dữ liệu).
    /// </summary>
    private async Task<HashSet<Guid>> PresentSampleIdsAsync(Guid batchId, CancellationToken ct)
    {
        var keys = await db.IngestSamples.AsNoTracking().Where(s => s.BatchId == batchId && s.Status == ReadingStatuses.Accepted)
            .Select(s => new { s.ProjectId, s.MeasurementId, s.MeasuredAt }).ToListAsync(ct);
        if (keys.Count == 0) return [];
        static string T(DateTimeOffset d) => d.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);
        var where = string.Join(" OR ", keys.GroupBy(k => k.ProjectId).Select(g =>
            $"(project_id = toUUID('{g.Key}') AND measurement_id IN ({string.Join(",", g.Select(k => k.MeasurementId).Distinct().Select(m => $"toUUID('{m}')"))})"
            + $" AND measured_at >= toDateTime64('{T(g.Min(k => k.MeasuredAt))}', 3, 'UTC') AND measured_at <= toDateTime64('{T(g.Max(k => k.MeasuredAt))}', 3, 'UTC'))"));
        return (await ch.ColumnAsync($"SELECT DISTINCT toString(sample_id) FROM {ch.Database}.raw_reading WHERE batch_id = toUUID('{batchId}') AND ({where})", ct))
            .Select(Guid.Parse).ToHashSet();
    }

    private sealed record Row(Guid SampleId, object Json, LatestPoint Latest);

    private async Task<List<Row>> BuildRowsAsync(Guid batchId, CancellationToken ct)
    {
        var journal = await db.IngestBatchJournals.AsNoTracking().SingleAsync(j => j.BatchId == batchId, ct);
        var batch = journal.Payload.Deserialize<CanonicalReadingBatch>(Web)!;
        var samples = await db.IngestSamples.AsNoTracking()
            .Where(s => s.BatchId == batchId && s.Status == ReadingStatuses.Accepted).ToListAsync(ct);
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
