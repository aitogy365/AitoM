using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AitoGSM.Contracts.Ingestion;
using AitoGSM.Domain.Ingestion;
using AitoGSM.Domain.Temporal;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AitoGSM.Infrastructure.Ingestion;

public enum IngestionResultKind
{
    /// <summary>202 – DURABLE_ACCEPTED / PARTIAL_ACCEPTED: journal đã commit bền.</summary>
    DurableAccepted,
    /// <summary>200 – ALREADY_ACCEPTED: gửi lại cùng batchId cùng nội dung.</summary>
    AlreadyAccepted,
    /// <summary>400 – JSON không đọc được.</summary>
    Malformed,
    /// <summary>422 – sai hợp đồng (schema) hoặc mọi giá trị bị từ chối.</summary>
    InvalidContract,
    /// <summary>403 – danh tính/dự án trong lô không khớp danh tính máy.</summary>
    ForbiddenSource,
    /// <summary>409 – cùng batchId khác nội dung.</summary>
    Collision,
    /// <summary>503 – kho bền không sẵn sàng; KHÔNG có xác nhận.</summary>
    Unavailable,
}

public sealed record IngestionResult(IngestionResultKind Kind, BatchReceipt? Receipt = null, IReadOnlyList<string>? Violations = null);

/// <summary>
/// Tiếp nhận lô theo ICD-04 §1–5 và ICD-02 §3, §5: kiểm hợp đồng → phạm vi danh tính → chống trùng mức lô →
/// quyết định từng giá trị → ghi journal + sổ mẫu + sổ xung đột + outbox trong MỘT giao dịch → mới trả biên nhận.
/// </summary>
public sealed class IngestionService(AitoDbContext db, TimeProvider clock, IngestionPolicy policy)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string HashToken(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>
    /// Xác thực danh tính máy từ token mang theo; chỉ danh tính đang hoạt động. Khóa của máy thu thập phục vụ NHIỀU dự án (28/11/2026):
    /// lô ghi sourceIdentityId của dự án (<paramref name="identityHint"/>) → nhận nếu danh tính đó liên kết với máy mang khóa này.
    /// </summary>
    public async Task<SourceIdentity?> AuthenticateAsync(string? bearerToken, CancellationToken ct, Guid? identityHint = null)
    {
        var all = await AuthenticateAllAsync(bearerToken, ct);
        return identityHint is { } h ? all.FirstOrDefault(s => s.SourceIdentityId == h) ?? all.FirstOrDefault() : all.FirstOrDefault();
    }

    /// <summary>Mọi danh tính token được dùng: danh tính mang đúng bản băm (gateway, nguồn HTTP, máy gán theo cách cũ) + danh tính liên kết với máy.</summary>
    public async Task<IReadOnlyList<SourceIdentity>> AuthenticateAllAsync(string? bearerToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(bearerToken)) return [];
        var hash = HashToken(bearerToken);
        var list = await db.SourceIdentities.AsNoTracking()
            .Where(s => s.SecretHash == hash && s.Status == "active" && s.RevokedAt == null && !(policy.RejectSimulated && s.Simulated)).ToListAsync(ct); // AR1
        var linked = await (from m in db.EdgeMachines.AsNoTracking()
                            join l in db.EdgeMachineIdentities.AsNoTracking() on m.MachineId equals l.MachineId
                            join s in db.SourceIdentities.AsNoTracking() on l.SourceIdentityId equals s.SourceIdentityId
                            where m.SecretHash == hash && s.Status == "active" && s.RevokedAt == null && !(policy.RejectSimulated && s.Simulated)
                            orderby l.LinkedAt, l.SourceIdentityId
                            select s).ToListAsync(ct);
        foreach (var s in linked) if (list.All(x => x.SourceIdentityId != s.SourceIdentityId)) list.Add(s);
        return list;
    }

    public async Task<IngestionResult> IngestAsync(SourceIdentity identity, JsonElement payload, CancellationToken ct)
    {
        var schema = ContractSchemas.ValidateBatch(payload);
        if (!schema.IsValid) return new(IngestionResultKind.InvalidContract, Violations: schema.Violations);

        var batch = payload.Deserialize<CanonicalReadingBatch>(Json)!;
        if (batch.SourceIdentityId != identity.SourceIdentityId || batch.ProjectId != identity.ProjectId)
            return new(IngestionResultKind.ForbiddenSource);

        var batchHash = CanonicalHash.Of(payload);
        var readingElements = payload.GetProperty("readings").EnumerateArray().ToList();
        var hashed = batch.Readings.Select((r, i) => new HashedReading(r, CanonicalHash.Of(readingElements[i]))).ToList();

        // Một lần thử lại khi đụng khóa duy nhất do lô khác ghi đồng thời.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var prior = await FindPriorBatchAsync(identity, batch.BatchId, batchHash, ct);
                if (prior is not null) return prior;
                return await PersistAsync(identity, batch, batchHash, hashed, payload, ct);
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex) && attempt < 2)
            {
                db.ChangeTracker.Clear();
            }
            catch (Exception ex) when (StoreFailures.IsUnavailable(ex))
            {
                db.ChangeTracker.Clear();
                return new(IngestionResultKind.Unavailable);
            }
        }
    }

    public async Task<BatchReceipt?> GetReceiptAsync(SourceIdentity identity, Guid batchId, CancellationToken ct)
    {
        var j = await db.IngestBatchJournals.AsNoTracking()
            .SingleOrDefaultAsync(x => x.BatchId == batchId && x.SourceIdentityId == identity.SourceIdentityId, ct);
        return j?.Receipt.Deserialize<BatchReceipt>(Json);
    }

    private async Task<IngestionResult?> FindPriorBatchAsync(SourceIdentity identity, Guid batchId, string batchHash, CancellationToken ct)
    {
        var prior = await db.IngestBatchJournals.AsNoTracking().SingleOrDefaultAsync(x => x.BatchId == batchId, ct);
        if (prior is null) return null;
        // batchId thuộc nguồn khác, hoặc cùng nguồn nhưng khác nội dung → xung đột mức lô (GAP-04).
        if (prior.SourceIdentityId != identity.SourceIdentityId || prior.PayloadHash != batchHash)
            return new(IngestionResultKind.Collision);
        var receipt = prior.Receipt.Deserialize<BatchReceipt>(Json)!;
        return new(IngestionResultKind.AlreadyAccepted, receipt with { Status = BatchStatuses.AlreadyAccepted });
    }

    private async Task<IngestionResult> PersistAsync(SourceIdentity identity, CanonicalReadingBatch batch, string batchHash,
        IReadOnlyList<HashedReading> hashed, JsonElement payload, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var lookup = await LoadLookupAsync(identity, batch, ct);
        var outcomes = IngestionEvaluator.Evaluate(batch, hashed, lookup, now, policy);
        var (status, accepted, rejected, pending) = IngestionEvaluator.Summarize(outcomes);

        var receipt = new BatchReceipt(Guid.CreateVersion7(), batch.BatchId, status, accepted, rejected, pending,
            outcomes.Select(o => new ReadingReceipt(o.Reading.SourceSampleId, o.Status, o.Code)).ToList());

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        db.IngestBatchJournals.Add(new IngestBatchJournal
        {
            BatchId = batch.BatchId,
            SourceIdentityId = identity.SourceIdentityId,
            ProjectId = identity.ProjectId,
            SchemaVersion = batch.SchemaVersion,
            PayloadHash = batchHash,
            Payload = JsonDocument.Parse(payload.GetRawText()),
            AcceptedAt = now,
            SampleCount = batch.Readings.Count,
            Status = status,
            ReceiptId = receipt.ReceiptId,
            Receipt = JsonSerializer.SerializeToDocument(receipt, Json),
        });

        foreach (var o in outcomes)
        {
            if (o.CreatesLedgerEntry)
            {
                db.IngestSamples.Add(new IngestSample
                {
                    SampleId = Guid.CreateVersion7(),
                    SourceIdentityId = o.Identity.SourceIdentityId,
                    SourceSampleId = o.Identity.SourceSampleId,
                    SignalSourceId = o.Identity.SignalSourceId,
                    MeasurementId = o.Identity.MeasurementId,
                    ProjectId = identity.ProjectId,
                    BatchId = batch.BatchId,
                    MeasuredAt = o.Reading.MeasuredAt.ToUniversalTime(),
                    ServerReceivedAt = now,
                    PayloadHash = o.PayloadHash,
                    Status = o.Status,
                    ReasonCode = o.Code,
                    MappingRevision = o.MappingRevision,
                });
            }
            else if (o.Status == ReadingStatuses.Conflict)
            {
                db.IngestSampleConflicts.Add(new IngestSampleConflict
                {
                    ConflictId = Guid.CreateVersion7(),
                    SourceIdentityId = o.Identity.SourceIdentityId,
                    SourceSampleId = o.Identity.SourceSampleId,
                    SignalSourceId = o.Identity.SignalSourceId,
                    MeasurementId = o.Identity.MeasurementId,
                    BatchId = batch.BatchId,
                    ExistingPayloadHash = lookup.ExistingSampleHashes.TryGetValue(o.Identity, out var h) ? h : "(trong-cung-lo)",
                    NewPayloadHash = o.PayloadHash,
                    DetectedAt = now,
                });
            }
        }

        if (accepted > 0)
        {
            db.IngestOutbox.Add(new IngestOutbox
            {
                JobId = Guid.CreateVersion7(),
                BatchId = batch.BatchId,
                Action = "RAW_PERSIST",
                Status = "PENDING",
                CreatedAt = now,
                NextAttemptAt = now,
            });
        }

        await db.SaveChangesAsync(ct);
        if (accepted > 0) await Events.EventBell.NotifyInTransactionAsync(db, Events.EventBell.Raw, ct); // R01 ②: chỉ phát khi COMMIT thành công
        await tx.CommitAsync(ct); // Chỉ sau dòng này mới được trả biên nhận bền (ICD-02 §5; ICD04-T11).

        return status == BatchStatuses.Rejected
            ? new(IngestionResultKind.InvalidContract, receipt)
            : new(IngestionResultKind.DurableAccepted, receipt);
    }

    private async Task<IngestionLookup> LoadLookupAsync(SourceIdentity identity, CanonicalReadingBatch batch, CancellationToken ct)
    {
        var sourceIds = batch.Readings.Select(r => r.SignalSourceId).Distinct().ToList();
        var sources = await db.SignalSources.AsNoTracking()
            .Where(s => sourceIds.Contains(s.SignalSourceId))
            .ToDictionaryAsync(s => s.SignalSourceId, s => new RegisteredSignalSource(s.SignalSourceId, s.SourceIdentityId, s.ProjectId), ct);

        var mappings = (await db.SourceMappingVersions.AsNoTracking()
                .Where(m => sourceIds.Contains(m.SignalSourceId) && m.SupersededAt == null)
                .ToListAsync(ct))
            .Select(m => new MappingVersion(m.SignalSourceId, m.MeasurementId, new ValidityInterval(m.EffectiveFrom, m.EffectiveTo), m.Revision, m.ChannelId))
            .ToList();

        var measurementIds = mappings.Select(m => m.MeasurementId).Distinct().ToList();
        var measurementDims = await (from me in db.Measurements.AsNoTracking()
                                     join q in db.QuantityDefinitions.AsNoTracking() on me.QuantityId equals q.QuantityId
                                     where measurementIds.Contains(me.MeasurementId)
                                     select new { me.MeasurementId, q.Dimension })
            .ToDictionaryAsync(x => x.MeasurementId, x => x.Dimension, ct);

        var unitCodes = batch.Readings.Select(r => r.SourceUnit).Distinct().ToList();
        var unitDims = await db.Units.AsNoTracking().Where(u => unitCodes.Contains(u.Code))
            .ToDictionaryAsync(u => u.Code, u => u.Dimension, StringComparer.Ordinal, ct);

        var sampleIds = batch.Readings.Select(r => r.SourceSampleId).Distinct().ToList();
        var existing = await db.IngestSamples.AsNoTracking()
            .Where(s => s.SourceIdentityId == identity.SourceIdentityId && sampleIds.Contains(s.SourceSampleId) && sourceIds.Contains(s.SignalSourceId))
            .Select(s => new { s.SourceSampleId, s.SignalSourceId, s.MeasurementId, s.PayloadHash })
            .ToListAsync(ct);

        return new IngestionLookup(sources, mappings,
            existing.ToDictionary(s => new SampleIdentity(identity.SourceIdentityId, s.SourceSampleId, s.SignalSourceId, s.MeasurementId),
                s => s.PayloadHash.Trim()),
            unitDims, measurementDims);
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
