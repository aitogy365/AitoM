using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Domain.Forecast;
using AitoMonitoring.Infrastructure.Access;
using AitoMonitoring.Infrastructure.Forecast;
using AitoMonitoring.Infrastructure.Ingestion;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.DuBao;

public sealed record ManualPointRole(string Role, string? Unit = null);
public sealed record ManualPointRequest(string Code, string? Name, string PointType, List<ManualPointRole> Roles, string? GroupCode = null, Guid? StructureId = null);
/// <summary>Một dòng mẫu Excel Việt Nam: STT · Ngày đo · Mã điểm · Cao độ (m) · Độ lún tích lũy (mm) · Chiều cao đắp (m) · Giai đoạn · Ghi chú.</summary>
/// <remarks>Mẫu chung (đập, thấm…): Role + Value thay cho các cột cố định – Ngày | Mã điểm | Vai trò | Giá trị (đơn vị hiển thị của vai trò).</remarks>
public sealed record ManualRowIn(string? PointCode, string? Date, string? Elevation, string? Settlement, string? FillHeight, string? Stage, string? Note, string? Role = null, string? Value = null);
public sealed record ManualEntryRequest(string DateFormat, string Decimal, List<ManualRowIn> Rows, string? FileName = null, string? FileSha256 = null);
public sealed record ManualParsedDto(int Row, string PointCode, Guid MeasurementId, string Role, DateTimeOffset MeasuredAt, double Value, string Unit, bool Exists);
public sealed record ManualErrorDto(int Row, string Field, string Message);
public sealed record ManualPreviewDto(IReadOnlyList<ManualParsedDto> Readings, IReadOnlyList<ManualErrorDto> Errors, IReadOnlyList<string> Stages, int Existing);
public sealed record ManualCorrectRequest(Guid MeasurementId, DateTimeOffset MeasuredAt, double Value, string Unit, string Reason);
public sealed record SurveyPointIn(string PointCode, double? H, double? SigmaHMm, double? X, double? Y, double? SigmaXyMm, bool? Stable);
public sealed record SurveyEpochRequest(DateTimeOffset EpochAt, string Method, string AdjustmentSource, string? Software, string? ReportSha256, JsonElement? Stats,
    List<SurveyPointIn> Points, string? Note, Guid? StructureId = null);

/// <summary>
/// F3 nhập số liệu đo định kỳ + F4 kỳ đo trắc địa (G1-DOT1/03 §2–3). Chỉ AITOGY ghi; xem trước bắt buộc; ghi qua chuỗi tiếp nhận hiện có
/// (ManualEntryService). Giá trị được đổi về ĐƠN VỊ GỐC của phép đo trước khi ghi (chuỗi số liệu đọc số thô).
/// </summary>
public static class ManualEntryEndpoints
{
    private static readonly Dictionary<string, (string Unit, string Suffix)> RoleDefaults = new()
    {
        ["MARK_ELEVATION"] = ("m", "H"), ["SETTLEMENT"] = ("mm", "S"), ["EMBANKMENT_HEIGHT"] = ("m", "FILL"), ["EXCAVATION_DEPTH"] = ("m", "DEPTH"),
        ["DISP_X"] = ("mm", "DX"), ["DISP_Y"] = ("mm", "DY"), ["DISP_Z"] = ("mm", "DZ"), ["WALL_DISP"] = ("mm", "WALL"), ["GROUNDWATER"] = ("m", "GW"),
        ["HEAD"] = ("m", "HEAD"), ["RESERVOIR_UP"] = ("m", "UP"), ["RESERVOIR_DOWN"] = ("m", "DOWN"), ["RAIN"] = ("mm", "RAIN"),
        ["PORE_PRESSURE"] = ("kPa", "PP"), ["AIR_TEMP"] = ("°C", "TA"), ["CONCRETE_TEMP"] = ("°C", "TC"), ["LOAD"] = ("kPa", "LOAD"), ["BAROMETRIC"] = ("kPa", "BARO"),
    };
    private static readonly string[] PointTypes = ["SURVEY_MARK", "SETTLEMENT_PLATE", "PLUMB", "WATER_GAUGE", "OTHER"];

    public static IEndpointRouteBuilder MapManualEntryEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        // Điểm đo định kỳ (mốc lún, bàn đo lún, quả dọi, thước nước) + phép đo + vai trò – một thao tác
        g.MapPost("/projects/{projectId:guid}/manual-points", async (HttpContext http, Guid projectId, ManualPointRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            if (!await db.Projects.AnyAsync(p => p.ProjectId == projectId, ct)) return ApiProblem.NotFound(http);
            var code = (r.Code ?? "").Trim();
            if (code.Length == 0 || !PointTypes.Contains(r.PointType)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", $"Cần mã điểm và loại điểm ({string.Join(", ", PointTypes)}).");
            if (r.Roles is not { Count: > 0 } || r.Roles.Any(x => !RoleDefaults.ContainsKey(x.Role)) || r.Roles.Select(x => x.Role).Distinct().Count() != r.Roles.Count)
                return ApiProblem.Of(http, 422, "VALIDATION_ERROR", $"Vai trò phải thuộc: {string.Join(", ", RoleDefaults.Keys)}, không trùng.");
            if (await db.MonitoringPoints.AnyAsync(p => p.ProjectId == projectId && p.Code == code, ct)) return ApiProblem.Of(http, 409, "CONFLICT", $"Mã điểm {code} đã có trong dự án.");
            var now = clock.GetUtcNow(); var actor = Actor(http);
            var point = new MonitoringPoint { PointId = Guid.CreateVersion7(), ProjectId = projectId, Code = code, Name = string.IsNullOrWhiteSpace(r.Name) ? code : r.Name.Trim(), PointType = r.PointType };
            db.MonitoringPoints.Add(point);
            var made = new List<object>();
            foreach (var role in r.Roles)
            {
                var unit = string.IsNullOrWhiteSpace(role.Unit) ? RoleDefaults[role.Role].Unit : role.Unit.Trim();
                var u = await db.Units.AsNoTracking().SingleOrDefaultAsync(x => x.Code == unit, ct);
                if (u is null || (SeriesRoles.Dimension[role.Role] is var dim && dim != "*" && dim != u.Dimension))
                    return ApiProblem.Of(http, 422, "INVALID_UNIT", $"Đơn vị {unit} không hợp với vai trò {role.Role}.");
                var q = await db.QuantityDefinitions.Where(x => x.Dimension == u.Dimension && x.CanonicalUnit == unit).OrderBy(x => x.Code).FirstOrDefaultAsync(ct);
                if (q is null)
                {
                    q = new QuantityDefinition { QuantityId = Guid.CreateVersion7(), Code = $"{role.Role}_{unit.ToUpperInvariant()}", Dimension = u.Dimension, CanonicalUnit = unit };
                    for (var i = 2; await db.QuantityDefinitions.AnyAsync(x => x.Code == q.Code, ct); i++) q.Code = $"{role.Role}_{unit.ToUpperInvariant()}_{i}";
                    db.QuantityDefinitions.Add(q);
                }
                var m = new Measurement { MeasurementId = Guid.CreateVersion7(), ProjectId = projectId, PointId = point.PointId, QuantityId = q.QuantityId, Code = $"{code}.{RoleDefaults[role.Role].Suffix}" };
                db.Measurements.Add(m);
                db.SeriesRoleSet.Add(new SeriesRole
                {
                    RoleId = Guid.CreateVersion7(), ProjectId = projectId, MeasurementId = m.MeasurementId, StructureId = r.StructureId, Role = role.Role,
                    GroupCode = string.IsNullOrWhiteSpace(r.GroupCode) ? null : r.GroupCode.Trim(), EffectiveFrom = DateTimeOffset.UnixEpoch, RecordedAt = now, CreatedBy = actor, ChangeReason = "Tạo điểm đo định kỳ",
                });
                made.Add(new { m.MeasurementId, m.Code, role.Role, unit });
            }
            svc.Audit(actor, "manual_point.create", "monitoring_point", point.PointId, projectId, new { code, r.PointType, roles = made }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/points/{point.PointId}", new { point.PointId, measurements = made });
        });

        g.MapPost("/projects/{projectId:guid}/manual-entry/preview", async (HttpContext http, Guid projectId, ManualEntryRequest r, AitoDbContext db, ManualEntryService svc, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var (pv, _) = await Parse(projectId, r, db, svc, ct);
            return pv is null ? ApiProblem.NotFound(http) : Results.Ok(pv);
        });

        g.MapPost("/projects/{projectId:guid}/manual-entry/commit", async (HttpContext http, Guid projectId, ManualEntryRequest r, AitoDbContext db, ManualEntryService svc, AccessService audit, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var (pv, rows) = await Parse(projectId, r, db, svc, ct);
            if (pv is null) return ApiProblem.NotFound(http);
            if (pv.Errors.Count > 0) return Results.UnprocessableEntity(new { code = "VALIDATION_ERROR", message = "Bảng nhập còn lỗi – sửa theo danh sách rồi ghi lại.", errors = pv.Errors });
            if (rows.Count == 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Không có giá trị nào để ghi.");
            var res = await svc.CommitAsync(projectId, rows, Actor(http), ct);
            audit.Audit(Actor(http), "manual_entry.commit", "ingest_batch", res.BatchId, projectId,
                new { r.FileName, r.FileSha256, rows = rows.Count, res.Accepted, res.Rejected, kind = res.Kind.ToString() }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return res.Kind is IngestionResultKind.DurableAccepted or IngestionResultKind.AlreadyAccepted
                ? Results.Ok(res)
                : Results.UnprocessableEntity(new { code = "INGEST_REJECTED", message = "Tiếp nhận từ chối lô nhập tay.", result = res });
        });

        g.MapPost("/projects/{projectId:guid}/manual-entry/correct", async (HttpContext http, Guid projectId, ManualCorrectRequest r, AitoDbContext db, ManualEntryService svc, AccessService audit, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            if (string.IsNullOrWhiteSpace(r.Reason)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Sửa số liệu bắt buộc ghi lý do.");
            var conv = await ToCanonical(db, projectId, r.MeasurementId, r.Value, r.Unit, ct);
            if (conv.Error is { } e) return ApiProblem.Of(http, 422, "INVALID_UNIT", e);
            var res = await svc.CorrectAsync(projectId, new ManualReading(r.MeasurementId, r.MeasuredAt.ToUniversalTime(), conv.Value, conv.Unit), r.Reason, Actor(http), ct);
            if (res.Accepted != 1) return Results.UnprocessableEntity(new { code = "CORRECTION_REJECTED", message = string.Join("; ", res.Problems), result = res });
            audit.Audit(Actor(http), "manual_entry.correct", "measurement", r.MeasurementId, projectId, new { r.MeasuredAt, r.Value, r.Unit, reason = r.Reason.Trim(), res.BatchId }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Ok(res);
        });

        // F4 – kỳ đo trắc địa: lưu siêu dữ liệu bình sai + ghi cao độ đã bình sai vào phép đo MARK_ELEVATION của từng điểm (qua tiếp nhận)
        g.MapGet("/projects/{projectId:guid}/survey-epochs", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            var rows = await db.SurveyEpochs.AsNoTracking().Where(x => x.ProjectId == projectId).OrderByDescending(x => x.EpochAt).ToListAsync(ct);
            return Results.Ok(rows.Select(x => new { x.EpochId, x.EpochAt, x.Method, x.AdjustmentSource, x.Software, x.ReportSha256, x.BatchId, Stats = x.Stats.RootElement, Points = x.Points.RootElement, x.Note, x.CreatedBy, x.CreatedAt }));
        });
        g.MapPost("/projects/{projectId:guid}/survey-epochs", async (HttpContext http, Guid projectId, SurveyEpochRequest r, AitoDbContext db, ManualEntryService svc, AccessService audit, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            if (!await db.Projects.AnyAsync(p => p.ProjectId == projectId, ct)) return ApiProblem.NotFound(http);
            string[] methods = ["LEVELING", "TOTAL_STATION", "GNSS", "PLUMB", "MANUAL"], sources = ["AITO_LEVELNET", "AITO_PLANNET", "EXTERNAL", "NONE"];
            if (!methods.Contains(r.Method) || !sources.Contains(r.AdjustmentSource)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Phương pháp đo / nguồn bình sai không hợp lệ.");
            if (r.Points is not { Count: > 0 }) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Kỳ đo cần ít nhất một điểm.");
            var codes = r.Points.Select(p => p.PointCode.Trim()).ToList();
            var map = await (from p in db.MonitoringPoints.AsNoTracking()
                             join m in db.Measurements.AsNoTracking() on p.PointId equals m.PointId
                             join sr in db.SeriesRoleSet.AsNoTracking() on m.MeasurementId equals sr.MeasurementId
                             join q in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals q.QuantityId
                             where p.ProjectId == projectId && codes.Contains(p.Code) && sr.Role == "MARK_ELEVATION" && sr.SupersededAt == null
                             select new { p.Code, m.MeasurementId, q.CanonicalUnit }).ToListAsync(ct);
            var errs = new List<string>(); var rows = new List<ManualReading>();
            foreach (var p in r.Points.Where(p => p.H is not null))
            {
                var m = map.FirstOrDefault(x => x.Code == p.PointCode.Trim());
                if (m is null) { errs.Add($"{p.PointCode}: chưa có phép đo vai trò MARK_ELEVATION."); continue; }
                if (!double.IsFinite(p.H!.Value)) { errs.Add($"{p.PointCode}: cao độ không hợp lệ."); continue; }
                var conv = await ToCanonical(db, projectId, m.MeasurementId, p.H.Value, "m", ct);
                if (conv.Error is { } e) { errs.Add($"{p.PointCode}: {e}"); continue; }
                rows.Add(new ManualReading(m.MeasurementId, r.EpochAt.ToUniversalTime(), conv.Value, conv.Unit));
            }
            if (errs.Count > 0) return Results.UnprocessableEntity(new { code = "VALIDATION_ERROR", message = "Kỳ đo còn lỗi.", errors = errs });
            Guid? batch = null;
            if (rows.Count > 0)
            {
                var res = await svc.CommitAsync(projectId, rows, Actor(http), ct);
                if (res.Kind is not (IngestionResultKind.DurableAccepted or IngestionResultKind.AlreadyAccepted) || res.Rejected > 0)
                    return Results.UnprocessableEntity(new { code = "INGEST_REJECTED", message = "Tiếp nhận từ chối cao độ của kỳ đo (trùng thời điểm với giá trị khác? dùng chức năng sửa).", result = res });
                batch = res.BatchId;
            }
            var ep = new SurveyEpoch
            {
                EpochId = Guid.CreateVersion7(), ProjectId = projectId, StructureId = r.StructureId, EpochAt = r.EpochAt.ToUniversalTime(), Method = r.Method, AdjustmentSource = r.AdjustmentSource,
                Software = r.Software, ReportSha256 = r.ReportSha256, BatchId = batch,
                Stats = r.Stats is { ValueKind: JsonValueKind.Object } st ? JsonDocument.Parse(st.GetRawText()) : JsonDocument.Parse("{}"),
                Points = JsonSerializer.SerializeToDocument(r.Points, new JsonSerializerOptions(JsonSerializerDefaults.Web)), Note = r.Note, CreatedBy = Actor(http), CreatedAt = clock.GetUtcNow(),
            };
            db.SurveyEpochs.Add(ep);
            audit.Audit(Actor(http), "survey_epoch.create", "survey_epoch", ep.EpochId, projectId, new { r.EpochAt, r.Method, r.AdjustmentSource, points = r.Points.Count, batch }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/projects/{projectId}/survey-epochs", new { ep.EpochId, ep.BatchId, values = rows.Count });
        });
        return app;
    }

    /// <summary>Đọc bảng nhập → giá trị theo vai trò của từng điểm; lỗi từng ô; không ghi gì.</summary>
    private static async Task<(ManualPreviewDto? Preview, List<ManualReading> Rows)> Parse(Guid projectId, ManualEntryRequest r, AitoDbContext db, ManualEntryService svc, CancellationToken ct)
    {
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.ProjectId == projectId, ct);
        if (project is null) return (null, []);
        var tz = TimeZoneInfo.FindSystemTimeZoneById(project.Timezone);
        var codes = r.Rows.Select(x => (x.PointCode ?? "").Trim()).Where(x => x.Length > 0).Distinct().ToList();
        var roles = await (from p in db.MonitoringPoints.AsNoTracking()
                           join m in db.Measurements.AsNoTracking() on p.PointId equals m.PointId
                           join sr in db.SeriesRoleSet.AsNoTracking() on m.MeasurementId equals sr.MeasurementId
                           where p.ProjectId == projectId && codes.Contains(p.Code) && sr.SupersededAt == null
                           select new { p.Code, sr.Role, m.MeasurementId }).ToListAsync(ct);
        var errors = new List<ManualErrorDto>(); var parsed = new List<(int Row, string Code, Guid M, string Role, DateTimeOffset T, double V, string U)>();
        for (var i = 0; i < r.Rows.Count; i++)
        {
            var x = r.Rows[i]; var row = i + 1; var code = (x.PointCode ?? "").Trim();
            if (code.Length == 0 && string.IsNullOrWhiteSpace(x.Date) && string.IsNullOrWhiteSpace(x.Elevation) && string.IsNullOrWhiteSpace(x.Settlement) && string.IsNullOrWhiteSpace(x.FillHeight) && string.IsNullOrWhiteSpace(x.Value)) continue;
            if (code.Length == 0) { errors.Add(new(row, "pointCode", "Thiếu mã điểm.")); continue; }
            DateTimeOffset t;
            try { t = ManualParse.Time(x.Date, r.DateFormat, tz); }
            catch (ForecastException e) { errors.Add(new(row, "date", e.Message)); continue; }
            var any = false;
            var cols = string.IsNullOrWhiteSpace(x.Role)
                ? new[] { ("elevation", x.Elevation, "MARK_ELEVATION", "m"), ("settlement", x.Settlement, "SETTLEMENT", "mm"), ("fillHeight", x.FillHeight, "EMBANKMENT_HEIGHT", "m") }
                : SeriesRoles.Dimension.ContainsKey(x.Role.Trim().ToUpperInvariant())
                    ? [("value", x.Value, x.Role.Trim().ToUpperInvariant(), ProblemService.DisplayUnit(x.Role.Trim().ToUpperInvariant()))]
                    : null;
            if (cols is null) { errors.Add(new(row, "role", $"Vai trò không hợp lệ: {x.Role}.")); continue; }
            foreach (var (field, text, role, unit) in cols)
            {
                if (string.IsNullOrWhiteSpace(text)) continue;
                any = true;
                double v;
                try { v = ManualParse.Number(text, r.Decimal); }
                catch (ForecastException e) { errors.Add(new(row, field, e.Message)); continue; }
                var m = roles.FirstOrDefault(z => z.Code == code && z.Role == role);
                if (m is null) { errors.Add(new(row, field, $"Điểm {code} chưa có phép đo vai trò {role} (tạo điểm đo định kỳ hoặc gắn vai trò trước).")); continue; }
                parsed.Add((row, code, m.MeasurementId, role, t, v, unit));
            }
            if (!any) errors.Add(new(row, "value", "Dòng không có giá trị."));
        }
        var dups = parsed.GroupBy(p => (p.M, p.T)).Where(gp => gp.Count() > 1).SelectMany(gp => gp.Skip(1)).ToList();
        foreach (var dp in dups) errors.Add(new(dp.Row, "date", $"Trùng thời điểm với dòng khác cho điểm {dp.Code} ({dp.Role})."));
        var readings = new List<ManualReading>();
        foreach (var p in parsed)
        {
            var conv = await ToCanonical(db, projectId, p.M, p.V, p.U, ct);
            if (conv.Error is { } e) { errors.Add(new(p.Row, p.Role, e)); continue; }
            readings.Add(new ManualReading(p.M, p.T, conv.Value, conv.Unit));
        }
        var exists = await svc.ExistingAsync(projectId, readings, ct);
        var dto = parsed.Zip(readings).Select(z => new ManualParsedDto(z.First.Row, z.First.Code, z.First.M, z.First.Role, z.First.T, z.Second.Value, z.Second.Unit,
            exists.Contains(ManualParse.SampleId(z.First.M, z.First.T)))).ToList();
        var stages = r.Rows.Select(x => x.Stage?.Trim()).Where(s => !string.IsNullOrEmpty(s)).Distinct().Select(s => s!).ToList();
        return (new ManualPreviewDto(dto, errors.OrderBy(e => e.Row).ToList(), stages, dto.Count(d => d.Exists)), errors.Count > 0 ? [] : readings);
    }

    /// <summary>Đổi giá trị sang đơn vị gốc của phép đo (hệ số SI của danh mục đơn vị); khác thứ nguyên → lỗi.</summary>
    private static async Task<(double Value, string Unit, string? Error)> ToCanonical(AitoDbContext db, Guid projectId, Guid measurementId, double value, string unit, CancellationToken ct)
    {
        var target = await (from m in db.Measurements.AsNoTracking() join q in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals q.QuantityId
                            where m.MeasurementId == measurementId && m.ProjectId == projectId select new { q.CanonicalUnit, q.Dimension }).SingleOrDefaultAsync(ct);
        if (target is null) return (0, "", "Phép đo không thuộc dự án.");
        var units = await db.Units.AsNoTracking().Where(u => u.Code == unit || u.Code == target.CanonicalUnit).ToListAsync(ct);
        var src = units.FirstOrDefault(u => u.Code == unit); var dst = units.FirstOrDefault(u => u.Code == target.CanonicalUnit);
        if (src is null || dst is null) return (0, "", $"Đơn vị {unit} chưa có trong danh mục.");
        if (src.Dimension != dst.Dimension) return (0, "", $"Đơn vị {unit} khác thứ nguyên với phép đo ({target.CanonicalUnit}).");
        var si = value * src.ToSiFactor + src.ToSiOffset;
        return ((si - dst.ToSiOffset) / dst.ToSiFactor, dst.Code, null);
    }

    private static async Task<IResult?> Admin(HttpContext http)
    {
        var scope = await http.ScopeAsync();
        if (scope is null) return Results.Unauthorized();
        return scope.IsAitogy ? null : ApiProblem.Forbidden(http);
    }

    private static string Actor(HttpContext http) => http.User.AccountId().ToString();
}
