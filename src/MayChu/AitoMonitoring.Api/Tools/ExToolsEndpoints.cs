using AitoMonitoring.Api.Access;
using AitoMonitoring.Domain.Tools;
using AitoMonitoring.Infrastructure.BaoCao;
using AitoMonitoring.Infrastructure.Persistence;

namespace AitoMonitoring.Api.Tools;

// ---- hợp đồng nhập nhóm "Hố đào – tầng hầm" (số liệu nhập tay, không lưu)
public sealed record ExDesignIn(string? Name, double WallDepth, double Phi, double ExcDepth, double? Width, double? Sw1, double? Sw2,
    double? PredSettle, double? PredDisp, double Eps = 3, double K = 2, int Grade = 1, double? MeasTop = null, double? MeasBody = null, double? MeasGround = null);

public sealed record ExMagReadIn(DateTimeOffset T, string Point, double Dist);
public sealed record ExMagTopIn(DateTimeOffset T, double H);
public sealed record ExMagIn(string? Name, string Mode, double H0, string? RefCode, List<ExMagReadIn>? Reads, List<ExMagTopIn>? Top);

public sealed record ExIclReadIn(DateTimeOffset T, double Depth, double? A0, double? A180, double? B0, double? B180, double? A, double? B);
public sealed record ExIclGeoIn(DateTimeOffset T, double Qx, double Qy);
public sealed record ExIclIn(string? Name, string Input, double Interval, double Ic, double Alpha, bool BottomStable, List<ExIclReadIn>? Reads, List<ExIclGeoIn>? Geo);

public sealed record ExWallPtIn(string Code, double X, double Y, double Qx, double Qy, double? Mqx, double? Mqy, double? Normal, bool InModel = true);
public sealed record ExEdgeIn(string Code, double X, double Q, double? Mq, bool InModel = true);
public sealed record ExVPtIn(string Code, double X, double H, double Q, double? Mq, bool InModel = true);
public sealed record ExStationIn(string Point, string Station, double Xs, double Ys, double X, double Y, double Ms, double Mb);
public sealed record ExWallIn(string? Name, List<ExWallPtIn>? Points, List<ExEdgeIn>? Edge, List<ExVPtIn>? Vertical, List<ExStationIn>? Stations);

public sealed record ExSpIn(string Code, double X, double Y, double S, double? Ms, bool InModel = true);
public sealed record ExTimeIn(double? T, DateTimeOffset? Date, double S, double? Ms);
public sealed record ExXyIn(double X, double Y);
public sealed record ExModelIn(string? Name, string Mode, string? Kind, List<ExSpIn>? Points, List<ExTimeIn>? Series, string? TimeUnit, int? Degree, List<double>? Forecast,
    List<ExXyIn>? Pairs, string? XName, string? YName);

public sealed record ExSpanIn(string Name, double L, double? H, double Av, double Bv, double? Al, double? Bl, double? Cl, double? Dl, double? Crack);
public sealed record ExDamageIn(string? Name, List<ExSpanIn>? Spans);

/// <summary>
/// Tools – nhóm "Hố đào – tầng hầm" (chủ dự án 03/12/2026: bổ sung các bài toán của tài liệu "tl1" – luận án TS Trần Ngọc Đông 2014 – mà AitoMonitoring chưa có).
/// 6 thẻ: thiết kế quan trắc hố đào, lún theo lớp (đĩa từ + thủy chuẩn), Inclinometer + trắc địa, chuyển dịch ngang tường vây, mô hình biến dạng, hư hại công trình lân cận.
/// Không lưu số liệu; giới hạn theo bậc như các thẻ Tools khác; đầu ra theo khuôn chung DsOut (giao diện = báo cáo PDF/Word/Excel).
/// </summary>
public static partial class ToolsEndpoints
{
    public static IEndpointRouteBuilder MapExToolsEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/tools/ex").AllowAnonymous().RequireCsrfHeaderOnWrites();
        g.MapPost("/design", (HttpContext http, ExDesignIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "ex-design", ct, _ => Results.Ok(SolveExDesign(r))));
        g.MapPost("/magnet", (HttpContext http, ExMagIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "ex-magnet", ct, lim => { Check((r.Reads?.Count ?? 0) + (r.Top?.Count ?? 0), x => x.HstRows, Readings, lim); return Results.Ok(SolveExMagnet(r)); }));
        g.MapPost("/incl", (HttpContext http, ExIclIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "ex-incl", ct, lim => { Check((r.Reads?.Count ?? 0) + (r.Geo?.Count ?? 0), x => x.HstRows * 4, Readings, lim); return Results.Ok(SolveExIncl(r)); }));
        g.MapPost("/wall", (HttpContext http, ExWallIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "ex-wall", ct, lim => { Check(WallCount(r), x => x.LevelObs, Observations, lim); return Results.Ok(SolveExWall(r)); }));
        g.MapPost("/model", (HttpContext http, ExModelIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "ex-model", ct, lim => { Check((r.Points?.Count ?? 0) + (r.Series?.Count ?? 0) + (r.Pairs?.Count ?? 0), x => x.HstRows, Readings, lim); return Results.Ok(SolveExModel(r)); }));
        g.MapPost("/damage", (HttpContext http, ExDamageIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "ex-damage", ct, lim => { Check(r.Spans?.Count ?? 0, x => x.LevelObs, Observations, lim); return Results.Ok(SolveExDamage(r)); }));

        g.MapPost("/{tool}/report", async (HttpContext http, string tool, string? format, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
        {
            UseLang(http);
            var fmt = (format ?? "pdf").ToLowerInvariant();
            if (fmt is not ("pdf" or "docx" or "xlsx")) return ApiProblem.Of(http, 422, "TOOL_INPUT", Lx.T("Định dạng báo cáo: pdf, docx hoặc xlsx.", "Report format: pdf, docx or xlsx."));
            var opts = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
            object? body;
            try
            {
                body = tool switch
                {
                    "design" => await http.Request.ReadFromJsonAsync<ExDesignIn>(opts, ct),
                    "magnet" => await http.Request.ReadFromJsonAsync<ExMagIn>(opts, ct),
                    "incl" => await http.Request.ReadFromJsonAsync<ExIclIn>(opts, ct),
                    "wall" => await http.Request.ReadFromJsonAsync<ExWallIn>(opts, ct),
                    "model" => await http.Request.ReadFromJsonAsync<ExModelIn>(opts, ct),
                    "damage" => await http.Request.ReadFromJsonAsync<ExDamageIn>(opts, ct),
                    _ => null,
                };
            }
            catch (System.Text.Json.JsonException) { return ApiProblem.Of(http, 422, "TOOL_INPUT", Lx.T("Số liệu gửi lên không đúng định dạng.", "The submitted data is not in the expected format.")); }
            if (body is null) return ApiProblem.NotFound(http);
            return await Run(http, db, rl, clock, "ex-" + tool + "-report", ct, lim =>
            {
                if (fmt != "pdf" && !lim.Office) throw new ToolLimitException(Lx.T("Xuất Word / Excel dành cho người dùng đã để lại email (miễn phí). Bấm \"Mở khóa miễn phí\" để nhận.",
                    "Word / Excel export is for users who left an email (free). Click \"Unlock for free\"."));
                var (o, name) = body switch
                {
                    ExDesignIn d => (SolveExDesign(d), d.Name), ExMagIn m => (SolveExMagnet(m), m.Name), ExIclIn i => (SolveExIncl(i), i.Name),
                    ExWallIn w => (SolveExWall(w), w.Name), ExModelIn md => (SolveExModel(md), md.Name), ExDamageIn dm => (SolveExDamage(dm), dm.Name),
                    _ => throw new ToolException(Lx.T("Bài toán không hỗ trợ.", "Unsupported tool.")),
                };
                var now = clock.GetUtcNow();
                var doc = ToolReportBuilder.DamSafeTool(o, name ?? "", now, lim.Promo ? PromoText : null);
                var file = $"AitoMonitoring-Tools-ex-{tool}-{now:yyyyMMdd-HHmm}";
                return fmt switch
                {
                    "docx" => Results.File(OfficeReportRenderer.Docx(doc, false, false), "application/vnd.openxmlformats-officedocument.wordprocessingml.document", file + ".docx"),
                    "xlsx" => Results.File(OfficeReportRenderer.Xlsx(doc), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", file + ".xlsx"),
                    _ => Results.File(PdfReportRenderer.Render(doc, false, false, true), "application/pdf", file + ".pdf"),
                };
            });
        });
        return app;
    }

    private static int WallCount(ExWallIn r) => (r.Points?.Count ?? 0) + (r.Edge?.Count ?? 0) + (r.Vertical?.Count ?? 0) + (r.Stations?.Count ?? 0);
}
