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

    /// <summary>
    /// Cấu hình cho máy phục vụ NHIỀU dự án (chủ dự án 28/11/2026): gộp thiết bị + nguồn đo của từng danh tính, mỗi mục mang danh tính/múi giờ
    /// dự án của mình. Danh tính đầu tiên = dự án chính (trường cấp trên, cho máy thu thập bản cũ).
    /// </summary>
    public async Task<EdgeConfiguration> BuildConfigurationAsync(IReadOnlyList<SourceIdentity> identities, CancellationToken ct)
    {
        if (identities.Count == 1) return await BuildConfigurationAsync(identities[0], ct);
        var parts = new List<EdgeConfiguration>();
        foreach (var id in identities) parts.Add(await BuildConfigurationAsync(id, ct));
        var codes = await db.Projects.AsNoTracking().Where(p => identities.Select(i => i.ProjectId).Contains(p.ProjectId)).ToDictionaryAsync(p => p.ProjectId, p => p.Code, ct);
        var devices = new List<EdgeDevice>(); var seen = new HashSet<Guid>();
        foreach (var part in parts) foreach (var d in part.Devices) if (seen.Add(d.DataloggerId)) devices.Add(d);
        var signals = parts.SelectMany(x => x.Signals).ToList();
        var projects = parts.Select(x => new EdgeProject(x.SourceIdentityId, x.ProjectId, codes.GetValueOrDefault(x.ProjectId), x.Timezone)).ToList();
        var revision = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { devices, signals, projects }, Json))));
        var main = parts[0];
        return new EdgeConfiguration(main.SourceIdentityId, main.ProjectId, revision, clock.GetUtcNow(), devices, signals, main.Timezone, projects);
    }

    public async Task<EdgeConfiguration> BuildConfigurationAsync(SourceIdentity identity, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var tz = await db.Projects.AsNoTracking().Where(p => p.ProjectId == identity.ProjectId).Select(p => p.Timezone).SingleOrDefaultAsync(ct);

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
                                 m.ChannelId, c == null ? null : c.DataloggerId, m.Revision, m.EffectiveFrom, m.EffectiveTo, s.SourceIdentityId))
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
        // Datalogger khai rõ máy thu thập này (connectionConfig.sourceIdentityId) – RS-485, Z-8AI qua Ethernet (Modbus TCP) và thiết bị tự gửi TCP (B2 26/11/2026),
        // chỉ khi đang gắn vào trạm của đúng dự án.
        var idText = identity.SourceIdentityId.ToString();
        var rs485 = await db.Dataloggers.AsNoTracking().Where(d => (d.Transport == Transports.Rs485 || d.Transport == Transports.TcpPush || d.Transport == Transports.ModbusTcp) && d.ConnectionConfig != null)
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
                channels.Where(c => c.DataloggerId == d.DataloggerId).Select(c => new EdgeChannel(c.ChannelId, c.ChannelCode, c.SignalKind)).ToList(),
                identity.SourceIdentityId, tz);
        }).ToList();

        var revision = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { devices, signals }, Json))));
        return new EdgeConfiguration(identity.SourceIdentityId, identity.ProjectId, revision, now, devices, signals, tz);
    }

    /// <summary>
    /// Máy gọi API collector: Identities = các dự án máy phục vụ (danh tính đang hoạt động, dự án chính trước); rỗng = máy chưa gán
    /// (chỉ báo sức khỏe/thiết bị dò thấy).
    /// </summary>
    public sealed record EdgeCaller(IReadOnlyList<SourceIdentity> Identities, EdgeMachine Machine)
    {
        public SourceIdentity? Identity => Identities.Count > 0 ? Identities[0] : null;
        /// <summary>Danh tính theo mã máy thu thập gửi kèm (phải thuộc máy này); trống/không khớp → dự án chính.</summary>
        public SourceIdentity? Pick(Guid? wanted) => wanted is { } w ? Identities.FirstOrDefault(i => i.SourceIdentityId == w) ?? Identity : Identity;
    }

    /// <summary>Danh tính đang hoạt động liên kết với máy, theo thứ tự gán (đầu tiên = dự án chính).</summary>
    public async Task<List<SourceIdentity>> IdentitiesOfAsync(Guid machineId, CancellationToken ct) =>
        await (from l in db.EdgeMachineIdentities.AsNoTracking()
               join s in db.SourceIdentities.AsNoTracking() on l.SourceIdentityId equals s.SourceIdentityId
               where l.MachineId == machineId && s.Status == "active" && s.RevokedAt == null
               orderby l.LinkedAt, l.SourceIdentityId
               select s).ToListAsync(ct);

    /// <summary>Số máy CHƯA GÁN tối đa được tự đăng ký (chống rác khi không còn mã kết nối).</summary>
    public const int MaxUnboundMachines = 500;

    /// <summary>
    /// QĐ 25/11 (bỏ "mã kết nối"): collector gửi khóa máy tự sinh (Bearer) + tên máy (X-Aito-Machine). Khóa đã gắn danh tính dự án →
    /// trả danh tính; khóa lạ → tự đăng ký máy ở trạng thái CHƯA GÁN (không gửi được số liệu cho tới khi AITOGY bấm Gán trên website).
    /// Khóa sai định dạng → null (401).
    /// </summary>
    public async Task<EdgeCaller?> ResolveAsync(string? key, string? hostname, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length is < 32 or > 200 || key.Any(ch => !(char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_'))) return null;
        var hash = Ingestion.IngestionService.HashToken(key);
        var now = clock.GetUtcNow();
        // danh tính mang đúng khóa máy (cách gán trước 28/11/2026) – có thì bảo đảm đã liên kết
        var identity = await db.SourceIdentities.AsNoTracking().SingleOrDefaultAsync(s => s.SecretHash == hash && s.Status == "active" && s.RevokedAt == null, ct);
        var m = await db.EdgeMachines.SingleOrDefaultAsync(x => x.SecretHash == hash, ct);
        var name = CleanHostname(hostname);
        if (m is null)
        {
            if (identity is null && await db.EdgeMachines.CountAsync(x => x.SourceIdentityId == null, ct) >= MaxUnboundMachines) return null;
            m = new EdgeMachine { MachineId = Guid.CreateVersion7(), SecretHash = hash, Hostname = name ?? "Máy thu thập", FirstSeenAt = now, LastSeenAt = now,
                SourceIdentityId = identity?.SourceIdentityId };
            db.EdgeMachines.Add(m);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
            {
                db.ChangeTracker.Clear(); // hai yêu cầu đầu tiên đến cùng lúc
                m = await db.EdgeMachines.SingleAsync(x => x.SecretHash == hash, ct);
            }
        }
        if (identity is not null && !await db.EdgeMachineIdentities.AnyAsync(l => l.SourceIdentityId == identity.SourceIdentityId, ct))
        {
            db.EdgeMachineIdentities.Add(new EdgeMachineIdentity { MachineId = m.MachineId, SourceIdentityId = identity.SourceIdentityId, LinkedAt = m.FirstSeenAt });
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { db.ChangeTracker.Clear(); m = await db.EdgeMachines.SingleAsync(x => x.MachineId == m.MachineId, ct); }
        }
        var ids = await IdentitiesOfAsync(m.MachineId, ct);
        var primary = ids.Count > 0 ? ids[0].SourceIdentityId : (Guid?)null;
        if (m.SourceIdentityId != primary || (name is not null && m.Hostname != name) || now - m.LastSeenAt > TimeSpan.FromMinutes(1))
        {
            m.SourceIdentityId = primary; // mọi danh tính bị thu hồi → máy về "chưa gán"
            if (name is not null) m.Hostname = name;
            m.LastSeenAt = now;
            await db.SaveChangesAsync(ct);
        }
        return new EdgeCaller(ids, m);
    }

    /// <summary>Ảnh chụp heartbeat của máy (cả khi chưa gán) – nguồn cho "Phát hiện thiết bị".</summary>
    public async Task RecordMachineSnapshotAsync(EdgeMachine m, HeartbeatRequest req, CancellationToken ct)
    {
        var tracked = await db.EdgeMachines.SingleAsync(x => x.MachineId == m.MachineId, ct);
        tracked.Snapshot = JsonDocument.Parse(req.Snapshot.GetRawText());
        tracked.CollectorVersion = req.CollectorVersion is { Length: > 64 } v ? v[..64] : req.CollectorVersion;
        tracked.LastSeenAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Cấu hình rỗng cho máy chưa gán: collector vẫn chạy, tự dò và báo thiết bị, không đọc thiết bị nào.</summary>
    public EdgeConfiguration Unbound() => new(Guid.Empty, Guid.Empty, "chua-gan", clock.GetUtcNow(), [], []);

    private static string? CleanHostname(string? h)
    {
        if (string.IsNullOrWhiteSpace(h)) return null;
        var t = new string(h.Trim().Where(ch => !char.IsControl(ch)).Take(64).ToArray());
        return t.Length == 0 ? null : t;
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
