using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Contracts.Edge;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Infrastructure.Edge;

public enum RawUploadResult { Created, Duplicate, HashMismatch, Invalid, TooLarge }

/// <summary>
/// Dịch vụ phía nền tảng cho collector (ICD-R01-03 §8). Mọi truy vấn giới hạn theo danh tính máy → dự án của nó;
/// collector không bao giờ thấy thiết bị/nguồn đo của dự án khác (ICD03-T11).
/// </summary>
public sealed class EdgeService(AitoDbContext db, TimeProvider clock)
{
    public const int MaxArtifactBytes = 8 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<EdgeConfiguration> BuildConfigurationAsync(SourceIdentity identity, CancellationToken ct)
    {
        var now = clock.GetUtcNow();

        // Nguồn tín hiệu của danh tính này + mọi phiên bản ánh xạ chưa bị thay thế.
        var signals = await (from s in db.SignalSources.AsNoTracking()
                             join m in db.SourceMappingVersions.AsNoTracking() on s.SignalSourceId equals m.SignalSourceId
                             join me in db.Measurements.AsNoTracking() on m.MeasurementId equals me.MeasurementId
                             join q in db.QuantityDefinitions.AsNoTracking() on me.QuantityId equals q.QuantityId
                             join c in db.PhysicalChannels.AsNoTracking() on m.ChannelId equals c.ChannelId into cj
                             from c in cj.DefaultIfEmpty()
                             where s.SourceIdentityId == identity.SourceIdentityId && s.ProjectId == identity.ProjectId && m.SupersededAt == null
                             orderby s.SignalSourceId, m.EffectiveFrom
                             select new EdgeSignal(s.SignalSourceId, s.Kind, me.MeasurementId, me.Code, q.Code, q.Dimension, q.CanonicalUnit,
                                 m.ChannelId, c == null ? null : c.DataloggerId, m.Revision, m.EffectiveFrom, m.EffectiveTo))
                            .ToListAsync(ct);

        // Thiết bị: datalogger có kênh nằm trong ánh xạ + datalogger cùng trạm với collector của danh tính này (hiện hành).
        var fromSignals = signals.Where(s => s.DataloggerId is not null).Select(s => s.DataloggerId!.Value).ToHashSet();
        var collectorIds = await db.Collectors.AsNoTracking().Where(c => c.SourceIdentityId == identity.SourceIdentityId)
            .Select(c => c.CollectorId).ToListAsync(ct);
        var stationIds = await db.StationDeviceAssignments.AsNoTracking()
            .Where(a => a.DeviceKind == "COLLECTOR" && collectorIds.Contains(a.DeviceId) && a.SupersededAt == null
                        && a.EffectiveFrom <= now && (a.EffectiveTo == null || a.EffectiveTo > now))
            .Select(a => a.StationId).ToListAsync(ct);
        // Chỉ trạm thuộc đúng dự án của danh tính.
        stationIds = await db.Stations.AsNoTracking().Where(s => stationIds.Contains(s.StationId) && s.ProjectId == identity.ProjectId)
            .Select(s => s.StationId).ToListAsync(ct);
        var fromStations = await db.StationDeviceAssignments.AsNoTracking()
            .Where(a => a.DeviceKind == "DATALOGGER" && stationIds.Contains(a.StationId) && a.SupersededAt == null
                        && a.EffectiveFrom <= now && (a.EffectiveTo == null || a.EffectiveTo > now))
            .Select(a => a.DeviceId).ToListAsync(ct);
        // Datalogger RS485 khai rõ máy thu thập này (connectionConfig.sourceIdentityId – từ "Phát hiện thiết bị" hoặc sửa kết nối),
        // chỉ khi đang gắn vào trạm của đúng dự án.
        var idText = identity.SourceIdentityId.ToString();
        var rs485 = await db.Dataloggers.AsNoTracking().Where(d => d.Transport == Transports.Rs485 && d.ConnectionConfig != null)
            .Select(d => new { d.DataloggerId, d.ConnectionConfig }).ToListAsync(ct);
        static string? Owner(JsonDocument c) => c.RootElement.TryGetProperty("sourceIdentityId", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var claimed = rs485.Where(d => Owner(d.ConnectionConfig!) == idText).Select(d => d.DataloggerId).ToList();
        // Đã giao rõ cho máy thu thập KHÁC → máy này không đọc (tránh hai máy cùng hỏi một thiết bị trên RS485).
        var otherOwner = rs485.Where(d => Owner(d.ConnectionConfig!) is { } o && o != idText).Select(d => d.DataloggerId).ToHashSet();
        if (claimed.Count > 0)
            claimed = await (from a in db.StationDeviceAssignments.AsNoTracking()
                             join st in db.Stations.AsNoTracking() on a.StationId equals st.StationId
                             where a.DeviceKind == "DATALOGGER" && claimed.Contains(a.DeviceId) && st.ProjectId == identity.ProjectId && a.SupersededAt == null
                                   && a.EffectiveFrom <= now && (a.EffectiveTo == null || a.EffectiveTo > now)
                             select a.DeviceId).ToListAsync(ct);
        var deviceIds = fromSignals.Union(fromStations).Where(x => !otherOwner.Contains(x)).Union(claimed).ToList();

        var loggers = await db.Dataloggers.AsNoTracking().Where(d => deviceIds.Contains(d.DataloggerId)).OrderBy(d => d.SerialNumber).ToListAsync(ct);
        var channels = await db.PhysicalChannels.AsNoTracking().Where(c => deviceIds.Contains(c.DataloggerId)).OrderBy(c => c.ChannelCode).ToListAsync(ct);
        var profiles = await db.DeviceProfiles.AsNoTracking().ToDictionaryAsync(p => p.Code, ct);

        var devices = loggers.Select(d =>
        {
            profiles.TryGetValue(d.ProfileCode ?? "", out var p);
            return new EdgeDevice(d.DataloggerId, d.Manufacturer, d.ModelCode, d.SerialNumber, d.Status, d.ProfileCode, p?.ApprovalStatus,
                p?.ClockPolicy, p?.MinCycleSeconds, d.Transport, d.ConnectionConfig?.RootElement.Clone(), d.ClockTimezone,
                channels.Where(c => c.DataloggerId == d.DataloggerId).Select(c => new EdgeChannel(c.ChannelId, c.ChannelCode, c.SignalKind)).ToList());
        }).ToList();

        var revision = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { devices, signals }, Json))));
        return new EdgeConfiguration(identity.SourceIdentityId, identity.ProjectId, revision, now, devices, signals);
    }

    public async Task<(RawUploadResult Result, RawArtifactReceipt? Receipt, string? Error)> StoreRawAsync(SourceIdentity identity, RawArtifactUpload req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Adapter) || req.Adapter.Length > 64 || string.IsNullOrWhiteSpace(req.ParserVersion) || req.ParserVersion.Length > 32
            || string.IsNullOrWhiteSpace(req.ContentType) || req.ContentType.Length > 100 || !RawParseStatuses.All.Contains(req.ParseStatus)
            || (req.DeviceSerial?.Length ?? 0) > 64 || (req.ParseNote?.Length ?? 0) > 500)
            return (RawUploadResult.Invalid, null, "Thiếu/sai adapter, parserVersion, contentType, parseStatus hoặc trường quá dài.");
        byte[] content;
        try { content = Convert.FromBase64String(req.ContentBase64 ?? ""); }
        catch (FormatException) { return (RawUploadResult.Invalid, null, "contentBase64 không hợp lệ."); }
        if (content.Length == 0) return (RawUploadResult.Invalid, null, "Nội dung rỗng.");
        if (content.Length > MaxArtifactBytes) return (RawUploadResult.TooLarge, null, $"Vượt {MaxArtifactBytes} byte.");
        var sha = Convert.ToHexStringLower(SHA256.HashData(content));
        if (!string.Equals(sha, req.Sha256, StringComparison.OrdinalIgnoreCase))
            return (RawUploadResult.HashMismatch, null, "SHA-256 không khớp nội dung.");

        var existing = await db.RawArtifacts.AsNoTracking()
            .Where(a => a.SourceIdentityId == identity.SourceIdentityId && a.Sha256 == sha).Select(a => (Guid?)a.ArtifactId).SingleOrDefaultAsync(ct);
        if (existing is { } id) return (RawUploadResult.Duplicate, new RawArtifactReceipt(id, sha, true), null);

        var a = new RawArtifact
        {
            ArtifactId = Guid.CreateVersion7(), SourceIdentityId = identity.SourceIdentityId, ProjectId = identity.ProjectId, Sha256 = sha,
            SizeBytes = content.Length, ContentType = req.ContentType, Content = content, Adapter = req.Adapter, ParserVersion = req.ParserVersion,
            DeviceSerial = req.DeviceSerial, CapturedAt = req.CapturedAt.ToUniversalTime(), ReceivedAt = clock.GetUtcNow(),
            ParseStatus = req.ParseStatus, ParseNote = req.ParseNote,
        };
        db.RawArtifacts.Add(a);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        {
            // Hai lần gửi đồng thời cùng bản tin – trả bản đã có (idempotent).
            db.ChangeTracker.Clear();
            var again = await db.RawArtifacts.AsNoTracking().Where(x => x.SourceIdentityId == identity.SourceIdentityId && x.Sha256 == sha)
                .Select(x => x.ArtifactId).SingleAsync(ct);
            return (RawUploadResult.Duplicate, new RawArtifactReceipt(again, sha, true), null);
        }
        return (RawUploadResult.Created, new RawArtifactReceipt(a.ArtifactId, sha, false), null);
    }

    public async Task RecordHeartbeatAsync(SourceIdentity identity, HeartbeatRequest req, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var h = await db.CollectorHealth.SingleOrDefaultAsync(x => x.SourceIdentityId == identity.SourceIdentityId, ct);
        var snapshot = JsonDocument.Parse(req.Snapshot.GetRawText());
        if (h is null)
        {
            db.CollectorHealth.Add(new CollectorHealth
            {
                SourceIdentityId = identity.SourceIdentityId, ProjectId = identity.ProjectId, ReportedAt = req.ReportedAt.ToUniversalTime(),
                ReceivedAt = now, CollectorVersion = Trim(req.CollectorVersion, 64), Snapshot = snapshot,
            });
        }
        else
        {
            h.ReportedAt = req.ReportedAt.ToUniversalTime(); h.ReceivedAt = now; h.CollectorVersion = Trim(req.CollectorVersion, 64); h.Snapshot = snapshot;
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task<string?> RecordDiagnosticAsync(SourceIdentity identity, DiagnosticRequest req, CancellationToken ct)
    {
        if (!EdgeDiagnosticCodes.All.Contains(req.Code)) return $"Mã chẩn đoán không hỗ trợ: {req.Code}";
        if (req.Detail is { } d && d.GetRawText().Length > 8000) return "Chi tiết chẩn đoán quá dài (> 8000 ký tự).";
        var now = clock.GetUtcNow();
        db.EdgeDiagnostics.Add(new EdgeDiagnostic
        {
            DiagnosticId = Guid.CreateVersion7(), SourceIdentityId = identity.SourceIdentityId, ProjectId = identity.ProjectId,
            OccurredAt = req.OccurredAt.ToUniversalTime(), ReceivedAt = now, Code = req.Code, DeviceSerial = Trim(req.DeviceSerial, 64),
            Detail = req.Detail is { } det ? JsonDocument.Parse(det.GetRawText()) : null,
        });

        if (req.Code == EdgeDiagnosticCodes.UnregisteredDevice)
        {
            var maker = Trim(req.Manufacturer, 64); var serial = Trim(req.DeviceSerial, 64);
            if (string.IsNullOrWhiteSpace(maker) || string.IsNullOrWhiteSpace(serial))
                return "UNREGISTERED_DEVICE cần manufacturer và deviceSerial.";
            Guid? artifact = req.Detail is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty("artifactId", out var ai) && ai.TryGetGuid(out var g) ? g : null;
            var u = await db.UnregisteredDevices.SingleOrDefaultAsync(x => x.SourceIdentityId == identity.SourceIdentityId && x.Manufacturer == maker && x.SerialNumber == serial, ct);
            if (u is null)
                db.UnregisteredDevices.Add(new UnregisteredDevice
                {
                    Id = Guid.CreateVersion7(), SourceIdentityId = identity.SourceIdentityId, ProjectId = identity.ProjectId, Manufacturer = maker,
                    SerialNumber = serial, FirstSeenAt = now, LastSeenAt = now, SeenCount = 1, LastArtifactId = artifact,
                });
            else { u.LastSeenAt = now; u.SeenCount++; u.LastArtifactId = artifact ?? u.LastArtifactId; }
        }
        await db.SaveChangesAsync(ct);
        return null;
    }

    private static string? Trim(string? s, int max) => s is null ? null : (s.Length > max ? s[..max] : s).Trim();
}
