using AitoMonitoring.Infrastructure.Access;
using AitoMonitoring.Infrastructure.Assistant;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.Access;

public sealed record AssistantPlanIn(DateTimeOffset? Until);
public sealed record AssistantFeedbackIn(string Question, string? Route, string? Matched, double? Score, bool? Helpful, string? Mode);

/// <summary>
/// Trợ lý (29/11/2026): chế độ ngoại tuyến miễn phí chạy trên trình duyệt (/assist-kb.json); chế độ AI (Claude) là dịch vụ TRẢ PHÍ theo khách hàng
/// – quản trị AITOGY bật cho khách hàng đến một ngày, đếm lượt/token theo tháng để tính phí. Quản trị AITOGY dùng được AI khi máy chủ có khóa API.
/// </summary>
public static class AssistantEndpoints
{
    public static IEndpointRouteBuilder MapAssistantEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        g.MapGet("/assistant/status", async (HttpContext http, AitoDbContext db, AssistantOptions o, TimeProvider clock, CancellationToken ct) =>
        {
            var (ok, reason, _) = await Entitled(http, db, o, clock, ct);
            return Results.Ok(new { ai = ok, reason, model = ok ? o.Model : null });
        });

        g.MapPost("/assistant/ask", async (HttpContext http, AskIn q, AitoDbContext db, AssistantOptions o, AssistantAi ai, AssistantLimiter lim, TimeProvider clock,
            IWebHostEnvironment env, CancellationToken ct) =>
        {
            var (ok, reason, key) = await Entitled(http, db, o, clock, ct);
            if (!ok) return ApiProblem.Of(http, 402, "AI_NOT_ENABLED", reason ?? "Chưa đăng ký Trợ lý AI");
            if (string.IsNullOrWhiteSpace(q.Question)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Câu hỏi trống");
            var now = clock.GetUtcNow();
            if (!lim.TryHit(http.User.AccountId(), DateOnly.FromDateTime(now.UtcDateTime), o.DailyLimitPerUser))
                return ApiProblem.Of(http, 429, "AI_DAILY_LIMIT", $"Đã dùng hết {o.DailyLimitPerUser} lượt hỏi AI hôm nay – trợ lý ngoại tuyến vẫn dùng được.");
            var scope = await http.ScopeAsync();
            var r = await ai.AskAsync(q, scope!.IsAitogy ? "admin" : "viewer", env.WebRootPath, ct);
            if (r.InputTokens > 0) await AssistantAi.RecordAsync(db, key!, now, r, ct);
            return r.Answer is null ? ApiProblem.Of(http, 503, "AI_UNAVAILABLE", r.Error ?? "Dịch vụ AI tạm thời không dùng được") : Results.Ok(r.Answer);
        });

        // ---------- vòng học: câu chưa hiểu + 👍/👎 (không lưu tài khoản)
        g.MapPost("/assistant/feedback", async (HttpContext http, AssistantFeedbackIn r, AitoDbContext db, AssistantLimiter lim, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) return Results.Unauthorized();
            var q = (r.Question ?? "").Trim();
            if (q.Length is 0) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Câu hỏi trống");
            var now = clock.GetUtcNow();
            var day = DateOnly.FromDateTime(now.UtcDateTime);
            if (!lim.TryHit($"fb:{scope.AccountId:N}", day, 300) || !lim.TryHit("fb:all", day, 20000)) return Results.NoContent(); // chống ghi tràn
            db.AssistantQuestions.Add(new AssistantQuestion
            {
                QuestionId = Guid.CreateVersion7(), At = now, Role = scope.IsAitogy ? "admin" : "viewer", Route = r.Route?[..Math.Min(r.Route.Length, 80)],
                Question = q[..Math.Min(q.Length, 300)], Matched = r.Matched?[..Math.Min(r.Matched.Length, 100)], Score = r.Score, Helpful = r.Helpful,
                Mode = r.Mode == "ai" ? "ai" : "offline",
            });
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        g.MapGet("/assistant/questions", async (HttpContext http, int? days, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if ((await http.ScopeAsync())?.IsAitogy != true) return ApiProblem.Forbidden(http);
            var from = clock.GetUtcNow().AddDays(-Math.Clamp(days ?? 30, 1, 365));
            var rows = await db.AssistantQuestions.AsNoTracking().Where(x => x.At >= from).OrderByDescending(x => x.At).Take(5000).ToListAsync(ct);
            var groups = rows.GroupBy(x => x.Question.Trim().ToLowerInvariant()).Select(g => new
            {
                question = g.First().Question, count = g.Count(), last = g.Max(x => x.At), matched = g.Select(x => x.Matched).FirstOrDefault(m => m != null),
                unanswered = g.Count(x => x.Matched == null), up = g.Count(x => x.Helpful == true), down = g.Count(x => x.Helpful == false),
                routes = g.Select(x => x.Route).Where(x => x != null).Distinct().Take(3), mode = g.First().Mode,
            }).OrderByDescending(x => x.unanswered + x.down).ThenByDescending(x => x.count).Take(300);
            return Results.Ok(new { total = rows.Count, unanswered = rows.Count(x => x.Matched == null), down = rows.Count(x => x.Helpful == false), up = rows.Count(x => x.Helpful == true), items = groups });
        });

        // ---------- quản trị: bật AI theo khách hàng + lượt dùng để tính phí ----------
        g.MapGet("/assistant/plans", async (HttpContext http, AitoDbContext db, TimeProvider clock, AssistantOptions o, CancellationToken ct) =>
        {
            if ((await http.ScopeAsync())?.IsAitogy != true) return ApiProblem.Forbidden(http);
            var now = clock.GetUtcNow(); var month = new DateOnly(now.Year, now.Month, 1); var prev = month.AddMonths(-1);
            var usage = await db.AssistantUsage.AsNoTracking().Where(u => u.Month >= prev).ToListAsync(ct);
            var customers = await db.Customers.AsNoTracking().OrderBy(c => c.Code).Select(c => new { c.CustomerId, c.Code, c.Name, c.AiAssistantUntil }).ToListAsync(ct);
            object U(string k, DateOnly m) => usage.Where(u => u.CustomerKey == k && u.Month == m).Select(u => new { u.Questions, u.InputTokens, u.OutputTokens, u.CacheReadTokens }).FirstOrDefault()
                ?? (object)new { Questions = 0, InputTokens = 0L, OutputTokens = 0L, CacheReadTokens = 0L };
            return Results.Ok(new
            {
                configured = o.Configured, model = o.Model, dailyLimitPerUser = o.DailyLimitPerUser, month, prevMonth = prev,
                internalUsage = new { thisMonth = U("AITOGY", month), lastMonth = U("AITOGY", prev) },
                customers = customers.Select(c => new { c.CustomerId, c.Code, c.Name, c.AiAssistantUntil, active = c.AiAssistantUntil > now,
                    thisMonth = U(c.CustomerId.ToString(), month), lastMonth = U(c.CustomerId.ToString(), prev) }),
            });
        });

        g.MapPut("/customers/{id:guid}/assistant", async (HttpContext http, Guid id, AssistantPlanIn r, AitoDbContext db, AccessService audit, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope?.IsAitogy != true) return ApiProblem.Forbidden(http);
            var c = await db.Customers.SingleOrDefaultAsync(x => x.CustomerId == id, ct);
            if (c is null) return ApiProblem.NotFound(http);
            var old = c.AiAssistantUntil; c.AiAssistantUntil = r.Until;
            audit.Audit(scope.AccountId.ToString(), "customer.assistant_ai", "customer", id, null, new { old, until = r.Until }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        return app;
    }

    /// <summary>Quyền dùng AI: máy chủ có khóa API; quản trị AITOGY luôn được; khách hàng cần AiAssistantUntil còn hạn.</summary>
    private static async Task<(bool Ok, string? Reason, string? CustomerKey)> Entitled(HttpContext http, AitoDbContext db, AssistantOptions o, TimeProvider clock, CancellationToken ct)
    {
        var scope = await http.ScopeAsync();
        if (scope is null) return (false, "Chưa đăng nhập", null);
        if (!o.Configured) return (false, "Máy chủ chưa cấu hình dịch vụ AI – đang dùng trợ lý ngoại tuyến (miễn phí).", null);
        if (scope.IsAitogy) return (true, null, "AITOGY");
        var cust = await db.Accounts.AsNoTracking().Where(a => a.AccountId == scope.AccountId).Select(a => a.CustomerId).SingleOrDefaultAsync(ct);
        if (cust is null) return (false, "Tài khoản chưa gắn khách hàng.", null);
        var until = await db.Customers.AsNoTracking().Where(c => c.CustomerId == cust).Select(c => c.AiAssistantUntil).SingleOrDefaultAsync(ct);
        return until > clock.GetUtcNow()
            ? (true, null, cust.Value.ToString())
            : (false, "Trợ lý AI là dịch vụ trả phí – liên hệ AITOGY (+84 867 751 331) để đăng ký. Trợ lý ngoại tuyến vẫn dùng miễn phí.", null);
    }
}
