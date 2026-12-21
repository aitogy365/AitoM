using System.Security.Cryptography;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Access;
using AitoGSM.Domain.Engineering;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Engineering;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AitoGSM.Api.KyThuat;

public sealed record SensorDto(Guid SensorId, string Manufacturer, string ModelCode, string SerialNumber, string Status, string? SensorProfileCode,
    Guid? PointId, string? PointCode, Guid? ProjectId);
public sealed record SetSensorProfileRequest(string? ProfileCode, string Reason);
public sealed record CreateCalibrationRequest(string CertificateNo, Dictionary<string, double> Coefficients, string OutputUnit, DateTimeOffset EffectiveFrom,
    string? Note, string? CertificateBase64, string? CertificateFileName, Dictionary<string, string>? CoefficientUnits = null);
public sealed record CalibrationDto(Guid CalibrationId, Guid SensorId, string CertificateNo, JsonElement Coefficients, string OutputUnit, DateTimeOffset EffectiveFrom,
    DateTimeOffset? EffectiveTo, string Status, string CreatedBy, string? ApprovedBy, DateTimeOffset? ApprovedAt, string? Note, string? CertificateFileName, string? CertificateSha256,
    JsonElement? CoefficientUnits = null);
public sealed record CreateZeroRequest(double R0Digit, double? T0Celsius, DateTimeOffset ReadAt, string Method, DateTimeOffset EffectiveFrom, string? Note,
    string? ZeroKind = null, double? BarometerAtZero = null, string? BarometerUnit = null);
public sealed record ZeroDto(Guid ZeroId, Guid SensorId, double R0Digit, double? T0Celsius, DateTimeOffset ReadAt, string Method, DateTimeOffset EffectiveFrom,
    DateTimeOffset? EffectiveTo, string Status, string CreatedBy, string? ApprovedBy, DateTimeOffset? ApprovedAt, string? Note,
    string ZeroKind = "FIELD", double? BarometerAtZero = null, string? BarometerUnit = null);
public sealed record CreateBaselineRequest(double Value, string Unit, DateTimeOffset PeriodFrom, DateTimeOffset PeriodTo, string Method, DateTimeOffset EffectiveFrom, string? Note);
public sealed record BaselineDto(Guid BaselineId, Guid MeasurementId, double Value, string Unit, DateTimeOffset PeriodFrom, DateTimeOffset PeriodTo, string Method,
    DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, string Status, string CreatedBy, string? ApprovedBy, string? Note);
public sealed record CreateFormulaRequest(Guid OutputMeasurementId, Guid SensorId, string Method, Guid FrequencyMeasurementId, Guid? TemperatureMeasurementId,
    FormulaParameters Parameters, DateTimeOffset EffectiveFrom, string? Note);
public sealed record FormulaDto(Guid FormulaId, Guid OutputMeasurementId, string OutputCode, Guid SensorId, string SensorSerial, string Method,
    Guid FrequencyMeasurementId, Guid? TemperatureMeasurementId, JsonElement Parameters, DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo,
    int Revision, string Status, string CreatedBy, string? ApprovedBy, DateTimeOffset? ApprovedAt, string? Note);
public sealed record DecisionRequest(string? Reason);
public sealed record RecalcRequest(DateTimeOffset From, DateTimeOffset To, string Reason);
public sealed record RunDto(Guid RunId, Guid FormulaId, string Kind, DateTimeOffset? FromTime, DateTimeOffset? ToTime, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt,
    string Status, int InputCount, int ResultCount, int UnavailableCount, string EngineVersion, string? RequestedBy, string? Reason, string? Error);
public sealed record EngineeringReadingDto(DateTimeOffset MeasuredAt, double? Value, string Unit, string Quality, string? Reason, Guid RunId, string Method,
    DateTimeOffset ComputedAt, int Versions, IReadOnlyList<RawInputDto>? Inputs = null);
/// <summary>Một số đo gốc đầu vào (vd. 12,003 mA; 2345,6 Hz; 25,1 °C).</summary>
public sealed record RawInputDto(double? Value, string Unit);
public sealed record EngineeringReadingsDto(Guid MeasurementId, string Timezone, DateTimeOffset From, DateTimeOffset To, IReadOnlyList<EngineeringReadingDto> Rows);

/// <summary>
/// Menu 06 (Hồ sơ thiết bị: cảm biến, chứng chỉ) và Menu 08 (Kỹ thuật: công thức, hiệu chuẩn, zero &amp; baseline) – SRS Ch.06–07, ICD-R01-05 §8.
/// Ghi chỉ AITOGY; AITOGY nhập là tự duyệt, có hiệu lực ngay (QĐ đơn giản hóa 24/11/2026 thay QĐ-G3-04). Kết quả kỹ thuật đọc theo quyền dự án (Viewer xem được).
/// </summary>
public static class EngineeringEndpoints
{
    private static readonly Dictionary<string, string> OutputDimension = new()
    {
        [OutputKinds.Pressure] = "pressure", [OutputKinds.WaterLevel] = "length", [OutputKinds.Displacement] = "length",
        [OutputKinds.Strain] = "strain", [OutputKinds.Force] = "force", [OutputKinds.Temperature] = "temperature",
    };
    private static readonly Dictionary<string, string> InputDimension = new()
    { [InputKinds.Frequency] = "frequency", [InputKinds.Current] = "current", [InputKinds.Voltage] = "voltage", [InputKinds.Resistance] = "resistance" };
    public const int MaxCertificateBytes = 10 * 1024 * 1024;

    public static IEndpointRouteBuilder MapEngineeringEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        // ---------- thư viện ----------
        g.MapGet("/methods", async (HttpContext http) => await Admin(http) is { } d ? d : Results.Ok(EngineeringMethods.All));
        g.MapGet("/sensor-profiles", async (HttpContext http, AitoDbContext db, CancellationToken ct) =>
            await Admin(http) is { } d ? d : Results.Ok(await db.SensorProfiles.AsNoTracking().OrderBy(p => p.Code).ToListAsync(ct)));

        // ---------- Menu 06: cảm biến ----------
        g.MapGet("/sensors", async (HttpContext http, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var now = clock.GetUtcNow();
            var inst = await (from i in db.InstallationVersions.AsNoTracking()
                              join p in db.MonitoringPoints.AsNoTracking() on i.PointId equals p.PointId
                              where i.SupersededAt == null && i.EffectiveFrom <= now && (i.EffectiveTo == null || i.EffectiveTo > now)
                              select new { i.SensorId, p.PointId, p.Code, p.ProjectId }).ToListAsync(ct);
            var sensors = await db.PhysicalSensors.AsNoTracking().OrderBy(s => s.Manufacturer).ThenBy(s => s.SerialNumber).ToListAsync(ct);
            return Results.Ok(sensors.Select(s =>
            {
                var i = inst.FirstOrDefault(x => x.SensorId == s.SensorId);
                return new SensorDto(s.SensorId, s.Manufacturer, s.ModelCode, s.SerialNumber, s.Status, s.SensorProfileCode, i?.PointId, i?.Code, i?.ProjectId);
            }));
        });

        g.MapPut("/sensors/{id:guid}/profile", async (HttpContext http, Guid id, SetSensorProfileRequest r, AitoDbContext db, AccessService svc, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var s = await db.PhysicalSensors.SingleOrDefaultAsync(x => x.SensorId == id, ct);
            if (s is null) return ApiProblem.NotFound(http);
            if (string.IsNullOrWhiteSpace(r.Reason)) return Bad(http, "Cần lý do.");
            if (r.ProfileCode is not null && !await db.SensorProfiles.AnyAsync(p => p.Code == r.ProfileCode, ct)) return Bad(http, "Hồ sơ cảm biến không tồn tại.");
            var before = s.SensorProfileCode;
            s.SensorProfileCode = r.ProfileCode;
            svc.Audit(Actor(http), "sensor.profile", "physical_sensor", id, null, new { before, after = r.ProfileCode, reason = r.Reason.Trim() }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // ---------- hiệu chuẩn (chứng chỉ serial) ----------
        g.MapGet("/sensors/{id:guid}/calibrations", async (HttpContext http, Guid id, AitoDbContext db, CancellationToken ct) =>
            await Admin(http) is { } d ? d : Results.Ok((await db.CalibrationVersions.AsNoTracking().Where(c => c.SensorId == id).OrderByDescending(c => c.EffectiveFrom).ToListAsync(ct)).Select(Cal)));

        g.MapPost("/sensors/{id:guid}/calibrations", async (HttpContext http, Guid id, CreateCalibrationRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            if (!await db.PhysicalSensors.AnyAsync(s => s.SensorId == id, ct)) return ApiProblem.NotFound(http);
            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(r.CertificateNo) || r.CertificateNo.Length > 128) errors.Add("Số chứng chỉ 1–128 ký tự");
            if (r.Coefficients is null || r.Coefficients.Count == 0 || r.Coefficients.Any(c => !double.IsFinite(c.Value) || c.Key.Length > 16)) errors.Add("Hệ số phải là số hữu hạn");
            if (!await db.Units.AnyAsync(u => u.Code == r.OutputUnit, ct)) errors.Add("Đơn vị đầu ra chưa có trong danh mục đơn vị");
            if (r.CoefficientUnits is { } cu && (cu.Keys.Any(k => r.Coefficients?.ContainsKey(k) != true) || cu.Values.Any(v => string.IsNullOrWhiteSpace(v) || v.Length > 32)))
                errors.Add("Đơn vị hệ số phải ứng với hệ số đã nhập (≤ 32 ký tự)");
            byte[]? file = null;
            if (r.CertificateBase64 is { Length: > 0 })
            {
                try { file = System.Convert.FromBase64String(r.CertificateBase64); } catch (FormatException) { errors.Add("Tệp chứng chỉ không hợp lệ"); }
                if (file is { Length: > MaxCertificateBytes }) errors.Add("Tệp chứng chỉ quá 10 MB");
            }
            if (errors.Count > 0) return Bad(http, "Hiệu chuẩn không hợp lệ.", errors);
            var c = new CalibrationVersion
            {
                CalibrationId = Guid.CreateVersion7(), SensorId = id, CertificateNo = r.CertificateNo.Trim(), Coefficients = JsonSerializer.SerializeToDocument(r.Coefficients),
                OutputUnit = r.OutputUnit, EffectiveFrom = r.EffectiveFrom.ToUniversalTime(), RecordedAt = clock.GetUtcNow(), Status = ApprovalStatuses.Draft,
                CoefficientUnits = r.CoefficientUnits is { Count: > 0 } u ? JsonSerializer.SerializeToDocument(u) : null,
                CreatedBy = Actor(http), Note = r.Note, CertificateFile = file, CertificateFileName = file is null ? null : Path.GetFileName(r.CertificateFileName ?? "chung-chi"),
                CertificateSha256 = file is null ? null : System.Convert.ToHexStringLower(SHA256.HashData(file)),
            };
            db.CalibrationVersions.Add(c);
            svc.Audit(Actor(http), "calibration.create", "calibration_version", c.CalibrationId, null, new { c.CertificateNo, r.Coefficients, c.OutputUnit, c.EffectiveFrom }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            if (await AutoApprove(http, db, svc, clock, ct, "calibration", c, CloseCal(db, ct)) is { } fail) return fail;
            return Results.Created($"/api/v1/calibrations/{c.CalibrationId}", Cal(c));
        }).WithMetadata(new RequestSizeLimitAttribute(16 * 1024 * 1024));

        g.MapGet("/calibrations/{id:guid}/certificate", async (HttpContext http, Guid id, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var c = await db.CalibrationVersions.AsNoTracking().SingleOrDefaultAsync(x => x.CalibrationId == id, ct);
            return c?.CertificateFile is null ? ApiProblem.NotFound(http) : Results.File(c.CertificateFile, "application/octet-stream", c.CertificateFileName);
        });

        g.MapPost("/calibrations/{id:guid}/approve", (HttpContext http, Guid id, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
            Decide(http, db, svc, clock, ct, "calibration", async () => await db.CalibrationVersions.SingleOrDefaultAsync(x => x.CalibrationId == id, ct), true, null,
                CloseCal(db, ct)));
        g.MapPost("/calibrations/{id:guid}/reject", (HttpContext http, Guid id, DecisionRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
            Decide<CalibrationVersion>(http, db, svc, clock, ct, "calibration", async () => await db.CalibrationVersions.SingleOrDefaultAsync(x => x.CalibrationId == id, ct), false, r.Reason, null));

        // ---------- zero ----------
        g.MapGet("/sensors/{id:guid}/zeros", async (HttpContext http, Guid id, AitoDbContext db, CancellationToken ct) =>
            await Admin(http) is { } d ? d : Results.Ok((await db.ZeroReadings.AsNoTracking().Where(z => z.SensorId == id).OrderByDescending(z => z.EffectiveFrom).ToListAsync(ct)).Select(Zero)));

        g.MapPost("/sensors/{id:guid}/zeros", async (HttpContext http, Guid id, CreateZeroRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            if (!await db.PhysicalSensors.AnyAsync(s => s.SensorId == id, ct)) return ApiProblem.NotFound(http);
            if (!double.IsFinite(r.R0Digit) || r.R0Digit <= 0 || (r.T0Celsius is { } t0 && !double.IsFinite(t0)) || string.IsNullOrWhiteSpace(r.Method))
                return Bad(http, "R0 (digit, > 0), T0 (°C) và phương pháp lấy zero là bắt buộc/hợp lệ.");
            var kind = (r.ZeroKind ?? "FIELD").ToUpperInvariant();
            if (kind is not ("FIELD" or "FACTORY")) return Bad(http, "Loại zero: FIELD (hiện trường) hoặc FACTORY (nhà máy).");
            if ((r.BarometerAtZero is null) != string.IsNullOrWhiteSpace(r.BarometerUnit) || (r.BarometerAtZero is { } s0 && !double.IsFinite(s0)))
                return Bad(http, "Khí áp tại zero cần cả giá trị và đơn vị.");
            if (r.BarometerUnit is { Length: > 0 } bu && !await db.Units.AnyAsync(u => u.Code == bu && u.Dimension == "pressure", ct))
                return Bad(http, "Đơn vị khí áp phải là đơn vị áp suất trong danh mục.");
            var z = new ZeroReadingVersion
            {
                ZeroId = Guid.CreateVersion7(), SensorId = id, R0Digit = r.R0Digit, T0Celsius = r.T0Celsius, ReadAt = r.ReadAt.ToUniversalTime(), Method = r.Method.Trim(),
                ZeroKind = kind, BarometerAtZero = r.BarometerAtZero, BarometerUnit = string.IsNullOrWhiteSpace(r.BarometerUnit) ? null : r.BarometerUnit.Trim(),
                EffectiveFrom = r.EffectiveFrom.ToUniversalTime(), RecordedAt = clock.GetUtcNow(), Status = ApprovalStatuses.Draft, CreatedBy = Actor(http), Note = r.Note,
            };
            db.ZeroReadings.Add(z);
            svc.Audit(Actor(http), "zero.create", "zero_reading", z.ZeroId, null, new { z.R0Digit, z.T0Celsius, z.ReadAt, z.Method, z.EffectiveFrom }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            if (await AutoApprove(http, db, svc, clock, ct, "zero", z, CloseZero(db, ct)) is { } fail) return fail;
            return Results.Created($"/api/v1/zeros/{z.ZeroId}", Zero(z));
        });
        g.MapPost("/zeros/{id:guid}/approve", (HttpContext http, Guid id, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
            Decide(http, db, svc, clock, ct, "zero", async () => await db.ZeroReadings.SingleOrDefaultAsync(x => x.ZeroId == id, ct), true, null,
                CloseZero(db, ct)));
        g.MapPost("/zeros/{id:guid}/reject", (HttpContext http, Guid id, DecisionRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
            Decide<ZeroReadingVersion>(http, db, svc, clock, ct, "zero", async () => await db.ZeroReadings.SingleOrDefaultAsync(x => x.ZeroId == id, ct), false, r.Reason, null));

        // ---------- baseline ----------
        g.MapGet("/measurements/{id:guid}/baselines", async (HttpContext http, Guid id, AitoDbContext db, CancellationToken ct) =>
            await Admin(http) is { } d ? d : Results.Ok((await db.Baselines.AsNoTracking().Where(b => b.MeasurementId == id).OrderByDescending(b => b.EffectiveFrom).ToListAsync(ct)).Select(Base)));
        g.MapPost("/measurements/{id:guid}/baselines", async (HttpContext http, Guid id, CreateBaselineRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            if (!await db.Measurements.AnyAsync(m => m.MeasurementId == id, ct)) return ApiProblem.NotFound(http);
            if (!double.IsFinite(r.Value) || r.PeriodTo <= r.PeriodFrom || string.IsNullOrWhiteSpace(r.Method) || !await db.Units.AnyAsync(u => u.Code == r.Unit, ct))
                return Bad(http, "Giá trị, giai đoạn ổn định (đến > từ), đơn vị đã đăng ký và phương pháp là bắt buộc.");
            var b = new BaselineVersion
            {
                BaselineId = Guid.CreateVersion7(), MeasurementId = id, Value = r.Value, Unit = r.Unit, PeriodFrom = r.PeriodFrom.ToUniversalTime(), PeriodTo = r.PeriodTo.ToUniversalTime(),
                Method = r.Method.Trim(), EffectiveFrom = r.EffectiveFrom.ToUniversalTime(), RecordedAt = clock.GetUtcNow(), Status = ApprovalStatuses.Draft, CreatedBy = Actor(http), Note = r.Note,
            };
            db.Baselines.Add(b);
            svc.Audit(Actor(http), "baseline.create", "baseline_version", b.BaselineId, null, new { b.Value, b.Unit, b.PeriodFrom, b.PeriodTo, b.Method }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            if (await AutoApprove(http, db, svc, clock, ct, "baseline", b, CloseBase(db, ct)) is { } fail) return fail;
            return Results.Created($"/api/v1/baselines/{b.BaselineId}", Base(b));
        });
        g.MapPost("/baselines/{id:guid}/approve", (HttpContext http, Guid id, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
            Decide(http, db, svc, clock, ct, "baseline", async () => await db.Baselines.SingleOrDefaultAsync(x => x.BaselineId == id, ct), true, null,
                CloseBase(db, ct)));
        g.MapPost("/baselines/{id:guid}/reject", (HttpContext http, Guid id, DecisionRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
            Decide<BaselineVersion>(http, db, svc, clock, ct, "baseline", async () => await db.Baselines.SingleOrDefaultAsync(x => x.BaselineId == id, ct), false, r.Reason, null));

        // ---------- Menu 08: công thức ----------
        g.MapGet("/projects/{projectId:guid}/formulas", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var list = await (from f in db.Formulas.AsNoTracking()
                              join m in db.Measurements.AsNoTracking() on f.OutputMeasurementId equals m.MeasurementId
                              join s in db.PhysicalSensors.AsNoTracking() on f.SensorId equals s.SensorId
                              where f.ProjectId == projectId
                              orderby m.Code, f.EffectiveFrom descending
                              select new { f, m.Code, s.SerialNumber }).ToListAsync(ct);
            return Results.Ok(list.Select(x => Form(x.f, x.Code, x.SerialNumber)));
        });

        g.MapPost("/projects/{projectId:guid}/formulas", async (HttpContext http, Guid projectId, CreateFormulaRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            if (!await db.Projects.AnyAsync(p => p.ProjectId == projectId, ct)) return ApiProblem.NotFound(http);
            var errors = await ValidateFormulaAsync(db, projectId, r, ct, isNew: true);
            if (errors.Count > 0) return Bad(http, "Công thức không hợp lệ.", errors);
            var f = new FormulaVersion
            {
                FormulaId = Guid.CreateVersion7(), ProjectId = projectId, OutputMeasurementId = r.OutputMeasurementId, SensorId = r.SensorId, Method = r.Method,
                FrequencyMeasurementId = r.FrequencyMeasurementId, TemperatureMeasurementId = r.TemperatureMeasurementId,
                Parameters = JsonSerializer.SerializeToDocument(r.Parameters, EngineeringService.ParamJson), EffectiveFrom = r.EffectiveFrom.ToUniversalTime(),
                RecordedAt = clock.GetUtcNow(), Status = ApprovalStatuses.Draft, CreatedBy = Actor(http), Note = r.Note,
                Revision = await db.Formulas.CountAsync(x => x.OutputMeasurementId == r.OutputMeasurementId, ct) + 1,
            };
            db.Formulas.Add(f);
            svc.Audit(Actor(http), "formula.create", "formula_version", f.FormulaId, projectId, new { r.Method, r.OutputMeasurementId, r.SensorId, r.Parameters, f.EffectiveFrom }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            if (await AutoApprove(http, db, svc, clock, ct, "formula", f, CloseForm(db, ct)) is { } fail) return fail;
            return Results.Created($"/api/v1/formulas/{f.FormulaId}", new { f.FormulaId });
        });

        g.MapPost("/formulas/{id:guid}/approve", async (HttpContext http, Guid id, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            var f = await db.Formulas.AsNoTracking().SingleOrDefaultAsync(x => x.FormulaId == id, ct);
            if (f is not null)
            {
                var req = new CreateFormulaRequest(f.OutputMeasurementId, f.SensorId, f.Method, f.FrequencyMeasurementId, f.TemperatureMeasurementId,
                    JsonSerializer.Deserialize<FormulaParameters>(f.Parameters.RootElement.GetRawText(), EngineeringService.ParamJson)!, f.EffectiveFrom, f.Note);
                var errs = await ValidateFormulaAsync(db, f.ProjectId, req, ct); // kiểm lại lúc duyệt (hồ sơ/đại lượng có thể đã đổi)
                if (errs.Count > 0 && await Admin(http) is null) return Bad(http, "Công thức không còn hợp lệ.", errs);
            }
            return await Decide(http, db, svc, clock, ct, "formula", async () => await db.Formulas.SingleOrDefaultAsync(x => x.FormulaId == id, ct), true, null,
                CloseForm(db, ct));
        });
        g.MapPost("/formulas/{id:guid}/reject", (HttpContext http, Guid id, DecisionRequest r, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct) =>
            Decide<FormulaVersion>(http, db, svc, clock, ct, "formula", async () => await db.Formulas.SingleOrDefaultAsync(x => x.FormulaId == id, ct), false, r.Reason, null));

        g.MapPost("/formulas/{id:guid}/recalculate", async (HttpContext http, Guid id, RecalcRequest r, AitoDbContext db, EngineeringService eng, AccessService svc, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var f = await db.Formulas.AsNoTracking().SingleOrDefaultAsync(x => x.FormulaId == id, ct);
            if (f is null) return ApiProblem.NotFound(http);
            if (f.Status != ApprovalStatuses.Approved || f.SupersededAt is not null) return Bad(http, "Chỉ tính lại công thức đã duyệt.");
            if (string.IsNullOrWhiteSpace(r.Reason) || r.To <= r.From || r.To - r.From > TimeSpan.FromDays(400)) return Bad(http, "Cần lý do và khoảng thời gian hợp lệ (≤ 400 ngày).");
            try
            {
                var run = await eng.RecalculateAsync(id, r.From, r.To, r.Reason.Trim(), Actor(http), ct);
                svc.Audit(Actor(http), "formula.recalculate", "calculation_run", run.RunId, f.ProjectId, new { r.From, r.To, reason = r.Reason.Trim(), run.ResultCount, run.UnavailableCount }, http.TraceIdentifier);
                await db.SaveChangesAsync(ct);
                return Results.Ok(Run(run));
            }
            catch (InvalidOperationException ex) { return Bad(http, ex.Message); }
            catch (ClickHouseException) { return ApiProblem.Of(http, 503, "TIMESERIES_UNAVAILABLE", "Kho chuỗi thời gian chưa sẵn sàng – chưa tính lại."); }
        });

        g.MapGet("/projects/{projectId:guid}/calculation-runs", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
            await Admin(http) is { } d ? d : Results.Ok((await db.CalculationRuns.AsNoTracking().Where(x => x.ProjectId == projectId).OrderByDescending(x => x.StartedAt).Take(200).ToListAsync(ct)).Select(Run)));

        // ---------- Menu 07: lớp ENGINEERING (theo quyền dự án) ----------
        g.MapGet("/projects/{projectId:guid}/data/engineering", async (HttpContext http, Guid projectId, Guid measurementId, DateTimeOffset? from, DateTimeOffset? to, int? limit,
            AitoDbContext db, EngineeringQueries q, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            if (!await db.Measurements.AnyAsync(m => m.MeasurementId == measurementId && m.ProjectId == projectId, ct)) return ApiProblem.NotFound(http);
            var t = to ?? clock.GetUtcNow(); var f = from ?? t.AddDays(-7);
            if (f >= t || t - f > TimeSpan.FromDays(400)) return Bad(http, "Khoảng thời gian không hợp lệ (tối đa 400 ngày).");
            var tz = await db.Projects.AsNoTracking().Where(p => p.ProjectId == projectId).Select(p => p.Timezone).SingleAsync(ct);
            try
            {
                var rows = await q.CurrentAsync(projectId, measurementId, f, t, Math.Clamp(limit ?? 1000, 1, 5000), ct);
                // Kèm số đo gốc đầu vào (mA, Hz, nhiệt độ…) của từng kết quả – bảng số liệu hiện thêm cột "Số đo gốc".
                var ids = rows.SelectMany(r => r.InputIds ?? []).Distinct().ToList();
                var raw = ids.Count == 0 ? [] : await q.RawBySamplesAsync(projectId, await AitoGSM.Infrastructure.Engineering.FormulaInputs.MeasurementsAsync(db, measurementId, ct), ids, f, t, ct);
                return Results.Ok(new EngineeringReadingsDto(measurementId, tz, f, t, rows.Select(r => new EngineeringReadingDto(
                    new DateTimeOffset(DateTime.SpecifyKind(r.MeasuredAt, DateTimeKind.Utc)), r.Value, r.Unit, r.Quality, r.Reason, r.RunId, r.Method,
                    new DateTimeOffset(DateTime.SpecifyKind(r.ComputedAt, DateTimeKind.Utc)), r.Versions,
                    (r.InputIds ?? []).Where(raw.ContainsKey).Select(i => new RawInputDto(raw[i].RawNumber, raw[i].SourceUnit))
                        .OrderBy(x => UnitOrder(x.Unit)).ToList())).ToList()));
            }
            catch (ClickHouseException) { return ApiProblem.Of(http, 503, "TIMESERIES_UNAVAILABLE", "Kho chuỗi thời gian chưa sẵn sàng."); }
        });

        return app;
    }

    /// <summary>Thứ tự hiển thị số đo gốc: tín hiệu chính (mA/V/Hz/digit) trước, nhiệt độ sau.</summary>
    private static int UnitOrder(string unit) => unit is "°C" or "degC" or "C" ? 1 : 0;

    // ------------------------------------------------------------------ kiểm tra công thức
    private static async Task<List<string>> ValidateFormulaAsync(AitoDbContext db, Guid projectId, CreateFormulaRequest r, CancellationToken ct, bool isNew = false)
    {
        var errors = new List<string>();
        var method = EngineeringMethods.Find(r.Method);
        if (method is null) { errors.Add("Phương pháp không có trong thư viện"); return errors; }
        if (isNew && method.AliasOf is not null) errors.Add($"Mã {r.Method} là mã cũ – dùng {method.AliasOf} (QĐ-SE-02)");
        if (isNew && r.Parameters.Output == OutputKinds.WaterLevel && !r.Parameters.RelativeLevel
            && (r.Parameters.SensorElevationM is not null || r.Parameters.ElevationSource is not null && r.Parameters.ElevationSource != ElevationSources.DepthPosition))
            errors.Add("Cao độ đầu đo lấy từ vị trí chiều sâu đã duyệt (ElevationSource = DEPTH_POSITION, QĐ-SE-05) – không nhập tay");
        var sensor = await db.PhysicalSensors.AsNoTracking().SingleOrDefaultAsync(s => s.SensorId == r.SensorId, ct);
        var profile = sensor?.SensorProfileCode is { } pc ? await db.SensorProfiles.AsNoTracking().SingleOrDefaultAsync(p => p.Code == pc, ct) : null;
        if (sensor is null) errors.Add("Cảm biến không tồn tại");
        else if (profile is null) errors.Add("Cảm biến chưa gán hồ sơ model (Menu 06)");
        else if (profile.Status != "VERIFIED") errors.Add($"Hồ sơ {profile.Code} chưa được xác minh");
        else if (!profile.AllowedMethods.Contains(r.Method)) errors.Add($"Phương pháp {r.Method} không thuộc hồ sơ {profile.Code} (REQ-ENG-008)");

        async Task<(Guid Project, string Dim)?> Meas(Guid id)
        {
            // Lấy bản ghi rồi dựng tuple trong bộ nhớ – EF Core không dịch được ValueTuple nullable trong phép chiếu.
            var x = await (from m in db.Measurements.AsNoTracking()
                           join q in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals q.QuantityId
                           where m.MeasurementId == id
                           select new { m.ProjectId, q.Dimension }).SingleOrDefaultAsync(ct);
            return x is null ? null : (x.ProjectId, x.Dimension);
        }
        var output = await Meas(r.OutputMeasurementId);
        if (output is null || output.Value.Project != projectId) errors.Add("Phép đo đầu ra không thuộc dự án");
        else if (OutputDimension.TryGetValue(r.Parameters.Output, out var dim) && output.Value.Dim != dim)
            errors.Add($"Phép đo đầu ra phải có thứ nguyên {dim} cho đầu ra {r.Parameters.Output}");
        var freq = await Meas(r.FrequencyMeasurementId);
        var inDim = InputDimension[method.InputKind];
        if (freq is null || freq.Value.Project != projectId || freq.Value.Dim != inDim) errors.Add($"Đầu vào chính phải là phép đo thứ nguyên {inDim} của dự án");
        if (r.Parameters.BarometerMeasurementId is { } bid)
        {
            var b = await Meas(bid);
            if (b is null || b.Value.Project != projectId || b.Value.Dim != "pressure") errors.Add("Phép đo khí áp phải là thứ nguyên pressure của dự án");
        }
        if (r.TemperatureMeasurementId is { } tid)
        {
            var temp = await Meas(tid);
            if (temp is null || temp.Value.Project != projectId || temp.Value.Dim != "temperature") errors.Add("Đầu vào nhiệt độ phải là phép đo thứ nguyên temperature của dự án");
        }
        else if (r.Parameters.TemperatureCorrection) errors.Add("Bật bù nhiệt cần chọn phép đo nhiệt độ");
        errors.AddRange(EngineeringMethods.Validate(r.Method, null, null, r.Parameters));
        return errors;
    }

    // ------------------------------------------------------------------ tự duyệt (QĐ đơn giản hóa 24/11/2026)
    /// <summary>AITOGY nhập là có hiệu lực ngay: duyệt luôn trong cùng yêu cầu (đóng bản cũ tại hiệu lực bản mới). Lịch sử phiên bản giữ nguyên.
    /// Trả null nếu đạt; lỗi (vd. chồng lấn hiệu lực) thì bản vẫn ở DRAFT và trả lỗi.</summary>
    private static async Task<IResult?> AutoApprove<T>(HttpContext http, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct, string kind,
        T item, Func<T, Task<List<Action>>> closePrevious) where T : class
    {
        var r = await Decide(http, db, svc, clock, ct, kind, () => Task.FromResult<T?>(item), true, "Tự duyệt khi AITOGY nhập", closePrevious);
        return r is Microsoft.AspNetCore.Http.HttpResults.NoContent ? null : r;
    }

    private static Func<CalibrationVersion, Task<List<Action>>> CloseCal(AitoDbContext db, CancellationToken ct) => async c => (await db.CalibrationVersions.Where(x => x.SensorId == c.SensorId && x.Status == ApprovalStatuses.Approved && x.SupersededAt == null && x.EffectiveTo == null && x.EffectiveFrom < c.EffectiveFrom).ToListAsync(ct))
                    .Select(o => (Action)(() => o.EffectiveTo = c.EffectiveFrom)).ToList();
    private static Func<ZeroReadingVersion, Task<List<Action>>> CloseZero(AitoDbContext db, CancellationToken ct) => async z => (await db.ZeroReadings.Where(x => x.SensorId == z.SensorId && x.Status == ApprovalStatuses.Approved && x.SupersededAt == null && x.EffectiveTo == null && x.EffectiveFrom < z.EffectiveFrom).ToListAsync(ct))
                    .Select(o => (Action)(() => o.EffectiveTo = z.EffectiveFrom)).ToList();
    private static Func<BaselineVersion, Task<List<Action>>> CloseBase(AitoDbContext db, CancellationToken ct) => async b => (await db.Baselines.Where(x => x.MeasurementId == b.MeasurementId && x.Status == ApprovalStatuses.Approved && x.SupersededAt == null && x.EffectiveTo == null && x.EffectiveFrom < b.EffectiveFrom).ToListAsync(ct))
                    .Select(o => (Action)(() => o.EffectiveTo = b.EffectiveFrom)).ToList();
    private static Func<FormulaVersion, Task<List<Action>>> CloseForm(AitoDbContext db, CancellationToken ct) => async n => (await db.Formulas.Where(x => x.OutputMeasurementId == n.OutputMeasurementId && x.Status == ApprovalStatuses.Approved && x.SupersededAt == null && x.EffectiveTo == null && x.EffectiveFrom < n.EffectiveFrom).ToListAsync(ct))
                    .Select(o => (Action)(() => o.EffectiveTo = n.EffectiveFrom)).ToList();

    // ------------------------------------------------------------------ duyệt / từ chối chung
    private static async Task<IResult> Decide<T>(HttpContext http, AitoDbContext db, AccessService svc, TimeProvider clock, CancellationToken ct, string kind,
        Func<Task<T?>> load, bool approve, string? reason, Func<T, Task<List<Action>>>? closePrevious) where T : class
    {
        if (await Admin(http) is { } d) return d;
        var item = await load();
        if (item is null) return ApiProblem.NotFound(http);
        dynamic x = item;
        if (approve && (string)x.Status == ApprovalStatuses.Approved) return Results.NoContent(); // đã hiệu lực (tự duyệt) – duyệt lại không làm gì
        if ((string)x.Status != ApprovalStatuses.Draft) return Bad(http, "Chỉ quyết định được bản ở trạng thái DRAFT.");
        var actor = Actor(http);
        if (!approve && string.IsNullOrWhiteSpace(reason)) return Bad(http, "Từ chối cần nêu lý do.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (approve && closePrevious is not null) foreach (var a in await closePrevious(item)) a(); // bản mở cũ đóng tại hiệu lực bản mới
        x.Status = approve ? ApprovalStatuses.Approved : ApprovalStatuses.Rejected;
        x.ApprovedBy = actor;
        x.ApprovedAt = clock.GetUtcNow();
        if (!approve) x.Note = ((string?)x.Note is { Length: > 0 } n ? n + " | " : "") + "Từ chối: " + reason!.Trim();
        Guid id = kind switch { "calibration" => x.CalibrationId, "zero" => x.ZeroId, "baseline" => x.BaselineId, _ => x.FormulaId };
        svc.Audit(actor, $"{kind}.{(approve ? "approve" : "reject")}", kind, id, null, new { reason }, http.TraceIdentifier);
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation })
        {
            return ApiProblem.Of(http, 409, "TEMPORAL_OVERLAP", "Khoảng hiệu lực chồng lấn với bản đã duyệt khác.");
        }
        return Results.NoContent();
    }

    private static async Task<IResult?> Admin(HttpContext http)
    {
        var scope = await http.ScopeAsync();
        if (scope is null) return Results.Unauthorized();
        return scope.IsAitogy ? null : ApiProblem.Forbidden(http);
    }

    private static string Actor(HttpContext http) => http.User.AccountId().ToString();
    private static IResult Bad(HttpContext http, string msg, IEnumerable<string>? errors = null) => ApiProblem.Of(http, 422, "VALIDATION_ERROR", msg, errors);

    private static CalibrationDto Cal(CalibrationVersion c) => new(c.CalibrationId, c.SensorId, c.CertificateNo, c.Coefficients.RootElement.Clone(), c.OutputUnit,
        c.EffectiveFrom, c.EffectiveTo, c.Status, c.CreatedBy, c.ApprovedBy, c.ApprovedAt, c.Note, c.CertificateFileName, c.CertificateSha256, c.CoefficientUnits?.RootElement.Clone());
    private static ZeroDto Zero(ZeroReadingVersion z) => new(z.ZeroId, z.SensorId, z.R0Digit, z.T0Celsius, z.ReadAt, z.Method, z.EffectiveFrom, z.EffectiveTo,
        z.Status, z.CreatedBy, z.ApprovedBy, z.ApprovedAt, z.Note, z.ZeroKind, z.BarometerAtZero, z.BarometerUnit);
    private static BaselineDto Base(BaselineVersion b) => new(b.BaselineId, b.MeasurementId, b.Value, b.Unit, b.PeriodFrom, b.PeriodTo, b.Method, b.EffectiveFrom,
        b.EffectiveTo, b.Status, b.CreatedBy, b.ApprovedBy, b.Note);
    private static FormulaDto Form(FormulaVersion f, string outCode, string serial) => new(f.FormulaId, f.OutputMeasurementId, outCode, f.SensorId, serial, f.Method,
        f.FrequencyMeasurementId, f.TemperatureMeasurementId, f.Parameters.RootElement.Clone(), f.EffectiveFrom, f.EffectiveTo, f.Revision, f.Status, f.CreatedBy,
        f.ApprovedBy, f.ApprovedAt, f.Note);
    private static RunDto Run(CalculationRun r) => new(r.RunId, r.FormulaId, r.Kind, r.FromTime, r.ToTime, r.StartedAt, r.FinishedAt, r.Status, r.InputCount,
        r.ResultCount, r.UnavailableCount, r.EngineVersion, r.RequestedBy, r.Reason, r.Error);
}
