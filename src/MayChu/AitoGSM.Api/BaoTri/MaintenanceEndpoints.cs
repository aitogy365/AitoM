using System.Security.Cryptography;
using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Infrastructure.Access;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.BaoTri;

public sealed record MeasureNote(DateTimeOffset? At, string Item, double? Value, string? Unit, string? Source, string? Quality, string? Note);
public sealed record ChecklistItem(string Code, string Label, string? Response, string? Remarks);
/// <summary>Đánh giá ảnh hưởng (REQ-MNT-018/019/020): khoảng nghi vấn, mất giám sát, tác động QA/cảnh báo/báo cáo, cần tính lại – chỉ GHI NHẬN, không tự sửa gì.</summary>
public sealed record ImpactNote(DateTimeOffset? SuspectFrom, DateTimeOffset? SuspectTo, DateTimeOffset? DowntimeFrom, DateTimeOffset? DowntimeTo,
    string? Scope, string? ZeroBaselineCalibration, bool NeedRecalculation, string? Notes);
/// <summary>Trở lại vận hành – độc lập với trạng thái phiếu (REQ-MNT-021/022).</summary>
public sealed record ReturnToServiceNote(string Outcome, string? Restrictions, List<string> Checks, string? Assessor, DateTimeOffset? AssessedAt);
public sealed record CreateWorkOrderRequest(string TargetKind, Guid? TargetId, string? TargetLabel, string Category, string? Priority, string Reason, DateTimeOffset? DueAt,
    string? Assignee, string? SourceKind, Guid? SourceId, string? IdempotencyKey);
public sealed record UpdateWorkOrderRequest(int ExpectedVersion, string? Priority, string? Reason, DateTimeOffset? DueAt, string? Assignee, DateTimeOffset? ActualFrom, DateTimeOffset? ActualTo,
    string? Actions, string? Result, List<MeasureNote>? Before, List<MeasureNote>? After, List<ChecklistItem>? Checklist, ImpactNote? Impact, ReturnToServiceNote? ReturnToService,
    string? FirmwareBefore, string? FirmwareAfter, string? EditReason);
public sealed record TransitionRequest(int ExpectedVersion, string To, string? Reason);
public sealed record PlanRequest(string TargetKind, Guid? TargetId, string? TargetLabel, string Category, int IntervalDays, string IntervalSource, DateOnly StartDate,
    DateOnly? LastCompleted, string? Assignee, bool? Enabled, int? ExpectedVersion);

/// <summary>
/// Menu 13 – Bảo trì R01 (hai thẻ Công việc/Lịch sử). Chỉ AITOGY (MIA-R02: khách hàng không có Bảo trì; mọi ghi từ Viewer bị từ chối – REQ-MNT-029).
/// Không có tác động ẩn: lưu phiếu không đổi cấu hình, mapping, hệ số, zero/baseline, cảnh báo hay số liệu (REQ-MNT-036).
/// </summary>
public static class MaintenanceEndpoints
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static readonly string[] Categories = ["KIEM_TRA", "BAO_DUONG", "XAC_MINH_LOI", "SUA_CHUA", "XAC_NHAN_HIEU_CHUAN", "HIEU_CHUAN_LAI", "THAY_THE", "CAP_NHAT_FIRMWARE", "PHUC_HOI"];
    public static readonly string[] Priorities = ["THAP", "TRUNG_BINH", "CAO"];
    public static readonly string[] TargetKinds = ["SENSOR", "DATALOGGER", "STATION", "OTHER"];
    public static readonly string[] RtsOutcomes = ["DU_DIEU_KIEN", "CO_HAN_CHE", "CHUA_DU"];
    public const long MaxEvidenceBytes = 10 * 1024 * 1024;
    private static readonly Dictionary<string, string> AllowedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".png"] = "image/png", [".pdf"] = "application/pdf", [".txt"] = "text/plain", [".csv"] = "text/csv",
        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
    };

    /// <summary>Checklist gợi ý theo loại – mỗi mục có "Không áp dụng" để không ép kiểm tra bất khả thi (vd. VW chôn sâu, REQ-MNT-012).</summary>
    public static List<ChecklistItem> Template(string category) => (category switch
    {
        "KIEM_TRA" or "BAO_DUONG" => new[] { ("NGUON", "Nguồn điện / ắc quy"), ("DEN", "Đèn trạng thái thiết bị"), ("TRUYEN_THONG", "Kết nối truyền thông"), ("DOC_THU", "Đọc thử số liệu"), ("CAP", "Cáp, đầu nối, chống ẩm"), ("TU", "Tủ, khóa, vệ sinh") },
        "XAC_MINH_LOI" or "SUA_CHUA" or "PHUC_HOI" => [("HIEN_TUONG", "Mô tả hiện tượng lỗi"), ("NGUYEN_NHAN", "Nguyên nhân xác định"), ("KHAC_PHUC", "Biện pháp khắc phục"), ("DOC_SAU", "Đọc kiểm tra sau khắc phục"), ("DU_LIEU", "Chuỗi số liệu sau can thiệp")],
        "XAC_NHAN_HIEU_CHUAN" or "HIEU_CHUAN_LAI" => [("CHUNG_CHI", "Chứng chỉ hiệu chuẩn (Hồ sơ thiết bị)"), ("SERIAL", "Đúng serial"), ("HE_SO", "Hệ số cập nhật tại mục Hệ số & công thức (nếu có)"), ("DOC_SO_SANH", "Đọc so sánh tham chiếu")],
        "THAY_THE" => [("SERIAL_CU", "Serial cũ – thời điểm tháo"), ("SERIAL_MOI", "Serial mới – thời điểm lắp"), ("GAN_DIEM", "Gán điểm quan trắc qua Điểm quan trắc"), ("ZERO", "Zero/baseline – đánh giá cần lấy lại"), ("DOC_SAU", "Đọc kiểm tra sau thay")],
        "CAP_NHAT_FIRMWARE" => [("PB_TRUOC", "Phiên bản trước"), ("PB_SAU", "Phiên bản sau"), ("HOP_DONG", "Ảnh hưởng định dạng dữ liệu"), ("DOC_SAU", "Đọc kiểm tra sau cập nhật")],
        _ => [("GHI_CHU", "Nội dung kiểm tra")],
    }).Select(x => new ChecklistItem(x.Item1, x.Item2, null, null)).ToList();

    public static IEndpointRouteBuilder MapMaintenanceEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        g.MapGet("/maintenance/checklist-template", (string? category) => Results.Ok(Template(category ?? "")));

        // Đối tượng bảo trì có trong danh mục dự án – không tạo thiết bị vật lý mới (REQ-MNT-001)
        g.MapGet("/projects/{projectId:guid}/maintenance/targets", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http, projectId) is { } d) return d;
            return Results.Ok(await Targets(db, projectId, ct));
        });

        g.MapGet("/projects/{projectId:guid}/maintenance/work-orders", async (HttpContext http, Guid projectId, string? status, string? category, string? q, string? due,
            int? page, int? size, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http, projectId) is { } d) return d;
            var now = clock.GetUtcNow();
            var all = db.WorkOrders.AsNoTracking().Where(w => w.ProjectId == projectId);
            var open = all.Where(w => w.Status == WorkOrderStatuses.Todo || w.Status == WorkOrderStatuses.Doing);
            var stats = new
            {
                todo = await all.CountAsync(w => w.Status == WorkOrderStatuses.Todo, ct),
                doing = await all.CountAsync(w => w.Status == WorkOrderStatuses.Doing, ct),
                overdue = await open.CountAsync(w => w.DueAt != null && w.DueAt < now, ct),
                awaitingRts = (await all.Where(w => w.Status == WorkOrderStatuses.Done).Select(w => w.ReturnToService).ToListAsync(ct))
                    .Count(r => r is null || r.RootElement.GetProperty("outcome").GetString() != "DU_DIEU_KIEN"),
            };
            var f = all;
            if (status is { Length: > 0 }) f = f.Where(w => w.Status == status);
            else f = f.Where(w => w.Status != WorkOrderStatuses.Cancelled && w.Status != WorkOrderStatuses.Done); // thẻ Công việc: việc còn mở
            if (category is { Length: > 0 }) f = f.Where(w => w.Category == category);
            if (due == "overdue") f = f.Where(w => w.DueAt != null && w.DueAt < now);
            if (due == "soon") f = f.Where(w => w.DueAt != null && w.DueAt >= now && w.DueAt < now.AddDays(14));
            if (q is { Length: > 0 }) { var k = q.Trim().ToLower(); f = f.Where(w => w.Code.ToLower().Contains(k) || w.TargetLabel.ToLower().Contains(k) || (w.TargetSerial != null && w.TargetSerial.ToLower().Contains(k))); }
            var sz = Math.Clamp(size ?? 50, 1, 200); var pg = Math.Max(1, page ?? 1);
            var total = await f.CountAsync(ct);
            var items = await f.OrderBy(w => w.DueAt == null).ThenBy(w => w.DueAt).ThenByDescending(w => w.CreatedAt).Skip((pg - 1) * sz).Take(sz)
                .Select(w => new { w.WorkOrderId, w.Code, w.TargetKind, w.TargetLabel, w.TargetSerial, w.Category, w.Priority, w.DueAt, w.Status, w.Assignee, w.SourceKind, w.Version,
                    overdue = w.DueAt != null && w.DueAt < now && (w.Status == WorkOrderStatuses.Todo || w.Status == WorkOrderStatuses.Doing) }).ToListAsync(ct);
            return Results.Ok(new { stats, total, page = pg, size = sz, items });
        });

        g.MapGet("/maintenance/work-orders/{id:guid}", async (HttpContext http, Guid id, AitoDbContext db, CancellationToken ct) =>
        {
            var w = await db.WorkOrders.AsNoTracking().SingleOrDefaultAsync(x => x.WorkOrderId == id, ct);
            if (w is null) return ApiProblem.NotFound(http);
            if (await Admin(http, w.ProjectId) is { } d) return d;
            var ev = await db.MaintenanceEvidence.AsNoTracking().Where(e => e.WorkOrderId == id).OrderBy(e => e.UploadedAt)
                .Select(e => new { e.EvidenceId, e.Kind, e.FileName, e.ContentType, e.Size, e.Sha256, e.CapturedAt, e.UploadedAt, e.UploadedBy, e.Note }).ToListAsync(ct);
            var audit = await db.AuditEvents.AsNoTracking().Where(a => a.TargetId == id).OrderBy(a => a.At)
                .Select(a => new { a.At, a.Actor, a.Action, detail = a.Detail }).ToListAsync(ct);
            return Results.Ok(new { workOrder = Dto(w), evidence = ev, audit = audit.Select(a => new { a.At, a.Actor, a.Action, detail = a.detail?.RootElement.Clone() }) });
        });

        g.MapPost("/projects/{projectId:guid}/maintenance/work-orders", async (HttpContext http, Guid projectId, CreateWorkOrderRequest r, AitoDbContext db, AccessService svc,
            TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http, projectId) is { } d) return d;
            var errors = new List<string>();
            if (!Categories.Contains(r.Category)) errors.Add("Loại công việc không hợp lệ.");
            if (r.Priority is { } pr && !Priorities.Contains(pr)) errors.Add("Độ ưu tiên không hợp lệ.");
            if (string.IsNullOrWhiteSpace(r.Reason)) errors.Add("Cần nêu mục tiêu/lý do công việc.");
            var target = await ResolveTarget(db, projectId, r.TargetKind, r.TargetId, r.TargetLabel, ct);
            if (target.Error is { } te) errors.Add(te);
            // Tạo từ cảnh báo: sự kiện phải thuộc CHÍNH dự án; khóa chống trùng mặc định theo sự kiện (REQ-MNT-008/032)
            if (r.SourceKind == "ALARM")
            {
                var ep = r.SourceId is { } sid ? await db.AlarmEpisodes.AsNoTracking().SingleOrDefaultAsync(e => e.EpisodeId == sid, ct) : null;
                if (ep is null || ep.ProjectId != projectId) errors.Add("Sự kiện cảnh báo không thuộc dự án.");
            }
            if (errors.Count > 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chưa tạo được công việc.", errors);
            var key = string.IsNullOrWhiteSpace(r.IdempotencyKey) ? (r.SourceKind is { } sk && r.SourceId is { } si ? $"{sk}:{si}:{r.Category}" : Guid.NewGuid().ToString("N")) : r.IdempotencyKey.Trim();
            var existing = await db.WorkOrders.AsNoTracking().SingleOrDefaultAsync(w => w.ProjectId == projectId && w.IdempotencyKey == key, ct);
            if (existing is not null) return Results.Ok(Dto(existing)); // gọi lặp → cùng một phiếu
            var w = await NewWorkOrder(db, projectId, target, r.Category, r.Priority ?? "TRUNG_BINH", r.Reason.Trim(), r.DueAt, r.Assignee, r.SourceKind, r.SourceId, null, key,
                Actor(http), clock.GetUtcNow(), ct);
            svc.Audit(Actor(http), "work_order.create", "work_order", w.WorkOrderId, projectId, new { w.Code, w.Category, w.TargetLabel, w.SourceKind, w.SourceId }, http.TraceIdentifier);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException) // tạo đồng thời cùng khóa → trả phiếu đã có
            {
                db.ChangeTracker.Clear();
                var again = await db.WorkOrders.AsNoTracking().SingleOrDefaultAsync(x => x.ProjectId == projectId && x.IdempotencyKey == key, ct);
                return again is null ? ApiProblem.Of(http, 409, "DUPLICATE_REQUEST", "Trùng mã phiếu – thử lại.") : Results.Ok(Dto(again));
            }
            return Results.Created($"/api/v1/maintenance/work-orders/{w.WorkOrderId}", Dto(w));
        });

        g.MapPut("/maintenance/work-orders/{id:guid}", async (HttpContext http, Guid id, UpdateWorkOrderRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            var w = await db.WorkOrders.SingleOrDefaultAsync(x => x.WorkOrderId == id, ct);
            if (w is null) return ApiProblem.NotFound(http);
            if (await Admin(http, w.ProjectId) is { } d) return d;
            if (w.Version != r.ExpectedVersion) return Conflict(http);
            if (w.Status == WorkOrderStatuses.Cancelled) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Phiếu đã hủy – chỉ tra cứu.");
            if (w.Status == WorkOrderStatuses.Done && string.IsNullOrWhiteSpace(r.EditReason)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Sửa phiếu đã hoàn thành cần lý do.");
            var errors = new List<string>();
            if (r.Priority is { } pr && !Priorities.Contains(pr)) errors.Add("Độ ưu tiên không hợp lệ.");
            if (r.ReturnToService is { } rts && !RtsOutcomes.Contains(rts.Outcome)) errors.Add("Kết quả trở lại vận hành phải là Đủ điều kiện / Có hạn chế / Chưa đủ.");
            if (r.ActualFrom is { } af && r.ActualTo is { } at && at < af) errors.Add("Thời điểm kết thúc trước thời điểm bắt đầu.");
            if (r.ReturnToService is { Outcome: "CO_HAN_CHE" } rr && string.IsNullOrWhiteSpace(rr.Restrictions)) errors.Add("Có hạn chế cần ghi rõ hạn chế còn lại.");
            if (errors.Count > 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Phiếu chưa hợp lệ.", errors);
            var before = Dto(w);
            if (r.Priority is not null) w.Priority = r.Priority;
            if (r.Reason is { Length: > 0 }) w.Reason = r.Reason.Trim();
            w.DueAt = r.DueAt ?? w.DueAt; w.Assignee = r.Assignee ?? w.Assignee; w.ActualFrom = r.ActualFrom ?? w.ActualFrom; w.ActualTo = r.ActualTo ?? w.ActualTo;
            w.Actions = r.Actions ?? w.Actions; w.Result = r.Result ?? w.Result; w.FirmwareBefore = r.FirmwareBefore ?? w.FirmwareBefore; w.FirmwareAfter = r.FirmwareAfter ?? w.FirmwareAfter;
            if (r.Before is not null) w.Before = JsonSerializer.SerializeToDocument(r.Before, Json); // số đo trống = null, không suy ra 0 (TC-MNT-10)
            if (r.After is not null) w.After = JsonSerializer.SerializeToDocument(r.After, Json);
            if (r.Checklist is not null) w.Checklist = JsonSerializer.SerializeToDocument(r.Checklist, Json);
            if (r.Impact is not null) w.Impact = JsonSerializer.SerializeToDocument(r.Impact, Json);
            if (r.ReturnToService is not null) w.ReturnToService = JsonSerializer.SerializeToDocument(r.ReturnToService with { AssessedAt = r.ReturnToService.AssessedAt ?? clock.GetUtcNow() }, Json);
            w.Version++; w.UpdatedAt = clock.GetUtcNow();
            svc.Audit(Actor(http), "work_order.update", "work_order", id, w.ProjectId, new { before, after = Dto(w), reason = r.EditReason }, http.TraceIdentifier);
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Conflict(http); }
            return Results.Ok(Dto(w));
        });

        // Chuyển trạng thái: Cần thực hiện → Đang thực hiện → Hoàn thành; Hủy cần lý do. Hoàn thành KHÔNG tự xác nhận trở lại vận hành (REQ-MNT-010/021).
        g.MapPost("/maintenance/work-orders/{id:guid}/transition", async (HttpContext http, Guid id, TransitionRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            var w = await db.WorkOrders.SingleOrDefaultAsync(x => x.WorkOrderId == id, ct);
            if (w is null) return ApiProblem.NotFound(http);
            if (await Admin(http, w.ProjectId) is { } d) return d;
            if (w.Version != r.ExpectedVersion) return Conflict(http);
            var ok = (w.Status, r.To) switch
            {
                (WorkOrderStatuses.Todo, WorkOrderStatuses.Doing) or (WorkOrderStatuses.Doing, WorkOrderStatuses.Done) or (WorkOrderStatuses.Todo, WorkOrderStatuses.Done) => true,
                (WorkOrderStatuses.Todo or WorkOrderStatuses.Doing, WorkOrderStatuses.Cancelled) => true,
                _ => false,
            };
            if (!ok) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chuyển trạng thái không hợp lệ.");
            if (r.To == WorkOrderStatuses.Cancelled && string.IsNullOrWhiteSpace(r.Reason)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Hủy phiếu cần lý do.");
            var now = clock.GetUtcNow();
            var from = w.Status;
            w.Status = r.To;
            if (r.To == WorkOrderStatuses.Doing) w.ActualFrom ??= now;
            if (r.To == WorkOrderStatuses.Done)
            {
                w.ActualFrom ??= now; w.ActualTo ??= now;
                if (w.PlanId is { } pid && await db.MaintenancePlans.SingleOrDefaultAsync(p => p.PlanId == pid, ct) is { } plan) // cập nhật lần gần nhất của kế hoạch
                {
                    plan.LastCompleted = DateOnly.FromDateTime(w.ActualTo!.Value.UtcDateTime); plan.Version++;
                }
            }
            if (r.To == WorkOrderStatuses.Cancelled) w.CancelReason = r.Reason!.Trim();
            w.Version++; w.UpdatedAt = now;
            svc.Audit(Actor(http), "work_order.transition", "work_order", id, w.ProjectId, new { from, to = r.To, reason = r.Reason }, http.TraceIdentifier);
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Conflict(http); }
            return Results.Ok(Dto(w));
        });

        // Bằng chứng: lưu tách khỏi phiếu, giới hạn 10 MB, chỉ loại tệp cho phép + kiểm chữ ký tệp; tải về kiểm quyền theo dự án (REQ-MNT-023, TC-MNT-44/45)
        g.MapPost("/maintenance/work-orders/{id:guid}/evidence", async (HttpContext http, Guid id, [FromForm] IFormFile file, [FromForm] string kind, [FromForm] string? note,
            [FromForm] DateTimeOffset? capturedAt, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            var w = await db.WorkOrders.AsNoTracking().SingleOrDefaultAsync(x => x.WorkOrderId == id, ct);
            if (w is null) return ApiProblem.NotFound(http);
            if (await Admin(http, w.ProjectId) is { } d) return d;
            if (file.Length is 0 or > MaxEvidenceBytes) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Tệp rỗng hoặc lớn hơn 10 MB.");
            var ext = Path.GetExtension(file.FileName);
            if (!AllowedTypes.TryGetValue(ext, out var ctype)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chỉ nhận ảnh JPG/PNG, PDF, TXT/CSV, Word, Excel.");
            using var ms = new MemoryStream(); await file.CopyToAsync(ms, ct);
            var bytes = ms.ToArray();
            if (!SignatureOk(ext, bytes)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Nội dung tệp không khớp phần mở rộng.");
            var e = new MaintenanceEvidence
            {
                EvidenceId = Guid.CreateVersion7(), WorkOrderId = id, ProjectId = w.ProjectId, Kind = string.IsNullOrWhiteSpace(kind) ? "KHAC" : kind.Trim(),
                FileName = AitoMonitoring.Domain.Reporting.ReportPeriod.SafeFileName(Path.GetFileNameWithoutExtension(file.FileName), "bang-chung", ext.TrimStart('.').ToLowerInvariant()),
                ContentType = ctype, Size = bytes.Length, Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)), Content = bytes,
                CapturedAt = capturedAt, UploadedAt = clock.GetUtcNow(), UploadedBy = Actor(http), Note = note?.Trim(),
            };
            db.MaintenanceEvidence.Add(e);
            svc.Audit(Actor(http), "work_order.evidence", "work_order", id, w.ProjectId, new { e.EvidenceId, e.FileName, e.Size, e.Sha256, e.Kind }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { e.EvidenceId, e.FileName, e.Size, e.Sha256 });
        }).DisableAntiforgery();

        g.MapGet("/maintenance/evidence/{id:guid}", async (HttpContext http, Guid id, AitoDbContext db, CancellationToken ct) =>
        {
            var e = await db.MaintenanceEvidence.AsNoTracking().SingleOrDefaultAsync(x => x.EvidenceId == id, ct);
            if (e is null) return ApiProblem.NotFound(http);
            if (await Admin(http, e.ProjectId) is { } d) return d; // biết evidenceId vẫn bị từ chối nếu không có quyền dự án
            return Results.File(e.Content, e.ContentType, e.FileName);
        });

        // Lịch sử theo đối tượng/serial: phiếu (kể cả đã hủy) + lắp/tháo cảm biến – serial cũ vẫn truy được sau khi thay (REQ-MNT-024)
        g.MapGet("/projects/{projectId:guid}/maintenance/history", async (HttpContext http, Guid projectId, string? q, Guid? targetId, DateTimeOffset? from, DateTimeOffset? to,
            AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http, projectId) is { } d) return d;
            var f = db.WorkOrders.AsNoTracking().Where(w => w.ProjectId == projectId);
            if (targetId is { } tid) f = f.Where(w => w.TargetId == tid);
            if (q is { Length: > 0 }) { var k = q.Trim().ToLower(); f = f.Where(w => w.Code.ToLower().Contains(k) || w.TargetLabel.ToLower().Contains(k) || (w.TargetSerial != null && w.TargetSerial.ToLower().Contains(k))); }
            if (from is { } fr) f = f.Where(w => (w.ActualTo ?? w.UpdatedAt) >= fr);
            if (to is { } t2) f = f.Where(w => w.CreatedAt <= t2);
            var orders = await f.OrderByDescending(w => w.ActualTo ?? w.UpdatedAt).Take(500).ToListAsync(ct);
            var installs = await (from i in db.InstallationVersions.AsNoTracking()
                                  join s in db.PhysicalSensors.AsNoTracking() on i.SensorId equals s.SensorId
                                  join p in db.MonitoringPoints.AsNoTracking() on i.PointId equals p.PointId
                                  where p.ProjectId == projectId && i.SupersededAt == null && (targetId == null || i.SensorId == targetId)
                                  select new { i.SensorId, s.SerialNumber, s.ModelCode, PointCode = p.Code, i.EffectiveFrom, i.EffectiveTo }).ToListAsync(ct);
            if (q is { Length: > 0 }) { var k = q.Trim().ToLower(); installs = installs.Where(x => x.SerialNumber.ToLower().Contains(k) || x.PointCode.ToLower().Contains(k)).ToList(); }
            var timeline = orders.Select(w => new { at = w.ActualTo ?? w.ActualFrom ?? w.CreatedAt, kind = "WORK_ORDER", w.WorkOrderId, w.Code, w.Category, w.Status, w.TargetLabel, w.TargetSerial,
                    rts = w.ReturnToService?.RootElement.GetProperty("outcome").GetString(), text = w.Result ?? w.Reason, cancel = w.CancelReason })
                .Cast<object>()
                .Concat(installs.SelectMany(x => new[] { (object)new { at = x.EffectiveFrom, kind = "INSTALL", serial = x.SerialNumber, x.ModelCode, point = x.PointCode },
                    }.Concat(x.EffectiveTo is { } et ? [new { at = et, kind = "REMOVE", serial = x.SerialNumber, x.ModelCode, point = x.PointCode }] : Array.Empty<object>())))
                .OrderByDescending(x => (DateTimeOffset)x.GetType().GetProperty("at")!.GetValue(x)!).ToList();
            return Results.Ok(timeline);
        });

        // ---------- kế hoạch định kỳ
        g.MapGet("/projects/{projectId:guid}/maintenance/plans", async (HttpContext http, Guid projectId, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http, projectId) is { } d) return d;
            var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
            var plans = await db.MaintenancePlans.AsNoTracking().Where(p => p.ProjectId == projectId).OrderBy(p => p.TargetLabel).ToListAsync(ct);
            return Results.Ok(plans.Select(p => new { p.PlanId, p.TargetKind, p.TargetId, p.TargetLabel, p.Category, p.IntervalDays, p.IntervalSource, p.StartDate, p.LastCompleted,
                nextDue = NextDue(p), dueRule = $"{(p.LastCompleted is null ? "Ngày bắt đầu" : "Lần gần nhất")} + {p.IntervalDays} ngày", overdue = NextDue(p) < today, p.Assignee, p.Enabled, p.Version }));
        });

        g.MapPost("/projects/{projectId:guid}/maintenance/plans", async (HttpContext http, Guid projectId, PlanRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http, projectId) is { } d) return d;
            var target = await ResolveTarget(db, projectId, r.TargetKind, r.TargetId, r.TargetLabel, ct);
            var errors = new List<string>();
            if (target.Error is { } te) errors.Add(te);
            if (!Categories.Contains(r.Category)) errors.Add("Loại công việc không hợp lệ.");
            if (r.IntervalDays is < 1 or > 3660) errors.Add("Chu kỳ 1–3660 ngày.");
            if (string.IsNullOrWhiteSpace(r.IntervalSource)) errors.Add("Ghi nguồn của chu kỳ (hướng dẫn hãng, tiêu chuẩn, yêu cầu dự án…).");
            if (errors.Count > 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Kế hoạch chưa hợp lệ.", errors);
            var p = new MaintenancePlan
            {
                PlanId = Guid.CreateVersion7(), ProjectId = projectId, TargetKind = r.TargetKind, TargetId = target.Id, TargetLabel = target.Label, Category = r.Category, IntervalDays = r.IntervalDays,
                IntervalSource = r.IntervalSource.Trim(), StartDate = r.StartDate, LastCompleted = r.LastCompleted, Assignee = r.Assignee, Enabled = r.Enabled ?? true,
                CreatedBy = Actor(http), CreatedAt = clock.GetUtcNow(),
            };
            db.MaintenancePlans.Add(p);
            svc.Audit(Actor(http), "maintenance_plan.create", "maintenance_plan", p.PlanId, projectId, new { p.TargetLabel, p.Category, p.IntervalDays, p.IntervalSource }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { p.PlanId, nextDue = NextDue(p) });
        });

        g.MapPut("/maintenance/plans/{id:guid}", async (HttpContext http, Guid id, PlanRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            var p = await db.MaintenancePlans.SingleOrDefaultAsync(x => x.PlanId == id, ct);
            if (p is null) return ApiProblem.NotFound(http);
            if (await Admin(http, p.ProjectId) is { } d) return d;
            if (r.ExpectedVersion is { } ev && ev != p.Version) return Conflict(http);
            if (r.IntervalDays is < 1 or > 3660 || string.IsNullOrWhiteSpace(r.IntervalSource)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chu kỳ 1–3660 ngày và nguồn chu kỳ là bắt buộc.");
            var before = new { p.IntervalDays, p.IntervalSource, p.StartDate, p.LastCompleted, p.Assignee, p.Enabled };
            p.IntervalDays = r.IntervalDays; p.IntervalSource = r.IntervalSource.Trim(); p.StartDate = r.StartDate; p.LastCompleted = r.LastCompleted ?? p.LastCompleted;
            p.Assignee = r.Assignee; p.Enabled = r.Enabled ?? p.Enabled; p.Version++;
            svc.Audit(Actor(http), "maintenance_plan.update", "maintenance_plan", id, p.ProjectId, new { before, after = new { p.IntervalDays, p.IntervalSource, p.StartDate, p.LastCompleted, p.Assignee, p.Enabled } }, http.TraceIdentifier);
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Conflict(http); }
            return Results.Ok(new { p.PlanId, nextDue = NextDue(p), p.Version });
        });

        // Sinh công việc cho kế hoạch đến hạn trong N ngày – khóa ổn định theo kỳ: PLAN:{planId}:{hạn} → gọi lại không tạo trùng (REQ-MNT-032)
        g.MapPost("/projects/{projectId:guid}/maintenance/plans/generate", async (HttpContext http, Guid projectId, int? days, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http, projectId) is { } d) return d;
            var now = clock.GetUtcNow();
            var horizon = DateOnly.FromDateTime(now.UtcDateTime).AddDays(Math.Clamp(days ?? 14, 0, 365));
            var created = 0;
            foreach (var p in await db.MaintenancePlans.AsNoTracking().Where(x => x.ProjectId == projectId && x.Enabled).ToListAsync(ct))
            {
                var due = NextDue(p);
                if (due > horizon) continue;
                var key = $"PLAN:{p.PlanId}:{due:yyyy-MM-dd}";
                if (await db.WorkOrders.AnyAsync(w => w.ProjectId == projectId && w.IdempotencyKey == key, ct)) continue;
                var w = await NewWorkOrder(db, projectId, (p.TargetId, p.TargetLabel, null, null), p.Category, "TRUNG_BINH", $"Định kỳ {p.IntervalDays} ngày – {p.IntervalSource}",
                    new DateTimeOffset(due.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), p.Assignee, "PLAN", p.PlanId, p.PlanId, key, Actor(http), now, ct, p.TargetKind);
                svc.Audit(Actor(http), "work_order.create", "work_order", w.WorkOrderId, projectId, new { w.Code, plan = p.PlanId, due }, http.TraceIdentifier);
                await db.SaveChangesAsync(ct);
                created++;
            }
            return Results.Ok(new { created });
        });

        return app;
    }

    // ------------------------------------------------------------------ tiện ích
    public static DateOnly NextDue(MaintenancePlan p) => (p.LastCompleted ?? p.StartDate.AddDays(-p.IntervalDays)).AddDays(p.IntervalDays);

    private static IResult Conflict(HttpContext http) => ApiProblem.Of(http, 409, "VERSION_CONFLICT", "Phiếu vừa được người khác cập nhật – tải lại để xem thay đổi trước khi lưu.");

    private static string Actor(HttpContext http) => http.User.AccountId().ToString();

    private static async Task<IResult?> Admin(HttpContext http, Guid projectId)
    {
        var scope = await http.ScopeAsync();
        if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
        return scope.IsAitogy ? null : ApiProblem.Forbidden(http);
    }

    public sealed record TargetDto(string Kind, Guid Id, string Label, string? Serial, string? Point);

    public static async Task<List<TargetDto>> Targets(AitoDbContext db, Guid projectId, CancellationToken ct)
    {
        var sensors = await (from i in db.InstallationVersions.AsNoTracking()
                             join s in db.PhysicalSensors.AsNoTracking() on i.SensorId equals s.SensorId
                             join p in db.MonitoringPoints.AsNoTracking() on i.PointId equals p.PointId
                             where p.ProjectId == projectId && i.SupersededAt == null
                             select new { s.SensorId, s.Manufacturer, s.ModelCode, s.SerialNumber, PointCode = p.Code, i.EffectiveTo }).ToListAsync(ct);
        var loggers = await (from a in db.StationDeviceAssignments.AsNoTracking()
                             join st in db.Stations.AsNoTracking() on a.StationId equals st.StationId
                             join d in db.Dataloggers.AsNoTracking() on a.DeviceId equals d.DataloggerId
                             where st.ProjectId == projectId && a.DeviceKind == "DATALOGGER" && a.SupersededAt == null
                             select new { d.DataloggerId, d.Manufacturer, d.ModelCode, d.SerialNumber, Station = st.Code }).Distinct().ToListAsync(ct);
        var stations = await db.Stations.AsNoTracking().Where(s => s.ProjectId == projectId).Select(s => new { s.StationId, s.Code, s.Name }).ToListAsync(ct);
        return sensors.GroupBy(s => s.SensorId).Select(g => g.OrderBy(x => x.EffectiveTo == null ? 0 : 1).First())
                .Select(s => new TargetDto("SENSOR", s.SensorId, $"{s.Manufacturer} {s.ModelCode}", s.SerialNumber, s.PointCode))
            .Concat(loggers.GroupBy(l => l.DataloggerId).Select(g => g.First()).Select(l => new TargetDto("DATALOGGER", l.DataloggerId, $"{l.Manufacturer} {l.ModelCode}", l.SerialNumber, l.Station)))
            .Concat(stations.Select(s => new TargetDto("STATION", s.StationId, $"Trạm {s.Code} – {s.Name}", null, null))).ToList();
    }

    /// <summary>Đối tượng phải thuộc CHÍNH dự án (REQ-MNT-001/029). OTHER (modem, nguồn, tủ… chưa có trong danh mục) chỉ cần nhãn.</summary>
    private static async Task<(Guid? Id, string Label, string? Serial, string? Error)> ResolveTarget(AitoDbContext db, Guid projectId, string kind, Guid? id, string? label, CancellationToken ct)
    {
        if (!TargetKinds.Contains(kind)) return (null, "", null, "Loại đối tượng không hợp lệ.");
        if (kind == "OTHER") return string.IsNullOrWhiteSpace(label) ? (null, "", null, "Nhập tên đối tượng (modem, nguồn, cáp, tủ…).") : (null, label.Trim(), null, null);
        var t = (await Targets(db, projectId, ct)).FirstOrDefault(x => x.Kind == kind && x.Id == id);
        return t is null ? (null, "", null, "Đối tượng không thuộc dự án.") : (t.Id, t.Serial is null ? t.Label : $"{t.Label} – {t.Serial}", t.Serial, null);
    }

    /// <summary>Phiếu bảo trì ĐÃ HOÀN THÀNH cho datalogger (theo số serial) – dùng khi nhập dự án bằng lệnh máy chủ. null = không thấy datalogger.</summary>
    internal static async Task<WorkOrder?> CompletedAsync(AitoDbContext db, Guid projectId, ThietLap.ImportMaintenance m, string actor, DateTimeOffset now, CancellationToken ct)
    {
        m = m with { From = m.From.ToUniversalTime(), To = m.To.ToUniversalTime() }; // timestamptz chỉ nhận UTC
        var t = (await Targets(db, projectId, ct)).FirstOrDefault(x => x.Kind == "DATALOGGER" && x.Serial == m.DataloggerSerial);
        if (t is null) return null;
        if (!Categories.Contains(m.Category)) throw new InvalidOperationException("Loại công việc không hợp lệ: " + m.Category);
        var target = await ResolveTarget(db, projectId, "DATALOGGER", t.Id, null, ct);
        var w = await NewWorkOrder(db, projectId, target, m.Category, "TRUNG_BINH", m.Reason, m.From, m.Assignee, null, null, null,
            $"NHAP:{m.DataloggerSerial}:{m.From:O}", actor, now, ct, "DATALOGGER");
        w.ActualFrom = m.From; w.ActualTo = m.To; w.Actions = m.Actions; w.Result = m.Result; w.Status = WorkOrderStatuses.Done;
        w.Impact = JsonSerializer.SerializeToDocument(new { downtimeFrom = m.From, downtimeTo = m.To, scope = target.Label, needRecalculation = false }, Json);
        w.ReturnToService = JsonSerializer.SerializeToDocument(new { outcome = "DU_DIEU_KIEN", checks = Array.Empty<string>(), assessor = m.Assignee, assessedAt = m.To }, Json);
        return w;
    }

    private static async Task<WorkOrder> NewWorkOrder(AitoDbContext db, Guid projectId, (Guid? Id, string Label, string? Serial, string? Error) t, string category, string priority, string reason,
        DateTimeOffset? due, string? assignee, string? sourceKind, Guid? sourceId, Guid? planId, string key, string actor, DateTimeOffset now, CancellationToken ct, string? kindOverride = null)
    {
        var n = await db.WorkOrders.CountAsync(w => w.ProjectId == projectId, ct) + 1;
        var kind = kindOverride ?? (t.Id is null ? "OTHER" : (await Targets(db, projectId, ct)).First(x => x.Id == t.Id).Kind);
        var serial = t.Serial ?? (t.Id is { } tid ? (await Targets(db, projectId, ct)).FirstOrDefault(x => x.Id == tid)?.Serial : null);
        var w = new WorkOrder
        {
            WorkOrderId = Guid.CreateVersion7(), ProjectId = projectId, Code = $"BT-{now:yyyy}-{n:0000}", TargetKind = kind, TargetId = t.Id, TargetLabel = t.Label, TargetSerial = serial,
            SourceKind = sourceKind ?? "MANUAL", SourceId = sourceId, PlanId = planId, IdempotencyKey = key, Category = category, Priority = priority, Reason = reason, DueAt = due,
            Status = WorkOrderStatuses.Todo, Assignee = assignee, Checklist = JsonSerializer.SerializeToDocument(Template(category), Json), CreatedBy = actor, CreatedAt = now, UpdatedAt = now,
        };
        db.WorkOrders.Add(w);
        return w;
    }

    private static bool SignatureOk(string ext, byte[] b) => ext.ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8,
        ".png" => b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47,
        ".pdf" => b.Length > 4 && b[0] == '%' && b[1] == 'P' && b[2] == 'D' && b[3] == 'F',
        ".xlsx" or ".docx" => b.Length > 4 && b[0] == 'P' && b[1] == 'K',
        _ => !b.Take(4096).Contains((byte)0), // văn bản: không có byte 0
    };

    public static object Dto(WorkOrder w) => new
    {
        w.WorkOrderId, w.ProjectId, w.Code, w.TargetKind, w.TargetId, w.TargetLabel, w.TargetSerial, w.PointId, w.SourceKind, w.SourceId, w.PlanId, w.Category, w.Priority, w.Reason,
        w.DueAt, w.ActualFrom, w.ActualTo, w.Status, w.Assignee, w.Actions, w.Result, w.CancelReason, w.FirmwareBefore, w.FirmwareAfter, w.Version, w.CreatedBy, w.CreatedAt, w.UpdatedAt,
        before = w.Before?.RootElement.Clone(), after = w.After?.RootElement.Clone(), checklist = w.Checklist?.RootElement.Clone(), impact = w.Impact?.RootElement.Clone(),
        returnToService = w.ReturnToService?.RootElement.Clone(),
    };
}
