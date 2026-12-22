using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Access;
using AitoGSM.Domain.Alarms;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Alarms;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AitoGSM.Api.CanhBao;

/// <summary>Mode (GD-4): "DRAFT" lưu nháp · "SUBMIT" gửi phê duyệt · null = luồng cũ (gửi rồi tự duyệt khi không áp dụng tách nhiệm vụ – công cụ nhập, kiểm thử).</summary>
public sealed record CreateRuleRequest(Guid MeasurementId, List<ThresholdLevel> Levels, DateTimeOffset? EffectiveFrom, string? Phase, string? SourceDocument, string? Note, string? Mode = null,
    EscalationPolicy? Escalation = null);
public sealed record RuleDto(Guid RuleId, Guid RuleKey, int Revision, Guid MeasurementId, string MeasurementCode, string Unit, string? Phase, IReadOnlyList<ThresholdLevel> Levels,
    string Status, DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, string CreatedBy, DateTimeOffset CreatedAt, string? SourceDocument, string? Note, string? RevokedReason,
    string? ApprovedBy = null, DateTimeOffset? ApprovedAt = null, EscalationPolicy? Escalation = null);
public sealed record AlarmDto(Guid EpisodeId, Guid MeasurementId, string MeasurementCode, string? PointCode, string? PointName, Guid? PointId, string Status,
    int LevelRank, string Level, string LevelLabel, double? Value, double? Limit, string Unit, double? Peak, DateTimeOffset OpenedAt, DateTimeOffset DetectedAt,
    DateTimeOffset LastMeasuredAt, DateTimeOffset LastReceivedAt, DateTimeOffset? ClearedAt, bool Read, string Freshness,
    // GD-2 (hồ sơ giao diện v3 – 2.1, 4.1): xử lý hồ sơ
    Guid ProjectId = default, string? ProjectName = null, DateTimeOffset? LevelSince = null, DateTimeOffset? AckDueAt = null, bool AwaitingAck = false, int Tier = 0,
    DateTimeOffset? AckedAt = null, string? AckedBy = null, DateTimeOffset? ClosedAt = null, string? ClosedBy = null, string? CloseResult = null, string? CloseCause = null,
    string? CloseOverride = null, int FieldCheckCount = 0,
    // GD-v3 4.1: số lần vượt lặp lại trong hồ sơ (xuống dưới ngưỡng hồi phục rồi vượt lại)
    int RepeatCount = 0);
public sealed record FieldCheckRequest(DateTimeOffset? CheckedAt, double? Value, string? Unit, string? Note);
public sealed record CloseAlarmRequest(string? Result, string? Cause, string? OverrideReason);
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

        // Tạo quy tắc (hoặc revision mới cho phép đo đã có quy tắc). GD-4 (hồ sơ v3 – 4.2): Lưu nháp / Gửi phê duyệt; có hiệu lực khi được duyệt
        // (người duyệt khác người lập khi có ≥ 2 quản trị – như hồ sơ tọa độ). Luồng cũ (không ghi Mode): gửi rồi tự duyệt nếu không vướng tách nhiệm vụ.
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
            errors.AddRange(AlarmEscalation.Validate(r.Escalation));
            if (errors.Count > 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Ngưỡng chưa hợp lệ.", errors);
            var mode = r.Mode?.Trim().ToUpperInvariant();
            if (mode is not (null or "DRAFT" or "SUBMIT")) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Mode phải là DRAFT hoặc SUBMIT.");

            var now = clock.GetUtcNow();
            var from = (r.EffectiveFrom ?? now).ToUniversalTime();
            if (mode is not null)
            {
                // 4.2 (44, 45): căn cứ bắt buộc; hiệu lực không lùi về quá khứ (cho lệch đồng hồ 5 phút)
                if (string.IsNullOrWhiteSpace(r.SourceDocument)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Cần ghi căn cứ (văn bản, điều, bảng).");
                if (from < now.AddMinutes(-5)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Hiệu lực không được lùi về quá khứ.");
            }
            var phase = string.IsNullOrWhiteSpace(r.Phase) ? null : r.Phase.Trim();
            var key = await db.ThresholdRules.AsNoTracking().Where(x => x.MeasurementId == r.MeasurementId && x.Phase == phase)
                .OrderByDescending(x => x.Revision).Select(x => new { x.RuleKey }).FirstOrDefaultAsync(ct);
            var rule = new ThresholdRule
            {
                RuleId = Guid.CreateVersion7(), RuleKey = key?.RuleKey ?? Guid.CreateVersion7(), ProjectId = projectId, MeasurementId = r.MeasurementId,
                Revision = key is null ? 1 : await db.ThresholdRules.Where(x => x.RuleKey == key.RuleKey).MaxAsync(x => x.Revision, ct) + 1,
                Unit = m.CanonicalUnit, Phase = phase, Levels = JsonSerializer.SerializeToDocument(r.Levels, AlarmService.Json),
                Escalation = r.Escalation is null ? null : JsonSerializer.SerializeToDocument(AlarmEscalation.Normalize(r.Escalation), AlarmService.Json),
                SourceDocument = r.SourceDocument?.Trim(), Note = r.Note?.Trim(), Status = mode == "DRAFT" ? AlarmRuleStatuses.Draft : AlarmRuleStatuses.Pending,
                EffectiveFrom = from, CreatedBy = scope.AccountId.ToString(), CreatedAt = now,
            };
            db.ThresholdRules.Add(rule);
            svc.Audit(scope.AccountId.ToString(), mode == "DRAFT" ? "alarm_rule.draft" : "alarm_rule.submit", "threshold_rule", rule.RuleId, projectId,
                new { m.Code, rule.Revision, rule.Unit, r.Levels, rule.EffectiveFrom, rule.SourceDocument, r.Escalation }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            if (mode is null && await SodApplies(db, rule.CreatedBy, scope.AccountId.ToString(), ct) is false)
            {
                var res = await ActivateAsync(http, rule.RuleId, scope.AccountId, db, svc, clock, ct);
                if (res is not null) { db.ThresholdRules.Remove(await db.ThresholdRules.SingleAsync(x => x.RuleId == rule.RuleId, ct)); await db.SaveChangesAsync(ct); return res; }
            }
            var saved = await db.ThresholdRules.AsNoTracking().SingleAsync(x => x.RuleId == rule.RuleId, ct);
            return Results.Created($"/api/v1/alarm-rules/{rule.RuleId}", Rule(saved, m.Code));
        });

        // GD-4: Gửi phê duyệt bản nháp
        g.MapPost("/alarm-rules/{id:guid}/submit", async (HttpContext http, Guid id, AitoDbContext db, AccessService svc, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var r = await db.ThresholdRules.SingleOrDefaultAsync(x => x.RuleId == id, ct);
            if (scope is null || r is null || !scope.CanRead(r.ProjectId)) return ApiProblem.NotFound(http);
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            if (r.Status != AlarmRuleStatuses.Draft) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chỉ gửi duyệt được bản nháp.");
            if (string.IsNullOrWhiteSpace(r.SourceDocument)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Cần ghi căn cứ (văn bản, điều, bảng).");
            r.Status = AlarmRuleStatuses.Pending; r.RevokedReason = null;
            svc.Audit(scope.AccountId.ToString(), "alarm_rule.submit", "threshold_rule", id, r.ProjectId, new { r.Revision }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // GD-4: Phê duyệt – người duyệt phải khác người lập khi có ≥ 2 quản trị; có hiệu lực từ «Hiệu lực từ», bản cũ đóng tại đó (SUPERSEDED).
        g.MapPost("/alarm-rules/{id:guid}/approve", async (HttpContext http, Guid id, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var r = await db.ThresholdRules.AsNoTracking().SingleOrDefaultAsync(x => x.RuleId == id, ct);
            if (scope is null || r is null || !scope.CanRead(r.ProjectId)) return ApiProblem.NotFound(http);
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            if (r.Status != AlarmRuleStatuses.Pending) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chỉ duyệt được bản đang chờ duyệt.");
            if (await SodApplies(db, r.CreatedBy, scope.AccountId.ToString(), ct))
                return ApiProblem.Of(http, 403, "SEPARATION_OF_DUTIES", "Người duyệt phải khác người lập.");
            return await ActivateAsync(http, id, scope.AccountId, db, svc, clock, ct) ?? Results.NoContent();
        });

        // GD-4: Trả lại (bắt buộc lý do) – bản chờ duyệt về nháp
        g.MapPost("/alarm-rules/{id:guid}/reject", async (HttpContext http, Guid id, ReasonBody b, AitoDbContext db, AccessService svc, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var r = await db.ThresholdRules.SingleOrDefaultAsync(x => x.RuleId == id, ct);
            if (scope is null || r is null || !scope.CanRead(r.ProjectId)) return ApiProblem.NotFound(http);
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            if (string.IsNullOrWhiteSpace(b.Reason)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Trả lại cần lý do.");
            if (r.Status != AlarmRuleStatuses.Pending) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chỉ trả lại được bản đang chờ duyệt.");
            r.Status = AlarmRuleStatuses.Draft; r.RevokedReason = "Trả lại: " + b.Reason.Trim();
            svc.Audit(scope.AccountId.ToString(), "alarm_rule.reject", "threshold_rule", id, r.ProjectId, new { reason = b.Reason.Trim() }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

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
            // GD-v3 4.1: cơ chế liên quan (hồ sơ an toàn đập nhận đợt vượt này) + ảnh của các lần kiểm tra hiện trường
            var mechanism = await db.SafetyEvents.AsNoTracking().Where(s => s.AlarmEpisodeId == id).OrderByDescending(s => s.CreatedAt).Select(s => s.Mechanism).FirstOrDefaultAsync(ct);
            var checkIds = await db.AlarmFieldChecks.AsNoTracking().Where(f => f.EpisodeId == id).Select(f => (Guid?)f.CheckId).ToListAsync(ct);
            var photos = await db.DsAttachments.AsNoTracking().Where(a => a.ProjectId == e.ProjectId && a.EventId == null && checkIds.Contains(a.EntryId))
                .OrderBy(a => a.At).Select(a => new { a.AttachmentId, a.EntryId, a.FileName, a.ContentType, a.At }).ToListAsync(ct);
            return Results.Ok(new
            {
                alarm = dto,
                rule = new { rule.RuleId, rule.Revision, rule.Unit, levels = AlarmService.Levels(rule), rule.EffectiveFrom, rule.EffectiveTo, rule.Status, rule.SourceDocument,
                    escalation = Escalation(rule) },
                mechanism,
                transitions = transitions.Select(x => new { x.Seq, x.FromLevel, x.ToLevel, x.ChangedAt, x.DetectedAt, x.Value, x.Limit, x.RuleRevision, x.CauseReadingKey }),
                evaluations = evals.Select(x => new { x.MeasuredAt, x.ReceivedAt, x.Value, x.Unit, x.Quality, x.State, x.Level, x.Limit, x.HistoricalOnly, x.RuleRevision, x.Reason }),
                fieldChecks = await (from f in db.AlarmFieldChecks.AsNoTracking()
                                     join u in db.Accounts.AsNoTracking() on f.CreatedBy equals u.AccountId into uj
                                     from u in uj.DefaultIfEmpty()
                                     where f.EpisodeId == id
                                     orderby f.CheckedAt descending
                                     select new { f.CheckId, f.CheckedAt, f.HandheldValue, f.Unit, f.Note, createdBy = u == null ? null : u.DisplayName, f.CreatedAt }).ToListAsync(ct),
                photos = photos.Select(p => new { p.AttachmentId, checkId = p.EntryId, p.FileName, p.ContentType, p.At }),
            });
        });

        // ---- GD-2 (hồ sơ giao diện v3 – 2.1, 4.1): xử lý hồ sơ. Không đổi cấp kỹ thuật; mọi thao tác ghi nhật ký.
        // Hồ sơ cần xử lý của MỌI dự án tài khoản được xem (Tổng quan «Cần xử lý ngay», chuông, số đỏ trên menu): chưa đóng.
        // GD-v3 1.x/2.1: ?projectId= → chỉ dự án đang chọn (Tổng quan một dự án); không có → mọi dự án được xem («Mở trang Cảnh báo» chế độ tất cả dự án).
        g.MapGet("/alarms/open", async (HttpContext http, Guid? projectId, AitoDbContext db, AlarmService alarms, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (projectId is { } only && !scope.CanRead(only)) return ApiProblem.NotFound(http);
            var list = await db.AlarmEpisodes.AsNoTracking().Where(e => e.ClosedAt == null && (scope.IsAitogy || scope.ViewerProjects.Contains(e.ProjectId))
                    && (projectId == null || e.ProjectId == projectId))
                .OrderByDescending(e => e.LevelRank).ThenBy(e => e.LevelSince ?? e.OpenedAt).Take(500).ToListAsync(ct);
            return Results.Ok(await ToDtos(list, scope.AccountId, db, alarms, clock, ct));
        });

        // Tiếp nhận: mọi người xem được dự án (kể cả khách hàng – chủ đầu tư nhận). Ghi người + giờ, dừng nhắc lặp; bấm lại không đổi người đầu.
        g.MapPost("/alarms/{id:guid}/ack", async (HttpContext http, Guid id, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var e = await db.AlarmEpisodes.SingleOrDefaultAsync(x => x.EpisodeId == id, ct);
            if (scope is null || e is null || !scope.CanRead(e.ProjectId)) return ApiProblem.NotFound(http);
            if (e.ClosedAt is not null) return ApiProblem.Of(http, 409, "CONFLICT", "Hồ sơ đã đóng.");
            if (!AlarmHandling.AwaitingAck(e.LevelRank, e.AckedRank, false)) return Results.NoContent();
            var now = clock.GetUtcNow();
            e.AckedAt = now; e.AckedBy = scope.AccountId; e.AckedRank = e.LevelRank;
            svc.Audit(scope.AccountId.ToString(), "alarm.ack", "alarm_episode", id, e.ProjectId, new { e.LevelCode, overdue = e.AckDueAt < now }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).DenyDemo(); // RS-05: tài khoản demo (mật khẩu công khai) chỉ xem

        // Ghi kiểm tra hiện trường (AITOGY): số đọc cầm tay + ghi chú vào diễn biến hồ sơ.
        g.MapPost("/alarms/{id:guid}/field-checks", async (HttpContext http, Guid id, FieldCheckRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var e = await db.AlarmEpisodes.AsNoTracking().SingleOrDefaultAsync(x => x.EpisodeId == id, ct);
            if (scope is null || e is null || !scope.CanRead(e.ProjectId)) return ApiProblem.NotFound(http);
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            if (string.IsNullOrWhiteSpace(r.Note) && r.Value is null) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Ghi số đọc cầm tay hoặc ghi chú.");
            var now = clock.GetUtcNow();
            var f = new AlarmFieldCheck
            {
                CheckId = Guid.CreateVersion7(), EpisodeId = id, ProjectId = e.ProjectId, CheckedAt = r.CheckedAt ?? now, HandheldValue = r.Value,
                Unit = string.IsNullOrWhiteSpace(r.Unit) ? e.Unit : r.Unit.Trim(), Note = (r.Note ?? "").Trim(), CreatedBy = scope.AccountId, CreatedAt = now,
            };
            db.AlarmFieldChecks.Add(f);
            svc.Audit(scope.AccountId.ToString(), "alarm.field_check", "alarm_episode", id, e.ProjectId, new { f.HandheldValue, f.Unit }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/alarms/{id}", new { f.CheckId });
        });

        // GD-v3 4.1 (34): ảnh của phiếu kiểm tra hiện trường – dùng chung kho tệp hiện trường (ds.attachment, entry_id = mã phiếu), ≤ 8 MB, chỉ ảnh.
        g.MapPost("/alarms/{id:guid}/field-checks/{checkId:guid}/photos", async (HttpContext http, Guid id, Guid checkId, IFormFile file, AitoDbContext db, AccessService svc,
            TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var f = await db.AlarmFieldChecks.AsNoTracking().SingleOrDefaultAsync(x => x.CheckId == checkId && x.EpisodeId == id, ct);
            if (scope is null || f is null || !scope.CanRead(f.ProjectId)) return ApiProblem.NotFound(http);
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            if (file.Length is 0 or > 8 * 1024 * 1024) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Ảnh phải từ 1 byte tới 8 MB.");
            if (!file.ContentType.StartsWith("image/", StringComparison.Ordinal)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chỉ nhận tệp ảnh.");
            if (await db.DsAttachments.CountAsync(a => a.EntryId == checkId && a.EventId == null, ct) >= 10) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Tối đa 10 ảnh mỗi lần kiểm tra.");
            using var ms = new MemoryStream(); await file.CopyToAsync(ms, ct); var bytes = ms.ToArray();
            var who = await db.Accounts.AsNoTracking().Where(a => a.AccountId == scope.AccountId).Select(a => a.DisplayName).FirstOrDefaultAsync(ct) ?? scope.AccountId.ToString();
            var a = new DsAttachment
            {
                AttachmentId = Guid.CreateVersion7(), ProjectId = f.ProjectId, EventId = null, EntryId = checkId, FileName = Path.GetFileName(file.FileName), ContentType = file.ContentType,
                Bytes = bytes, Sha256 = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)), UploadedBy = who, At = clock.GetUtcNow(),
            };
            db.DsAttachments.Add(a);
            svc.Audit(scope.AccountId.ToString(), "alarm.field_check_photo", "alarm_episode", id, f.ProjectId, new { checkId, a.FileName, a.Sha256 }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/alarms/{id}/photos/{a.AttachmentId}", new { a.AttachmentId });
        }).DisableAntiforgery();
        g.MapGet("/alarms/{id:guid}/photos/{photoId:guid}", async (HttpContext http, Guid id, Guid photoId, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var e = await db.AlarmEpisodes.AsNoTracking().SingleOrDefaultAsync(x => x.EpisodeId == id, ct);
            if (scope is null || e is null || !scope.CanRead(e.ProjectId)) return ApiProblem.NotFound(http);
            var checkIds = await db.AlarmFieldChecks.AsNoTracking().Where(f => f.EpisodeId == id).Select(f => (Guid?)f.CheckId).ToListAsync(ct);
            // RS-07: chỉ ảnh thuộc CÙNG dự án với hồ sơ (tệp Dam Safe dự án khác gắn trùng mã lần kiểm tra không lộ sang đây)
            var a = await db.DsAttachments.AsNoTracking().FirstOrDefaultAsync(x => x.AttachmentId == photoId && x.ProjectId == e.ProjectId && x.EventId == null && checkIds.Contains(x.EntryId), ct);
            return a is null ? ApiProblem.NotFound(http) : Results.File(a.Bytes, a.ContentType, a.FileName);
        });

        // Đóng (AITOGY): bắt buộc kết quả xử lý + nguyên nhân; chưa hồi phục (đang ACTIVE) chỉ đóng khi ghi rõ lý do. Số liệu, lịch sử giữ nguyên.
        g.MapPost("/alarms/{id:guid}/close", async (HttpContext http, Guid id, CloseAlarmRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var e = await db.AlarmEpisodes.SingleOrDefaultAsync(x => x.EpisodeId == id, ct);
            if (scope is null || e is null || !scope.CanRead(e.ProjectId)) return ApiProblem.NotFound(http);
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            if (e.ClosedAt is not null) return ApiProblem.Of(http, 409, "CONFLICT", "Hồ sơ đã đóng.");
            if (AlarmHandling.CloseError(e.Status == "CLEARED", r.Result, r.Cause, r.OverrideReason) is { } err) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", err);
            e.ClosedAt = clock.GetUtcNow(); e.ClosedBy = scope.AccountId;
            e.CloseResult = r.Result!.Trim(); e.CloseCause = r.Cause!.Trim(); e.CloseOverride = string.IsNullOrWhiteSpace(r.OverrideReason) ? null : r.OverrideReason.Trim();
            svc.Audit(scope.AccountId.ToString(), "alarm.close", "alarm_episode", id, e.ProjectId,
                new { e.Status, result = e.CloseResult, cause = e.CloseCause, overrideReason = e.CloseOverride }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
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

    /// <summary>Một định nghĩa độ mới cho toàn hệ thống (A1, 16/12/2026) – xem <see cref="DataFreshness"/>.</summary>
    public static string Freshness(DateTimeOffset? last, int pollSeconds, DateTimeOffset now) => DataFreshness.Of(last, pollSeconds, now);

    /// <summary>Tách nhiệm vụ áp dụng khi có ≥ 2 quản trị đang hoạt động và người duyệt chính là người lập (cùng quy tắc với hồ sơ tọa độ).</summary>
    private static async Task<bool> SodApplies(AitoDbContext db, string createdBy, string approver, CancellationToken ct) =>
        createdBy == approver && await db.Accounts.CountAsync(a => a.Role == Roles.AitogyAdmin && a.Status == "active", ct) >= 2;

    /// <summary>Đưa bản chờ duyệt vào hiệu lực: bản đang hiệu lực đóng tại «Hiệu lực từ» (SUPERSEDED); tạo trạng thái theo dõi nếu chưa có. Null = thành công.</summary>
    private static async Task<IResult?> ActivateAsync(HttpContext http, Guid id, Guid approver, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var rule = await db.ThresholdRules.SingleAsync(x => x.RuleId == id, ct);
        var current = await db.ThresholdRules.Where(x => x.MeasurementId == rule.MeasurementId && x.Phase == rule.Phase && x.Status == AlarmRuleStatuses.Active
            && (x.EffectiveTo == null || x.EffectiveTo > rule.EffectiveFrom)).OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync(ct);
        if (current is not null && current.EffectiveFrom >= rule.EffectiveFrom)
            return ApiProblem.Of(http, 409, "TEMPORAL_OVERLAP", "Đã có quy tắc hiệu lực từ cùng thời điểm hoặc muộn hơn – chọn thời điểm hiệu lực sau đó.");
        if (current is not null) { current.EffectiveTo = rule.EffectiveFrom; current.Status = AlarmRuleStatuses.Superseded; }
        rule.Status = AlarmRuleStatuses.Active; rule.ApprovedBy = approver.ToString(); rule.ApprovedAt = now;
        if (!await db.AlarmStates.AnyAsync(s => s.MeasurementId == rule.MeasurementId, ct))
            db.AlarmStates.Add(new AlarmMeasurementState
            {
                MeasurementId = rule.MeasurementId, ProjectId = rule.ProjectId, Tracker = JsonSerializer.SerializeToDocument(new EpisodeState(), AlarmService.Json),
                Watermark = now.AddMinutes(-15), UpdatedAt = now, // đánh giá cả số đo vừa nhận gần đây
            });
        svc.Audit(approver.ToString(), current is null ? "alarm_rule.create" : "alarm_rule.revise", "threshold_rule", rule.RuleId, rule.ProjectId,
            new { rule.Revision, rule.Unit, rule.EffectiveFrom, rule.SourceDocument, approvedBy = approver }, http.TraceIdentifier);
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation })
        {
            return ApiProblem.Of(http, 409, "TEMPORAL_OVERLAP", "Hai quy tắc chồng lấn hiệu lực trên cùng phép đo.");
        }
        return null;
    }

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
        var pids = list.Select(e => e.ProjectId).Distinct().ToList();
        var projects = await db.Projects.AsNoTracking().Where(p => pids.Contains(p.ProjectId)).ToDictionaryAsync(p => p.ProjectId, p => p.Name, ct);
        var people = list.SelectMany(e => new[] { e.AckedBy, e.ClosedBy }).OfType<Guid>().Distinct().ToList();
        var names = await db.Accounts.AsNoTracking().Where(a => people.Contains(a.AccountId)).ToDictionaryAsync(a => a.AccountId, a => a.DisplayName, ct);
        var checks = await db.AlarmFieldChecks.AsNoTracking().Where(f => eids.Contains(f.EpisodeId)).GroupBy(f => f.EpisodeId)
            .Select(x => new { x.Key, N = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var raises = await db.AlarmTransitions.AsNoTracking().Where(t => eids.Contains(t.EpisodeId) && t.FromRank == 0 && t.ToRank > 0).GroupBy(t => t.EpisodeId)
            .Select(x => new { x.Key, N = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        string? Name(Guid? id) => id is { } g && names.TryGetValue(g, out var n) ? n : null;
        return list.Select(e =>
        {
            var m = meas[e.MeasurementId];
            states.TryGetValue(e.MeasurementId, out var st);
            var awaiting = AlarmHandling.AwaitingAck(e.LevelRank, e.AckedRank, e.ClosedAt is not null);
            return new AlarmDto(e.EpisodeId, e.MeasurementId, m.Code, m.PointCode, m.PointName, m.PointId, e.Status, e.LevelRank, e.LevelCode, e.LevelLabel,
                e.LastValue, e.LastLimit, e.Unit, e.PeakValue, e.OpenedAt, e.DetectedAt, e.LastMeasuredAt, e.LastReceivedAt, e.ClearedAt, read.Contains(e.EpisodeId),
                Freshness(st?.LastLiveMeasuredAt, polls.GetValueOrDefault(e.MeasurementId, AlarmService.DefaultPollSeconds), now),
                e.ProjectId, projects.GetValueOrDefault(e.ProjectId), e.LevelSince ?? e.OpenedAt, e.AckDueAt, awaiting,
                awaiting && e.AckDueAt is { } due ? AlarmHandling.Tier(due, now) : 0,
                e.AckedAt, Name(e.AckedBy), e.ClosedAt, Name(e.ClosedBy), e.CloseResult, e.CloseCause, e.CloseOverride, checks.GetValueOrDefault(e.EpisodeId),
                AlarmHandling.RepeatCount(raises.GetValueOrDefault(e.EpisodeId)));
        }).ToList();
    }

    private static RuleDto Rule(ThresholdRule r, string code) => new(r.RuleId, r.RuleKey, r.Revision, r.MeasurementId, code, r.Unit, r.Phase, AlarmService.Levels(r),
        r.Status, r.EffectiveFrom, r.EffectiveTo, r.CreatedBy, r.CreatedAt, r.SourceDocument, r.Note, r.RevokedReason, r.ApprovedBy, r.ApprovedAt, Escalation(r));

    /// <summary>GD-v3 4.2: cấu hình leo thang của quy tắc (chưa khai báo → mặc định).</summary>
    internal static EscalationPolicy Escalation(ThresholdRule r) => AlarmEscalation.Normalize(r.Escalation is null ? null
        : JsonSerializer.Deserialize<EscalationPolicy>(r.Escalation.RootElement.GetRawText(), AlarmService.Json));
}
