using System.IO.Compression;
using System.Text;
using System.Text.Json;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AitoGSM.Infrastructure.Setup;

public sealed record TrashView(Guid TrashId, Guid? ProjectId, string Kind, Guid ObjectId, string Label, DateTimeOffset DeletedAt, string DeletedBy,
    DateTimeOffset PurgeAfter, int Children);

/// <summary>
/// Thùng rác (QĐ chủ dự án 24/11/2026 – 1a/2a): Xóa = ẩn khỏi mọi màn hình, khôi phục trong 30 ngày; Xóa vĩnh viễn = chỉ AITOGY, TỰ SAO LƯU
/// (tệp nén gồm mọi dòng PostgreSQL + số liệu ClickHouse) rồi xóa hẳn cả số liệu đo. Không sao lưu được → không xóa.
/// Quá 30 ngày trong Thùng rác → tự xóa vĩnh viễn (vẫn sao lưu trước).
/// </summary>
public sealed class TrashService(AitoDbContext db, SensorSetupService setup, ClickHouseClient ch, Access.AccessService access, IConfiguration cfg, TimeProvider clock,
    ILogger<TrashService> log)
{
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);
    public string BackupDir => cfg["Trash:BackupDir"] ?? "/var/lib/aitomonitoring/sao-luu-xoa";

    // ======================================================================= Xóa (vào Thùng rác)
    public async Task<TrashItem> TrashAsync(string kind, Guid id, Guid actorId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var actor = actorId.ToString();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var item = await TrashOneAsync(kind, id, null, actorId, now, ct);
        access.Audit(actor, "trash.delete", kind.ToLowerInvariant(), id, item.ProjectId, new { item.Label }, "trash");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return item;
    }

    private async Task<TrashItem> TrashOneAsync(string kind, Guid id, Guid? parent, Guid actorId, DateTimeOffset now, CancellationToken ct)
    {
        var actor = actorId.ToString();
        TrashItem New(Guid? project, string label, object? snap = null) => new()
        {
            TrashId = Guid.CreateVersion7(), Kind = kind, ObjectId = id, ProjectId = project, Label = label, ParentTrashId = parent, DeletedAt = now, DeletedBy = actor,
            Snapshot = snap is null ? null : JsonSerializer.SerializeToDocument(snap),
        };
        TrashItem item;
        switch (kind)
        {
            case TrashKinds.Sensor:
            {
                var p = await db.MonitoringPoints.SingleOrDefaultAsync(x => x.PointId == id, ct) ?? throw Missing();
                var snap = await setup.TrashSensorAsync(p.ProjectId, id, now, actor, ct);
                item = New(p.ProjectId, p.Code, snap);
                break;
            }
            case TrashKinds.Datalogger:
            {
                var d = await db.Dataloggers.SingleOrDefaultAsync(x => x.DataloggerId == id, ct) ?? throw Missing();
                var project = await (from a in db.StationDeviceAssignments join s in db.Stations on a.StationId equals s.StationId
                                     where a.DeviceId == id && a.SupersededAt == null && (a.EffectiveTo == null || a.EffectiveTo > now)
                                     select (Guid?)s.ProjectId).FirstOrDefaultAsync(ct);
                item = New(project, $"{d.ModelCode} · {d.SerialNumber}");
                db.TrashItems.Add(item);
                await db.SaveChangesAsync(ct);
                foreach (var pid in await setup.PointsOnLoggerAsync(id, now, ct))
                {
                    var child = await TrashChild(TrashKinds.Sensor, pid, item.TrashId);
                    db.TrashItems.Add(child);
                }
                // số đọc thô chưa thuộc cảm biến nào trên các kênh: đóng nối kênh, ẩn chuỗi (khôi phục mở lại)
                var chans = await db.PhysicalChannels.Where(c => c.DataloggerId == id).Select(c => c.ChannelId).ToListAsync(ct);
                var legacy = await db.SourceMappingVersions.Where(m => m.ChannelId != null && chans.Contains(m.ChannelId.Value) && m.SensorId == null
                    && m.SupersededAt == null && m.EffectiveFrom <= now && (m.EffectiveTo == null || m.EffectiveTo > now)).ToListAsync(ct);
                foreach (var m in legacy) m.EffectiveTo = now;
                var mids = legacy.Select(m => m.MeasurementId).Distinct().ToList();
                foreach (var m in await db.Measurements.Where(x => mids.Contains(x.MeasurementId) && x.PointId == null).ToListAsync(ct)) m.DeletedAt = now;
                d.DeletedAt = now;
                item.Snapshot = JsonSerializer.SerializeToDocument(new { legacyMaps = legacy.Select(m => m.MappingVersionId).ToList(), hidden = mids });
                return item;
            }
            case TrashKinds.Channel:
            {
                // Xóa "kênh" = dọn số đọc thô trên kênh (chưa thuộc cảm biến nào); kênh vẫn là một ô của datalogger, thành Trống.
                var chn = await db.PhysicalChannels.SingleOrDefaultAsync(x => x.ChannelId == id, ct) ?? throw Missing();
                var d = await db.Dataloggers.SingleAsync(x => x.DataloggerId == chn.DataloggerId, ct);
                var project = await (from a in db.StationDeviceAssignments join st in db.Stations on a.StationId equals st.StationId
                                     where a.DeviceId == d.DataloggerId && a.SupersededAt == null && (a.EffectiveTo == null || a.EffectiveTo > now)
                                     select (Guid?)st.ProjectId).FirstOrDefaultAsync(ct);
                var maps = await db.SourceMappingVersions.Where(m => m.ChannelId == id && m.SupersededAt == null && m.EffectiveFrom <= now
                    && (m.EffectiveTo == null || m.EffectiveTo > now)).ToListAsync(ct);
                var sids = maps.Where(m => m.SensorId != null).Select(m => m.SensorId!.Value).Distinct().ToList();
                // chỉ chặn khi kênh đang mang cảm biến khai theo thư viện (có dòng riêng để Xóa); cảm biến khai cũ thì dọn cùng kênh
                if (sids.Count > 0 && await (from i in db.InstallationVersions join ps in db.PhysicalSensors on i.SensorId equals ps.SensorId
                                             where sids.Contains(i.SensorId) && ps.SensorTypeCode != null && (i.EffectiveTo == null || i.EffectiveTo > now)
                                             select i).AnyAsync(ct))
                    throw new SetupValidationException(["Kênh đang có cảm biến – xóa cảm biến đó (chọn dòng cảm biến rồi Xóa)."]);
                if (maps.Count == 0) throw new SetupValidationException(["Kênh đang trống – không có gì để xóa."]);
                foreach (var m in maps) m.EffectiveTo = now;
                var mids = maps.Select(m => m.MeasurementId).Distinct().ToList();
                var hidden = new List<Guid>();
                foreach (var m in await db.Measurements.Where(x => mids.Contains(x.MeasurementId) && x.PointId == null).ToListAsync(ct)) { m.DeletedAt = now; hidden.Add(m.MeasurementId); }
                item = New(project, $"{d.ModelCode} {d.SerialNumber} · kênh {chn.ChannelCode}",
                    new { legacyMaps = maps.Select(m => m.MappingVersionId).ToList(), hidden });
                break;
            }
            case TrashKinds.Gateway:
            {
                var gw = await db.Gateways.SingleOrDefaultAsync(x => x.GatewayId == id, ct) ?? throw Missing();
                gw.DeletedAt = now; // mã kết nối của gateway không còn dùng được khi gateway bị xóa (xác thực tìm gateway đang hoạt động)
                item = New(gw.ProjectId, $"Gateway {gw.Code}");
                break;
            }
            case TrashKinds.Project:
            {
                var p = await db.Projects.SingleOrDefaultAsync(x => x.ProjectId == id, ct) ?? throw Missing();
                p.DeletedAt = now;
                item = New(id, $"{p.Code} – {p.Name}");
                break;
            }
            case TrashKinds.Customer:
            {
                var c = await db.Customers.SingleOrDefaultAsync(x => x.CustomerId == id, ct) ?? throw Missing();
                item = New(null, $"{c.Code} – {c.Name}");
                db.TrashItems.Add(item);
                await db.SaveChangesAsync(ct);
                foreach (var pid in await db.Projects.Where(x => x.CustomerId == id).Select(x => x.ProjectId).ToListAsync(ct))
                    db.TrashItems.Add(await TrashChild(TrashKinds.Project, pid, item.TrashId));
                foreach (var aid in await db.Accounts.Where(x => x.CustomerId == id).Select(x => x.AccountId).ToListAsync(ct))
                    db.TrashItems.Add(await TrashChild(TrashKinds.Account, aid, item.TrashId));
                c.DeletedAt = now;
                return item;
            }
            case TrashKinds.Account:
            {
                var a = await db.Accounts.SingleOrDefaultAsync(x => x.AccountId == id, ct) ?? throw Missing();
                if (id == actorId) throw new SetupValidationException(["Không tự xóa tài khoản đang đăng nhập."]);
                if (a.Role == "AITOGY_ADMIN" && await db.Accounts.CountAsync(x => x.Role == "AITOGY_ADMIN" && x.Status == "active", ct) <= 1)
                    throw new SetupValidationException(["Không xóa quản trị AITOGY cuối cùng."]);
                a.DeletedAt = now; a.SecurityStamp++; // vô hiệu phiên đăng nhập đang mở
                item = New(null, $"{a.DisplayName} ({a.Email})");
                break;
            }
            case TrashKinds.WorkOrder:
            {
                var w = await db.WorkOrders.SingleOrDefaultAsync(x => x.WorkOrderId == id, ct) ?? throw Missing();
                w.DeletedAt = now; item = New(w.ProjectId, $"{w.Code} · {w.TargetLabel}");
                break;
            }
            case TrashKinds.Plan:
            {
                var p = await db.MaintenancePlans.SingleOrDefaultAsync(x => x.PlanId == id, ct) ?? throw Missing();
                item = New(p.ProjectId, $"{p.Category} · {p.TargetLabel}");
                db.TrashItems.Add(item);
                await db.SaveChangesAsync(ct);
                foreach (var wid in await db.WorkOrders.Where(x => x.PlanId == id).Select(x => x.WorkOrderId).ToListAsync(ct))
                    db.TrashItems.Add(await TrashChild(TrashKinds.WorkOrder, wid, item.TrashId));
                p.DeletedAt = now;
                return item;
            }
            case TrashKinds.AnalysisRun:
            {
                var r = await db.AnalysisRuns.SingleOrDefaultAsync(x => x.RunId == id, ct) ?? throw Missing();
                r.DeletedAt = now; item = New(r.ProjectId, $"Phiên phân tích {r.RunId.ToString()[..8]}");
                break;
            }
            case TrashKinds.Drawing:
            {
                // DH-3: bản vẽ xóa mềm – vị trí cảm biến, vẽ thêm giữ nguyên để khôi phục đầy đủ; tệp gốc vẫn ở kho tệp gốc
                var d = await db.Drawings.SingleOrDefaultAsync(x => x.DrawingId == id, ct) ?? throw Missing();
                d.DeletedAt = now; item = New(d.ProjectId, d.Code ?? d.Name);
                break;
            }
            default: throw new SetupValidationException(["Loại đối tượng không xóa được."]);
        }
        db.TrashItems.Add(item);
        return item;

        Task<TrashItem> TrashChild(string k, Guid cid, Guid parentId) => TrashOneAsync(k, cid, parentId, actorId, now, ct);
    }

    // ======================================================================= Khôi phục
    public async Task<IReadOnlyList<string>> RestoreAsync(Guid trashId, Guid actorId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var actor = actorId.ToString();
        var item = await db.TrashItems.SingleOrDefaultAsync(x => x.TrashId == trashId && x.RestoredAt == null && x.PurgedAt == null, ct) ?? throw Missing();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var warnings = new List<string>();
        await RestoreOneAsync(item, actor, now, warnings, ct);
        access.Audit(actor, "trash.restore", item.Kind.ToLowerInvariant(), item.ObjectId, item.ProjectId, new { item.Label, warnings }, "trash");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return warnings;
    }

    private async Task RestoreOneAsync(TrashItem item, string actor, DateTimeOffset now, List<string> warnings, CancellationToken ct)
    {
        var id = item.ObjectId;
        switch (item.Kind)
        {
            case TrashKinds.Sensor:
            {
                var snap = item.Snapshot!.Deserialize<SensorSetupService.SensorTrashSnapshot>()!;
                var p = await db.MonitoringPoints.IgnoreQueryFilters().SingleAsync(x => x.PointId == id, ct);
                if (await setup.RestoreSensorAsync(p.ProjectId, id, snap, now, actor, ct) is { } w) warnings.Add($"{item.Label}: {w}");
                break;
            }
            case TrashKinds.Datalogger or TrashKinds.Channel:
            {
                if (item.Kind == TrashKinds.Datalogger)
                {
                    var d = await db.Dataloggers.IgnoreQueryFilters().SingleAsync(x => x.DataloggerId == id, ct);
                    if (await db.Dataloggers.AnyAsync(x => x.Manufacturer == d.Manufacturer && x.ModelCode == d.ModelCode && x.SerialNumber == d.SerialNumber, ct))
                        throw new SetupValidationException([$"Đã có datalogger {d.ModelCode} serial {d.SerialNumber} khác – không khôi phục được."]);
                    d.DeletedAt = null;
                }
                var snap = item.Snapshot!.RootElement;
                var hidden = snap.GetProperty("hidden").Deserialize<List<Guid>>()!;
                foreach (var m in await db.Measurements.IgnoreQueryFilters().Where(x => hidden.Contains(x.MeasurementId)).ToListAsync(ct)) m.DeletedAt = null;
                await db.SaveChangesAsync(ct);
                var mapIds = snap.GetProperty("legacyMaps").Deserialize<List<Guid>>()!;
                foreach (var m in await db.SourceMappingVersions.AsNoTracking().Where(x => mapIds.Contains(x.MappingVersionId)).ToListAsync(ct))
                {
                    if (await db.SourceMappingVersions.AnyAsync(x => (x.ChannelId == m.ChannelId || x.SignalSourceId == m.SignalSourceId) && x.SupersededAt == null
                            && x.EffectiveFrom <= now && (x.EffectiveTo == null || x.EffectiveTo > now), ct)) continue; // kênh đã dùng cho việc khác
                    db.SourceMappingVersions.Add(new SourceMappingVersion
                    {
                        MappingVersionId = Guid.CreateVersion7(), SignalSourceId = m.SignalSourceId, MeasurementId = m.MeasurementId, ChannelId = m.ChannelId,
                        EffectiveFrom = now, RecordedAt = now, ChangeReason = "Khôi phục datalogger từ Thùng rác", ChangedBy = actor,
                        Revision = await db.SourceMappingVersions.Where(x => x.SignalSourceId == m.SignalSourceId).MaxAsync(x => x.Revision, ct) + 1,
                    });
                }
                await db.SaveChangesAsync(ct);
                break;
            }
            case TrashKinds.Project:
            {
                var p = await db.Projects.IgnoreQueryFilters().SingleAsync(x => x.ProjectId == id, ct);
                if (await db.Projects.AnyAsync(x => x.CustomerId == p.CustomerId && x.Code == p.Code, ct))
                    throw new SetupValidationException([$"Đã có dự án mã {p.Code} khác – đổi mã dự án đó trước khi khôi phục."]);
                p.DeletedAt = null;
                break;
            }
            case TrashKinds.Customer:
            {
                var c = await db.Customers.IgnoreQueryFilters().SingleAsync(x => x.CustomerId == id, ct);
                if (await db.Customers.AnyAsync(x => x.Code == c.Code, ct)) throw new SetupValidationException([$"Đã có khách hàng mã {c.Code} khác."]);
                c.DeletedAt = null;
                await db.SaveChangesAsync(ct);
                break;
            }
            case TrashKinds.Account:
            {
                var a = await db.Accounts.IgnoreQueryFilters().SingleAsync(x => x.AccountId == id, ct);
                if (await db.Accounts.AnyAsync(x => x.Email == a.Email, ct)) throw new SetupValidationException([$"Đã có tài khoản {a.Email} khác."]);
                a.DeletedAt = null;
                break;
            }
            case TrashKinds.WorkOrder: (await db.WorkOrders.IgnoreQueryFilters().SingleAsync(x => x.WorkOrderId == id, ct)).DeletedAt = null; break;
            case TrashKinds.Gateway:
            {
                var gw = await db.Gateways.IgnoreQueryFilters().SingleAsync(x => x.GatewayId == id, ct);
                if (await db.Gateways.AnyAsync(x => x.ProjectId == gw.ProjectId && x.Code == gw.Code, ct)) throw new SetupValidationException([$"Đã có gateway {gw.Code} khác."]);
                gw.DeletedAt = null;
                break;
            }
            case TrashKinds.Plan: (await db.MaintenancePlans.IgnoreQueryFilters().SingleAsync(x => x.PlanId == id, ct)).DeletedAt = null; break;
            case TrashKinds.AnalysisRun: (await db.AnalysisRuns.IgnoreQueryFilters().SingleAsync(x => x.RunId == id, ct)).DeletedAt = null; break;
            case TrashKinds.Drawing: (await db.Drawings.IgnoreQueryFilters().SingleAsync(x => x.DrawingId == id, ct)).DeletedAt = null; break;
        }
        item.RestoredAt = now; item.RestoredBy = actor;
        await db.SaveChangesAsync(ct);
        foreach (var child in await db.TrashItems.Where(x => x.ParentTrashId == item.TrashId && x.RestoredAt == null && x.PurgedAt == null).ToListAsync(ct))
            await RestoreOneAsync(child, actor, now, warnings, ct);
    }

    // ======================================================================= Xóa vĩnh viễn (tự sao lưu trước)
    public async Task<string> PurgeAsync(Guid trashId, string actor, CancellationToken ct)
    {
        var item = await db.TrashItems.SingleOrDefaultAsync(x => x.TrashId == trashId && x.RestoredAt == null && x.PurgedAt == null, ct) ?? throw Missing();
        if (item.ParentTrashId is not null) throw new SetupValidationException(["Mục này bị xóa kèm đối tượng khác – xóa vĩnh viễn đối tượng đó."]);
        Directory.CreateDirectory(BackupDir);
        var probe = Path.Combine(BackupDir, $".thu-ghi-{Guid.NewGuid():N}");
        try { await File.WriteAllTextAsync(probe, "ok", ct); File.Delete(probe); }
        catch (Exception ex) { throw new SetupValidationException([$"Không ghi được thư mục sao lưu ({ex.Message}) – chưa xóa gì."]); }

        // mục con trước (vd. cảm biến của datalogger), rồi chính nó
        var order = new List<TrashItem>();
        async Task Collect(TrashItem t)
        {
            foreach (var c in await db.TrashItems.Where(x => x.ParentTrashId == t.TrashId && x.RestoredAt == null && x.PurgedAt == null).ToListAsync(ct)) await Collect(c);
            order.Add(t);
        }
        await Collect(item);

        var now = clock.GetUtcNow();
        var file = Path.Combine(BackupDir, $"{now:yyyyMMdd-HHmmss}-{item.Kind.ToLowerInvariant()}-{Safe(item.Label)}-{item.TrashId.ToString()[..8]}.json.gz");
        var pgParts = new List<string>();
        var meas = new HashSet<Guid>(); var projects = new HashSet<Guid>();
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            var conn = db.Database.GetDbConnection();
            foreach (var t in order.Where(t => t.Kind != TrashKinds.Account || order.All(o => o.Kind != TrashKinds.Customer)))
            {
                if (t.Kind == TrashKinds.Project && order.Any(o => o.Kind == TrashKinds.Customer)) continue; // hàm xóa khách hàng đã gồm dự án, tài khoản
                if (t.Kind == TrashKinds.Gateway)
                {
                    // Gateway: xóa cấu hình + sổ số thứ tự, thu hồi mã kết nối. Số liệu đo của Z-8AI thuộc datalogger/cảm biến – xóa ở đó.
                    var gw = await db.Gateways.IgnoreQueryFilters().SingleAsync(x => x.GatewayId == t.ObjectId, ct);
                    var seqs = await db.GatewaySequences.Where(x => x.GatewayId == gw.GatewayId).ToListAsync(ct);
                    pgParts.Add(JsonSerializer.Serialize(new { kind = "GATEWAY", tables = new { gateway = new[] { new { gw.GatewayId, gw.ProjectId, gw.Code, gw.Name, gw.Model,
                        gw.StationCode, gw.SourceIdentityId, config = gw.Config.RootElement, gw.ConfigVersion } }, gateway_sequence = seqs.Select(x => new { x.BootId, x.LastSequence }) },
                        measurements = Array.Empty<Guid>(), projects = Array.Empty<Guid>() }));
                    db.GatewaySequences.RemoveRange(seqs);
                    db.Gateways.Remove(gw);
                    var ident = await db.SourceIdentities.SingleAsync(x => x.SourceIdentityId == gw.SourceIdentityId, ct);
                    ident.Status = "revoked"; ident.RevokedAt = now;
                    await db.SaveChangesAsync(ct);
                    continue;
                }
                if (t.Kind == TrashKinds.Drawing)
                {
                    // DH-3: bản vẽ không có số liệu đo – sao lưu thông tin + vị trí cảm biến + vẽ thêm rồi xóa (tệp gốc vẫn ở kho tệp gốc theo SHA-256)
                    var dw = await db.Drawings.IgnoreQueryFilters().SingleAsync(x => x.DrawingId == t.ObjectId, ct);
                    var pl = await db.DrawingPlacements.Where(x => x.DrawingId == dw.DrawingId).ToListAsync(ct);
                    pgParts.Add(JsonSerializer.Serialize(new { kind = "DRAWING", tables = new { drawing = new[] { new { dw.DrawingId, dw.ProjectId, dw.Name, dw.Kind, dw.Group, dw.Code,
                        dw.FileName, dw.Sha256, dw.CrsId, dw.LineId, dw.ChainageM, dw.Block, dw.Georef, dw.Markup } }, drawing_placement = pl.Select(x => new { x.PointId, x.X, x.Y }) },
                        measurements = Array.Empty<Guid>(), projects = Array.Empty<Guid>() }));
                    db.DrawingPlacements.RemoveRange(pl);
                    db.Drawings.Remove(dw);
                    await db.SaveChangesAsync(ct);
                    continue;
                }
                await using var cmd = conn.CreateCommand();
                cmd.Transaction = tx.GetDbTransaction();
                cmd.CommandText = "SELECT ops.xoa_vinh_vien(@k, @id)::text";
                cmd.CommandTimeout = db.Database.GetCommandTimeout() ?? 30; // lệnh quản trị xoa-du-an đặt dài hơn cho dự án lớn
                var k = cmd.CreateParameter(); k.ParameterName = "k"; k.Value = t.Kind; cmd.Parameters.Add(k);
                var i = cmd.CreateParameter(); i.ParameterName = "id"; i.Value = t.ObjectId; cmd.Parameters.Add(i);
                var json = (string)(await cmd.ExecuteScalarAsync(ct))!;
                pgParts.Add(json);
                using var doc = JsonDocument.Parse(json);
                foreach (var m in doc.RootElement.GetProperty("measurements").EnumerateArray()) meas.Add(m.GetGuid());
                foreach (var p in doc.RootElement.GetProperty("projects").EnumerateArray()) projects.Add(p.GetGuid());
            }
            // số liệu ClickHouse vào cùng tệp sao lưu
            var where = ChWhere(meas, projects);
            var raw = where is null ? "" : await ch.QueryAsync($"SELECT * FROM {ch.Database}.raw_reading WHERE {where} FORMAT JSONEachRow", new Dictionary<string, string>(), ct);
            var eng = where is null ? "" : await ch.QueryAsync($"SELECT * FROM {ch.Database}.engineering_result WHERE {where} FORMAT JSONEachRow", new Dictionary<string, string>(), ct);
            await WriteBackupAsync(file, item, actor, now, pgParts, raw, eng, ct);
            foreach (var t in order) { t.PurgedAt = now; t.PurgedBy = actor; t.BackupFile = Path.GetFileName(file); }
            // dự án đã xóa hẳn → các mục khác của dự án đó trong Thùng rác cũng không còn đối tượng
            foreach (var t in await db.TrashItems.Where(x => x.ProjectId != null && projects.Contains(x.ProjectId.Value) && x.PurgedAt == null && x.RestoredAt == null).ToListAsync(ct))
            { t.PurgedAt = now; t.PurgedBy = actor; t.BackupFile = Path.GetFileName(file); }
            access.Audit(actor, "trash.purge", item.Kind.ToLowerInvariant(), item.ObjectId, item.ProjectId,
                new { item.Label, backup = Path.GetFileName(file), measurements = meas.Count, projects = projects.Count }, "trash");
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        // C1 (R04, S1 – 16/12/2026): KHÔNG xóa số liệu đo gốc. raw_reading và engineering_result trong ClickHouse được GIỮ NGUYÊN
        // (chỉ cấu hình/siêu dữ liệu bị xóa, có sao lưu). Xóa vĩnh viễn số liệu gốc chỉ làm theo quy trình 2 người duyệt (Đợt 1, chưa có).
        if (meas.Count > 0 || projects.Count > 0)
            log.LogInformation("Xóa vĩnh viễn {Item}: giữ nguyên số liệu đo gốc của {M} phép đo / {P} dự án trong ClickHouse (C1)", item.TrashId, meas.Count, projects.Count);
        return Path.GetFileName(file);
    }

    /// <summary>
    /// Tự xóa vĩnh viễn mục quá 30 ngày trong Thùng rác – TẮT từ 16/12/2026 (C1, R04): không có xóa vĩnh viễn nào mà không có người bấm.
    /// Mục quá hạn vẫn nằm trong Thùng rác (khôi phục được) cho tới khi quản trị chủ động xóa.
    /// </summary>
    public static bool AutoPurgeEnabled { get; } = false;

    public async Task<int> PurgeExpiredAsync(CancellationToken ct)
    {
        if (!AutoPurgeEnabled) return 0;
        var limit = clock.GetUtcNow() - Retention;
        var ids = await db.TrashItems.Where(x => x.ParentTrashId == null && x.RestoredAt == null && x.PurgedAt == null && x.DeletedAt < limit)
            .OrderBy(x => x.DeletedAt).Select(x => x.TrashId).Take(20).ToListAsync(ct);
        var n = 0;
        foreach (var id in ids)
            try { await PurgeAsync(id, "he-thong:tu-don-30-ngay", ct); n++; db.ChangeTracker.Clear(); }
            catch (Exception ex) { log.LogWarning(ex, "Tự xóa vĩnh viễn {Item} chưa được", id); db.ChangeTracker.Clear(); }
        return n;
    }

    public async Task<IReadOnlyList<TrashView>> ListAsync(Guid? projectId, CancellationToken ct)
    {
        var q = db.TrashItems.AsNoTracking().Where(x => x.ParentTrashId == null && x.RestoredAt == null && x.PurgedAt == null);
        if (projectId is { } p) q = q.Where(x => x.ProjectId == p || x.ProjectId == null);
        var items = await q.OrderByDescending(x => x.DeletedAt).Take(500).ToListAsync(ct);
        var ids = items.Select(i => i.TrashId).ToList();
        var kids = await db.TrashItems.AsNoTracking().Where(x => x.ParentTrashId != null && ids.Contains(x.ParentTrashId.Value)).GroupBy(x => x.ParentTrashId)
            .Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key!.Value, x => x.N, ct);
        return items.Select(i => new TrashView(i.TrashId, i.ProjectId, i.Kind, i.ObjectId, i.Label, i.DeletedAt, i.DeletedBy, i.DeletedAt + Retention,
            kids.GetValueOrDefault(i.TrashId))).ToList();
    }

    // ======================================================================= tiện ích
    private static string? ChWhere(IReadOnlyCollection<Guid> meas, IReadOnlyCollection<Guid> projects)
    {
        static string L(IEnumerable<Guid> ids) => string.Join(",", ids.Select(g => $"toUUID('{g:D}')")); // Guid đã kiểu hóa – không chèn được chuỗi lạ
        var parts = new List<string>();
        if (meas.Count > 0) parts.Add($"measurement_id IN ({L(meas)})");
        if (projects.Count > 0) parts.Add($"project_id IN ({L(projects)})");
        return parts.Count == 0 ? null : string.Join(" OR ", parts);
    }

    private static async Task WriteBackupAsync(string file, TrashItem item, string actor, DateTimeOffset now, List<string> pg, string raw, string eng, CancellationToken ct)
    {
        var tmp = file + ".tmp";
        await using (var fs = File.Create(tmp))
        await using (var gz = new GZipStream(fs, CompressionLevel.Optimal))
        await using (var w = new StreamWriter(gz, new UTF8Encoding(false)))
        {
            await w.WriteAsync("{\"loai\":" + JsonSerializer.Serialize(item.Kind) + ",\"doi_tuong\":" + JsonSerializer.Serialize(item.Label) + ",\"id\":\"" + item.ObjectId
                + "\",\"nguoi_xoa\":" + JsonSerializer.Serialize(actor) + ",\"luc\":\"" + now.ToString("O") + "\",\"postgres\":[" + string.Join(",", pg) + "],\"clickhouse\":{\"raw_reading\":");
            await w.WriteAsync(JsonSerializer.Serialize(raw));
            await w.WriteAsync(",\"engineering_result\":");
            await w.WriteAsync(JsonSerializer.Serialize(eng));
            await w.WriteAsync("}}");
        }
        File.Move(tmp, file, overwrite: false);
    }

    private static string Safe(string s)
    {
        var x = new string(s.Normalize(NormalizationForm.FormD).Where(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_').ToArray());
        return x.Length == 0 ? "doi-tuong" : x.Length > 40 ? x[..40] : x;
    }

    private static SetupValidationException Missing() => new(["Không tìm thấy đối tượng (có thể đã xóa hoặc đã khôi phục)."]);
}
