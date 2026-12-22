using System.Security.Cryptography;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Domain.DamSafe;
using AitoGSM.Infrastructure.DamSafe;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.DamSafe;

public sealed record DamConfigRequest(JsonElement Config, string? Reason);
public sealed record RunRequest(string[]? Modules);
public sealed record FieldLogRequest(string Kind, string Text, JsonElement? Checklist, bool TurbidOrMaterial, bool SinkholeOrWetSpot, Guid? EventId);
public sealed record SensorState(Guid MeasurementId, string Role, string? Section, string Point, Guid? PointId, string Unit, DateTimeOffset? Last, double? Value, string Quality,
    double? X, double? Y);
public sealed record ChannelRequest(string Kind, string Target, string Label, int MinRank, bool IsBackup, bool Enabled = true);

/// <summary>
/// AitoDam Safety – menu "Dam Safe" (QĐ Q4 30/11/2026). Ánh xạ OC-API-01…06 (R07.6 ICD): /dam-summary → GET dams; /events; /events/{id}/actions; /analysis/{id} → runs/{id};
/// /reports. ĐỌC: AITOGY hoặc khách hàng được cấp dự án – khách hàng xem ĐẦY ĐỦ lớp công nhân, kỹ sư, quản lý và báo cáo (QĐ Q2). GHI (cấu hình, thao tác sự kiện,
/// nhật ký, kênh thông báo, chạy phân tích): chỉ AITOGY. Mọi phản hồi có schemaVersion + generatedAt (R07.6 ICD).
/// </summary>
public static class DamSafeEndpoints
{
    private const string Schema = "damsafe-1";
    private static readonly JsonSerializerOptions Json = DamSafeConfig.Json;

    private static IResult Ok(object body) => Results.Json(new { schemaVersion = Schema, generatedAt = DateTimeOffset.UtcNow, data = body }, Json);

    public static IEndpointRouteBuilder MapDamSafeEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        // ------------------------------------------------ OC-API-01 tóm tắt đập
        g.MapGet("/projects/{projectId:guid}/damsafe/dams", async (HttpContext http, Guid projectId, AitoDbContext db, DamSafeData data, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var dams = await data.DamsAsync(projectId, ct); var now = clock.GetUtcNow();
            var list = new List<object>();
            foreach (var dam in dams)
            {
                var (_, row, cfg) = await data.DamAsync(projectId, dam.StructureId, ct);
                var open = await db.SafetyEvents.AsNoTracking().Where(e => e.DamId == dam.StructureId && e.Status != EventStatus.Closed && e.Status != EventStatus.DuplicateLinked)
                    .Select(e => new { e.LevelRank, e.LevelLabel, e.Source, e.Status, e.DueAt, e.ConditionActive }).ToListAsync(ct);
                var lastRun = await db.DsRuns.AsNoTracking().Where(r => r.DamId == dam.StructureId).MaxAsync(r => (DateTimeOffset?)r.CalculatedAt, ct);
                // độ mới dữ liệu từng cảm biến được gán (thiếu dữ liệu ≠ an toàn)
                var fresh = new List<SensorState>();
                foreach (var b in cfg.Instruments)
                {
                    var s = await data.SeriesAsync(projectId, b, now.AddDays(-7), now, cfg.StaleHours, ct);
                    fresh.Add(new(b.MeasurementId, b.Role, b.Section, s.PointName ?? s.PointCode ?? s.Code, s.PointId, s.Unit, s.Last, s.Points.LastOrDefault()?.V, s.Quality, b.X, b.Y));
                }
                list.Add(new
                {
                    damId = dam.StructureId, dam.Name, dam.Kind, configRevision = row?.Revision ?? 0, configured = row is not null,
                    openEvents = open.Count, maxLevel = open.Where(o => o.LevelRank > 0).Select(o => (int?)o.LevelRank).Max(),
                    maxLevelLabel = open.Where(o => o.LevelRank > 0).OrderByDescending(o => o.LevelRank).Select(o => o.LevelLabel).FirstOrDefault(),
                    activeConditions = open.Count(o => o.ConditionActive && o.Source == "ALARM"), awaitingVerification = open.Count(o => o.Status is EventStatus.New or EventStatus.Reopened),
                    // Hồ sơ vượt ngưỡng đã hết điều kiện, chờ người xác nhận đóng – KHÔNG đếm là "đang vượt" (A2)
                    clearedAwaiting = open.Count(o => !o.ConditionActive && o.Source == "ALARM"),
                    overdue = open.Count(o => AckEscalation.IsOverdue(o.Status, o.DueAt, now)),
                    dataMissing = fresh.Count(f => f.Quality is "MISSING" or "STALE"), sensors = fresh, lastAnalysis = lastRun,
                    sections = cfg.Sections.Select(s => new { s.Code, s.Name, s.Polygon, s.BaseElevation, s.DrainX, s.DrainEfficiency }), arch = cfg.Arch is not null, // GD-v3 4.3: hàng thoát nước cho mặt cắt đẩy nổi
                });
            }
            return Ok(list);
        });

        // ------------------------------------------------ cấu hình đập (theo từng dự án, từng đập – Q9)
        g.MapGet("/projects/{projectId:guid}/damsafe/dams/{damId:guid}/config", async (HttpContext http, Guid projectId, Guid damId, DamSafeData data, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            return await Guard(http, async () =>
            {
                var (dam, row, cfg) = await data.DamAsync(projectId, damId, ct);
                var history = await db.DamConfigs.AsNoTracking().Where(c => c.DamId == damId).OrderByDescending(c => c.Revision)
                    .Select(c => new { c.Revision, c.RecordedAt, c.CreatedBy, c.ChangeReason }).Take(50).ToListAsync(ct);
                return Ok(new { dam = new { dam.StructureId, dam.Name, dam.Kind, dam.VerticalDatum }, revision = row?.Revision ?? 0, config = cfg, history,
                    roles = DamRoles.All, modules = DsModules.All });
            });
        });
        g.MapPut("/projects/{projectId:guid}/damsafe/dams/{damId:guid}/config", async (HttpContext http, Guid projectId, Guid damId, DamConfigRequest r, DamSafeData data, AitoDbContext db,
            TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            return await Guard(http, async () =>
            {
                var (dam, row, _) = await data.DamAsync(projectId, damId, ct);
                DamSafeConfig cfg;
                try { cfg = JsonSerializer.Deserialize<DamSafeConfig>(r.Config.GetRawText(), Json) ?? throw new JsonException("rỗng"); }
                catch (JsonException ex) { return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Cấu hình không đúng định dạng: " + ex.Message); }
                var errs = await ValidateAsync(cfg with { DamType = dam.Kind }, projectId, db, ct);
                if (errs.Count > 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Cấu hình chưa hợp lệ.", errs);
                var now = clock.GetUtcNow();
                if (row is not null) { var cur = await db.DamConfigs.FirstAsync(c => c.ConfigId == row.ConfigId, ct); cur.SupersededAt = now; }
                var nr = new DamConfig { ConfigId = Guid.CreateVersion7(), ProjectId = projectId, DamId = damId, Revision = (row?.Revision ?? 0) + 1,
                    Config = JsonSerializer.SerializeToDocument(cfg with { DamType = dam.Kind }, Json), RecordedAt = now, CreatedBy = await ActorName(http, db, ct),
                    ChangeReason = string.IsNullOrWhiteSpace(r.Reason) ? "Cập nhật cấu hình" : r.Reason.Trim() };
                db.DamConfigs.Add(nr); await db.SaveChangesAsync(ct);
                return Ok(new { revision = nr.Revision });
            });
        }).AuditWrite("damsafe.config", "dam"); // RS-06
        g.MapGet("/projects/{projectId:guid}/damsafe/measurements", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var rows = await (from m in db.Measurements.AsNoTracking()
                              join q in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals q.QuantityId
                              join p in db.MonitoringPoints.AsNoTracking() on m.PointId equals p.PointId into pj
                              from p in pj.DefaultIfEmpty()
                              where m.ProjectId == projectId
                              orderby p != null ? p.Code : m.Code
                              select new { m.MeasurementId, m.Code, unit = q.CanonicalUnit, dimension = q.Dimension, point = p != null ? p.Name : null, pointCode = p != null ? p.Code : null,
                                  term = p != null ? p.QuantityTerm : null }).ToListAsync(ct);
            return Ok(rows);
        });

        // ------------------------------------------------ chạy phân tích (qua damsafe-worker)
        g.MapPost("/projects/{projectId:guid}/damsafe/dams/{damId:guid}/run", async (HttpContext http, Guid projectId, Guid damId, RunRequest r, AitoDbContext db, DamSafeData data,
            TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            return await Guard(http, async () =>
            {
                await data.DamAsync(projectId, damId, ct);
                if (r.Modules?.Any(m => !DsModules.All.Contains(m)) == true) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Mô-đun không hợp lệ.");
                var job = new ForecastJob { JobId = Guid.CreateVersion7(), ProjectId = projectId, Kind = DamSafeRegistration.JobKind,
                    Payload = JsonSerializer.SerializeToDocument(new { damId, modules = r.Modules }, Json), Status = "QUEUED", CreatedBy = await ActorName(http, db, ct), CreatedAt = clock.GetUtcNow() };
                db.ForecastJobs.Add(job); await db.SaveChangesAsync(ct);
                return Ok(new { job.JobId, job.Status });
            });
        }).AuditWrite("damsafe.run", "dam"); // RS-06
        g.MapGet("/projects/{projectId:guid}/damsafe/jobs/{jobId:guid}", async (HttpContext http, Guid projectId, Guid jobId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var j = await db.ForecastJobs.AsNoTracking().FirstOrDefaultAsync(x => x.JobId == jobId && x.ProjectId == projectId && x.Kind == DamSafeRegistration.JobKind, ct);
            return j is null ? ApiProblem.NotFound(http) : Ok(new { j.JobId, j.Status, j.Progress, j.Error, j.CreatedAt, j.StartedAt, j.FinishedAt });
        });

        // ------------------------------------------------ OC-API-04 kết quả phân tích
        g.MapGet("/projects/{projectId:guid}/damsafe/dams/{damId:guid}/runs", async (HttpContext http, Guid projectId, Guid damId, string? module, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var q = db.DsRuns.AsNoTracking().Where(r => r.DamId == damId && r.ProjectId == projectId);
            if (!string.IsNullOrEmpty(module)) q = q.Where(r => r.Module == module);
            var latest = await q.GroupBy(r => new { r.Module, r.Subject }).Select(g => g.OrderByDescending(r => r.CalculatedAt).First()).ToListAsync(ct);
            return Ok(latest.OrderBy(r => r.Module).ThenBy(r => r.Subject).Select(r => new { r.RunId, r.Module, r.Subject, r.Status, r.AlgorithmVersion, r.ConfigRevision,
                r.CalculatedAt, r.DataFrom, r.DataTo, summary = DamSafeReports.Key(r), r.CreatedBy }));
        });
        g.MapGet("/projects/{projectId:guid}/damsafe/runs/{runId:guid}", async (HttpContext http, Guid projectId, Guid runId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var r = await db.DsRuns.AsNoTracking().FirstOrDefaultAsync(x => x.RunId == runId && x.ProjectId == projectId, ct);
            if (r is null) return ApiProblem.NotFound(http);
            var history = await db.DsRuns.AsNoTracking().Where(x => x.DamId == r.DamId && x.Module == r.Module && x.Subject == r.Subject).OrderByDescending(x => x.CalculatedAt).Take(30)
                .Select(x => new { x.RunId, x.Status, x.CalculatedAt, x.AlgorithmVersion, x.ConfigRevision }).ToListAsync(ct);
            return Ok(new { r.RunId, r.Module, r.Subject, r.Status, r.AlgorithmVersion, r.ConfigRevision, r.InputFingerprint, r.DataFrom, r.DataTo, r.CalculatedAt, r.CreatedBy,
                result = r.Result.RootElement, history });
        });

        // ------------------------------------------------ OC-API-02/03 sự kiện
        g.MapGet("/projects/{projectId:guid}/damsafe/events", async (HttpContext http, Guid projectId, Guid? damId, string? status, string? mechanism, int? minRank, DateTimeOffset? from,
            DateTimeOffset? to, int? page, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var q = db.SafetyEvents.AsNoTracking().Where(e => e.ProjectId == projectId);
            if (damId is { } dm) q = q.Where(e => e.DamId == dm);
            if (status == "OPEN") q = q.Where(e => e.Status != EventStatus.Closed && e.Status != EventStatus.DuplicateLinked);
            else if (!string.IsNullOrEmpty(status)) q = q.Where(e => e.Status == status);
            if (!string.IsNullOrEmpty(mechanism)) q = q.Where(e => e.Mechanism == mechanism);
            if (minRank is { } mr) q = q.Where(e => e.LevelRank >= mr);
            if (from is { } f) q = q.Where(e => e.CreatedAt >= f);
            if (to is { } t) q = q.Where(e => e.CreatedAt < t);
            var total = await q.CountAsync(ct); var pg = Math.Max(1, page ?? 1);
            var rows = await q.OrderByDescending(e => e.Status != EventStatus.Closed).ThenByDescending(e => e.LevelRank).ThenByDescending(e => e.CreatedAt).Skip((pg - 1) * 50).Take(50)
                .Select(e => new { e.EventId, e.DamId, e.Source, e.Mechanism, e.Location, e.PointId, e.AlarmEpisodeId, e.LevelCode, e.LevelRank, e.LevelLabel, e.Status, e.DataQuality, e.Assessment, e.ConditionActive,
                    e.TitleVi, e.MessageVi, e.ActionVi, e.Responsible, e.ObservedAt, e.CreatedAt, e.UpdatedAt, e.DueAt, e.EscalationLevel, e.RuleRevision,
                    // Lần vượt lặp lại (hồ sơ 4.1/4.3): đợt vượt mới gộp vào hồ sơ + hồ sơ lặp cũ đã gộp (A2, 16/12/2026)
                    repeats = db.SafetyEvents.Count(x => x.DuplicateOf == e.EventId) + db.SafetyEventActions.Count(a => a.EventId == e.EventId && a.ActionType == "REPEAT") })
                .ToListAsync(ct);
            var now = clock.GetUtcNow();
            return Ok(new { total, page = pg, rows = rows.Select(r => new { r.EventId, r.DamId, r.Source, r.Mechanism, r.Location, r.PointId, r.AlarmEpisodeId, r.LevelCode, r.LevelRank, r.LevelLabel, r.Status,
                r.DataQuality, r.Assessment, r.ConditionActive, r.TitleVi, r.MessageVi, r.ActionVi, r.Responsible, r.ObservedAt, r.CreatedAt, r.UpdatedAt, r.DueAt,
                r.EscalationLevel, tier = r.EscalationLevel + 1, overdue = AckEscalation.IsOverdue(r.Status, r.DueAt, now), r.RuleRevision, r.repeats }) });
        });
        g.MapGet("/projects/{projectId:guid}/damsafe/events/{eventId:guid}", async (HttpContext http, Guid projectId, Guid eventId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var e = await db.SafetyEvents.AsNoTracking().FirstOrDefaultAsync(x => x.EventId == eventId && x.ProjectId == projectId, ct);
            if (e is null) return ApiProblem.NotFound(http);
            var acts = await db.SafetyEventActions.AsNoTracking().Where(a => a.EventId == eventId).OrderBy(a => a.At)
                .Select(a => new { a.ActionId, a.ActionType, a.Actor, a.FromStatus, a.ToStatus, a.Note, data = a.Data, a.At }).ToListAsync(ct);
            var del = await db.NotifyDeliveries.AsNoTracking().Where(x => x.EventId == eventId).OrderBy(x => x.At).Select(x => new { x.Kind, x.Reason, x.Status, x.Error, x.At, x.Attempt }).ToListAsync(ct);
            var files = await db.DsAttachments.AsNoTracking().Where(a => a.EventId == eventId).Select(a => new { a.AttachmentId, a.FileName, a.ContentType, a.At, a.UploadedBy }).ToListAsync(ct);
            return Ok(new { evt = new { e.EventId, e.DamId, e.Source, e.Mechanism, e.Location, e.PointId, e.AlarmEpisodeId, e.RuleId, e.RuleRevision, e.LevelRank, e.LevelCode, e.LevelLabel,
                e.Status, e.DataQuality, e.Assessment, e.ConditionActive, e.TitleVi, e.MessageVi, e.ActionVi, e.Responsible, evidence = e.Evidence.RootElement, e.ObservedAt, e.CreatedAt,
                e.UpdatedAt, e.DueAt, e.EscalationLevel }, actions = acts, deliveries = del, attachments = files,
                next = EventStatus.All.Where(s => EventStatus.CanMove(e.Status, s)) });
        });
        g.MapPost("/projects/{projectId:guid}/damsafe/events/{eventId:guid}/actions", async (HttpContext http, Guid projectId, Guid eventId, DamSafeEvents.ActionRequest r,
            DamSafeEvents ev, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d; // QĐ Q2: khách hàng chỉ xem
            return await Guard(http, async () => { var e = await ev.ActAsync(projectId, eventId, r, await ActorName(http, db, ct), ct); return Ok(new { e.EventId, e.Status }); });
        }).AuditWrite("damsafe.event.action", "damsafe_event"); // RS-06

        // ------------------------------------------------ nhật ký ca, kiểm tra hiện trường, tệp
        g.MapGet("/projects/{projectId:guid}/damsafe/dams/{damId:guid}/fieldlogs", async (HttpContext http, Guid projectId, Guid damId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var rows = await db.FieldLogs.AsNoTracking().Where(f => f.DamId == damId && f.ProjectId == projectId).OrderByDescending(f => f.At).Take(200)
                .Select(f => new { f.EntryId, f.EventId, f.Kind, f.Author, f.Text, checklist = f.Checklist, f.TurbidOrMaterial, f.SinkholeOrWetSpot, f.At }).ToListAsync(ct);
            return Ok(rows);
        });
        g.MapPost("/projects/{projectId:guid}/damsafe/dams/{damId:guid}/fieldlogs", async (HttpContext http, Guid projectId, Guid damId, FieldLogRequest r, AitoDbContext db, DamSafeData data,
            TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            return await Guard(http, async () =>
            {
                await data.DamAsync(projectId, damId, ct);
                if (r.Kind is not ("SHIFT" or "FIELD_CHECK") || string.IsNullOrWhiteSpace(r.Text) || r.Text.Length > 4000) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Nhập nội dung (≤ 4000 ký tự).");
                var f = new FieldLog { EntryId = Guid.CreateVersion7(), ProjectId = projectId, DamId = damId, EventId = r.EventId, Kind = r.Kind, Author = await ActorName(http, db, ct), Text = r.Text.Trim(),
                    Checklist = r.Checklist is { } c ? JsonDocument.Parse(c.GetRawText()) : null, TurbidOrMaterial = r.TurbidOrMaterial, SinkholeOrWetSpot = r.SinkholeOrWetSpot, At = clock.GetUtcNow() };
                db.FieldLogs.Add(f); await db.SaveChangesAsync(ct);
                return Ok(new { f.EntryId });
            });
        }).AuditWrite("damsafe.fieldlog.create", "dam"); // RS-06
        g.MapPost("/projects/{projectId:guid}/damsafe/attachments", async (HttpContext http, Guid projectId, Guid? eventId, Guid? entryId, IFormFile file, AitoDbContext db, TimeProvider clock,
            CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            if (file.Length is 0 or > 8 * 1024 * 1024) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Tệp phải từ 1 byte tới 8 MB.");
            if (!(file.ContentType.StartsWith("image/", StringComparison.Ordinal) || file.ContentType == "application/pdf")) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chỉ nhận ảnh hoặc PDF.");
            if (eventId is { } ev && !await db.SafetyEvents.AnyAsync(e => e.EventId == ev && e.ProjectId == projectId, ct)) return ApiProblem.NotFound(http);
            using var ms = new MemoryStream(); await file.CopyToAsync(ms, ct); var bytes = ms.ToArray();
            var a = new DsAttachment { AttachmentId = Guid.CreateVersion7(), ProjectId = projectId, EventId = eventId, EntryId = entryId, FileName = Path.GetFileName(file.FileName),
                ContentType = file.ContentType, Bytes = bytes, Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)), UploadedBy = await ActorName(http, db, ct), At = clock.GetUtcNow() };
            db.DsAttachments.Add(a); await db.SaveChangesAsync(ct);
            return Ok(new { a.AttachmentId, a.Sha256 });
        }).AuditWrite("damsafe.attachment.create", "damsafe_attachment").DisableAntiforgery(); // RS-06
        g.MapGet("/projects/{projectId:guid}/damsafe/attachments/{id:guid}", async (HttpContext http, Guid projectId, Guid id, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var a = await db.DsAttachments.AsNoTracking().FirstOrDefaultAsync(x => x.AttachmentId == id && x.ProjectId == projectId, ct);
            return a is null ? ApiProblem.NotFound(http) : Results.File(a.Bytes, a.ContentType, a.FileName);
        });

        // ------------------------------------------------ kênh thông báo (Email + Telegram – Q6)
        g.MapGet("/projects/{projectId:guid}/damsafe/channels", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            return Ok(await db.NotifyChannels.AsNoTracking().Where(c => c.ProjectId == projectId).OrderBy(c => c.IsBackup).ThenBy(c => c.Label).ToListAsync(ct));
        });
        g.MapPost("/projects/{projectId:guid}/damsafe/channels", async (HttpContext http, Guid projectId, ChannelRequest r, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            if (r.Kind is not ("EMAIL" or "TELEGRAM") || string.IsNullOrWhiteSpace(r.Target) || string.IsNullOrWhiteSpace(r.Label))
                return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Nhập loại (EMAIL/TELEGRAM), địa chỉ nhận và tên kênh.");
            if (r.Kind == "EMAIL" && !MimeKit.MailboxAddress.TryParse(r.Target.Trim(), out _)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Địa chỉ email không hợp lệ.");
            var c = new NotifyChannel { ChannelId = Guid.CreateVersion7(), ProjectId = projectId, Kind = r.Kind, Target = r.Target.Trim(), Label = r.Label.Trim(), MinRank = Math.Max(0, r.MinRank),
                IsBackup = r.IsBackup, Enabled = r.Enabled, CreatedBy = await ActorName(http, db, ct), CreatedAt = clock.GetUtcNow() };
            db.NotifyChannels.Add(c); await db.SaveChangesAsync(ct);
            return Ok(c);
        }).AuditWrite("damsafe.channel.create", "notify_channel"); // RS-06
        g.MapDelete("/projects/{projectId:guid}/damsafe/channels/{id:guid}", async (HttpContext http, Guid projectId, Guid id, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var c = await db.NotifyChannels.FirstOrDefaultAsync(x => x.ChannelId == id && x.ProjectId == projectId, ct);
            if (c is null) return ApiProblem.NotFound(http);
            c.DeletedAt = clock.GetUtcNow(); await db.SaveChangesAsync(ct);
            return Ok(new { id });
        }).AuditWrite("damsafe.channel.delete", "notify_channel"); // RS-06
        g.MapPost("/projects/{projectId:guid}/damsafe/channels/test", async (HttpContext http, Guid projectId, Guid damId, AitoDbContext db, DamSafeEvents ev, DamSafeData data,
            DamSafeNotifier notifier, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            return await Guard(http, async () =>
            {
                var (_, _, cfg) = await data.DamAsync(projectId, damId, ct);
                var e = await ev.RaiseAnalysisAsync(projectId, damId, "THRESHOLD", "Kiểm tra kênh", $"TEST:{Guid.NewGuid():N}", 0, "Tin THỬ kênh thông báo – không phải sự kiện thật.",
                    JsonDocument.Parse("{}"), cfg, ct);
                var n = await notifier.SendAsync(e, "TEST", true, ct);
                var tracked = await db.SafetyEvents.FirstAsync(x => x.EventId == e.EventId, ct);
                tracked.Status = EventStatus.DuplicateLinked; await db.SaveChangesAsync(ct); // tin thử: không để lại sự kiện mở
                var del = await db.NotifyDeliveries.AsNoTracking().Where(x => x.EventId == e.EventId).Select(x => new { x.Kind, x.Status, x.Error }).ToListAsync(ct);
                return Ok(new { sent = n, deliveries = del });
            });
        }).AuditWrite("damsafe.channel.test", "notify_channel"); // RS-06

        // ------------------------------------------------ OC-API-05/06 báo cáo
        g.MapPost("/projects/{projectId:guid}/damsafe/reports", async (HttpContext http, Guid projectId, DamSafeReports.Request r, DamSafeReports rep, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d; // khách hàng được cung cấp báo cáo đầy đủ (Q2)
            return await Guard(http, async () =>
            {
                var x = await rep.GenerateAsync(projectId, r, await ActorName(http, db, ct), ct);
                return Ok(new { x.ReportId, x.Version, x.Scope, x.Layer, x.Format, x.Sha256, x.GeneratedAt });
            });
        }).DenyDemo(); // RS-05: tài khoản demo (mật khẩu công khai) chỉ xem
        g.MapGet("/projects/{projectId:guid}/damsafe/dams/{damId:guid}/reports", async (HttpContext http, Guid projectId, Guid damId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            return Ok(await db.DsReports.AsNoTracking().Where(x => x.DamId == damId && x.ProjectId == projectId).OrderByDescending(x => x.GeneratedAt).Take(100)
                .Select(x => new { x.ReportId, x.Scope, x.Layer, x.Format, x.PeriodStart, x.PeriodEnd, x.EventId, x.Version, x.GeneratedAt, x.GeneratedBy, x.Sha256 }).ToListAsync(ct));
        });
        g.MapGet("/projects/{projectId:guid}/damsafe/reports/{id:guid}/file", async (HttpContext http, Guid projectId, Guid id, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Read(http, projectId) is { } d) return d;
            var x = await db.DsReports.AsNoTracking().FirstOrDefaultAsync(r => r.ReportId == id && r.ProjectId == projectId, ct);
            if (x is null) return ApiProblem.NotFound(http);
            var name = $"DamSafe_{x.Scope}_{x.Layer}_{x.PeriodStart:yyyyMMdd}_v{x.Version}";
            return x.Format == "DOCX" ? Results.File(x.Content, "application/vnd.openxmlformats-officedocument.wordprocessingml.document", name + ".docx")
                : Results.File(x.Content, "application/pdf", name + ".pdf");
        });
        return app;
    }

    private static async Task<List<string>> ValidateAsync(DamSafeConfig c, Guid projectId, AitoDbContext db, CancellationToken ct)
    {
        var e = new List<string>();
        var ids = c.Instruments.Select(i => i.MeasurementId).Distinct().ToList();
        var have = await db.Measurements.AsNoTracking().Where(m => ids.Contains(m.MeasurementId) && m.ProjectId == projectId).Select(m => m.MeasurementId).ToListAsync(ct);
        foreach (var i in c.Instruments)
        {
            if (!have.Contains(i.MeasurementId)) e.Add($"Phép đo {i.MeasurementId} không thuộc dự án.");
            if (!DamRoles.All.Contains(i.Role)) e.Add($"Vai trò không hợp lệ: {i.Role}.");
            if (i.Role is DamRoles.Piezometer or DamRoles.DrainPiezometer && i.TipElevation is null) e.Add($"Đầu đo áp lực {i.Label ?? i.MeasurementId.ToString()}: nhập cao độ đầu đo (R07.2 T06).");
        }
        if (c.Instruments.GroupBy(i => (i.MeasurementId, i.Role)).Any(g => g.Count() > 1)) e.Add("Một phép đo bị gán trùng vai trò.");
        foreach (var s in c.Sections)
        {
            if (string.IsNullOrWhiteSpace(s.Code)) e.Add("Mặt cắt thiếu mã.");
            if (s.Polygon.Count < 3 || s.Polygon.Any(p => p.Length != 2 || !double.IsFinite(p[0]) || !double.IsFinite(p[1]))) { e.Add($"Mặt cắt {s.Code}: đa giác cần ≥ 3 đỉnh [x, y]."); continue; }
            var (area, _, _) = Stability.Geometry([.. s.Polygon.Select(p => (p[0], p[1]))]);
            if (!(area > 0)) e.Add($"Mặt cắt {s.Code}: đa giác phải ngược chiều kim đồng hồ (diện tích dương).");
            if (!s.Polygon.Any(p => p[0] == 0 && p[1] == 0)) e.Add($"Mặt cắt {s.Code}: gót thượng lưu phải ở (0, 0).");
            if (s.DrainEfficiency is { } de && de is < 0 or > 1) e.Add($"Mặt cắt {s.Code}: hiệu quả thoát nước 0–1.");
            if (s.FrictionDeg is { } f && f is < 0 or >= 90) e.Add($"Mặt cắt {s.Code}: góc ma sát 0–90°.");
            if (!(s.ConcreteUnitWeight > 0)) e.Add($"Mặt cắt {s.Code}: nhập trọng lượng riêng bê tông.");
        }
        if (c.Sections.GroupBy(s => s.Code).Any(g => g.Count() > 1)) e.Add("Trùng mã mặt cắt.");
        if (c.Arch is { } a && !(a.ExtradosRadius > 0 && a.HalfAngleDeg is > 0 and < 90 && a.Height > 0 && a.ThicknessBase > 0 && a.ThicknessCrest > 0 && a.EGpa > 0))
            e.Add("Hình học / vật liệu vòm chưa đủ.");
        if (c.DamType == "DAM_ARCH" && c.Arch is null) e.Add("Đập vòm: cần khai báo mô hình vòm 3D (không dùng lật 2D – R08 P1-07).");
        return e;
    }

    private static async Task<IResult> Guard(HttpContext http, Func<Task<IResult>> f)
    {
        try { return await f(); }
        catch (DamSafeException ex) { return ApiProblem.Of(http, ex.Code == "NOT_FOUND" ? 404 : ex.Code == "REVISION_CONFLICT" ? 409 : 422, ex.Code, ex.Message); }
    }

    private static async Task<IResult?> Read(HttpContext http, Guid projectId)
    {
        var scope = await http.ScopeAsync();
        return scope is null || !scope.CanRead(projectId) ? ApiProblem.NotFound(http) : null;
    }

    private static async Task<IResult?> Admin(HttpContext http)
    {
        var scope = await http.ScopeAsync();
        if (scope is null) return Results.Unauthorized();
        return scope.IsAitogy ? null : ApiProblem.Forbidden(http);
    }

    private static async Task<string> ActorName(HttpContext http, AitoDbContext db, CancellationToken ct)
    {
        var id = http.User.AccountId();
        return await db.Accounts.AsNoTracking().Where(a => a.AccountId == id).Select(a => a.DisplayName).FirstOrDefaultAsync(ct) ?? id.ToString();
    }
}
