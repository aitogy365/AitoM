using System.Globalization;
using System.Text.Json;
using AitoMonitoring.Domain.DamSafe;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Infrastructure.DamSafe;

/// <summary>
/// HỒ SƠ SỰ KIỆN AN TOÀN (M05 – R07.5 AC-01/04/05; R07.6 OC-03). Lớp bên trên bộ đánh giá ngưỡng R01 (QĐ Q-01 30/11/2026: ALM R01 giữ nguyên, chỉ dự án đập):
/// • luồng khẩn: đợt vượt ngưỡng (alm.episode) → sự kiện ngay (không chờ mô hình); cấp do quy tắc ĐÃ DUYỆT, chỉ TĂNG tự động, không tự hạ (TC-11);
/// • điều kiện cảnh báo (ConditionActive) theo đợt alm – đóng sự kiện không xóa điều kiện (R07.6 T08);
/// • quá hạn chưa tiếp nhận → chuyển cấp thông báo (TC-12); gửi lặp → một hồ sơ (TC-09, khóa DedupKey + khóa thao tác chống lặp);
/// • thông báo công nhân theo MẪU: hiện tượng – vị trí – thời điểm – mức độ – việc cần làm – người nhận (TC-19). Không đưa lệnh vận hành (AC-05).
/// </summary>
public sealed class DamSafeEvents(AitoDbContext db, DamSafeNotifier notifier, TimeProvider clock)
{
    private const string Sys = "SYSTEM";
    public static readonly string[] ActionTypes = ["ACKNOWLEDGE", "STATUS", "NOTE", "FIELD_CHECK", "ESCALATE"];

    public static string DefaultAction(string mechanism) => mechanism switch
    {
        Mechanisms.InstrumentFault => "Kiểm tra nguồn điện, cáp, datalogger và truyền tin tại vị trí; ghi nhận hiện trạng thiết bị.",
        Mechanisms.InternalErosion => "Quan sát ngay vị trí thấm: màu nước, vật liệu cuốn theo, hố sụt; chụp ảnh; báo người phụ trách; giữ khoảng cách an toàn.",
        Mechanisms.AbnormalSeepage or Mechanisms.DrainageDegradation => "Kiểm tra hành lang thoát nước, giếng giảm áp và vị trí thấm; đo lưu lượng thủ công đối chứng; ghi nhận và báo người phụ trách.",
        Mechanisms.ThermalCracking => "Kiểm tra khe / vết nứt tại vị trí; đo thủ công đối chứng; chụp ảnh có thước; báo người phụ trách.",
        _ => "Kiểm tra thiết bị và hiện trường tại vị trí; đo đối chứng nếu có thể; báo ngay người phụ trách theo kế hoạch ứng phó đã duyệt.",
    };

    private static (string Action, string Responsible, int Due) Response(DamSafeConfig cfg, string mechanism)
    {
        var r = cfg.Responses.FirstOrDefault(x => x.Mechanism == mechanism) ?? cfg.Responses.FirstOrDefault(x => x.Mechanism == "*");
        return (r?.ActionVi ?? DefaultAction(mechanism), r?.Responsible ?? cfg.DefaultResponsible ?? "Kỹ sư phụ trách quan trắc", r?.DueMinutes ?? cfg.DefaultDueMinutes);
    }

    public static string WorkerMessage(string phenomenon, string location, DateTimeOffset at, TimeZoneInfo tz, string level, string action, string responsible) =>
        $"HIỆN TƯỢNG: {phenomenon}\nVỊ TRÍ: {location}\nTHỜI ĐIỂM: {TimeZoneInfo.ConvertTime(at, tz).ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture)}\n" +
        $"MỨC: {level}\nVIỆC CẦN LÀM: {action}\nNGƯỜI NHẬN / PHỤ TRÁCH: {responsible}";

    private async Task<TimeZoneInfo> TzAsync(Guid projectId, CancellationToken ct)
    {
        var tzId = await db.Projects.AsNoTracking().Where(p => p.ProjectId == projectId).Select(p => p.Timezone).FirstOrDefaultAsync(ct) ?? "Asia/Ho_Chi_Minh";
        try { return TimeZoneInfo.FindSystemTimeZoneById(tzId); } catch (TimeZoneNotFoundException) { return TimeZoneInfo.Utc; }
    }

    private void Log(SafetyEvent e, string type, string actor, string? from, string? to, string? note, object? data, string? key = null) =>
        db.SafetyEventActions.Add(new()
        {
            ActionId = Guid.CreateVersion7(), EventId = e.EventId, ProjectId = e.ProjectId, IdempotencyKey = key ?? $"{type}:{e.EventId}:{Guid.NewGuid():N}",
            ActionType = type, Actor = actor, FromStatus = from, ToStatus = to, Note = note, Data = data is null ? null : JsonSerializer.SerializeToDocument(data, DamSafeConfig.Json),
            At = clock.GetUtcNow(),
        });

    /// <summary>Sự kiện phân tích / mất số liệu đang có điều kiện nhưng lượt phân tích mới không còn phát hiện → điều kiện kết thúc (không đóng sự kiện).
    /// <paramref name="includeEvidence"/> = false khi chạy một phần mô-đun (bằng chứng chưa đủ để kết luận đã hết).</summary>
    public async Task<int> EndConditionsAsync(Guid damId, IReadOnlyCollection<string> stillRaised, bool includeEvidence, CancellationToken ct)
    {
        var now = clock.GetUtcNow(); var keep = stillRaised.ToHashSet();
        var list = await db.SafetyEvents.Where(e => e.DamId == damId && e.ConditionActive && (e.Source == "DATA_LOSS" || (includeEvidence && e.Source == "ANALYSIS"))).ToListAsync(ct);
        var n = 0;
        foreach (var e in list.Where(e => !keep.Contains(e.DedupKey)))
        {
            e.ConditionActive = false; e.UpdatedAt = now; n++;
            Log(e, "CONDITION", Sys, e.Status, e.Status, e.Source == "DATA_LOSS"
                ? "Số liệu đã về đủ / đúng hạn ở lượt phân tích mới (điều kiện kết thúc) – sự kiện vẫn cần xem xét và đóng"
                : "Lượt phân tích mới không còn đủ bằng chứng (điều kiện kết thúc) – sự kiện vẫn cần xem xét và đóng", null);
        }
        if (n > 0) await db.SaveChangesAsync(ct);
        return n;
    }

    /// <summary>Sự kiện từ phân tích (bằng chứng) – cấp 0 "Cần xác minh" (không phải cấp cảnh báo ngưỡng). Đã mở cùng khóa → cập nhật bằng chứng.</summary>
    public async Task<SafetyEvent> RaiseAnalysisAsync(Guid projectId, Guid damId, string mechanism, string location, string dedupKey, int rank, string phenomenon,
        JsonDocument evidence, DamSafeConfig cfg, CancellationToken ct, bool urgent = false, string source = "ANALYSIS")
    {
        var now = clock.GetUtcNow(); var key = $"{damId}:{dedupKey}";
        var open = await db.SafetyEvents.FirstOrDefaultAsync(e => e.DedupKey == key && e.Status != EventStatus.Closed && e.Status != EventStatus.DuplicateLinked, ct);
        if (open is not null) { open.Evidence = evidence; open.UpdatedAt = now; open.ConditionActive = true; await db.SaveChangesAsync(ct); return open; }
        var (action, resp, due) = Response(cfg, mechanism); var tz = await TzAsync(projectId, ct);
        var label = urgent ? "XÁC MINH KHẨN" : source == "DATA_LOSS" ? "Mất dữ liệu" : "Cần xác minh";
        var e = new SafetyEvent
        {
            EventId = Guid.CreateVersion7(), ProjectId = projectId, DamId = damId, DedupKey = key, Source = source, Mechanism = mechanism, Location = location,
            LevelRank = rank, LevelLabel = label, Status = EventStatus.New, DataQuality = source == "DATA_LOSS" ? "MISSING" : "ACCEPTED",
            Assessment = urgent ? "REQUIRES_REVIEW" : "INSUFFICIENT_EVIDENCE", ConditionActive = true,
            TitleVi = $"{Evidence.NameVi(mechanism)} – {location}", MessageVi = WorkerMessage(phenomenon, location, now, tz, label, action, resp), ActionVi = action, Responsible = resp,
            Evidence = evidence, ObservedAt = now, CreatedAt = now, UpdatedAt = now, DueAt = now.AddMinutes(due),
        };
        db.SafetyEvents.Add(e); Log(e, "CREATE", Sys, null, EventStatus.New, phenomenon, null);
        await db.SaveChangesAsync(ct);
        if (urgent || source == "DATA_LOSS") await notifier.SendAsync(e, "NEW", urgent, ct);
        return e;
    }

    /// <summary>Luồng khẩn (15 s): đồng bộ đợt vượt ngưỡng của các dự án có đập → sự kiện; cập nhật điều kiện; chuyển cấp quá hạn.</summary>
    public async Task<int> SyncAsync(CancellationToken ct)
    {
        var dams = await db.StructureProfiles.AsNoTracking().Where(s => s.SupersededAt == null && s.Kind.StartsWith("DAM_")).Select(s => new { s.ProjectId, s.StructureId, s.Name }).ToListAsync(ct);
        if (dams.Count == 0) return 0;
        var n = 0; var now = clock.GetUtcNow();
        foreach (var pg in dams.GroupBy(d => d.ProjectId))
        {
            var projectId = pg.Key;
            var dam = pg.First(); // dự án nhiều đập: gán theo cấu hình đập có phép đo
            var cfgRows = await db.DamConfigs.AsNoTracking().Where(c => c.ProjectId == projectId && c.SupersededAt == null).ToListAsync(ct);
            var cfgs = cfgRows.Select(r => (r.DamId, Cfg: JsonSerializer.Deserialize<DamSafeConfig>(r.Config.RootElement.GetRawText(), DamSafeConfig.Json)!)).ToList();
            Guid DamOf(Guid meas) => cfgs.FirstOrDefault(c => c.Cfg.Instruments.Any(i => i.MeasurementId == meas)).DamId is { } d && d != Guid.Empty ? d : dam.StructureId;
            DamSafeConfig CfgOf(Guid damId) => cfgs.FirstOrDefault(c => c.DamId == damId).Cfg ?? new DamSafeConfig();
            var tz = await TzAsync(projectId, ct);
            var episodes = await (from e in db.AlarmEpisodes.AsNoTracking()
                                  join m in db.Measurements.AsNoTracking() on e.MeasurementId equals m.MeasurementId
                                  join p in db.MonitoringPoints.AsNoTracking() on m.PointId equals p.PointId into pj
                                  from p in pj.DefaultIfEmpty()
                                  join r in db.ThresholdRules.AsNoTracking() on e.RuleId equals r.RuleId
                                  where e.ProjectId == projectId && (e.Status == "ACTIVE" || e.ClearedAt > now.AddDays(-2))
                                  select new { e, m.Code, PointName = p != null ? p.Name : null, PointId = (Guid?)m.PointId, r.Revision, r.ApprovedBy }).ToListAsync(ct);
            foreach (var x in episodes)
            {
                var key = $"ALARM:{x.e.EpisodeId}";
                var ev = await db.SafetyEvents.FirstOrDefaultAsync(s => s.DedupKey == key, ct);
                var active = x.e.Status == "ACTIVE";
                if (ev is null)
                {
                    if (!active) continue;
                    var damId = DamOf(x.e.MeasurementId); var cfg = CfgOf(damId);
                    var role = cfg.Instruments.FirstOrDefault(i => i.MeasurementId == x.e.MeasurementId)?.Role;
                    var mech = role switch
                    {
                        DamRoles.Displacement => Mechanisms.AbnormalDisplacement, DamRoles.Piezometer => Mechanisms.Sliding, DamRoles.DrainPiezometer => Mechanisms.DrainageDegradation,
                        DamRoles.Flow => Mechanisms.AbnormalSeepage, DamRoles.Joint or DamRoles.Strain => Mechanisms.ThermalCracking, _ => "THRESHOLD",
                    };
                    var loc = x.PointName ?? x.Code; var (action, resp, due) = Response(cfg, mech);
                    var phen = $"{loc} vượt ngưỡng \"{x.e.LevelLabel}\": {x.e.LastValue:0.###} {x.e.Unit} (giới hạn {x.e.LastLimit:0.###} {x.e.Unit})";
                    ev = new SafetyEvent
                    {
                        EventId = Guid.CreateVersion7(), ProjectId = projectId, DamId = damId, DedupKey = key, Source = "ALARM", Mechanism = mech, Location = loc,
                        PointId = x.PointId, AlarmEpisodeId = x.e.EpisodeId, RuleId = x.e.RuleId, RuleRevision = x.Revision, LevelRank = x.e.LevelRank, LevelCode = x.e.LevelCode,
                        LevelLabel = x.e.LevelLabel, Status = EventStatus.New, DataQuality = "ACCEPTED", Assessment = "NOT_EVALUATED", ConditionActive = true,
                        TitleVi = $"Vượt ngưỡng – {loc}", MessageVi = WorkerMessage(phen, loc, x.e.OpenedAt, tz, x.e.LevelLabel, action, resp), ActionVi = action, Responsible = resp,
                        Evidence = JsonSerializer.SerializeToDocument(new { episode = x.e.EpisodeId, rule = x.e.RuleId, ruleRevision = x.Revision, approvedBy = x.ApprovedBy,
                            value = x.e.LastValue, limit = x.e.LastLimit, unit = x.e.Unit, measuredAt = x.e.LastMeasuredAt }, DamSafeConfig.Json),
                        ObservedAt = x.e.OpenedAt, CreatedAt = now, UpdatedAt = now, DueAt = now.AddMinutes(due),
                    };
                    db.SafetyEvents.Add(ev); Log(ev, "CREATE", Sys, null, EventStatus.New, phen, null, $"CREATE:{key}");
                    await db.SaveChangesAsync(ct); n++;
                    await notifier.SendAsync(ev, "NEW", false, ct);
                    continue;
                }
                // cập nhật: cấp chỉ tăng; điều kiện theo đợt
                if (active && x.e.LevelRank > ev.LevelRank)
                {
                    var old = ev.LevelLabel; ev.LevelRank = x.e.LevelRank; ev.LevelCode = x.e.LevelCode; ev.LevelLabel = x.e.LevelLabel; ev.UpdatedAt = now;
                    Log(ev, "ESCALATE", Sys, ev.Status, ev.Status, $"Cấp tăng {old} → {x.e.LevelLabel} theo quy tắc", null);
                    if (!EventStatus.IsOpen(ev.Status)) { var from = ev.Status; ev.Status = EventStatus.Reopened; Log(ev, "STATUS", Sys, from, ev.Status, "Mở lại do cấp tăng", null); }
                    await db.SaveChangesAsync(ct); await notifier.SendAsync(ev, "ESCALATE", false, ct); n++;
                }
                if (ev.ConditionActive != active)
                {
                    ev.ConditionActive = active; ev.UpdatedAt = now;
                    Log(ev, "CONDITION", Sys, ev.Status, ev.Status, active ? "Điều kiện vượt ngưỡng xuất hiện lại" : "Số đo đã trở lại dưới ngưỡng (điều kiện kết thúc) – sự kiện vẫn cần xử lý / đóng", null);
                    await db.SaveChangesAsync(ct); n++;
                }
            }
        }
        // chuyển cấp quá hạn (chưa tiếp nhận)
        var overdue = await db.SafetyEvents.Where(e => (e.Status == EventStatus.New || e.Status == EventStatus.Reopened) && e.DueAt != null && e.DueAt < now).ToListAsync(ct);
        foreach (var e in overdue)
        {
            e.EscalationLevel++; e.DueAt = now.AddMinutes(60); e.UpdatedAt = now;
            Log(e, "ESCALATE", Sys, e.Status, e.Status, $"Quá hạn chưa tiếp nhận – chuyển cấp thông báo lần {e.EscalationLevel}", null);
            await db.SaveChangesAsync(ct); await notifier.SendAsync(e, "ESCALATE", false, ct); n++;
        }
        return n;
    }

    public sealed record ActionRequest(string Type, string IdempotencyKey, string? ToStatus, string? Note, JsonElement? Data, bool? TurbidOrMaterial, bool? SinkholeOrWetSpot);

    /// <summary>Thao tác trên sự kiện (chỉ AITOGY – QĐ Q2). Khóa chống lặp: cùng khóa → trả kết quả cũ, không tạo thao tác thứ hai (R07.6 T11).</summary>
    public async Task<SafetyEvent> ActAsync(Guid projectId, Guid eventId, ActionRequest r, string actor, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(r.IdempotencyKey) || r.IdempotencyKey.Length > 100) throw new DamSafeException("VALIDATION_ERROR", "Thiếu khóa chống lặp (idempotencyKey).");
        if (!ActionTypes.Contains(r.Type)) throw new DamSafeException("VALIDATION_ERROR", "Loại thao tác không hợp lệ.");
        var e = await db.SafetyEvents.FirstOrDefaultAsync(x => x.EventId == eventId && x.ProjectId == projectId, ct) ?? throw new DamSafeException("NOT_FOUND", "Không tìm thấy sự kiện.");
        if (await db.SafetyEventActions.AnyAsync(a => a.IdempotencyKey == r.IdempotencyKey, ct)) return e;
        var from = e.Status; string? to = null;
        switch (r.Type)
        {
            case "ACKNOWLEDGE":
                if (!EventStatus.CanMove(e.Status, EventStatus.Acknowledged)) throw new DamSafeException("REVISION_CONFLICT", $"Không thể tiếp nhận khi đang {e.Status}.");
                to = EventStatus.Acknowledged; break; // KHÔNG hạ cấp (TC-11)
            case "STATUS":
                to = r.ToStatus ?? throw new DamSafeException("VALIDATION_ERROR", "Thiếu trạng thái đích.");
                if (!EventStatus.CanMove(e.Status, to)) throw new DamSafeException("REVISION_CONFLICT", $"Không chuyển được {e.Status} → {to}.");
                if (to is EventStatus.Closed or EventStatus.Resolved && string.IsNullOrWhiteSpace(r.Note)) throw new DamSafeException("VALIDATION_ERROR", "Ghi rõ kết quả xử lý trước khi đóng.");
                break;
            case "FIELD_CHECK":
                db.FieldLogs.Add(new FieldLog { EntryId = Guid.CreateVersion7(), ProjectId = projectId, DamId = e.DamId, EventId = e.EventId, Kind = "FIELD_CHECK", Author = actor,
                    Text = r.Note ?? "", Checklist = r.Data is { } d ? JsonDocument.Parse(d.GetRawText()) : null, TurbidOrMaterial = r.TurbidOrMaterial ?? false,
                    SinkholeOrWetSpot = r.SinkholeOrWetSpot ?? false, At = clock.GetUtcNow() });
                if (e.Status is EventStatus.New or EventStatus.Acknowledged or EventStatus.Reopened && EventStatus.CanMove(e.Status, EventStatus.Investigating)) to = EventStatus.Investigating;
                break;
            case "ESCALATE":
                e.EscalationLevel++; break;
        }
        if (to is not null) e.Status = to;
        e.UpdatedAt = clock.GetUtcNow();
        Log(e, r.Type, actor, from, to ?? from, r.Note, r.Data, r.IdempotencyKey);
        await db.SaveChangesAsync(ct);
        if (r.Type == "ESCALATE") await notifier.SendAsync(e, "ESCALATE", false, ct);
        return e;
    }
}
