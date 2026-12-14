using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Domain.Forecast;
using AitoMonitoring.Infrastructure.Access;
using AitoMonitoring.Infrastructure.Forecast;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.DuBao;

public sealed record DecisionBody(string? Note);
public sealed record RunBody(double HorizonDays);
public sealed record ModelDto(Guid ModelId, string Problem, string Algorithm, string AlgorithmVersion, Guid MeasurementId, string? MeasurementCode, string? PointCode,
    DateTimeOffset WindowFrom, DateTimeOffset WindowTo, Guid? LoadEventId, JsonElement Params, DateTimeOffset DataCutoff, string InputFingerprint,
    JsonElement Result, JsonElement? Acceptance, string ValidStatus, string ValidLabel, string ApprovalStatus, string CreatedBy, DateTimeOffset CreatedAt,
    string? ApprovedBy, DateTimeOffset? ApprovedAt, string? DecisionNote);
public sealed record RunDto(Guid RunId, Guid ModelId, DateTimeOffset OriginAt, double HorizonDays, string Status, string StatusLabel, JsonElement Series,
    JsonElement Outputs, JsonElement Warnings, string CreatedBy, DateTimeOffset CreatedAt, string? MeasurementCode, string? PointCode);

/// <summary>
/// F6 – dự báo gắn dự án (Đợt 1: Asaoka nền đắp đất yếu). Lập / duyệt mô hình và tạo lần dự báo: chỉ AITOGY.
/// Khách hàng (viewer) chỉ thấy lần dự báo VẬN HÀNH của mô hình đã duyệt (Q-08). Lỗi đầu vào có mã ổn định + thông điệp tiếng Việt;
/// không bao giờ trả 200 với dự báo không hợp lệ. Asaoka chạy đồng bộ trong giới hạn (≤ 3 000 nút, ≤ 20 000 số đo).
/// </summary>
public static class ForecastEndpoints
{
    public static IEndpointRouteBuilder MapForecastEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        g.MapPost("/projects/{projectId:guid}/forecast/asaoka/check", async (HttpContext http, Guid projectId, AsaokaRequest r, ForecastService svc, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            return await Guard(http, async () => Results.Ok(await svc.CheckAsync(projectId, r, ct)));
        });
        g.MapPost("/projects/{projectId:guid}/forecast/asaoka/models", async (HttpContext http, Guid projectId, AsaokaRequest r, ForecastService svc, AccessService audit, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            if (!await db.Measurements.AnyAsync(m => m.MeasurementId == r.MeasurementId && m.ProjectId == projectId, ct)) return ApiProblem.NotFound(http);
            return await Guard(http, async () =>
            {
                var m = await svc.CreateAsaokaAsync(projectId, r, Actor(http), ct);
                audit.Audit(Actor(http), "forecast.model.create", "model_version", m.ModelId, projectId, new { m.Algorithm, r.MeasurementId, r.StepDays, m.ValidStatus }, http.TraceIdentifier);
                await db.SaveChangesAsync(ct);
                return Results.Created($"/api/v1/forecast/models/{m.ModelId}", await ModelOut(db, m, ct));
            });
        });
        g.MapGet("/projects/{projectId:guid}/forecast/models", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var rows = await db.ModelVersions.AsNoTracking().Where(m => m.ProjectId == projectId).OrderByDescending(m => m.CreatedAt).Take(200).ToListAsync(ct);
            var list = new List<ModelDto>();
            foreach (var m in rows) list.Add(await ModelOut(db, m, ct));
            return Results.Ok(list);
        });
        g.MapGet("/forecast/models/{modelId:guid}", async (HttpContext http, Guid modelId, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var m = await db.ModelVersions.AsNoTracking().SingleOrDefaultAsync(x => x.ModelId == modelId, ct);
            return m is null ? ApiProblem.NotFound(http) : Results.Ok(await ModelOut(db, m, ct));
        });
        g.MapPost("/forecast/models/{modelId:guid}/approve", (HttpContext http, Guid modelId, DecisionBody b, ForecastService svc, AccessService audit, AitoDbContext db, CancellationToken ct) =>
            Decide(http, modelId, true, b, svc, audit, db, ct));
        g.MapPost("/forecast/models/{modelId:guid}/reject", (HttpContext http, Guid modelId, DecisionBody b, ForecastService svc, AccessService audit, AitoDbContext db, CancellationToken ct) =>
            Decide(http, modelId, false, b, svc, audit, db, ct));
        g.MapPost("/forecast/models/{modelId:guid}/runs", async (HttpContext http, Guid modelId, RunRequest b, ProblemService svc, AccessService audit, AitoDbContext db, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            return await Guard(http, async () =>
            {
                var run = await svc.RunAsync(modelId, b, Actor(http), ct);
                audit.Audit(Actor(http), "forecast.run.create", "forecast_run", run.RunId, run.ProjectId, new { modelId, b.HorizonDays, run.Status }, http.TraceIdentifier);
                await db.SaveChangesAsync(ct);
                return Results.Created($"/api/v1/forecast/runs/{run.RunId}", await RunOut(db, run, ct));
            });
        });
        g.MapGet("/projects/{projectId:guid}/forecast/runs", async (HttpContext http, Guid projectId, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            var q = db.ForecastRuns.AsNoTracking().Where(r => r.ProjectId == projectId);
            if (!scope.IsAitogy) // Q-08: khách chỉ thấy dự báo vận hành của mô hình đã duyệt
                q = q.Where(r => r.Status == ForecastStatus.ValidatedForecast && db.ModelVersions.Any(m => m.ModelId == r.ModelId && m.ApprovalStatus == ApprovalStatuses.Approved));
            var rows = await q.OrderByDescending(r => r.CreatedAt).Take(200).ToListAsync(ct);
            var list = new List<RunDto>();
            foreach (var r in rows) list.Add(await RunOut(db, r, ct));
            return Results.Ok(list);
        });
        g.MapGet("/forecast/runs/{runId:guid}", async (HttpContext http, Guid runId, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var r = await db.ForecastRuns.AsNoTracking().SingleOrDefaultAsync(x => x.RunId == runId, ct);
            if (scope is null || r is null || !scope.CanRead(r.ProjectId)) return ApiProblem.NotFound(http);
            if (!scope.IsAitogy && (r.Status != ForecastStatus.ValidatedForecast
                || !await db.ModelVersions.AnyAsync(m => m.ModelId == r.ModelId && m.ApprovalStatus == ApprovalStatuses.Approved, ct))) return ApiProblem.NotFound(http);
            return Results.Ok(await RunOut(db, r, ct));
        });
        // Báo cáo lần dự báo (PDF / DOCX / XLSX) qua bộ xuất báo cáo chung – cùng quy tắc xem như /forecast/runs/{id}
        g.MapGet("/forecast/runs/{runId:guid}/report", async (HttpContext http, Guid runId, string? format, string? lang, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var r = await db.ForecastRuns.AsNoTracking().SingleOrDefaultAsync(x => x.RunId == runId, ct);
            if (scope is null || r is null || !scope.CanRead(r.ProjectId)) return ApiProblem.NotFound(http);
            var m = await db.ModelVersions.AsNoTracking().SingleAsync(x => x.ModelId == r.ModelId, ct);
            if (!scope.IsAitogy && (r.Status != ForecastStatus.ValidatedForecast || m.ApprovalStatus != ApprovalStatuses.Approved)) return ApiProblem.NotFound(http);
            var project = await db.Projects.AsNoTracking().SingleAsync(x => x.ProjectId == r.ProjectId, ct);
            var customer = await db.Customers.AsNoTracking().Where(c => c.CustomerId == project.CustomerId).Select(c => c.Name).SingleOrDefaultAsync(ct);
            var (mc, pc) = await Codes(db, m.MeasurementId, ct);
            AitoMonitoring.Domain.Tools.Lx.En = string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase);
            var doc = m.Algorithm == "ASAOKA" ? AitoMonitoring.Infrastructure.BaoCao.ForecastReportBuilder.Asaoka(project, customer, m, r, mc ?? "", pc, clock.GetUtcNow())
                : AitoMonitoring.Infrastructure.BaoCao.ForecastReportBuilder.Generic(project, customer, m, r, mc ?? "", pc, clock.GetUtcNow());
            var name = $"du-bao-{m.Algorithm.ToLowerInvariant()}_{project.Code}_{pc ?? mc}_{r.CreatedAt:yyyyMMdd-HHmm}";
            return (format ?? "pdf").ToLowerInvariant() switch
            {
                "docx" => Results.File(AitoMonitoring.Infrastructure.BaoCao.OfficeReportRenderer.Docx(doc, false, false), "application/vnd.openxmlformats-officedocument.wordprocessingml.document", name + ".docx"),
                "xlsx" => Results.File(AitoMonitoring.Infrastructure.BaoCao.OfficeReportRenderer.Xlsx(doc), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name + ".xlsx"),
                _ => Results.File(AitoMonitoring.Infrastructure.BaoCao.PdfReportRenderer.Render(doc, false, true, true), "application/pdf", name + ".pdf"),
            };
        });
        return app;
    }

    private static async Task<IResult> Decide(HttpContext http, Guid modelId, bool approve, DecisionBody b, ForecastService svc, AccessService audit, AitoDbContext db, CancellationToken ct)
    {
        if (await Admin(http) is { } d) return d;
        return await Guard(http, async () =>
        {
            var m = await svc.DecideAsync(modelId, approve, b.Note, Actor(http), ct);
            audit.Audit(Actor(http), approve ? "forecast.model.approve" : "forecast.model.reject", "model_version", modelId, m.ProjectId, new { note = b.Note }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Ok(await ModelOut(db, m, ct));
        });
    }

    /// <summary>Lỗi nghiệp vụ dự báo → 422 có mã ổn định; không tìm thấy → 404.</summary>
    private static async Task<IResult> Guard(HttpContext http, Func<Task<IResult>> f)
    {
        try { return await f(); }
        catch (ForecastException e) when (e.Code == "NOT_FOUND") { return ApiProblem.NotFound(http); }
        catch (ForecastException e) { return ApiProblem.Of(http, 422, e.Code, e.Message); }
        catch (AitoMonitoring.Domain.Tools.ToolException e) { return ApiProblem.Of(http, 422, "MODEL_NOT_APPLICABLE", e.Message); }
    }

    private static async Task<(string? M, string? P)> Codes(AitoDbContext db, Guid measurementId, CancellationToken ct)
    {
        var x = await (from m in db.Measurements.AsNoTracking() join p in db.MonitoringPoints.AsNoTracking() on m.PointId equals p.PointId into pj
                       from p in pj.DefaultIfEmpty() where m.MeasurementId == measurementId select new { m.Code, Point = p == null ? null : p.Code }).SingleOrDefaultAsync(ct);
        return (x?.Code, x?.Point);
    }

    private static async Task<ModelDto> ModelOut(AitoDbContext db, ModelVersion m, CancellationToken ct)
    {
        var (mc, pc) = await Codes(db, m.MeasurementId, ct);
        return new ModelDto(m.ModelId, m.Problem, m.Algorithm, m.AlgorithmVersion, m.MeasurementId, mc, pc, m.WindowFrom, m.WindowTo, m.LoadEventId, m.Params.RootElement.Clone(),
            m.DataCutoff, m.InputFingerprint, m.Result.RootElement.Clone(), m.Acceptance?.RootElement.Clone(), m.ValidStatus, ForecastStatus.Label(m.ValidStatus), m.ApprovalStatus,
            m.CreatedBy, m.CreatedAt, m.ApprovedBy, m.ApprovedAt, m.DecisionNote);
    }

    private static async Task<RunDto> RunOut(AitoDbContext db, ForecastRun r, CancellationToken ct)
    {
        var mid = await db.ModelVersions.AsNoTracking().Where(m => m.ModelId == r.ModelId).Select(m => m.MeasurementId).SingleAsync(ct);
        var (mc, pc) = await Codes(db, mid, ct);
        return new RunDto(r.RunId, r.ModelId, r.OriginAt, r.HorizonDays, r.Status, ForecastStatus.Label(r.Status), r.Series.RootElement.Clone(), r.Outputs.RootElement.Clone(),
            r.Warnings.RootElement.Clone(), r.CreatedBy, r.CreatedAt, mc, pc);
    }

    private static async Task<IResult?> Admin(HttpContext http)
    {
        var scope = await http.ScopeAsync();
        if (scope is null) return Results.Unauthorized();
        return scope.IsAitogy ? null : ApiProblem.Forbidden(http);
    }

    private static string Actor(HttpContext http) => http.User.AccountId().ToString();
}
