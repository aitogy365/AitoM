using AitoGSM.Contracts.Ingestion;
using AitoGSM.Domain.Temporal;

namespace AitoGSM.Domain.Ingestion;

/// <summary>Nguồn tín hiệu đã đăng ký và phạm vi của nó (ICD-01 §2; DMD-R01 E-05: một nguồn – một dự án).</summary>
public sealed record RegisteredSignalSource(Guid SignalSourceId, Guid SourceIdentityId, Guid ProjectId);

/// <summary>Phiên bản ánh xạ nguồn → đại lượng đang được ghi nhận (superseded_at rỗng).</summary>
public sealed record MappingVersion(Guid SignalSourceId, Guid MeasurementId, ValidityInterval Validity, int Revision, Guid? ChannelId = null);

/// <summary>Dữ liệu tra cứu đã nạp sẵn cho một lô – giữ bộ quyết định thuần, kiểm thử được.</summary>
public sealed record IngestionLookup(
    IReadOnlyDictionary<Guid, RegisteredSignalSource> SignalSources,
    IReadOnlyList<MappingVersion> Mappings,
    IReadOnlyDictionary<SampleIdentity, string> ExistingSampleHashes,
    /// <summary>Danh mục đơn vị: mã (phân biệt hoa/thường) → thứ nguyên.</summary>
    IReadOnlyDictionary<string, string> UnitDimensions,
    /// <summary>Thứ nguyên đại lượng của từng measurement.</summary>
    IReadOnlyDictionary<Guid, string> MeasurementDimensions);

/// <summary>Một giá trị đo kèm hash nội dung đã tính.</summary>
public sealed record HashedReading(CanonicalReading Reading, string PayloadHash);

public sealed record ReadingOutcome(
    CanonicalReading Reading,
    SampleIdentity Identity,
    string PayloadHash,
    string Status,
    string? Code,
    Guid? MappedMeasurementId,
    int? MappingRevision)
{
    /// <summary>Mẫu mới cần ghi sổ chống trùng (đã nhận hoặc đang cách ly chờ cấu hình).</summary>
    public bool CreatesLedgerEntry => Status is ReadingStatuses.Accepted or ReadingStatuses.Quarantined;
}

/// <param name="RejectSimulated">AR1 (R04): môi trường chính thức từ chối mọi nguồn gắn cờ SIMULATED (bộ giả lập thiết bị).</param>
public sealed record IngestionPolicy(TimeSpan FutureClockTolerance, bool RejectSimulated = false)
{
    /// <summary>
    /// Dung sai thời điểm đo vượt quá hiện tại. ICD-R01 KHÔNG quy định con số – giá trị mặc định 5 phút
    /// là tham số TẠM (ghi trong báo cáo G1), cấu hình được, chờ chủ dự án chốt.
    /// </summary>
    public static readonly IngestionPolicy Default = new(TimeSpan.FromMinutes(5));
}

/// <summary>
/// Bộ quyết định trạng thái từng giá trị đo – ICD-04 §2–4, ICD-02 §6.
/// Thứ tự: phạm vi nguồn → đồng hồ → chống trùng/xung đột → ánh xạ as-of measuredAt → kênh → đơn vị/thứ nguyên.
/// Không loại bỏ âm thầm: mọi giá trị đều có trạng thái và mã lý do.
/// </summary>
public static class IngestionEvaluator
{
    public static IReadOnlyList<ReadingOutcome> Evaluate(
        CanonicalReadingBatch batch,
        IReadOnlyList<HashedReading> readings,
        IngestionLookup lookup,
        DateTimeOffset nowUtc,
        IngestionPolicy policy)
    {
        var outcomes = new List<ReadingOutcome>(readings.Count);
        var seenInBatch = new Dictionary<SampleIdentity, string>();

        foreach (var (reading, hash) in readings.Select(r => (r.Reading, r.PayloadHash)))
        {
            var identity = new SampleIdentity(batch.SourceIdentityId, reading.SourceSampleId, reading.SignalSourceId, reading.MeasurementId);
            var measuredAt = reading.MeasuredAt.ToUniversalTime();

            // 1. Nguồn phải đăng ký, thuộc đúng danh tính máy và dự án (ICD-01 §5; REQ-STA-013).
            if (!lookup.SignalSources.TryGetValue(reading.SignalSourceId, out var source)
                || source.SourceIdentityId != batch.SourceIdentityId
                || source.ProjectId != batch.ProjectId)
            {
                outcomes.Add(Outcome(reading, identity, hash, ReadingStatuses.Rejected, IngestionErrorCodes.SourceAuthFailed));
                continue;
            }

            // 2. Đồng hồ: thời điểm đo ở tương lai quá dung sai (ICD-08 CLOCK_UNRELIABLE).
            if (measuredAt > nowUtc + policy.FutureClockTolerance)
            {
                outcomes.Add(Outcome(reading, identity, hash, ReadingStatuses.Rejected, IngestionErrorCodes.ClockUnreliable));
                continue;
            }

            // 3. Chống trùng: đã có trong sổ hoặc lặp ngay trong lô.
            if (lookup.ExistingSampleHashes.TryGetValue(identity, out var existing) || seenInBatch.TryGetValue(identity, out existing))
            {
                outcomes.Add(existing == hash
                    ? Outcome(reading, identity, hash, ReadingStatuses.Duplicate, null)
                    : Outcome(reading, identity, hash, ReadingStatuses.Conflict, IngestionErrorCodes.SampleIdCollision));
                continue;
            }
            seenInBatch[identity] = hash;

            // 4. Ánh xạ có hiệu lực tại measuredAt; measurementId của nguồn phải khớp (GAP-01: máy chủ quyết).
            var mapping = lookup.Mappings.FirstOrDefault(m =>
                m.SignalSourceId == reading.SignalSourceId && m.Validity.Contains(measuredAt));
            if (mapping is null || mapping.MeasurementId != reading.MeasurementId)
            {
                outcomes.Add(Outcome(reading, identity, hash, ReadingStatuses.Quarantined, IngestionErrorCodes.SourceNotMapped,
                    mapping?.MeasurementId, mapping?.Revision));
                continue;
            }

            // 5. Kênh nguồn tự khai (nếu có) phải khớp kênh của ánh xạ (ICD-01 §3: kênh có điều kiện, không tin client).
            if (reading.ChannelId is { } ch && ch != mapping.ChannelId)
            {
                outcomes.Add(Outcome(reading, identity, hash, ReadingStatuses.Quarantined, IngestionErrorCodes.SourceNotMapped,
                    mapping.MeasurementId, mapping.Revision));
                continue;
            }

            // 6. Đơn vị phải có trong danh mục và cùng thứ nguyên với đại lượng (ICD-04 §2; ICD-01 §5). Không tự chuyển đổi.
            if (!lookup.UnitDimensions.TryGetValue(reading.SourceUnit, out var unitDim))
            {
                outcomes.Add(Outcome(reading, identity, hash, ReadingStatuses.Quarantined, IngestionErrorCodes.UnitNotRegistered,
                    mapping.MeasurementId, mapping.Revision));
                continue;
            }
            if (!lookup.MeasurementDimensions.TryGetValue(mapping.MeasurementId, out var measDim) || measDim != unitDim)
            {
                outcomes.Add(Outcome(reading, identity, hash, ReadingStatuses.Quarantined, IngestionErrorCodes.UnitDimensionMismatch,
                    mapping.MeasurementId, mapping.Revision));
                continue;
            }

            outcomes.Add(Outcome(reading, identity, hash, ReadingStatuses.Accepted, null, mapping.MeasurementId, mapping.Revision));
        }

        return outcomes;
    }

    /// <summary>Tổng hợp biên nhận lô từ trạng thái từng giá trị.</summary>
    public static (string Status, int Accepted, int Rejected, int Pending) Summarize(IReadOnlyList<ReadingOutcome> outcomes)
    {
        var accepted = outcomes.Count(o => o.Status == ReadingStatuses.Accepted);
        var duplicate = outcomes.Count(o => o.Status == ReadingStatuses.Duplicate);
        var rejected = outcomes.Count(o => o.Status == ReadingStatuses.Rejected);
        var pending = outcomes.Count(o => o.Status is ReadingStatuses.Quarantined or ReadingStatuses.Conflict);

        string status;
        if (rejected == 0 && pending == 0) status = BatchStatuses.DurableAccepted;
        else if (accepted + duplicate + pending == 0) status = BatchStatuses.Rejected;
        else status = BatchStatuses.PartialAccepted;
        return (status, accepted, rejected, pending);
    }

    private static ReadingOutcome Outcome(CanonicalReading r, SampleIdentity id, string hash, string status, string? code,
        Guid? mapped = null, int? revision = null) => new(r, id, hash, status, code, mapped, revision);
}
