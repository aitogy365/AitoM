using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Analytics;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Analytics;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.PhanTich;

public sealed record RunRequest(Guid MeasurementId, DateTimeOffset From, DateTimeOffset To, int? HampelWindow, double? HampelK, int? StuckMinRun, bool? IncludeSuspect,
    int? ExpectedSeconds, double? Repeatability);
public sealed record ReviewRequest(Evidence Evidence, string? Reason);
/// <summary>GD-v3 3.3: kỹ sư chọn 1/4 loại kết luận của phiên (Classification ∈ <see cref="ConclusionClasses.All"/>); SuggestedText = kết luận đề xuất đang hiện (căn cứ).</summary>
public sealed record ConclusionRequest(string Classification, string? SuggestedText, string? Note);

/// <summary>
/// Phân tích & QA R01 (menu Phân tích + Dữ liệu › Chất lượng). Đọc/chạy: AITOGY hoặc khách hàng được cấp dự án (chạy phân tích không sửa dữ liệu);
/// kết luận nghi vấn: chỉ AITOGY (ANA-SRS-060). Mọi truy vấn kiểm phạm vi dự án ở máy chủ (ANA-SRS-059).
/// </summary>
public static class AnalyticsEndpoints
{
    public static IEndpointRouteBuilder MapAnalyticsEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        g.MapPost("/projects/{projectId:guid}/analytics/runs", async (HttpContext http, Guid projectId, RunRequest r, AitoDbContext db, AnalyticsService svc, AccessService audit, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            if (!await db.Measurements.AnyAsync(m => m.MeasurementId == r.MeasurementId && m.ProjectId == projectId, ct)) return ApiProblem.NotFound(http);
            var p = new AnalysisParams(r.HampelWindow ?? 7, r.HampelK ?? 3.0, r.StuckMinRun ?? 0, r.IncludeSuspect ?? false, r.ExpectedSeconds, r.Repeatability ?? 0);
            try
            {
                var run = await svc.RunAsync(projectId, r.MeasurementId, r.From.ToUniversalTime(), r.To.ToUniversalTime(), p, scope.AccountId.ToString(), ct);
                // RS-05: lần phân tích được lưu (schema ana) → ghi nhật ký như mọi thao tác ghi
                audit.Audit(scope.AccountId.ToString(), "analytics.run", "analysis_run", run.RunId, projectId, new { r.MeasurementId, r.From, r.To }, http.TraceIdentifier);
                await db.SaveChangesAsync(ct);
                return Results.Ok(await Dto(run, db, ct));
            }
            catch (AnalyticsException e)
            {
                return ApiProblem.Of(http, 422, e.Code, e.Code switch
                {
                    "WINDOW_ODD_REQUIRED" => "Cửa sổ Hampel phải là số lẻ 3–101.", "K_INVALID" => "Hệ số k phải > 0 và ≤ 20.",
                    "RANGE_INVALID" => "Khoảng thời gian không hợp lệ (tối đa 400 ngày).", _ => "Không phân tích được.",
                });
            }
        }).DenyDemo(); // RS-05: tài khoản demo (mật khẩu công khai) chỉ xem

        g.MapGet("/projects/{projectId:guid}/analytics/runs", async (HttpContext http, Guid projectId, Guid? measurementId, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            var q = db.AnalysisRuns.AsNoTracking().Where(r => r.ProjectId == projectId);
            if (measurementId is { } m) q = q.Where(r => r.MeasurementId == m);
            var list = await q.OrderByDescending(r => r.CreatedAt).Take(100)
                .Select(r => new { r.RunId, r.MeasurementId, r.From, r.To, r.DataCutoff, r.MethodVersion, r.Status, r.CreatedAt }).ToListAsync(ct);
            return Results.Ok(list);
        });

        g.MapGet("/analytics/runs/{id:guid}", async (HttpContext http, Guid id, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var run = await db.AnalysisRuns.AsNoTracking().SingleOrDefaultAsync(r => r.RunId == id, ct);
            if (scope is null || run is null || !scope.CanRead(run.ProjectId)) return ApiProblem.NotFound(http); // chống IDOR
            return Results.Ok(await Dto(run, db, ct));
        });

        // Chuỗi kèm cờ QA để vẽ (ANA-ICD-034). Không lưu; ghim cutoff của phiên nếu có runId.
        g.MapGet("/projects/{projectId:guid}/analytics/series", async (HttpContext http, Guid projectId, Guid measurementId, DateTimeOffset from, DateTimeOffset to,
            AitoDbContext db, AnalyticsService svc, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            if (!await db.Measurements.AnyAsync(m => m.MeasurementId == measurementId && m.ProjectId == projectId, ct)) return ApiProblem.NotFound(http);
            if (to <= from) return ApiProblem.Of(http, 422, "RANGE_INVALID", "Khoảng thời gian không hợp lệ."); // TR-01: bỏ trần 400 ngày
            var (pts, unit, source, expected, truncated) = await svc.SeriesAsync(projectId, measurementId, from.ToUniversalTime(), to.ToUniversalTime(), clock.GetUtcNow(), new AnalysisParams(), ct, svc.ScreenMaxPoints);
            return Results.Ok(new
            {
                unit, source, expectedSeconds = expected, truncated,
                points = pts.Select(x => new { t = x.MeasuredAt, r = x.ReceivedAt, v = x.Value, q = x.Quality, seg = x.Segment, flags = x.Flags, inc = x.Included }),
                gaps = AitoGSM.Domain.Analytics.AnalyticsMath.GapIntervals(pts.Select(x => x.MeasuredAt).Distinct().Order().ToList(), Math.Max(expected, 60))
                    .Select(g => new { from = g.From, to = g.To, missing = g.Missing }),
            });
        });

        g.MapGet("/projects/{projectId:guid}/analytics/cases", async (HttpContext http, Guid projectId, Guid? measurementId, bool? open, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            var q = db.AnomalyCases.AsNoTracking().Where(c => c.ProjectId == projectId);
            if (measurementId is { } m) q = q.Where(c => c.MeasurementId == m);
            var cases = await q.OrderByDescending(c => c.OnsetAt).Take(300).ToListAsync(ct);
            var reviews = await LatestReviews(db, cases.Select(c => c.CaseId).ToList(), ct);
            var res = cases.Select(c => CaseDto(c, reviews.GetValueOrDefault(c.CaseId)));
            return Results.Ok(open == true ? res.Where(c => c.Classification == Classifications.CanXacMinh).ToList() : res.ToList());
        });

        // Kỹ sư xem xét một nghi vấn: phân loại TÍNH TỪ BẰNG CHỨNG (ALG-15), không chọn tay; ghi thêm, không sửa phiên (ANA-SRS-028/040).
        g.MapPost("/analytics/cases/{id:guid}/review", async (HttpContext http, Guid id, ReviewRequest r, AitoDbContext db, AccessService audit, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var c = await db.AnomalyCases.AsNoTracking().SingleOrDefaultAsync(x => x.CaseId == id, ct);
            if (scope is null || c is null || !scope.CanRead(c.ProjectId)) return ApiProblem.NotFound(http);
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            if (string.IsNullOrWhiteSpace(r.Reason)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Kết luận nghi vấn cần ghi căn cứ.");
            var cls = AnalyticsMath.Classify(r.Evidence);
            var rv = new AnomalyReview
            {
                ReviewId = Guid.CreateVersion7(), CaseId = id, Classification = cls, Evidence = JsonSerializer.SerializeToDocument(r.Evidence, AnalyticsService.Json),
                Reason = r.Reason.Trim(), ReviewedBy = scope.AccountId.ToString(), ReviewedAt = clock.GetUtcNow(),
            };
            db.AnomalyReviews.Add(rv);
            audit.Audit(scope.AccountId.ToString(), "anomaly.review", "anomaly_case", id, c.ProjectId, new { cls, r.Evidence, reason = rv.Reason }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { classification = cls });
        });

        // GD-v3 3.3 (QĐ chủ dự án 20/12/2026): kỹ sư BẤM CHỌN TAY 1/4 loại kết luận cho phiên; ghi thêm, bản mới nhất là hiện hành; lưu người chọn + thời điểm.
        g.MapPost("/analytics/runs/{id:guid}/conclusion", async (HttpContext http, Guid id, ConclusionRequest r, AitoDbContext db, AccessService audit, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var run = await db.AnalysisRuns.AsNoTracking().SingleOrDefaultAsync(x => x.RunId == id, ct);
            if (scope is null || run is null || !scope.CanRead(run.ProjectId)) return ApiProblem.NotFound(http); // chống IDOR
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http); // kết luận: kỹ sư AITOGY (ANA-SRS-060)
            if (!ConclusionClasses.IsValid(r.Classification))
                return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Phân loại phải là một trong: Lỗi thiết bị, Dao động bình thường, Cần xác minh, Ứng xử thật.");
            var suggested = string.IsNullOrWhiteSpace(r.SuggestedText) ? null : r.SuggestedText.Trim()[..Math.Min(4000, r.SuggestedText.Trim().Length)];
            var c = new AnalysisConclusion
            {
                ConclusionId = Guid.CreateVersion7(), RunId = id, ProjectId = run.ProjectId, MeasurementId = run.MeasurementId, Classification = r.Classification,
                SuggestedText = suggested, Note = ConclusionClasses.CleanNote(r.Note), ChosenBy = scope.AccountId.ToString(), ChosenAt = clock.GetUtcNow(),
            };
            db.AnalysisConclusions.Add(c);
            audit.Audit(scope.AccountId.ToString(), "analysis.conclusion", "analysis_run", id, run.ProjectId, new { cls = c.Classification, note = c.Note }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Ok(await ConclusionDto(db, c, ct));
        }).DenyDemo(); // RS-05: tài khoản demo (mật khẩu công khai) chỉ xem

        return app;
    }

    public sealed record ConclusionDtoRec(string Classification, string ChosenBy, string? ChosenByName, DateTimeOffset ChosenAt, string? Note, string? SuggestedText);

    private static async Task<ConclusionDtoRec> ConclusionDto(AitoDbContext db, AnalysisConclusion c, CancellationToken ct)
    {
        string? name = null;
        if (Guid.TryParse(c.ChosenBy, out var acc)) name = await db.Accounts.AsNoTracking().Where(a => a.AccountId == acc).Select(a => a.DisplayName).FirstOrDefaultAsync(ct);
        return new(c.Classification, c.ChosenBy, name, c.ChosenAt, c.Note, c.SuggestedText);
    }

    public sealed record CaseDtoRec(Guid CaseId, Guid RunId, Guid MeasurementId, string Kind, DateTimeOffset OnsetAt, DateTimeOffset? EndAt, double? Magnitude,
        string Method, string Confidence, JsonElement Detail, string Classification, string? ReviewReason, DateTimeOffset? ReviewedAt);

    private static CaseDtoRec CaseDto(AnomalyCase c, AnomalyReview? r) => new(c.CaseId, c.RunId, c.MeasurementId, c.Kind, c.OnsetAt, c.EndAt, c.Magnitude, c.Method,
        c.Confidence, c.Detail.RootElement.Clone(), r?.Classification ?? Classifications.CanXacMinh, r?.Reason, r?.ReviewedAt);

    private static async Task<Dictionary<Guid, AnomalyReview>> LatestReviews(AitoDbContext db, List<Guid> ids, CancellationToken ct) =>
        (await db.AnomalyReviews.AsNoTracking().Where(r => ids.Contains(r.CaseId)).ToListAsync(ct))
            .GroupBy(r => r.CaseId).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.ReviewedAt).First());

    private static async Task<object> Dto(AnalysisRun run, AitoDbContext db, CancellationToken ct)
    {
        var cases = await db.AnomalyCases.AsNoTracking().Where(c => c.RunId == run.RunId).OrderBy(c => c.OnsetAt).ToListAsync(ct);
        var reviews = await LatestReviews(db, cases.Select(c => c.CaseId).ToList(), ct);
        var code = await db.Measurements.AsNoTracking().Where(m => m.MeasurementId == run.MeasurementId).Select(m => m.Code).SingleAsync(ct);
        var last = await db.AnalysisConclusions.AsNoTracking().Where(c => c.RunId == run.RunId).OrderByDescending(c => c.ChosenAt).FirstOrDefaultAsync(ct);
        return new
        {
            run.RunId, run.ProjectId, run.MeasurementId, measurementCode = code, run.From, run.To, run.DataCutoff, run.MethodVersion, run.Status, run.CreatedAt,
            run.InputFingerprint, @params = run.Params.RootElement.Clone(), result = run.Result.RootElement.Clone(),
            cases = cases.Select(c => CaseDto(c, reviews.GetValueOrDefault(c.CaseId))),
            conclusion = last is null ? null : await ConclusionDto(db, last, ct), // GD-v3 3.3: phân loại kỹ sư đã chọn (null = chưa chọn)
        };
    }
}
