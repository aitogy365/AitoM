using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AitoGSM.Contracts.Ingestion;
using AitoGSM.Domain.Forecast;
using AitoGSM.Infrastructure.Ingestion;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Infrastructure.Forecast;

/// <summary>Một giá trị nhập tay đã đọc xong: phép đo, thời điểm UTC, giá trị theo đơn vị nguồn.</summary>
public sealed record ManualReading(Guid MeasurementId, DateTimeOffset MeasuredAt, double Value, string Unit);

public sealed record ManualCommitResult(Guid BatchId,
    [property: System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<IngestionResultKind>))] IngestionResultKind Kind,
    int Accepted, int Rejected, IReadOnlyList<string> Problems);

/// <summary>
/// F3 – nhập số liệu đo định kỳ (G1-DOT1/03 §2): đi qua CHÍNH chuỗi tiếp nhận hiện có (lô bất biến, chống trùng, outbox → ClickHouse, Cổng QA).
/// Mỗi dự án một SourceIdentity "nhập tay" (bí mật ngẫu nhiên, không cấp cho máy nào) ghi trong fc.manual_source; mỗi phép đo một signal source
/// loại DIRECT với ánh xạ hiệu lực từ 1900. Mã mẫu ổn định (ManualParse.SampleId) → nhập lại cùng giá trị là idempotent.
/// Sửa (QĐ-G1-03): mẫu mới "#revN" cùng thời điểm + fc.manual_correction; truy vấn chuỗi lấy bản ghi nhận sau cùng của mẫu nhập tay.
/// </summary>
public sealed class ManualEntryService(AitoDbContext db, IngestionService ingestion, TimeProvider clock)
{
    public const string DisplayName = "Nhập tay (AitoGSM)";
    private static readonly DateTimeOffset MappingFrom = new(1900, 1, 1, 0, 0, 0, TimeSpan.Zero);
    // hợp đồng lô (canonical-reading-batch.schema.json) không nhận giá trị null – bỏ hẳn trường trống
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    public async Task<SourceIdentity> SourceAsync(Guid projectId, CancellationToken ct)
    {
        var ms = await db.ManualSources.AsNoTracking().SingleOrDefaultAsync(x => x.ProjectId == projectId, ct);
        if (ms is not null) return await db.SourceIdentities.AsNoTracking().SingleAsync(s => s.SourceIdentityId == ms.SourceIdentityId, ct);
        var id = new SourceIdentity
        {
            SourceIdentityId = Guid.CreateVersion7(), ProjectId = projectId, DisplayName = DisplayName,
            SecretHash = IngestionService.HashToken(Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))), // không ai giữ token này
        };
        db.SourceIdentities.Add(id);
        db.ManualSources.Add(new ManualSource { ProjectId = projectId, SourceIdentityId = id.SourceIdentityId, CreatedAt = clock.GetUtcNow() });
        await db.SaveChangesAsync(ct);
        return id;
    }

    private async Task<Guid> SignalSourceAsync(Guid projectId, Guid identityId, Guid measurementId, string actor, CancellationToken ct)
    {
        var existing = await (from mv in db.SourceMappingVersions.AsNoTracking()
                              join s in db.SignalSources.AsNoTracking() on mv.SignalSourceId equals s.SignalSourceId
                              where s.SourceIdentityId == identityId && mv.MeasurementId == measurementId && mv.SupersededAt == null
                              select (Guid?)s.SignalSourceId).FirstOrDefaultAsync(ct);
        if (existing is { } e) return e;
        var src = new SignalSource { SignalSourceId = Guid.CreateVersion7(), ProjectId = projectId, SourceIdentityId = identityId, Kind = "DIRECT" };
        db.SignalSources.Add(src);
        db.SourceMappingVersions.Add(new SourceMappingVersion
        {
            MappingVersionId = Guid.CreateVersion7(), SignalSourceId = src.SignalSourceId, MeasurementId = measurementId, EffectiveFrom = MappingFrom,
            RecordedAt = clock.GetUtcNow(), Revision = 1, ChangeReason = "Nguồn nhập tay (F3)", ChangedBy = actor,
        });
        await db.SaveChangesAsync(ct);
        return src.SignalSourceId;
    }

    /// <summary>Các mẫu nhập tay đã có (theo mã mẫu gốc) – để xem trước báo trùng/cần sửa.</summary>
    public async Task<HashSet<string>> ExistingAsync(Guid projectId, IEnumerable<ManualReading> rows, CancellationToken ct)
    {
        var ids = rows.Select(r => ManualParse.SampleId(r.MeasurementId, r.MeasuredAt)).Distinct().ToList();
        var ms = await db.ManualSources.AsNoTracking().SingleOrDefaultAsync(x => x.ProjectId == projectId, ct);
        if (ms is null || ids.Count == 0) return [];
        return [.. await db.IngestSamples.AsNoTracking().Where(s => s.SourceIdentityId == ms.SourceIdentityId && ids.Contains(s.SourceSampleId)).Select(s => s.SourceSampleId).ToListAsync(ct)];
    }

    /// <summary>Ghi các giá trị nhập tay thành MỘT lô tiếp nhận. batchId tất định theo nội dung → gửi lại = ALREADY_ACCEPTED.</summary>
    public async Task<ManualCommitResult> CommitAsync(Guid projectId, IReadOnlyList<ManualReading> rows, string actor, CancellationToken ct,
        IReadOnlyDictionary<(Guid, DateTimeOffset), int>? revisions = null, string timestampQuality = SourceTimestampQualities.ManualRecorded)
    {
        if (rows.Count == 0) return new(Guid.Empty, IngestionResultKind.InvalidContract, 0, 0, ["Không có giá trị nào."]);
        var identity = await SourceAsync(projectId, ct);
        var sources = new Dictionary<Guid, Guid>();
        foreach (var m in rows.Select(r => r.MeasurementId).Distinct()) sources[m] = await SignalSourceAsync(projectId, identity.SourceIdentityId, m, actor, ct);
        var readings = rows.Select(r => new CanonicalReading(
            ManualParse.SampleId(r.MeasurementId, r.MeasuredAt, revisions?.GetValueOrDefault((r.MeasurementId, r.MeasuredAt), 1) ?? 1),
            sources[r.MeasurementId], r.MeasurementId, r.MeasuredAt.ToUniversalTime(), new RawValue(RawValue.KindNumber, r.Value), r.Unit,
            timestampQuality)).ToList();
        var canon = string.Join("\n", readings.Select(x => $"{x.SourceSampleId}|{x.RawValue.Number:R}|{x.SourceUnit}"));
        var batchId = DeterministicGuid($"{projectId:N}\n{canon}");
        // cùng nội dung đã nhập (lô tất định) → trả "đã tiếp nhận" với số mẫu thật; không gửi lại (sentAt khác sẽ làm lệch băm lô → va chạm)
        if (await db.IngestBatchJournals.AsNoTracking().AnyAsync(x => x.BatchId == batchId, ct))
        {
            var ok = await db.IngestSamples.AsNoTracking().CountAsync(x => x.BatchId == batchId && x.Status == ReadingStatuses.Accepted, ct);
            return new(batchId, IngestionResultKind.AlreadyAccepted, ok, readings.Count - ok, []);
        }
        var batch = new CanonicalReadingBatch("1.0.0", batchId, identity.SourceIdentityId, projectId, clock.GetUtcNow(), readings);
        var payload = JsonSerializer.SerializeToElement(batch, Json);
        var res = await ingestion.IngestAsync(identity, payload, ct);
        var problems = new List<string>(res.Violations ?? []);
        int acc = 0, rej = 0;
        foreach (var x in res.Receipt?.Readings ?? [])
        {
            if (x.Status is ReadingStatuses.Accepted or ReadingStatuses.Duplicate) acc++;
            else { rej++; problems.Add($"{x.SourceSampleId}: {x.Status} {x.Code}".Trim()); }
        }
        return new(batchId, res.Kind, acc, rej, problems);
    }

    /// <summary>Sửa một giá trị nhập tay (QĐ-G1-03): mẫu "#rev(N+1)" cùng thời điểm + bản ghi sửa có lý do. Giá trị cũ vẫn còn để truy vết.</summary>
    public async Task<ManualCommitResult> CorrectAsync(Guid projectId, ManualReading row, string reason, string actor, CancellationToken ct)
    {
        var identity = await SourceAsync(projectId, ct);
        var baseId = ManualParse.SampleId(row.MeasurementId, row.MeasuredAt);
        var prior = await db.IngestSamples.AsNoTracking()
            .Where(s => s.SourceIdentityId == identity.SourceIdentityId && (s.SourceSampleId == baseId || s.SourceSampleId.StartsWith(baseId + "#rev")))
            .Select(s => s.SourceSampleId).ToListAsync(ct);
        if (prior.Count == 0) return new(Guid.Empty, IngestionResultKind.InvalidContract, 0, 0, ["Chưa có giá trị nhập tay tại thời điểm này – dùng nhập mới, không phải sửa."]);
        static int Rev(string id) { var i = id.IndexOf("#rev", StringComparison.Ordinal); return i < 0 ? 1 : int.Parse(id[(i + 4)..], System.Globalization.CultureInfo.InvariantCulture); }
        var last = prior.OrderBy(Rev).Last();
        var next = Rev(last) + 1;
        var res = await CommitAsync(projectId, [row], actor, ct, new Dictionary<(Guid, DateTimeOffset), int> { [(row.MeasurementId, row.MeasuredAt)] = next });
        if (res.Accepted == 1)
        {
            db.ManualCorrections.Add(new ManualCorrection
            {
                CorrectionId = Guid.CreateVersion7(), ProjectId = projectId, MeasurementId = row.MeasurementId, MeasuredAt = row.MeasuredAt.ToUniversalTime(),
                OldSourceSampleId = last, NewSourceSampleId = ManualParse.SampleId(row.MeasurementId, row.MeasuredAt, next), Reason = reason.Trim(), CreatedBy = actor, CreatedAt = clock.GetUtcNow(),
            });
            await db.SaveChangesAsync(ct);
        }
        return res;
    }

    private static Guid DeterministicGuid(string s)
    {
        var h = SHA256.HashData(Encoding.UTF8.GetBytes(s));
        h[6] = (byte)((h[6] & 0x0F) | 0x80); // phiên bản 8 (tùy biến), biến thể RFC
        h[8] = (byte)((h[8] & 0x3F) | 0x80);
        return new Guid(h.AsSpan(0, 16), bigEndian: true);
    }
}
