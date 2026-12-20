using System.Globalization;
using System.Text.Json;
using AitoGSM.Domain.DamSafe;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Infrastructure.DamSafe;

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
                                  orderby e.OpenedAt
                                  select new { e, m.Code, PointName = p != null ? p.Name : null, PointId = (Guid?)m.PointId, r.Revision, r.ApprovedBy, r.Levels }).ToListAsync(ct);
            n += await MergeDuplicateAlarmEventsAsync(projectId, ct);
            foreach (var x in episodes)
            {
                var key = $"ALARM:{x.e.EpisodeId}";
                // Hồ sơ của đợt này: theo khóa của chính đợt, hoặc hồ sơ đã nhận đợt này khi gộp (A2, 16/12/2026)
                var ev = await db.SafetyEvents.FirstOrDefaultAsync(s => s.DedupKey == key || s.AlarmEpisodeId == x.e.EpisodeId, ct);
                var active = x.e.Status == "ACTIVE";
                if (ev is null)
                {
                    if (!active) continue;
                    // A2 (16/12/2026): đã có hồ sơ vượt ngưỡng CÒN MỞ của cùng phép đo → gộp đợt mới vào hồ sơ đó, KHÔNG tạo hồ sơ thứ hai.
                    // Trước đây số đo dao động quanh ngưỡng (DT-2 22,15 ↔ 22,00 L/s) sinh 46 hồ sơ NEW riêng → 134 "cảnh báo mở" cho 3 điều kiện vượt.
                    var same = await OpenAlarmEventOfAsync(projectId, x.e.MeasurementId, ct);
                    if (same is not null)
                    {
                        var from = same.Status;
                        same.AlarmEpisodeId = x.e.EpisodeId; same.ConditionActive = true; same.UpdatedAt = now;
                        Log(same, "REPEAT", Sys, from, same.Status, $"Vượt ngưỡng lại \"{x.e.LevelLabel}\": {x.e.LastValue:0.###} {x.e.Unit} lúc {TimeZoneInfo.ConvertTime(x.e.OpenedAt, tz):HH:mm dd/MM} – gộp vào hồ sơ đang mở",
                            new { episode = x.e.EpisodeId }, $"REPEAT:{same.EventId}:{x.e.EpisodeId}");
                        if (same.Status == EventStatus.Resolved && EventStatus.CanMove(same.Status, EventStatus.Reopened))
                        {
                            same.Status = EventStatus.Reopened;
                            Log(same, "STATUS", Sys, from, same.Status, "Mở lại do vượt ngưỡng lại sau khi đã xử lý xong", null);
                            same.DueAt = now.AddMinutes(DueMinutesOf(x.Levels, x.e.LevelRank, Response(CfgOf(same.DamId), same.Mechanism).Due));
                            same.EscalationLevel = 0;
                        }
                        await db.SaveChangesAsync(ct); n++;
                        continue;
                    }
                    var damId = DamOf(x.e.MeasurementId); var cfg = CfgOf(damId);
                    var role = cfg.Instruments.FirstOrDefault(i => i.MeasurementId == x.e.MeasurementId)?.Role;
                    var mech = role switch
                    {
                        DamRoles.Displacement => Mechanisms.AbnormalDisplacement, DamRoles.Piezometer => Mechanisms.Sliding, DamRoles.DrainPiezometer => Mechanisms.DrainageDegradation,
                        DamRoles.Flow => Mechanisms.AbnormalSeepage, DamRoles.Joint or DamRoles.Strain => Mechanisms.ThermalCracking, _ => "THRESHOLD",
                    };
                    var loc = x.PointName ?? x.Code; var (action, resp, respDue) = Response(cfg, mech);
                    var due = DueMinutesOf(x.Levels, x.e.LevelRank, respDue); // hạn tiếp nhận theo CẤP (Đỏ 30 phút, Vàng 24 giờ…) – A3
                    var phen = $"{loc} vượt ngưỡng \"{x.e.LevelLabel}\": {x.e.LastValue:0.###} {x.e.Unit} (giới hạn {x.e.LastLimit:0.###} {x.e.Unit})";
                    ev = new SafetyEvent
                    {
                        EventId = Guid.CreateVersion7(), ProjectId = projectId, DamId = damId, DedupKey = key, Source = "ALARM", Mechanism = mech, Location = loc,
                        PointId = x.PointId, AlarmEpisodeId = x.e.EpisodeId, RuleId = x.e.RuleId, RuleRevision = x.Revision, LevelRank = x.e.LevelRank, LevelCode = x.e.LevelCode,
                        LevelLabel = x.e.LevelLabel, Status = EventStatus.New, DataQuality = "ACCEPTED", Assessment = "NOT_EVALUATED", ConditionActive = true,
                        TitleVi = $"Vượt ngưỡng – {loc}", MessageVi = WorkerMessage(phen, loc, x.e.OpenedAt, tz, x.e.LevelLabel, action, resp), ActionVi = action, Responsible = resp,
                        Evidence = JsonSerializer.SerializeToDocument(new { episode = x.e.EpisodeId, rule = x.e.RuleId, ruleRevision = x.Revision, approvedBy = x.ApprovedBy,
                            value = x.e.LastValue, limit = x.e.LastLimit, unit = x.e.Unit, measuredAt = x.e.LastMeasuredAt }, DamSafeConfig.Json),
                        // Hạn CỐ ĐỊNH tính từ lúc phát hiện đợt vượt (không đẩy lùi) – A3
                        ObservedAt = x.e.OpenedAt, CreatedAt = now, UpdatedAt = now, DueAt = x.e.DetectedAt.AddMinutes(due),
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
                    Log(ev, "LEVEL", Sys, ev.Status, ev.Status, $"Cấp tăng {old} → {x.e.LevelLabel} theo quy tắc", null);
                    // Cấp mới có hạn tiếp nhận ngắn hơn và hồ sơ chưa ai tiếp nhận → hạn rút về theo cấp mới (không bao giờ lùi ra xa hơn)
                    var tighter = now.AddMinutes(DueMinutesOf(x.Levels, x.e.LevelRank, Response(CfgOf(ev.DamId), ev.Mechanism).Due));
                    if (EventStatus.AwaitingAck(ev.Status) && (ev.DueAt is null || tighter < ev.DueAt)) ev.DueAt = tighter;
                    if (!EventStatus.IsOpen(ev.Status)) { var from = ev.Status; ev.Status = EventStatus.Reopened; Log(ev, "STATUS", Sys, from, ev.Status, "Mở lại do cấp tăng", null); }
                    await db.SaveChangesAsync(ct); await notifier.SendAsync(ev, "ESCALATE", false, ct); n++;
                }
                // Điều kiện theo ĐỢT HIỆN HÀNH của hồ sơ: đợt cũ đã gộp kết thúc không được tắt điều kiện của đợt mới (A2)
                if (ev.AlarmEpisodeId == x.e.EpisodeId && ev.ConditionActive != active)
                {
                    ev.ConditionActive = active; ev.UpdatedAt = now;
                    // GD-v3 4.1/4.3: hồ sơ cảnh báo nay mở lại CHÍNH đợt cũ khi vượt lặp lại → ghi REPEAT để đếm «lần vượt lặp lại» như khi gộp đợt mới
                    Log(ev, active ? "REPEAT" : "CONDITION", Sys, ev.Status, ev.Status, active ? "Điều kiện vượt ngưỡng xuất hiện lại (vượt lặp lại)" : "Số đo đã trở lại dưới ngưỡng (điều kiện kết thúc) – sự kiện vẫn cần xử lý / đóng", null);
                    await db.SaveChangesAsync(ct); n++;
                }
            }
        }
        n += await RepairEscalationAsync(ct);
        // Chuyển bậc người nhận khi quá hạn chưa tiếp nhận (A3, 16/12/2026): HẠN GIỮ NGUYÊN; bậc 2 khi quá hạn, bậc 3 khi quá hạn + 1 giờ; tối đa bậc 3.
        var overdue = await db.SafetyEvents.Where(e => (e.Status == EventStatus.New || e.Status == EventStatus.Reopened) && e.DueAt != null && e.DueAt < now
            && e.EscalationLevel < AckEscalation.MaxLevel).ToListAsync(ct);
        foreach (var e in overdue)
        {
            var target = AckEscalation.LevelAt(e.DueAt!.Value, now);
            if (target <= e.EscalationLevel) continue;
            while (e.EscalationLevel < target)
            {
                e.EscalationLevel++;
                Log(e, "ESCALATE", Sys, e.Status, e.Status, $"Quá hạn tiếp nhận – chuyển bậc người nhận {e.EscalationLevel + 1}", null);
            }
            e.UpdatedAt = now;
            await db.SaveChangesAsync(ct); await notifier.SendAsync(e, "ESCALATE", false, ct); n++;
        }
        return n;
    }

    /// <summary>Hạn tiếp nhận (phút) của một cấp: AckMinutes của cấp trong quy tắc đã duyệt; không khai → theo cấu hình ứng phó của đập.</summary>
    private static int DueMinutesOf(JsonDocument levelsJson, int rank, int fallback)
    {
        try
        {
            var levels = JsonSerializer.Deserialize<List<Domain.Alarms.ThresholdLevel>>(levelsJson.RootElement.GetRawText(), Alarms.AlarmService.Json);
            return levels?.FirstOrDefault(l => l.Rank == rank)?.AckMinutes ?? fallback;
        }
        catch (JsonException) { return fallback; }
    }

    /// <summary>Hồ sơ vượt ngưỡng còn mở (chưa đóng / chưa gộp) của một phép đo – hồ sơ cũ nhất.</summary>
    private Task<SafetyEvent?> OpenAlarmEventOfAsync(Guid projectId, Guid measurementId, CancellationToken ct) =>
        (from s in db.SafetyEvents
         from ep in db.AlarmEpisodes
         where ep.EpisodeId == s.AlarmEpisodeId && s.ProjectId == projectId && s.Source == "ALARM" && s.Status != EventStatus.Closed && s.Status != EventStatus.DuplicateLinked
               && ep.MeasurementId == measurementId
         orderby s.CreatedAt
         select s).FirstOrDefaultAsync(ct);

    /// <summary>
    /// Dọn hồ sơ lặp đã sinh trước 16/12/2026 (A2): mỗi phép đo chỉ giữ MỘT hồ sơ vượt ngưỡng còn mở (cũ nhất); các hồ sơ còn lại chưa ai xử lý
    /// (NEW / REOPENED / ACKNOWLEDGED) chuyển DUPLICATE_LINKED, trỏ về hồ sơ giữ lại, có lưu vết. Hồ sơ đã có người điều tra thì GIỮ NGUYÊN để người xử lý quyết.
    /// Không xóa gì. Chạy lặp lại an toàn (không còn nhóm lặp thì không làm gì).
    /// </summary>
    public async Task<int> MergeDuplicateAlarmEventsAsync(Guid projectId, CancellationToken ct)
    {
        var rows = await (from s in db.SafetyEvents
                          from ep in db.AlarmEpisodes
                          where ep.EpisodeId == s.AlarmEpisodeId && s.ProjectId == projectId && s.Source == "ALARM" && s.Status != EventStatus.Closed && s.Status != EventStatus.DuplicateLinked
                          select new { s, ep.MeasurementId, ep.OpenedAt, ep.Status }).ToListAsync(ct);
        var n = 0; var now = clock.GetUtcNow();
        foreach (var g in rows.GroupBy(r => r.MeasurementId).Where(g => g.Count() > 1))
        {
            var keep = g.OrderBy(r => r.s.CreatedAt).First();
            var latest = g.OrderByDescending(r => r.OpenedAt).First();
            var merged = 0;
            foreach (var r in g.Where(r => r.s.EventId != keep.s.EventId))
            {
                if (!EventStatus.CanMove(r.s.Status, EventStatus.DuplicateLinked)) continue; // đang điều tra → để người xử lý
                var from = r.s.Status;
                r.s.Status = EventStatus.DuplicateLinked; r.s.DuplicateOf = keep.s.EventId; r.s.UpdatedAt = now;
                Log(r.s, "STATUS", Sys, from, r.s.Status, "Gộp vào hồ sơ vượt ngưỡng đang mở của cùng cảm biến (hồ sơ lặp do số đo dao động quanh ngưỡng)",
                    new { keep = keep.s.EventId }, $"MERGE:{r.s.EventId}");
                merged++;
            }
            if (merged == 0) continue;
            keep.s.AlarmEpisodeId = latest.s.AlarmEpisodeId;
            keep.s.ConditionActive = g.Any(r => r.Status == "ACTIVE");
            keep.s.LevelRank = g.Max(r => r.s.LevelRank);
            var top = g.OrderByDescending(r => r.s.LevelRank).First().s;
            keep.s.LevelCode = top.LevelCode; keep.s.LevelLabel = top.LevelLabel; keep.s.UpdatedAt = now;
            Log(keep.s, "MERGE", Sys, keep.s.Status, keep.s.Status, $"Gộp {merged} hồ sơ lặp của cùng cảm biến vào hồ sơ này", new { merged });
            n += merged;
        }
        if (n > 0) await db.SaveChangesAsync(ct);
        return n;
    }

    /// <summary>
    /// Sửa dữ liệu cũ của lỗi A3: hồ sơ có EscalationLevel vượt bậc 3 (lỗi cộng dồn mỗi 15 s) hoặc hạn bị đẩy lùi.
    /// Hạn đặt lại = thời điểm tạo hồ sơ + hạn tiếp nhận theo cấu hình; bậc đặt lại theo hạn đó. Có lưu vết; chạy lặp lại an toàn.
    /// </summary>
    public async Task<int> RepairEscalationAsync(CancellationToken ct)
    {
        var bad = await db.SafetyEvents.Where(e => e.EscalationLevel > AckEscalation.MaxLevel).ToListAsync(ct);
        if (bad.Count == 0) return 0;
        var now = clock.GetUtcNow();
        var cfgRows = await db.DamConfigs.AsNoTracking().Where(c => c.SupersededAt == null).ToListAsync(ct);
        var episodeIds = bad.Where(e => e.AlarmEpisodeId != null).Select(e => e.AlarmEpisodeId!.Value).ToList();
        var levelsOf = await (from ep in db.AlarmEpisodes.AsNoTracking()
                              join r in db.ThresholdRules.AsNoTracking() on ep.RuleId equals r.RuleId
                              where episodeIds.Contains(ep.EpisodeId)
                              select new { ep.EpisodeId, ep.DetectedAt, r.Levels }).ToListAsync(ct);
        foreach (var e in bad)
        {
            var cfgRow = cfgRows.FirstOrDefault(c => c.DamId == e.DamId);
            var cfg = cfgRow is null ? new DamSafeConfig() : JsonSerializer.Deserialize<DamSafeConfig>(cfgRow.Config.RootElement.GetRawText(), DamSafeConfig.Json) ?? new DamSafeConfig();
            var lv = levelsOf.FirstOrDefault(x => x.EpisodeId == e.AlarmEpisodeId);
            var minutes = lv is null ? Response(cfg, e.Mechanism).Due : DueMinutesOf(lv.Levels, e.LevelRank, Response(cfg, e.Mechanism).Due);
            var start = lv?.DetectedAt ?? e.CreatedAt;
            var (oldLevel, oldDue) = (e.EscalationLevel, e.DueAt);
            e.DueAt = start.AddMinutes(minutes);
            e.EscalationLevel = EventStatus.AwaitingAck(e.Status) ? AckEscalation.LevelAt(e.DueAt.Value, now) : Math.Min(oldLevel, AckEscalation.MaxLevel);
            e.UpdatedAt = now;
            Log(e, "CORRECTION", Sys, e.Status, e.Status,
                $"Hiệu chỉnh lỗi leo thang (16/12/2026): bậc {oldLevel} → {e.EscalationLevel}, hạn {oldDue:yyyy-MM-dd HH:mm} → {e.DueAt:yyyy-MM-dd HH:mm} UTC",
                new { oldLevel, oldDue }, $"FIXESC:{e.EventId}");
        }
        await db.SaveChangesAsync(ct);
        return bad.Count;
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
                if (e.EscalationLevel >= AckEscalation.MaxLevel) throw new DamSafeException("REVISION_CONFLICT", "Hồ sơ đã ở bậc người nhận cao nhất (bậc 3).");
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
