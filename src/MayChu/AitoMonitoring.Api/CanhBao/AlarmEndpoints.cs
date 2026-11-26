using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Domain.Alarms;
using AitoMonitoring.Infrastructure.Access;
using AitoMonitoring.Infrastructure.Alarms;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AitoMonitoring.Api.CanhBao;

public sealed record CreateRuleRequest(Guid MeasurementId, List<ThresholdLevel> Levels, DateTimeOffset? EffectiveFrom, string? Phase, string? SourceDocument, string? Note);
public sealed record RuleDto(Guid RuleId, Guid RuleKey, int Revision, Guid MeasurementId, string MeasurementCode, string Unit, string? Phase, IReadOnlyList<ThresholdLevel> Levels,
    string Status, DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, string CreatedBy, DateTimeOffset CreatedAt, string? SourceDocument, string? Note, string? RevokedReason);
public sealed record AlarmDto(Guid EpisodeId, Guid MeasurementId, string MeasurementCode, string? PointCode, string? PointName, Guid? PointId, string Status,
    int LevelRank, string Level, string LevelLabel, double? Value, double? Limit, string Unit, double? Peak, DateTimeOffset OpenedAt, DateTimeOffset DetectedAt,
    DateTimeOffset LastMeasuredAt, DateTimeOffset LastReceivedAt, DateTimeOffset? ClearedAt, bool Read, string Freshness);
public sealed record MeasurementAlarmState(Guid MeasurementId, string MeasurementCode, Guid? PointId, string State, string? Level, string? LevelLabel, Guid? EpisodeId,
    DateTimeOffset? LastMeasuredAt, string Freshness, string? Reason, int Rank = 0);
public sealed record ReasonBody(string? Reason);

/// <summary>
/// Cảnh báo vượt ngưỡng R01 (Menu Cảnh báo + Bản đồ). Đọc: AITOGY hoặc khách hàng được cấp dự án; ghi quy tắc: chỉ AITOGY.
/// Không có hành động ứng phó/phân công (ALM-ICD-23). "Đã xem" không đổi cấp kỹ thuật (ALM-SRS-35).
/// </summary>
public static class AlarmEndpoints
{
    public static IEndpointRouteBuilder MapAlarmEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        g.MapGet("/projects/{projectId:guid}/alarm-rules", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            var rows = await (from r in db.ThresholdRules.AsNoTracking()
                              join m in db.Measurements.AsNoTracking() on r.MeasurementId equals m.MeasurementId
                              where r.ProjectId == projectId
                              orderby m.Code, r.Revision descending
                              select new { r, m.Code }).ToListAsync(ct);
            return Results.Ok(rows.Select(x => Rule(x.r, x.Code)));
        });

        // Tạo quy tắc (hoặc revision mới cho phép đo đã có quy tắc). AITOGY nhập = hiệu lực ngay (QĐ 24/11/2026).
        g.MapPost("/projects/{projectId:guid}/alarm-rules", async (HttpContext http, Guid projectId, CreateRuleRequest r, AitoDbContext db, AccessService svc,
            TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            var m = await (from me in db.Measurements.AsNoTracking()
                           join q in db.QuantityDefinitions.AsNoTracking() on me.QuantityId equals q.QuantityId
                           where me.MeasurementId == r.MeasurementId
                           select new { me.ProjectId, me.Code, q.CanonicalUnit }).SingleOrDefaultAsync(ct);
            if (m is null || m.ProjectId != projectId) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Phép đo không thuộc dự án.");
            var errors = ThresholdEngine.Validate(m.CanonicalUnit, r.Levels ?? []);
            if (errors.Count > 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Ngưỡng chưa hợp lệ.", errors);

            var now = clock.GetUtcNow();
            var from = (r.EffectiveFrom ?? now).ToUniversalTime();
            var phase = string.IsNullOrWhiteSpace(r.Phase) ? null : r.Phase.Trim();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var current = await db.ThresholdRules.Where(x => x.MeasurementId == r.MeasurementId && x.Phase == phase && x.Status == AlarmRuleStatuses.Active
                && (x.EffectiveTo == null || x.EffectiveTo > from)).OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync(ct);
            if (current is not null && current.EffectiveFrom >= from)
                return ApiProblem.Of(http, 409, "TEMPORAL_OVERLAP", "Đã có quy tắc hiệu lực từ cùng thời điểm hoặc muộn hơn – chọn thời điểm hiệu lực sau đó.");
            var rule = new ThresholdRule
            {
                RuleId = Guid.CreateVersion7(), RuleKey = current?.RuleKey ?? Guid.CreateVersion7(), ProjectId = projectId, MeasurementId = r.MeasurementId,
                Revision = current is null ? 1 : await db.ThresholdRules.Where(x => x.RuleKey == current.RuleKey).MaxAsync(x => x.Revision, ct) + 1,
                Unit = m.CanonicalUnit, Phase = phase, Levels = JsonSerializer.SerializeToDocument(r.Levels, AlarmService.Json),
                SourceDocument = r.SourceDocument?.Trim(), Note = r.Note?.Trim(), Status = AlarmRuleStatuses.Active, EffectiveFrom = from,
                CreatedBy = scope.AccountId.ToString(), CreatedAt = now, ApprovedBy = scope.AccountId.ToString(), ApprovedAt = now,
            };
            if (current is not null) { current.EffectiveTo = from; current.Status = AlarmRuleStatuses.Superseded; }
            db.ThresholdRules.Add(rule);
            if (!await db.AlarmStates.AnyAsync(s => s.MeasurementId == r.MeasurementId, ct))
                db.AlarmStates.Add(new AlarmMeasurementState
                {
                    MeasurementId = r.MeasurementId, ProjectId = projectId, Tracker = JsonSerializer.SerializeToDocument(new EpisodeState(), AlarmService.Json),
                    Watermark = now.AddMinutes(-15), UpdatedAt = now, // đánh giá cả số đo vừa nhận gần đây
                });
            svc.Audit(scope.AccountId.ToString(), current is null ? "alarm_rule.create" : "alarm_rule.revise", "threshold_rule", rule.RuleId, projectId,
                new { m.Code, rule.Revision, rule.Unit, r.Levels, rule.EffectiveFrom, rule.SourceDocument }, http.TraceIdentifier);
            try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation })
            {
                return ApiProblem.Of(http, 409, "TEMPORAL_OVERLAP", "Hai quy tắc chồng lấn hiệu lực trên cùng phép đo.");
            }
            return Results.Created($"/api/v1/alarm-rules/{rule.RuleId}", Rule(rule, m.Code));
        });

        // Thu hồi quy tắc: thay đổi cách cảnh báo → bắt buộc lý do. Sự kiện đang mở KHÔNG tự đóng (ALM-TC-036).
        g.MapPost("/alarm-rules/{id:guid}/revoke", async (HttpContext http, Guid id, ReasonBody b, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            var r = await db.ThresholdRules.SingleOrDefaultAsync(x => x.RuleId == id, ct);
            if (r is null || !scope.CanRead(r.ProjectId)) return ApiProblem.NotFound(http);
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            if (string.IsNullOrWhiteSpace(b.Reason)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Thu hồi ngưỡng cần lý do.");
            if (r.Status != AlarmRuleStatuses.Active) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Quy tắc không ở trạng thái hiệu lực.");
            var now = clock.GetUtcNow();
            r.Status = AlarmRuleStatuses.Revoked; r.RevokedReason = b.Reason.Trim();
            if (r.EffectiveTo is null || r.EffectiveTo > now) r.EffectiveTo = now > r.EffectiveFrom ? now : r.EffectiveFrom.AddTicks(1);
            svc.Audit(scope.AccountId.ToString(), "alarm_rule.revoke", "threshold_rule", id, r.ProjectId, new { reason = r.RevokedReason }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapGet("/projects/{projectId:guid}/alarms", async (HttpContext http, Guid projectId, string? status, int? level, DateTimeOffset? from, DateTimeOffset? to,
            bool? unread, AitoDbContext db, AlarmService alarms, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            var q = db.AlarmEpisodes.AsNoTracking().Where(e => e.ProjectId == projectId);
            if (status is "ACTIVE" or "CLEARED") q = q.Where(e => e.Status == status);
            if (level is { } lv) q = q.Where(e => e.LevelRank == lv);
            if (from is { } f) q = q.Where(e => e.LastMeasuredAt >= f.ToUniversalTime());
            if (to is { } t) q = q.Where(e => e.OpenedAt <= t.ToUniversalTime());
            var list = await q.OrderByDescending(e => e.Status == "ACTIVE").ThenByDescending(e => e.LevelRank).ThenByDescending(e => e.LastMeasuredAt).Take(500).ToListAsync(ct);
            var res = await ToDtos(list, scope.AccountId, db, alarms, clock, ct);
            return Results.Ok(unread == true ? res.Where(x => !x.Read).ToList() : res);
        });

        g.MapGet("/alarms/{id:guid}", async (HttpContext http, Guid id, AitoDbContext db, AlarmService alarms, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var e = await db.AlarmEpisodes.AsNoTracking().SingleOrDefaultAsync(x => x.EpisodeId == id, ct);
            if (scope is null || e is null || !scope.CanRead(e.ProjectId)) return ApiProblem.NotFound(http);
            var dto = (await ToDtos([e], scope.AccountId, db, alarms, clock, ct)).Single();
            var transitions = await db.AlarmTransitions.AsNoTracking().Where(x => x.EpisodeId == id).OrderBy(x => x.Seq).ToListAsync(ct);
            var evals = await db.AlarmEvaluations.AsNoTracking().Where(x => x.MeasurementId == e.MeasurementId && x.MeasuredAt >= e.OpenedAt.AddHours(-1)
                && (e.ClearedAt == null || x.MeasuredAt <= e.ClearedAt.Value.AddHours(1))).OrderByDescending(x => x.MeasuredAt).Take(200).ToListAsync(ct);
            var rule = await db.ThresholdRules.AsNoTracking().SingleAsync(x => x.RuleId == e.RuleId, ct);
            return Results.Ok(new
            {
                alarm = dto,
                rule = new { rule.RuleId, rule.Revision, rule.Unit, levels = AlarmService.Levels(rule), rule.EffectiveFrom, rule.EffectiveTo, rule.Status, rule.SourceDocument },
                transitions = transitions.Select(x => new { x.Seq, x.FromLevel, x.ToLevel, x.ChangedAt, x.DetectedAt, x.Value, x.Limit, x.RuleRevision, x.CauseReadingKey }),
                evaluations = evals.Select(x => new { x.MeasuredAt, x.ReceivedAt, x.Value, x.Unit, x.Quality, x.State, x.Level, x.Limit, x.HistoricalOnly, x.RuleRevision, x.Reason }),
            });
        });

        // "Đã xem" – chỉ ghi nhận người dùng đã đọc, không đổi cấp kỹ thuật (ALM-SRS-35, ALM-TC-037).
        g.MapPost("/alarms/{id:guid}/read", async (HttpContext http, Guid id, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var e = await db.AlarmEpisodes.AsNoTracking().SingleOrDefaultAsync(x => x.EpisodeId == id, ct);
            if (scope is null || e is null || !scope.CanRead(e.ProjectId)) return ApiProblem.NotFound(http);
            if (!await db.AlarmReadReceipts.AnyAsync(x => x.EpisodeId == id && x.AccountId == scope.AccountId, ct))
            {
                db.AlarmReadReceipts.Add(new AlarmReadReceipt { EpisodeId = id, AccountId = scope.AccountId, ReadAt = clock.GetUtcNow() });
                try { await db.SaveChangesAsync(ct); } catch (DbUpdateException) { /* đã có (gửi đồng thời) */ }
            }
            return Results.NoContent();
        });

        // Trạng thái cảnh báo từng phép đo (Tổng quan, Bản đồ). Không có quy tắc → NOT_CONFIGURED, không bao giờ "Bình thường" giả (ALM-SRS-07).
        g.MapGet("/projects/{projectId:guid}/alarm-states", async (HttpContext http, Guid projectId, AitoDbContext db, AlarmService alarms, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            return Results.Ok(await StatesAsync(projectId, db, alarms, clock, ct));
        });

        // Số cảnh báo đang hoạt động chưa xem của người dùng (huy hiệu menu).
        g.MapGet("/alarms/unread-count", async (HttpContext http, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            var me = scope.AccountId;
            var n = await db.AlarmEpisodes.AsNoTracking()
                .Where(e => e.Status == "ACTIVE" && (scope.IsAitogy || scope.ViewerProjects.Contains(e.ProjectId)))
                .Where(e => !db.AlarmReadReceipts.Any(r => r.EpisodeId == e.EpisodeId && r.AccountId == me)).CountAsync(ct);
            return Results.Ok(new { count = n });
        });

        return app;
    }

    public static async Task<List<MeasurementAlarmState>> StatesAsync(Guid projectId, AitoDbContext db, AlarmService alarms, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var meas = await db.Measurements.AsNoTracking().Where(m => m.ProjectId == projectId).Select(m => new { m.MeasurementId, m.Code, m.PointId }).ToListAsync(ct);
        var rules = await db.ThresholdRules.AsNoTracking().Where(r => r.ProjectId == projectId && r.Status == AlarmRuleStatuses.Active
            && r.EffectiveFrom <= now && (r.EffectiveTo == null || r.EffectiveTo > now)).Select(r => r.MeasurementId).ToListAsync(ct);
        var ruleSet = rules.ToHashSet();
        var states = await db.AlarmStates.AsNoTracking().Where(s => s.ProjectId == projectId).ToDictionaryAsync(s => s.MeasurementId, ct);
        var open = await db.AlarmEpisodes.AsNoTracking().Where(e => e.ProjectId == projectId && e.Status == "ACTIVE").ToDictionaryAsync(e => e.MeasurementId, ct);
        var polls = await alarms.PollSecondsAsync(meas.Select(m => m.MeasurementId).ToList(), ct);
        return meas.Select(m =>
        {
            states.TryGetValue(m.MeasurementId, out var st);
            open.TryGetValue(m.MeasurementId, out var ep);
            var fresh = Freshness(st?.LastLiveMeasuredAt, polls.GetValueOrDefault(m.MeasurementId, AlarmService.DefaultPollSeconds), now);
            if (ep is not null) return new MeasurementAlarmState(m.MeasurementId, m.Code, m.PointId, "ACTIVE", ep.LevelCode, ep.LevelLabel, ep.EpisodeId, ep.LastMeasuredAt, fresh, null, ep.LevelRank);
            if (!ruleSet.Contains(m.MeasurementId)) return new MeasurementAlarmState(m.MeasurementId, m.Code, m.PointId, AlarmStates.NotConfigured, null, null, null, st?.LastLiveMeasuredAt, fresh, "Chưa cấu hình ngưỡng");
            if (st?.LastLiveState is null) return new MeasurementAlarmState(m.MeasurementId, m.Code, m.PointId, AlarmStates.InsufficientData, null, null, null, null, fresh, "Chưa có số đo để đánh giá");
            // Số liệu quá cũ: không hiển thị "Bình thường" giả (ALM-TC-050)
            if (fresh != "FRESH" && st.LastLiveState == AlarmStates.Normal)
                return new MeasurementAlarmState(m.MeasurementId, m.Code, m.PointId, AlarmStates.InsufficientData, null, null, null, st.LastLiveMeasuredAt, fresh, "Số liệu cũ – chưa đủ căn cứ");
            return new MeasurementAlarmState(m.MeasurementId, m.Code, m.PointId, st.LastLiveState, null, null, null, st.LastLiveMeasuredAt, fresh, null);
        }).ToList();
    }

    /// <summary>Gộp trạng thái các phép đo của một điểm cho bản đồ: cấp cao nhất đang mở; không có quy tắc nào → NOT_CONFIGURED.</summary>
    public static (string State, string? Level, string? Label, string Reason) Combine(IEnumerable<MeasurementAlarmState> list)
    {
        var l = list.ToList();
        if (l.Where(x => x.State == "ACTIVE").OrderByDescending(x => x.Rank).FirstOrDefault() is { } a)
            return ("ACTIVE", a.Level, a.LevelLabel, $"Vượt ngưỡng {a.LevelLabel} – {a.MeasurementCode}");
        if (l.Count == 0 || l.All(x => x.State == AlarmStates.NotConfigured)) return (AlarmStates.NotConfigured, null, null, "Chưa cấu hình ngưỡng");
        if (l.Any(x => x.State == AlarmStates.InsufficientData)) return (AlarmStates.InsufficientData, null, null, "Chưa đủ số liệu hợp lệ/mới để kết luận");
        return (AlarmStates.Normal, null, null, "Không vượt ngưỡng (không đồng nghĩa công trình an toàn)");
    }

    public static string Freshness(DateTimeOffset? last, int pollSeconds, DateTimeOffset now) =>
        last is null ? "NO_DATA" : now - last.Value <= TimeSpan.FromSeconds(3 * Math.Max(pollSeconds, 60)) ? "FRESH" : "STALE";

    internal static async Task<List<AlarmDto>> ToDtos(List<AlarmEpisode> list, Guid me, AitoDbContext db, AlarmService alarms, TimeProvider clock, CancellationToken ct)
    {
        var ids = list.Select(e => e.MeasurementId).Distinct().ToList();
        var meas = await (from m in db.Measurements.AsNoTracking()
                          join p in db.MonitoringPoints.AsNoTracking() on m.PointId equals p.PointId into pj
                          from p in pj.DefaultIfEmpty()
                          where ids.Contains(m.MeasurementId)
                          select new { m.MeasurementId, m.Code, PointId = (Guid?)p.PointId, PointCode = p.Code, PointName = p.Name }).ToDictionaryAsync(x => x.MeasurementId, ct);
        var eids = list.Select(e => e.EpisodeId).ToList();
        var read = (await db.AlarmReadReceipts.AsNoTracking().Where(r => r.AccountId == me && eids.Contains(r.EpisodeId)).Select(r => r.EpisodeId).ToListAsync(ct)).ToHashSet();
        var states = await db.AlarmStates.AsNoTracking().Where(s => ids.Contains(s.MeasurementId)).ToDictionaryAsync(s => s.MeasurementId, ct);
        var polls = await alarms.PollSecondsAsync(ids, ct);
        var now = clock.GetUtcNow();
        return list.Select(e =>
        {
            var m = meas[e.MeasurementId];
            states.TryGetValue(e.MeasurementId, out var st);
            return new AlarmDto(e.EpisodeId, e.MeasurementId, m.Code, m.PointCode, m.PointName, m.PointId, e.Status, e.LevelRank, e.LevelCode, e.LevelLabel,
                e.LastValue, e.LastLimit, e.Unit, e.PeakValue, e.OpenedAt, e.DetectedAt, e.LastMeasuredAt, e.LastReceivedAt, e.ClearedAt, read.Contains(e.EpisodeId),
                Freshness(st?.LastLiveMeasuredAt, polls.GetValueOrDefault(e.MeasurementId, AlarmService.DefaultPollSeconds), now));
        }).ToList();
    }

    private static RuleDto Rule(ThresholdRule r, string code) => new(r.RuleId, r.RuleKey, r.Revision, r.MeasurementId, code, r.Unit, r.Phase, AlarmService.Levels(r),
        r.Status, r.EffectiveFrom, r.EffectiveTo, r.CreatedBy, r.CreatedAt, r.SourceDocument, r.Note, r.RevokedReason);
}
