using AitoGSM.Domain.Access;
using AitoGSM.Domain.Engineering;
using AitoGSM.Contracts.Devices;
using System.Text.Json;
using System.Text.Json.Nodes;
using AitoGSM.Api.Access;
using AitoGSM.Api.TruyenDuLieu;
using AitoGSM.Domain.Gateway;
using AitoGSM.Domain.Setup;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Engineering;
using AitoGSM.Infrastructure.Gateway;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.Setup;
using AitoGSM.Infrastructure.TimeSeries;
using AitoGSM.Infrastructure.Transfer;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.ThietLap;

// ---------------------------------------------------------------------------------------------------------------------------------
// Thiết lập dự án MỘT LUỒNG (QĐ chủ dự án 26/11/2026): Tạo dự án (thông tin, khách hàng, vị trí, tần suất, truyền về cơ quan)
// → Thêm datalogger → Chọn phương thức truyền tin → Thêm cảm biến → Xem lại & Lưu. Một lần Lưu = một giao dịch: lỗi thì không ghi gì.
// ---------------------------------------------------------------------------------------------------------------------------------

/// <summary>Dự án. Khách hàng: chọn có sẵn (CustomerId) hoặc gõ tên mới (NewCustomerName). Mã dự án bỏ trống = tự đặt theo tên.</summary>
/// <remarks>
/// EffectiveFrom (chủ dự án duyệt 27/11/2026): CHỈ khi tạo dự án MỚI – mọi lắp đặt, hệ số, zero, công thức, ngưỡng, liên kết kênh có hiệu lực từ ngày này
/// (lùi tối đa 13 tháng) để nhập/gửi bù số liệu cũ của datalogger (dự án mẫu 10 tháng, dự án thật có số liệu trước khi lên hệ thống).
/// Bỏ trống = hiệu lực từ lúc lưu như trước. Thời điểm ghi nhận (recorded/approved) vẫn là lúc lưu – không sửa dấu vết.
/// </remarks>
public sealed record PlanProject(Guid? ProjectId, Guid? CustomerId, string? NewCustomerName, string Name, string? Code, string? Timezone, string? Description,
    string? Address, double? Latitude, double? Longitude, int MeasureIntervalSeconds, DateTimeOffset? EffectiveFrom = null);

/// <summary>Truyền về cơ quan quản lý (TT 17/2021, TT 64/2025). Null = không truyền. Cảm biến gửi đi: ô "ký hiệu thông số" của từng cảm biến.</summary>
public sealed record PlanTransfer(string Agency, string Protocol, string Format, string ProvinceCode, string FacilityCode, string StationCode,
    string? Host, int? Port, string? RemotePath, string? Url, string? AuthMode, string? Username, string? Secret, string? EmailTo, string? Separator);

/// <summary>Gateway USR-M300 (Ethernet + 4G, Node-RED). Key: khóa tạm trong bản thiết lập để datalogger tham chiếu (gateway mới chưa có Id).</summary>
/// <remarks>Model: "USR-M300" (mặc định) hoặc "USR-M100" (khôi phục 15/12/2026 – máy chủ hỏi ADL-200A qua MQTT truyền trong suốt).</remarks>
public sealed record PlanGateway(string Key, Guid? GatewayId, string Name, string? Model = null);

/// <summary>Phương thức truyền tin của một datalogger: USR_M300 (cổng COM1/COM2 + ID logger / slave) hoặc COLLECTOR (máy thu thập PC – cổng để trống = gán sau).</summary>
/// Thiết bị tự gửi TCP (VW-RTU, DCT20S): ListenPort = cổng nhận trên máy thu thập, ClockTimezone = múi giờ đồng hồ thiết bị.
/// Z-8AI qua Ethernet (bộ chuyển Z-KEY / RS-485↔TCP, chủ dự án duyệt 26/11/2026 – cách A): Host + TcpPort, SlaveId = địa chỉ Modbus của Z-8AI.
public sealed record PlanConnection(string Kind, string? GatewayKey, string? Port, int? SlaveId, int? BaudRate, string? Parity, int? StopBits, Guid? MachineId,
    int? ListenPort = null, string? ClockTimezone = null, string? Host = null, int? TcpPort = null);

/// <summary>Tín hiệu của cảm biến: kênh theo SỐ KÊNH (datalogger mới chưa có Id kênh). Hệ số, zero, ngưỡng đều không bắt buộc.</summary>
public sealed record PlanSignal(string Code, string? Channel, Dictionary<string, double>? Coefficients, double? ZeroR0, double? ZeroT0, string? Direction,
    double? Yellow, double? Orange, double? Red, PlanSheetCheck? Check = null);

/// <summary>Bảng "Check theo phiếu hiệu chuẩn" của một tín hiệu (29/11/2026): đơn vị số đọc trên phiếu, cột so sánh, số đọc zero nhà máy, các dòng; hoặc lý do bỏ qua.</summary>
public sealed record PlanSheetCheck(string ReadingUnit, string? Basis, double? FactoryZero, List<SheetRow>? Rows, string? SkipReason, Dictionary<string, double>? SheetOnly = null);

public sealed record PlanSensor(Guid? PointId, string Name, string? Serial, string SensorType, string Quantity, string Unit, string Method, double? RangeMin,
    double? RangeMax, double? Lat, double? Lon, double? Elevation, List<PlanSignal> Signals, string? TransferParameter = null, string? QuantityTerm = null);

public sealed record PlanDatalogger(Guid? DataloggerId, string ProfileCode, string Serial, PlanConnection? Connection, List<PlanSensor> Sensors);

public sealed record ProjectPlan(PlanProject Project, PlanTransfer? Transfer, List<PlanGateway>? Gateways, List<PlanDatalogger>? Dataloggers);
/// <summary>GD-4 (5.2): bản thiết lập chờ duyệt (danh sách).</summary>
public sealed record SetupChangeDto(Guid ChangeId, string Summary, string Status, Guid CreatedBy, string? CreatedByName, DateTimeOffset CreatedAt,
    Guid? DecidedBy, string? DecidedByName, DateTimeOffset? DecidedAt, string? RejectReason, bool CanApprove);
public sealed record SetupReason(string? Reason);

public static class ProjectPlanEndpoints
{
    /// <summary>Tần suất quan trắc chọn sẵn (giây): 1, 5, 10, 15, 30 phút; 1, 2, 3, 6, 12 giờ; 1 ngày.</summary>
    public static readonly int[] Intervals = [60, 300, 600, 900, 1800, 3600, 7200, 10800, 21600, 43200, 86400];
    /// <summary>Trạm mặc định – trạm không còn trên giao diện (QĐ 26/11/2026), hệ thống tự gắn.</summary>
    public const string DefaultStation = "Trạm chính";

    public static IEndpointRouteBuilder MapProjectPlanEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();
        g.MapGet("/project-plan/intervals", () => Results.Ok(Intervals));
        // Mọi máy thu thập đã tự đăng ký (để chọn ở bước Truyền tin). MỘT MÁY – NHIỀU DỰ ÁN (chủ dự án 28/11/2026): máy đang phục vụ dự án khác
        // vẫn chọn được – chọn là THÊM dự án này vào máy, dự án kia vẫn chạy. assigned = máy đã phục vụ dự án này; projects = các dự án máy đang phục vụ.
        g.MapGet("/projects/{projectId:guid}/collector-machines", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            var links = await (from l in db.EdgeMachineIdentities.AsNoTracking()
                               join s in db.SourceIdentities.AsNoTracking() on l.SourceIdentityId equals s.SourceIdentityId
                               join p in db.Projects.AsNoTracking() on s.ProjectId equals p.ProjectId
                               where s.Status == "active"
                               orderby l.LinkedAt
                               select new { l.MachineId, s.ProjectId, p.Code, s.SourceIdentityId }).ToListAsync(ct);
            var machines = await db.EdgeMachines.AsNoTracking().OrderByDescending(m => m.LastSeenAt)
                .Select(m => new { m.MachineId, m.Hostname, m.LastSeenAt, m.CollectorVersion }).ToListAsync(ct);
            var rows = machines.Select(m => new
            {
                m.MachineId, m.Hostname, m.LastSeenAt, m.CollectorVersion,
                assigned = links.Any(l => l.MachineId == m.MachineId && l.ProjectId == projectId),
                projects = links.Where(l => l.MachineId == m.MachineId).Select(l => l.Code).Distinct().ToList(),
                // danh tính của máy TRONG dự án này – giao diện biết datalogger đã lưu đang gán máy nào (connectionConfig.sourceIdentityId)
                identities = links.Where(l => l.MachineId == m.MachineId && l.ProjectId == projectId).Select(l => l.SourceIdentityId).ToList(),
            }).OrderByDescending(r => r.assigned).ThenByDescending(r => r.LastSeenAt).ToList();
            return Results.Ok(rows);
        });
        g.MapPost("/project-plan", async (HttpContext http, ProjectPlan plan, AitoDbContext db, SensorSetupService svc, AccessService access, TransferService transfer,
            IGatewayMqtt mqtt, MqttSecret secret, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            // GD-4 (5.2): đang có bản chờ duyệt → không cho lưu thẳng (bản duyệt sau sẽ ghi đè thay đổi này)
            if (plan.Project.ProjectId is { } pid && await db.SetupChanges.AnyAsync(x => x.ProjectId == pid && x.Status == ApprovalFlow.Pending, ct))
                return ApiProblem.Of(http, 409, "SETUP_PENDING", "Dự án đang có bản thiết lập chờ duyệt – duyệt hoặc trả lại bản đó trước.");
            return await ApplyPlanAsync(http, plan, scope.AccountId.ToString(), db, svc, access, transfer, mqtt, secret, clock, ct);
        });
        MapSetupApproval(g);
        return app;
    }

    /// <summary>Áp một bản thiết lập (một giao dịch), cấp tài khoản MQTT gateway mới, tính lại kết quả kỹ thuật khi hệ số đổi.</summary>
    private static async Task<IResult> ApplyPlanAsync(HttpContext http, ProjectPlan plan, string actor, AitoDbContext db, SensorSetupService svc, AccessService access,
        TransferService transfer, IGatewayMqtt mqtt, MqttSecret secret, TimeProvider clock, CancellationToken ct)
    {
            try
            {
                var (projectId, provision, recalc) = await SaveAsync(plan, db, svc, access, transfer, clock, actor, http.TraceIdentifier, ct, secret);
                var notes = new List<string>();
                foreach (var (user, pw, topicBase, m100) in provision)
                    if (await (m100 ? mqtt.ProvisionAsync(user, pw, GatewayService.M100Acls(topicBase), ct) : mqtt.ProvisionAsync(user, pw, topicBase, ct)) is { } note) notes.Add(note);
                if (recalc.Count == 0) return Results.Ok(new { projectId, mqttNotes = notes, recalculated = true });
                // QM-13: tính lại chạy NỀN (worker thu-nhan) – trả 202 + mã tác vụ; tiến độ: GET /projects/{p}/recalc-jobs/{jobId}
                var queued = await http.RequestServices.GetRequiredService<RecalcJobService>()
                    .EnqueueAsync(recalc, actor, RecalcJobService.DefaultReason, http.TraceIdentifier, ct);
                return Results.Accepted($"/api/v1/projects/{projectId}/recalc-jobs?active=true",
                    new { projectId, mqttNotes = notes, recalculated = false, recalcQueued = queued.Count > 0, recalcJobIds = queued.Select(j => j.JobId) });
            }
            catch (SetupValidationException ex) { return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chưa lưu được – kiểm tra các mục được báo.", ex.Errors); }
            catch (ClickHouseException) { return ApiProblem.Of(http, 503, "TIMESERIES_UNAVAILABLE", "Kho chuỗi thời gian chưa sẵn sàng – thử lại sau."); }
    }

    /// <summary>
    /// GD-4 (hồ sơ giao diện v3 – 5.2): «Lưu và gửi duyệt» – bản thiết lập của dự án ĐÃ CÓ nằm ở «Chờ duyệt», chưa áp; quản trị khác người lập Duyệt (áp đúng bản đã gửi)
    /// hoặc Trả lại (bắt buộc lý do). Mỗi dự án tối đa một bản chờ duyệt. Dự án mới vẫn tạo trực tiếp.
    /// </summary>
    private static void MapSetupApproval(RouteGroupBuilder g)
    {
        g.MapPost("/project-plan/submit", async (HttpContext http, ProjectPlan plan, AitoDbContext db, AccessService access, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            if (plan.Project.ProjectId is not { } pid) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Dự án mới: bấm Lưu để tạo; gửi duyệt dùng cho thay đổi thiết lập của dự án đã có.");
            if (!await db.Projects.AnyAsync(p => p.ProjectId == pid, ct)) return ApiProblem.NotFound(http);
            if (await db.SetupChanges.AnyAsync(x => x.ProjectId == pid && x.Status == ApprovalFlow.Pending, ct))
                return ApiProblem.Of(http, 409, "SETUP_PENDING", "Dự án đang có bản thiết lập chờ duyệt.");
            var loggers = plan.Dataloggers ?? [];
            var summary = $"{loggers.Count} datalogger · {loggers.Sum(d => d.Sensors?.Count ?? 0)} cảm biến · {plan.Gateways?.Count ?? 0} gateway";
            var c = new SetupChange
            {
                ChangeId = Guid.CreateVersion7(), ProjectId = pid, PlanJson = JsonSerializer.Serialize(plan, JsonSerializerOptions.Web), Summary = summary,
                Status = ApprovalFlow.Pending, CreatedBy = scope.AccountId, CreatedAt = clock.GetUtcNow(),
            };
            db.SetupChanges.Add(c);
            access.Audit(scope.AccountId.ToString(), "setup.submit", "setup_change", c.ChangeId, pid, new { summary }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/setup-changes/{c.ChangeId}", new { c.ChangeId });
        });

        g.MapGet("/projects/{projectId:guid}/setup/changes", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            var admins = await db.Accounts.CountAsync(a => a.Role == Roles.AitogyAdmin && a.Status == "active", ct);
            var rows = await (from x in db.SetupChanges.AsNoTracking()
                              join c in db.Accounts.AsNoTracking() on x.CreatedBy equals c.AccountId into cj
                              from c in cj.DefaultIfEmpty()
                              join a in db.Accounts.AsNoTracking() on x.DecidedBy equals a.AccountId into aj
                              from a in aj.DefaultIfEmpty()
                              where x.ProjectId == projectId
                              orderby x.CreatedAt descending
                              select new { x, Creator = c == null ? null : c.DisplayName, Decider = a == null ? null : a.DisplayName }).Take(50).ToListAsync(ct);
            return Results.Ok(rows.Select(r => new SetupChangeDto(r.x.ChangeId, r.x.Summary, r.x.Status, r.x.CreatedBy, r.Creator, r.x.CreatedAt, r.x.DecidedBy, r.Decider,
                r.x.DecidedAt, r.x.RejectReason, r.x.Status == ApprovalFlow.Pending && !TwoPersonRule.Blocks(r.x.CreatedBy.ToString(), scope.AccountId.ToString(), admins))));
        });

        g.MapPost("/setup-changes/{id:guid}/approve", async (HttpContext http, Guid id, AitoDbContext db, SensorSetupService svc, AccessService access, TransferService transfer,
            IGatewayMqtt mqtt, MqttSecret secret, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            var c = await db.SetupChanges.SingleOrDefaultAsync(x => x.ChangeId == id, ct);
            if (c is null) return ApiProblem.NotFound(http);
            if (ApprovalFlow.Next(c.Status, ApprovalFlow.Approve) is not { } next) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chỉ duyệt được bản đang chờ duyệt.");
            var admins = await db.Accounts.CountAsync(a => a.Role == Roles.AitogyAdmin && a.Status == "active", ct);
            if (TwoPersonRule.Blocks(c.CreatedBy.ToString(), scope.AccountId.ToString(), admins))
                return ApiProblem.Of(http, 403, "SEPARATION_OF_DUTIES", "Người duyệt phải khác người lập.");
            var plan = JsonSerializer.Deserialize<ProjectPlan>(c.PlanJson, JsonSerializerOptions.Web)!;
            var result = await ApplyPlanAsync(http, plan, c.CreatedBy.ToString(), db, svc, access, transfer, mqtt, secret, clock, ct);
            if (result is not IStatusCodeHttpResult { StatusCode: 200 }) return result; // không áp được → vẫn chờ duyệt, báo lỗi để người lập sửa và gửi lại
            db.ChangeTracker.Clear();
            var fresh = await db.SetupChanges.SingleAsync(x => x.ChangeId == id, ct);
            fresh.Status = next; fresh.DecidedBy = scope.AccountId; fresh.DecidedAt = clock.GetUtcNow();
            access.Audit(scope.AccountId.ToString(), "setup.approve", "setup_change", id, fresh.ProjectId, new { selfApproved = fresh.CreatedBy == scope.AccountId }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return result;
        });

        g.MapPost("/setup-changes/{id:guid}/reject", async (HttpContext http, Guid id, SetupReason b, AitoDbContext db, AccessService access, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            var c = await db.SetupChanges.SingleOrDefaultAsync(x => x.ChangeId == id, ct);
            if (c is null) return ApiProblem.NotFound(http);
            if (string.IsNullOrWhiteSpace(b.Reason)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Trả lại cần lý do.");
            if (ApprovalFlow.Next(c.Status, ApprovalFlow.Reject) is not { } next) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chỉ trả lại được bản đang chờ duyệt.");
            c.Status = next; c.DecidedBy = scope.AccountId; c.DecidedAt = clock.GetUtcNow();
            c.RejectReason = b.Reason.Trim()[..Math.Min(1000, b.Reason.Trim().Length)];
            access.Audit(scope.AccountId.ToString(), "setup.reject", "setup_change", id, c.ProjectId, new { reason = c.RejectReason }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // người lập mở lại bản đã gửi (đang chờ hoặc bị trả lại) để sửa tiếp
        g.MapGet("/setup-changes/{id:guid}/plan", async (HttpContext http, Guid id, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            var c = await db.SetupChanges.AsNoTracking().SingleOrDefaultAsync(x => x.ChangeId == id, ct);
            return c is null ? ApiProblem.NotFound(http) : Results.Content(c.PlanJson, "application/json");
        });

        // hủy bản chờ duyệt của chính mình (để lưu thẳng / gửi bản khác)
        g.MapDelete("/setup-changes/{id:guid}", async (HttpContext http, Guid id, AitoDbContext db, AccessService access, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            var c = await db.SetupChanges.SingleOrDefaultAsync(x => x.ChangeId == id, ct);
            if (c is null) return ApiProblem.NotFound(http);
            if (c.Status != ApprovalFlow.Pending) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chỉ hủy được bản đang chờ duyệt.");
            // RS-07: chỉ người gửi hủy được; quản trị khác dùng «Trả lại» (bắt buộc lý do, có nhật ký)
            if (c.CreatedBy != scope.AccountId) return ApiProblem.Of(http, 403, "FORBIDDEN", "Chỉ người gửi mới hủy được bản chờ duyệt – người khác dùng «Trả lại» kèm lý do.");
            c.Status = ApprovalFlow.Rejected; c.DecidedBy = scope.AccountId; c.DecidedAt = clock.GetUtcNow(); c.RejectReason = "Người gửi hủy";
            access.Audit(scope.AccountId.ToString(), "setup.withdraw", "setup_change", id, c.ProjectId, null, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    /// <summary>Lưu bằng chứng Check (máy chủ tự tính lại); bỏ qua nếu giống hệt lần gần nhất của cùng tín hiệu.</summary>
    internal static async Task SaveSheetCheckAsync(AitoDbContext db, Guid projectId, Guid pointId, string method, PlanSignal sg, string unit, string actor, DateTimeOffset now,
        CancellationToken ct)
    {
        var ck = sg.Check!;
        // hệ số dùng tại công trường + hệ số in trên phiếu chỉ để Check (vd. C của đa thức) – lưu cả hai làm bằng chứng
        var coef = new Dictionary<string, double>(sg.Coefficients ?? []);
        foreach (var (k, v) in ck.SheetOnly ?? []) if (double.IsFinite(v)) coef[k] = v;
        var skip = ck.SkipReason?.Trim() is { Length: > 0 } sr ? (sr.Length > 300 ? sr[..300] : sr) : null;
        if (skip is null && (ck.Rows is not { Count: > 0 })) return; // chưa nhập gì – không ghi
        var basis = ck.Basis == SheetBases.Applied ? SheetBases.Applied : SheetBases.Calculated;
        var res = skip is null ? CalibrationCheck.Run(method, coef, ck.ReadingUnit, ck.Rows!, ck.FactoryZero, unit, basis) : null;
        var rowsJson = JsonSerializer.SerializeToDocument(res?.Rows ?? (IReadOnlyList<SheetRowResult>)[], JsonSerializerOptions.Web); // khóa camelCase như API trả về
        var coefJson = JsonSerializer.SerializeToDocument(coef.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary());
        var last = await db.CalibrationChecks.AsNoTracking().Where(x => x.ProjectId == projectId && x.PointId == pointId && x.SignalCode == sg.Code)
            .OrderByDescending(x => x.At).FirstOrDefaultAsync(ct);
        var verdict = res?.Verdict ?? "SKIPPED";
        // so theo GIÁ TRỊ (jsonb tự sắp lại khóa/khoảng trắng – so chuỗi thô luôn "khác", bài học GeoConvert 8983173)
        if (last is not null && last.Method == method && last.Verdict == verdict && last.SkipReason == skip && last.ReadingUnit == ck.ReadingUnit && last.Basis == basis
            && last.FactoryZero == ck.FactoryZero && SameCoef(last.Coefficients, coef) && SameRows(last.Rows, res?.Rows ?? [])) return;
        db.CalibrationChecks.Add(new CalibrationCheckRecord
        {
            CheckId = Guid.CreateVersion7(), ProjectId = projectId, PointId = pointId, SignalCode = sg.Code, Method = method, Coefficients = coefJson,
            ReadingUnit = SheetReadingUnits.All.Contains(ck.ReadingUnit) ? ck.ReadingUnit : SheetReadingUnits.Digit, Basis = basis, FactoryZero = ck.FactoryZero,
            Rows = rowsJson, Verdict = verdict, MaxDiffPctFs = res?.MaxDiffPctFs, Diagnosis = res?.Diagnosis is { } dg ? (dg.Length > 500 ? dg[..500] : dg) : null,
            SkipReason = skip, At = now, Actor = actor,
        });
        await db.SaveChangesAsync(ct);
    }

    private static bool SameCoef(JsonDocument stored, Dictionary<string, double> now)
    {
        var a = JsonSerializer.Deserialize<Dictionary<string, double>>(stored.RootElement.GetRawText()) ?? [];
        return a.Count == now.Count && a.All(kv => now.TryGetValue(kv.Key, out var v) && v == kv.Value);
    }

    private static bool SameRows(JsonDocument stored, IReadOnlyList<SheetRowResult> now)
    {
        var a = stored.RootElement.EnumerateArray().Select(e => (e.GetProperty("expected").GetDouble(), e.GetProperty("reading").GetDouble())).ToList();
        return a.SequenceEqual(now.Select(r => (r.Expected, r.Reading)));
    }

    internal static async Task<(Guid ProjectId, List<(string User, string Password, string TopicBase, bool M100)> Provision, List<Guid> Recalc)> SaveAsync(ProjectPlan plan,
        AitoDbContext db, SensorSetupService svc, AccessService access, TransferService transfer, TimeProvider clock, string actor, string trace, CancellationToken ct,
        MqttSecret? secret = null)
    {
        // PostgreSQL timestamptz chỉ nhận DateTimeOffset UTC – ngày gửi kèm múi giờ (vd. +07:00) quy về UTC (lỗi bắt được khi tập dượt nhập dự án mẫu 27/11/2026)
        var p = plan.Project.EffectiveFrom is { } ef0 ? plan.Project with { EffectiveFrom = ef0.ToUniversalTime() } : plan.Project;
        var loggers = plan.Dataloggers ?? [];
        var gateways = plan.Gateways ?? [];
        var errors = new List<string>();
        var name = p.Name?.Trim() ?? "";
        if (name.Length is 0 or > 256) errors.Add("Nhập tên dự án.");
        var tz = string.IsNullOrWhiteSpace(p.Timezone) ? "Asia/Ho_Chi_Minh" : p.Timezone.Trim();
        if (!tz.Contains('/') || !TimeZoneInfo.TryFindSystemTimeZoneById(tz, out _)) errors.Add("Múi giờ phải là mã IANA hợp lệ, ví dụ Asia/Ho_Chi_Minh.");
        if (!Intervals.Contains(p.MeasureIntervalSeconds)) errors.Add("Chọn tần suất quan trắc trong danh sách.");
        if (loggers.Any(l => l.ProfileCode == AceAdl200a.ProfileCode) && p.MeasureIntervalSeconds < AceAdl200a.MinPollSeconds)
            errors.Add("Dự án có ACE ADL-200A: tần suất quan trắc ít nhất 5 phút.");
        if ((p.Latitude is not null || p.Longitude is not null) && SetupLibrary.CheckLatLon(p.Latitude, p.Longitude) is { } ge) errors.Add("Vị trí dự án: " + ge);
        if (p.CustomerId is null && string.IsNullOrWhiteSpace(p.NewCustomerName)) errors.Add("Chọn khách hàng hoặc nhập tên khách hàng mới.");
        foreach (var l in loggers)
        {
            var label = $"Datalogger {l.Serial}";
            if (SetupLibrary.Datalogger(l.ProfileCode) is null) errors.Add($"{label}: chọn loại trong thư viện.");
            if (l.Connection is { } c)
            {
                if (c.Kind is not ("USR_M300" or "USR_M100" or "COLLECTOR")) errors.Add($"{label}: phương thức truyền tin USR-M100, USR-M300 hoặc máy thu thập.");
                if (c.Kind == "USR_M100" && l.ProfileCode != AceAdl200a.ProfileCode) errors.Add($"{label}: USR-M100 chỉ dùng cho ACE ADL-200A.");
                if (c.Kind == "USR_M100" && !gateways.Any(x => x.Key == c.GatewayKey && x.Model == UsrM100.Model)) errors.Add($"{label}: chọn bộ truyền tin USR-M100.");
                if (c.Kind == "USR_M100" && c.Port is not ("COM1" or "COM2")) errors.Add($"{label}: cổng của USR-M100 là COM1 hoặc COM2.");
                if (c.Kind == "USR_M300" && l.ProfileCode is not (AceAdl200a.ProfileCode or "SENECA_Z8AI_R02"))
                    errors.Add($"{label}: USR-M300 đọc ACE ADL-200A và Seneca Z-8AI qua RS-485.");
                if (c.Kind == "USR_M300" && gateways.All(x => x.Key != c.GatewayKey)) errors.Add($"{label}: chọn gateway USR-M300.");
                if (c.Kind == "USR_M300" && c.Port is not ("COM1" or "COM2")) errors.Add($"{label}: cổng của USR-M300 là COM1 hoặc COM2.");
                if (c.Kind == "COLLECTOR" && !string.IsNullOrWhiteSpace(c.Host) && l.ProfileCode != "SENECA_Z8AI_R02")
                    errors.Add($"{label}: nối qua Ethernet (Modbus TCP) hiện chỉ cho Seneca Z-8AI.");
            }
        }
        // USR-M300: một cổng = một đường RS-485 → một loại datalogger, một tốc độ; ADL-200A tối đa 7 logger/cổng; ID/slave khác nhau
        foreach (var grp in loggers.Where(l => l.Connection is { Kind: "USR_M300" or "USR_M100" }).GroupBy(l => (l.Connection!.GatewayKey, l.Connection.Port)))
        {
            if (grp.Select(l => l.ProfileCode).Distinct().Count() > 1) errors.Add($"Cổng {grp.Key.Port} của một USR-M300: chỉ một loại datalogger (ADL-200A và Z-8AI dùng giao thức khác nhau).");
            if (grp.Select(l => l.Connection!.BaudRate ?? 38400).Distinct().Count() > 1) errors.Add($"Cổng {grp.Key.Port} của một USR-M300: các datalogger phải cùng baud rate.");
            if (grp.Any(l => l.ProfileCode == AceAdl200a.ProfileCode) && grp.Count() > AceAdl200a.MaxLogger)
                errors.Add($"Cổng {grp.Key.Port} của một USR-M300 tối đa {AceAdl200a.MaxLogger} ADL-200A.");
            foreach (var dup in grp.GroupBy(l => l.Connection!.SlaveId).Where(x => x.Count() > 1))
                errors.Add($"Cổng {grp.Key.Port}: hai datalogger cùng ID {dup.Key}.");
        }
        var now = clock.GetUtcNow();
        if (p.EffectiveFrom is { } effFrom)
        {
            if (p.ProjectId is not null) errors.Add("\"Hiệu lực từ ngày\" chỉ dùng khi tạo dự án mới.");
            else if (effFrom > now) errors.Add("\"Hiệu lực từ ngày\" không được ở tương lai.");
            else if (effFrom < now.AddMonths(-MaxBackdateMonths)) errors.Add($"\"Hiệu lực từ ngày\" lùi tối đa {MaxBackdateMonths} tháng.");
        }
        if (errors.Count > 0) throw new SetupValidationException(errors);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // ---- 1. Khách hàng + dự án
        Guid customerId;
        if (p.CustomerId is { } cid)
        {
            if (!await db.Customers.AnyAsync(c => c.CustomerId == cid, ct)) throw new SetupValidationException(["Khách hàng không tồn tại."]);
            customerId = cid;
        }
        else
        {
            var cname = p.NewCustomerName!.Trim();
            var exist = await db.Customers.FirstOrDefaultAsync(c => c.Name == cname, ct);
            if (exist is null)
            {
                var code = await UniqueAsync(Slug(cname), x => db.Customers.AnyAsync(c => c.Code == x, ct));
                exist = new Customer { CustomerId = Guid.CreateVersion7(), Code = code, Name = cname.Length > 256 ? cname[..256] : cname };
                db.Customers.Add(exist);
                access.Audit(actor, "customer.create", "customer", exist.CustomerId, null, new { exist.Code, exist.Name }, trace);
            }
            customerId = exist.CustomerId;
        }
        Project project;
        if (p.ProjectId is { } pid)
        {
            project = await db.Projects.SingleOrDefaultAsync(x => x.ProjectId == pid, ct) ?? throw new SetupValidationException(["Dự án không tồn tại."]);
            var before = new { project.Name, project.Timezone, project.CustomerId, project.MeasureIntervalSeconds };
            project.Name = name; project.Timezone = tz; project.CustomerId = customerId;
            Apply(project, p);
            access.Audit(actor, "project.update", "project", project.ProjectId, project.ProjectId, new { before, after = p }, trace);
        }
        else
        {
            var wanted = string.IsNullOrWhiteSpace(p.Code) ? Slug(name) : p.Code.Trim();
            if (!System.Text.RegularExpressions.Regex.IsMatch(wanted, "^[A-Za-z0-9_-]{1,64}$")) throw new SetupValidationException(["Mã dự án chỉ gồm chữ, số, - và _."]);
            var code = await UniqueAsync(wanted, x => db.Projects.AnyAsync(z => z.CustomerId == customerId && z.Code == x, ct));
            project = new Project { ProjectId = Guid.CreateVersion7(), CustomerId = customerId, Code = code, Name = name, Timezone = tz };
            Apply(project, p);
            db.Projects.Add(project);
            access.Audit(actor, "project.create", "project", project.ProjectId, project.ProjectId, p, trace);
        }
        await db.SaveChangesAsync(ct);
        var projectId = project.ProjectId;

        // ---- 2. Trạm mặc định (ẩn)
        var station = await db.Stations.FirstOrDefaultAsync(s => s.ProjectId == projectId && s.Name == DefaultStation, ct);
        if (station is null)
        {
            station = new Station { StationId = Guid.CreateVersion7(), ProjectId = projectId, Code = await UniqueAsync("TRAM-CHINH", x => db.Stations.AnyAsync(s => s.ProjectId == projectId && s.Code == x, ct)),
                Name = DefaultStation };
            db.Stations.Add(station);
            await db.SaveChangesAsync(ct);
        }

        // ---- 3. Gateway USR-M300 (mật khẩu MQTT lưu trong cấu hình – luôn xem được, QĐ 26/11/2026)
        var provision = new List<(string, string, string, bool)>();
        var gwByKey = new Dictionary<string, Infrastructure.Persistence.Gateway>();
        foreach (var pg in gateways)
        {
            var model = pg.Model == UsrM100.Model ? UsrM100.Model : UsrM300.Model;
            var gname = pg.Name?.Trim() is { Length: > 0 } gn ? gn : model;
            if (gname.Length > 80) gname = gname[..80];
            if (pg.GatewayId is { } gid)
            {
                var x = await db.Gateways.SingleOrDefaultAsync(z => z.GatewayId == gid && z.ProjectId == projectId, ct)
                    ?? throw new SetupValidationException([$"Bộ truyền tin {gname} không thuộc dự án."]);
                x.Name = gname;
                gwByKey[pg.Key] = x;
                continue;
            }
            var prefix = model == UsrM100.Model ? "M100-" : "M300-";
            var code = await UniqueAsync(prefix + Guid.CreateVersion7().ToString("N")[^8..].ToUpperInvariant(), c => db.Gateways.IgnoreQueryFilters().AnyAsync(z => z.Code == c, ct));
            var identity = new SourceIdentity { SourceIdentityId = Guid.CreateVersion7(), ProjectId = projectId, DisplayName = $"Gateway {model} {code}", SecretHash = SensorSetupService.Unusable() };
            db.SourceIdentities.Add(identity);
            var pw = GatewayService.NewMqttPassword();
            var cfg = model == UsrM100.Model ? GatewayService.DefaultM100Config() : GatewayService.DefaultM300Config();
            cfg[GatewayService.MqttPasswordKey] = secret?.Protect(pw) ?? pw; // C2: mã hóa khi lưu
            var gw = new Infrastructure.Persistence.Gateway
            {
                GatewayId = Guid.CreateVersion7(), ProjectId = projectId, Code = code, Name = gname, Model = model, StationCode = station.Code,
                SourceIdentityId = identity.SourceIdentityId, Config = JsonSerializer.SerializeToDocument(cfg), CreatedAt = now, CreatedBy = actor,
            };
            db.Gateways.Add(gw);
            access.Audit(actor, "gateway.create", "gateway", gw.GatewayId, projectId, new { code, name = gname, model }, trace);
            provision.Add((GatewayService.MqttUser(gw), pw, GatewayService.TopicBase(project.Code, gw), model == UsrM100.Model));
            gwByKey[pg.Key] = gw;
        }
        await db.SaveChangesAsync(ct);
        // Chu kỳ của gateway theo dự án TRƯỚC khi nối logger (ACE kiểm chu kỳ ≥ 5 phút)
        await ApplyIntervalAsync(db, projectId, p.MeasureIntervalSeconds, ct);

        // ---- 4. Datalogger + phương thức truyền tin
        var push = (await db.DeviceProfiles.AsNoTracking().Where(x => x.InterfaceType == "TCP_PUSH").Select(x => x.Code).ToListAsync(ct)).ToHashSet();
        var loggerIds = new List<Guid>();
        foreach (var l in loggers)
        {
            ConnectionInput? conn = l.Connection switch
            {
                { Kind: "USR_M300" or "USR_M100" } c => new ConnectionInput(Connections.Wecon, gwByKey[c.GatewayKey!].GatewayId, c.Port, c.SlaveId, c.BaudRate ?? 38400, c.Parity ?? "NONE",
                    c.StopBits ?? 1, Dimensions: l.ProfileCode == AceAdl200a.ProfileCode ? AceDims(l) : null),
                { Kind: "COLLECTOR" } c when push.Contains(l.ProfileCode) && (c.ListenPort is not null || c.MachineId is not null || c.ClockTimezone is not null) =>
                    new ConnectionInput(Connections.Collector, null, null, null, null, null, null, null, p.MeasureIntervalSeconds, c.MachineId, null, c.ListenPort, c.ClockTimezone ?? ""),
                { Kind: "COLLECTOR", Host: { Length: > 0 } } c => new ConnectionInput(Connections.Collector, null, null, c.SlaveId ?? 1, null, null, null, null,
                    p.MeasureIntervalSeconds, c.MachineId, Host: c.Host, TcpPort: c.TcpPort),
                { Kind: "COLLECTOR", Port: { Length: > 0 } } c => new ConnectionInput(Connections.Collector, null, c.Port, c.SlaveId ?? 1, c.BaudRate ?? 38400, c.Parity ?? "NONE",
                    c.StopBits ?? 1, null, p.MeasureIntervalSeconds, c.MachineId, l.ProfileCode == AceAdl200a.ProfileCode ? AceDims(l) : null),
                _ => null,
            };
            if (l.DataloggerId is { } did)
            {
                await svc.UpdateDataloggerAsync(projectId, did, l.Serial, null, null, actor, ct, conn);
                loggerIds.Add(did);
            }
            else
            {
                var (d, _, _) = await svc.AddDataloggerAsync(projectId, l.ProfileCode, l.Serial, DefaultStation, null, actor, ct, conn);
                loggerIds.Add(d.DataloggerId);
            }
        }
        await db.SaveChangesAsync(ct);
        await ApplyIntervalAsync(db, projectId, p.MeasureIntervalSeconds, ct);

        // ---- 5. Cảm biến (mới: lắp; có sẵn: chuyển kênh nếu đổi + sửa nếu khác)
        var views = (await svc.ProjectAsync(projectId, ct)).SelectMany(v => v.Sensors).ToDictionary(s => s.PointId);
        var recalc = new List<Guid>();
        var transferPoints = new List<(Guid PointId, string Parameter, string Unit)>();
        for (var i = 0; i < loggers.Count; i++)
        {
            var dId = loggerIds[i];
            var chans = await db.PhysicalChannels.AsNoTracking().Where(c => c.DataloggerId == dId).ToDictionaryAsync(c => c.ChannelCode, c => c.ChannelId, ct);
            foreach (var s in loggers[i].Sensors)
            {
                var signals = s.Signals.Select(x => new SignalInput(x.Code, x.Channel is { } code && chans.TryGetValue(code, out var cId) ? cId : null,
                    x.Coefficients, x.ZeroR0, x.ZeroT0, x.Direction, x.Yellow, x.Orange, x.Red)).ToList();
                Guid pointId;
                if (s.PointId is { } ptId && views.TryGetValue(ptId, out var cur))
                {
                    pointId = ptId;
                    if (signals.Any(x => x.ChannelId is { } c && cur.Signals.First(y => y.Code == x.Code).ChannelId != c))
                        await svc.MoveAsync(projectId, ptId, new MoveSensorRequest(signals), actor, ct);
                    if (Changed(s, cur))
                        recalc.AddRange(await svc.UpdateAsync(projectId, ptId, new UpdateSensorRequest(s.Lat ?? cur.Lat, s.Lon ?? cur.Lon, s.Elevation, signals, s.Name,
                            s.Serial, s.SensorType, s.Quantity, s.Unit, s.Method, s.RangeMin, s.RangeMax), actor, ct));
                }
                else
                {
                    pointId = await svc.InstallAsync(projectId, dId, new InstallSensorRequest(s.Name, s.SensorType, s.Quantity, s.Unit, s.Method, s.Serial ?? "",
                        s.RangeMin, s.RangeMax, s.Lat, s.Lon, s.Elevation, signals), actor, ct);
                }
                if (s.TransferParameter?.Trim() is { Length: > 0 } tp) transferPoints.Add((pointId, tp, s.Unit));
                // Thuật ngữ đại lượng (tn.xlsx 29/11/2026): menu Dữ liệu nhóm theo tên này – đồng bộ ngay khi lưu
                if (s.QuantityTerm is { } qt && AitoGSM.Domain.Setup.QuantityTerms.Find(qt) is null) throw new SetupValidationException([$"{s.Name}: đại lượng '{qt}' không có trong bảng thuật ngữ."]);
                if (await db.MonitoringPoints.SingleOrDefaultAsync(x => x.PointId == pointId, ct) is { } mp && mp.QuantityTerm != AitoGSM.Domain.Setup.QuantityTerms.Normalize(s.QuantityTerm))
                { mp.QuantityTerm = AitoGSM.Domain.Setup.QuantityTerms.Normalize(s.QuantityTerm); await db.SaveChangesAsync(ct); }   // mã cũ → mã mới (danh mục 04/12/2026)
                foreach (var sg in s.Signals.Where(x => x.Check is not null))
                    await SaveSheetCheckAsync(db, projectId, pointId, s.Method, sg, s.Unit, actor, now, ct);
            }
        }

        // ---- 6. Truyền về cơ quan quản lý: để trống = không truyền (tắt nơi nhận đang có)
        var dest = await db.TransferDestinations.Where(x => x.ProjectId == projectId).OrderBy(x => x.CreatedAt).FirstOrDefaultAsync(ct);
        if (plan.Transfer is null)
        {
            if (dest is { Enabled: true }) { dest.Enabled = false; access.Audit(actor, "transfer.disable", "transfer_destination", dest.DestinationId, projectId, new { dest.Name }, trace); }
        }
        else
        {
            var t = plan.Transfer;
            var items = new List<TransferItemRequest>();
            foreach (var (ptId, param, unit) in transferPoints)
            {
                var outs = await db.Measurements.AsNoTracking().Where(m => m.PointId == ptId).Select(m => new { m.MeasurementId, m.Code }).ToListAsync(ct);
                var pointCode = await db.MonitoringPoints.AsNoTracking().Where(x => x.PointId == ptId).Select(x => x.Code).SingleAsync(ct);
                var o = outs.FirstOrDefault(m => m.Code == pointCode) ?? outs.OrderBy(m => m.Code).FirstOrDefault(m => m.Code.StartsWith(pointCode + "-", StringComparison.Ordinal));
                if (o is not null) items.Add(new TransferItemRequest(o.MeasurementId, t.StationCode?.Trim() ?? "", param, unit));
            }
            var req = new TransferRequest(t.Agency?.Trim() is { Length: > 0 } a ? (a.Length > 80 ? a[..80] : a) : "Cơ quan quản lý", t.Agency ?? "", t.Protocol, t.Format,
                t.ProvinceCode, t.FacilityCode, t.Host, t.Port, t.RemotePath, t.Url, t.AuthMode, t.Username, t.Secret, t.EmailTo, t.Separator,
                IntervalMinutes: 1, Enabled: true, items); // đo xong gửi luôn: xét số liệu mới mỗi phút
            var terr = await TransferEndpoints.ValidateAsync(db, projectId, req, ct);
            if (terr.Count > 0) throw new SetupValidationException([.. terr.Select(e => "Truyền về cơ quan: " + e)]);
            if (dest is null)
            {
                dest = new TransferDestination
                {
                    DestinationId = Guid.CreateVersion7(), ProjectId = projectId, Name = req.Name, Agency = req.Agency.Trim(), Protocol = req.Protocol, Format = req.Format,
                    ProvinceCode = req.ProvinceCode.Trim(), FacilityCode = req.FacilityCode.Trim(), CreatedAt = now, CreatedBy = actor, SentUntil = now,
                };
                db.TransferDestinations.Add(dest);
            }
            else
            {
                dest.Name = req.Name; dest.Agency = req.Agency.Trim(); dest.Protocol = req.Protocol; dest.Format = req.Format;
                dest.ProvinceCode = req.ProvinceCode.Trim(); dest.FacilityCode = req.FacilityCode.Trim();
                db.TransferItems.RemoveRange(await db.TransferItems.Where(x => x.DestinationId == dest.DestinationId).ToListAsync(ct));
            }
            TransferEndpoints.Apply(dest, req);
            try { dest.SecretEnc = string.IsNullOrEmpty(t.Secret) ? null : transfer.Protect(dest.DestinationId, t.Secret); }
            catch (TransferException ex) { throw new SetupValidationException(["Truyền về cơ quan: " + ex.Message]); }
            TransferEndpoints.AddItems(db, dest.DestinationId, items);
            access.Audit(actor, "transfer.save", "transfer_destination", dest.DestinationId, projectId,
                new { dest.Agency, dest.Protocol, dest.Format, dest.ProvinceCode, dest.FacilityCode, items = items.Count }, trace);
        }
        await db.SaveChangesAsync(ct);
        if (p.EffectiveFrom is { } from)
        {
            // mốc bắt đầu giao dịch làm tròn xuống mili giây: PostgreSQL lưu tới micro giây, .NET tới 100 ns
            await BackdateAsync(db, projectId, from, new DateTimeOffset(now.UtcTicks - now.UtcTicks % TimeSpan.TicksPerMillisecond, TimeSpan.Zero), ct);
            access.Audit(actor, "project.backdate", "project", projectId, projectId, new { effectiveFrom = from }, trace);
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        return (projectId, provision, [.. recalc.Distinct()]);
    }

    public const int MaxBackdateMonths = 13;

    /// <summary>
    /// Dự án MỚI tạo trong giao dịch này: mọi phiên bản đang mở (effective_to rỗng) ghi từ <paramref name="txStart"/> → hiệu lực từ <paramref name="from"/>.
    /// Phiên bản trung gian vừa mở vừa đóng trong cùng giao dịch (vd. kênh thô trước khi lắp cảm biến) đánh dấu superseded – nếu không sẽ chồng khoảng hiệu lực.
    /// recorded_at / approved_at giữ nguyên (lúc lưu).
    /// </summary>
    internal static async Task BackdateAsync(AitoDbContext db, Guid projectId, DateTimeOffset from, DateTimeOffset txStart, CancellationToken ct)
    {
        var sources = db.SignalSources.Where(s => s.ProjectId == projectId).Select(s => s.SignalSourceId);
        var stations = db.Stations.Where(s => s.ProjectId == projectId).Select(s => s.StationId);
        var points = db.MonitoringPoints.IgnoreQueryFilters().Where(x => x.ProjectId == projectId).Select(x => x.PointId);
        var sensors = db.InstallationVersions.Where(i => points.Contains(i.PointId)).Select(i => i.SensorId);
        var measurements = db.Measurements.IgnoreQueryFilters().Where(m => m.ProjectId == projectId).Select(m => m.MeasurementId);

        // 1. phiên bản trung gian (mở rồi đóng trong giao dịch này)
        await db.SourceMappingVersions.Where(v => sources.Contains(v.SignalSourceId) && v.RecordedAt >= txStart && v.EffectiveTo != null && v.SupersededAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(v => v.SupersededAt, txStart), ct);
        await db.StationDeviceAssignments.Where(v => stations.Contains(v.StationId) && v.RecordedAt >= txStart && v.EffectiveTo != null && v.SupersededAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(v => v.SupersededAt, txStart), ct);
        await db.InstallationVersions.Where(v => points.Contains(v.PointId) && v.RecordedAt >= txStart && v.EffectiveTo != null && v.SupersededAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(v => v.SupersededAt, txStart), ct);
        await db.CalibrationVersions.Where(v => sensors.Contains(v.SensorId) && v.RecordedAt >= txStart && v.EffectiveTo != null && v.SupersededAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(v => v.SupersededAt, txStart), ct);
        await db.ZeroReadings.Where(v => sensors.Contains(v.SensorId) && v.RecordedAt >= txStart && v.EffectiveTo != null && v.SupersededAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(v => v.SupersededAt, txStart), ct);
        await db.Formulas.Where(v => v.ProjectId == projectId && v.RecordedAt >= txStart && v.EffectiveTo != null && v.SupersededAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(v => v.SupersededAt, txStart), ct);

        // 2. phiên bản đang mở → hiệu lực từ ngày đã chọn
        await db.SourceMappingVersions.Where(v => sources.Contains(v.SignalSourceId) && v.RecordedAt >= txStart && v.EffectiveTo == null && v.SupersededAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(v => v.EffectiveFrom, from), ct);
        await db.StationDeviceAssignments.Where(v => stations.Contains(v.StationId) && v.RecordedAt >= txStart && v.EffectiveTo == null && v.SupersededAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(v => v.EffectiveFrom, from), ct);
        await db.InstallationVersions.Where(v => points.Contains(v.PointId) && v.RecordedAt >= txStart && v.EffectiveTo == null && v.SupersededAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(v => v.EffectiveFrom, from), ct);
        await db.CalibrationVersions.Where(v => sensors.Contains(v.SensorId) && v.RecordedAt >= txStart && v.EffectiveTo == null && v.SupersededAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(v => v.EffectiveFrom, from), ct);
        await db.ZeroReadings.Where(v => sensors.Contains(v.SensorId) && v.RecordedAt >= txStart && v.EffectiveTo == null && v.SupersededAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(v => v.EffectiveFrom, from), ct);
        await db.Baselines.Where(v => measurements.Contains(v.MeasurementId) && v.RecordedAt >= txStart && v.EffectiveTo == null && v.SupersededAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(v => v.EffectiveFrom, from), ct);
        await db.Formulas.Where(v => v.ProjectId == projectId && v.RecordedAt >= txStart && v.EffectiveTo == null && v.SupersededAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(v => v.EffectiveFrom, from), ct);
        await db.GeometryVersions.Where(v => v.ProjectId == projectId && v.RecordedAt >= txStart && v.EffectiveTo == null && v.SupersededAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(v => v.EffectiveFrom, from), ct);
        await db.DepthPositions.Where(v => v.ProjectId == projectId && v.RecordedAt >= txStart && v.EffectiveTo == null && v.SupersededAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(v => v.EffectiveFrom, from), ct);
        await db.ThresholdRules.Where(v => v.ProjectId == projectId && v.CreatedAt >= txStart && v.EffectiveTo == null)
            .ExecuteUpdateAsync(u => u.SetProperty(v => v.EffectiveFrom, from), ct);
        db.ChangeTracker.Clear(); // các thực thể đang theo dõi mang giá trị cũ
    }

    /// <summary>ADL-200A có cảm biến analog (cổng C/D) → lấy thêm điện áp; chỉ dây rung → tần số + nhiệt độ.</summary>
    private static List<string> AceDims(PlanDatalogger l) =>
        l.Sensors.Any(s => SetupLibrary.Sensor(s.SensorType)?.Signals.Any(x => x.Kind == SignalKinds.Voltage) == true)
            ? [.. AceAdl200a.AllDimensions] : [.. AceAdl200a.DefaultDimensions];

    private static void Apply(Project x, PlanProject p)
    {
        x.Description = string.IsNullOrWhiteSpace(p.Description) ? null : p.Description.Trim();
        x.Address = string.IsNullOrWhiteSpace(p.Address) ? null : p.Address.Trim();
        x.Latitude = p.Latitude; x.Longitude = p.Longitude;
        x.MeasureIntervalSeconds = p.MeasureIntervalSeconds;
    }

    /// <summary>
    /// Một chu kỳ cho cả dự án (QĐ 26/11/2026): ghi xuống pollSeconds của mọi datalogger có cấu hình kết nối và mọi gateway của dự án
    /// (WECON: chu kỳ gửi = chu kỳ đo – đo xong gửi luôn). Bộ đọc giữ nguyên cách đọc pollSeconds; đổi chu kỳ có hiệu lực từ mốc kế tiếp.
    /// </summary>
    public static async Task ApplyIntervalAsync(AitoDbContext db, Guid projectId, int seconds, CancellationToken ct)
    {
        var ids = await (from a in db.StationDeviceAssignments
                         join s in db.Stations on a.StationId equals s.StationId
                         where s.ProjectId == projectId && a.DeviceKind == "DATALOGGER" && a.SupersededAt == null && a.EffectiveTo == null
                         select a.DeviceId).ToListAsync(ct);
        foreach (var d in await db.Dataloggers.Where(x => ids.Contains(x.DataloggerId) && x.ConnectionConfig != null).ToListAsync(ct))
        {
            if (JsonNode.Parse(d.ConnectionConfig!.RootElement.GetRawText()) is not JsonObject o) continue;
            if (o["via"]?.GetValue<string>() == Connections.Wecon) continue; // logger qua gateway: chu kỳ là của gateway
            if (o["pollSeconds"]?.GetValue<int>() == seconds) continue;
            o["pollSeconds"] = seconds;
            d.ConnectionConfig = JsonSerializer.SerializeToDocument(o);
        }
        foreach (var g in await db.Gateways.Where(x => x.ProjectId == projectId).ToListAsync(ct))
        {
            var o = JsonNode.Parse(g.Config.RootElement.GetRawText())!.AsObject();
            var changed = o["pollSeconds"]?.GetValue<int>() != seconds;
            o["pollSeconds"] = seconds;
            if (g.Model != UsrM300.Model && o["publishSeconds"]?.GetValue<int>() != seconds) { o["publishSeconds"] = seconds; changed = true; }
            if (!changed) continue;
            g.Config = JsonSerializer.SerializeToDocument(o);
            g.ConfigVersion++;
        }
        await db.SaveChangesAsync(ct);
    }

    private static bool Changed(PlanSensor s, SensorSetupService.SensorView v)
    {
        if (s.Name != v.Name || (s.Serial ?? v.Serial) != v.Serial || s.SensorType != v.Type || s.Quantity != v.Quantity || s.Unit != v.Unit || s.Method != v.Method
            || s.RangeMin != v.RangeMin || s.RangeMax != v.RangeMax || (s.Lat ?? v.Lat) != v.Lat || (s.Lon ?? v.Lon) != v.Lon || s.Elevation != v.Elevation) return true;
        foreach (var x in s.Signals)
        {
            var y = v.Signals.FirstOrDefault(z => z.Code == x.Code);
            if (y is null) return true;
            var a = x.Coefficients ?? [];
            if (a.Count != y.Coefficients.Count || a.Any(kv => !y.Coefficients.TryGetValue(kv.Key, out var w) || w != kv.Value)) return true;
            if (x.ZeroR0 is not null && (x.ZeroR0 != y.ZeroR0 || x.ZeroT0 != y.ZeroT0)) return true;
            if (x.Yellow != y.Yellow || x.Orange != y.Orange || x.Red != y.Red || (x.Direction ?? ">") != (y.Direction ?? ">")) return true;
        }
        return false;
    }

    private static async Task<string> UniqueAsync(string baseCode, Func<string, Task<bool>> taken)
    {
        var code = baseCode;
        for (var i = 2; await taken(code); i++) code = $"{baseCode}-{i}";
        return code;
    }

    /// <summary>Mã từ tên: bỏ dấu, chữ hoa, chữ/số/-; tối đa 30 ký tự.</summary>
    public static string Slug(string s)
    {
        var norm = s.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder();
        foreach (var ch in norm)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            var x = ch is 'đ' or 'Đ' ? 'D' : char.ToUpperInvariant(ch);
            sb.Append(char.IsAsciiLetterOrDigit(x) ? x : '-');
        }
        var r = System.Text.RegularExpressions.Regex.Replace(sb.ToString(), "-+", "-").Trim('-');
        return r.Length == 0 ? "DA" : r.Length > 30 ? r[..30].TrimEnd('-') : r;
    }
}
