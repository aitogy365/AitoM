using System.Globalization;
using AitoGSM.Api.Access;
using AitoGSM.Domain.DamSafe;
using AitoGSM.Domain.Tools;
using AitoGSM.Infrastructure.BaoCao;
using AitoGSM.Infrastructure.Persistence;

namespace AitoGSM.Api.Tools;

// ---- hợp đồng nhập (số liệu nhập tay, không lưu)
public sealed record DsHstRow(DateTimeOffset T, double H, double Y);
public sealed record DsHstIn(string? Name, string? Unit, List<DsHstRow>? Rows, int HorizonDays = 365, string Scenario = "REPEAT_YEAR", double? HoldLevel = null);

public sealed record DsPiezo(string Code, double PressureKpa, double? TipElevation, bool Absolute = false, double? AtmKpa = null, string? Zone = null, double? X = null);
public sealed record DsPair(string A, string B, double LengthM);
public sealed record DsXU(double X, double U);
public sealed record DsUpliftIn(double BaseLength, double HUp, double HDown, double? DrainX, double? DrainEfficiency, List<DsXU>? Points, bool FromPiezos = true);
public sealed record DsFlowRow(DateTimeOffset T, double Q, double DeltaH);
public sealed record DsDrainRow(DateTimeOffset T, double HUp, double HDrain, double HDown);
public sealed record DsErosionIn(bool? FlowRising, bool? GradientRising, bool? Deformation, bool Turbid, bool Sinkhole);
public sealed record DsSeepIn(string? Name, List<DsPiezo>? Piezos, List<DsPair>? Pairs, DsUpliftIn? Uplift, List<DsFlowRow>? Flow, List<DsDrainRow>? Drain, DsErosionIn? Erosion);

public sealed record DsXY(double X, double Y);
public sealed record DsCaseIn(string Code, string? Name, double HUp, double HDown, double Kh = 0, double SiltHeight = 0, double SiltFluid = 0, double? RequiredFs = null,
    double? DrainEfficiency = null, bool UseMeasuredUplift = false);
public sealed record DsWedgeIn(double[] F, double[] N1, double[] N2, double A1, double A2, double C1, double Phi1, double C2, double Phi2, double? RequiredFs);
public sealed record DsStabIn(string? Name, List<DsXY>? Polygon, double UnitWeight, double CohesionKpa, double FrictionDeg, double? DrainX, double? DrainEfficiency,
    List<DsCaseIn>? Cases, List<DsXU>? MeasuredUplift, DsWedgeIn? Wedge);

public sealed record DsJointRow(DateTimeOffset T, double W, double Temp);
public sealed record DsStrainRow(string Code, double TotalMicro, double DeltaT, double? NoStressMicro);
public sealed record DsTV(DateTimeOffset T, double V);
public sealed record DsThermIn(string? Name, List<DsJointRow>? Joint, double? EGpa, double? Poisson, double? AlphaPerC, double? Creep, List<DsStrainRow>? Strains,
    double? RebarEsGpa, double? RebarFyMpa, List<DsTV>? Series);

public sealed record DsTemp(double X, double Y, double T);
public sealed record DsFemIn(string? Name, string Mode, List<DsXY>? Polygon, double MeshSize, double EGpa, double Poisson, double AlphaPerC, double UnitWeight,
    double? WaterUp, double? WaterDown, bool Gravity, List<DsTemp>? Temps, double? TRef,
    double ExtradosRadius, double HalfAngleDeg, double Height, double ThicknessBase, double ThicknessCrest, double WaterDepth, double DeltaT, bool SelfWeight);

/// <summary>
/// Tools – nhóm "Đập – hồ chứa" dùng LÕI Dam Safe với số liệu nhập tay (chủ dự án 30/11/2026: đưa lõi Dam Safe ra Tools, mỗi lõi một thẻ, đưa lại HST với lõi HST-2).
/// Không lưu số liệu; giới hạn theo bậc (vãng lai / email / khách hàng) như các thẻ Tools khác. Đầu ra theo khuôn chung DsOut (giao diện = báo cáo).
/// </summary>
public static partial class ToolsEndpoints
{
    public static IEndpointRouteBuilder MapDsToolsEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/tools/ds").AllowAnonymous().RequireCsrfHeaderOnWrites();
        g.MapPost("/hst", (HttpContext http, DsHstIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "ds-hst", ct, lim => { Check(r.Rows?.Count ?? 0, x => x.HstRows * 4, Readings, lim); return Results.Ok(SolveDsHst(r)); }));
        g.MapPost("/seepage", (HttpContext http, DsSeepIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "ds-seepage", ct, lim => { Check(SeepCount(r), x => x.HstRows * 4, Readings, lim); return Results.Ok(SolveDsSeep(r)); }));
        g.MapPost("/stability", (HttpContext http, DsStabIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "ds-stability", ct, lim => { Check((r.Polygon?.Count ?? 0) + (r.Cases?.Count ?? 0), x => x.LevelObs, Observations, lim); return Results.Ok(SolveDsStab(r)); }));
        g.MapPost("/thermal", (HttpContext http, DsThermIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "ds-thermal", ct, lim => { Check(ThermCount(r), x => x.HstRows * 4, Readings, lim); return Results.Ok(SolveDsTherm(r)); }));
        g.MapPost("/fem", (HttpContext http, DsFemIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "ds-fem", ct, lim => Results.Ok(SolveDsFem(r, FemNodes(lim)))));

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
                    "hst" => await http.Request.ReadFromJsonAsync<DsHstIn>(opts, ct),
                    "seepage" => await http.Request.ReadFromJsonAsync<DsSeepIn>(opts, ct),
                    "stability" => await http.Request.ReadFromJsonAsync<DsStabIn>(opts, ct),
                    "thermal" => await http.Request.ReadFromJsonAsync<DsThermIn>(opts, ct),
                    "fem" => await http.Request.ReadFromJsonAsync<DsFemIn>(opts, ct),
                    _ => null,
                };
            }
            catch (System.Text.Json.JsonException) { return ApiProblem.Of(http, 422, "TOOL_INPUT", Lx.T("Số liệu gửi lên không đúng định dạng.", "The submitted data is not in the expected format.")); }
            if (body is null) return ApiProblem.NotFound(http);
            return await Run(http, db, rl, clock, "ds-" + tool + "-report", ct, lim =>
            {
                if (fmt != "pdf" && !lim.Office) throw new ToolLimitException(Lx.T("Xuất Word / Excel dành cho người dùng đã để lại email (miễn phí). Bấm \"Mở khóa miễn phí\" để nhận.",
                    "Word / Excel export is for users who left an email (free). Click \"Unlock for free\"."));
                var (o, name) = body switch
                {
                    DsHstIn h => (SolveDsHst(h), h.Name), DsSeepIn s => (SolveDsSeep(s), s.Name), DsStabIn s2 => (SolveDsStab(s2), s2.Name),
                    DsThermIn t => (SolveDsTherm(t), t.Name), DsFemIn f => (SolveDsFem(f, FemNodes(lim)), f.Name),
                    _ => throw new ToolException(Lx.T("Bài toán không hỗ trợ.", "Unsupported tool.")),
                };
                var now = clock.GetUtcNow();
                var doc = ToolReportBuilder.DamSafeTool(o, name ?? "", now, lim.Promo ? PromoText : null);
                var file = $"AitoGSM-Tools-ds-{tool}-{now:yyyyMMdd-HHmm}";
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

    private static int SeepCount(DsSeepIn r) => (r.Piezos?.Count ?? 0) + (r.Flow?.Count ?? 0) + (r.Drain?.Count ?? 0) + (r.Uplift?.Points?.Count ?? 0);
    private static int ThermCount(DsThermIn r) => (r.Joint?.Count ?? 0) + (r.Strains?.Count ?? 0) + (r.Series?.Count ?? 0);
    /// <summary>TR-02: số nút lưới FEM tối đa – một mức kỹ thuật CHUNG cho mọi bậc (giải hệ thưa; bảo vệ bộ nhớ máy chủ), không còn phân theo bậc.
    /// Bước lưới quá nhỏ → tự nới bước và GHI CHÚ trong kết quả (không lặng lẽ đổi lưới).</summary>
    private static int FemNodes(ToolLimits lim) => 20000;

    // ---------------------------------------------------------------- tiện ích định dạng
    private static string Fm(double v, int dp = 2) => double.IsFinite(v) ? v.ToString("N" + dp, CultureInfo.CurrentCulture) : "—";
    private static string Fm(double? v, int dp = 2) => v is { } x ? Fm(x, dp) : "—";
    private static string Dd(DateTimeOffset t) => t.ToOffset(TimeSpan.FromHours(7)).ToString(Lx.En ? "yyyy-MM-dd" : "dd/MM/yyyy", CultureInfo.InvariantCulture);
    private static double Ms(DateTimeOffset t) => t.ToUnixTimeMilliseconds();
    private static string Sg(double v, int dp) => (v < 0 ? " − " : " + ") + Fm(Math.Abs(v), dp);

    public static string StatusLabel(string s) => s switch
    {
        ResultStatus.Valid => Lx.T("Hợp lệ", "Valid"), ResultStatus.Provisional => Lx.T("Tạm thời (số liệu còn ngắn)", "Provisional (short record)"),
        ResultStatus.ReviewRequired => Lx.T("Cần kỹ sư xem xét", "Review required"), ResultStatus.InsufficientData => Lx.T("Thiếu số liệu", "Insufficient data"),
        ResultStatus.OutOfDomain => Lx.T("Ngoài miền áp dụng", "Out of domain"), ResultStatus.NotApplicable => Lx.T("Không áp dụng", "Not applicable"),
        ResultStatus.ModelInvalid => Lx.T("Mô hình không hợp lệ", "Model invalid"), ResultStatus.CalculationFailed => Lx.T("Tính toán lỗi", "Calculation failed"), _ => s,
    };

    /// <summary>Gói kết quả + làm sạch: ô không xác định (NaN/∞) → trống (null, không phải 0); điểm đồ thị không xác định → bỏ (JSON không chứa NaN).</summary>
    private static DsOut Out(string tool, string title, string status, List<string[]> inputs, List<DsKpi> kpis, string? eq, List<string> defs, List<string> summary,
        List<DsTable> tables, List<DsChart> charts, List<string> notes)
    {
        static object? Cell(object? v) => v is double d && !double.IsFinite(d) ? null : v;
        var t2 = tables.Select(t => t with { Rows = [.. t.Rows.Select(r => r.Select(Cell).ToArray())] }).ToList();
        var c2 = charts.Select(c => c with { Series = [.. c.Series.Select(s => s with { Points = [.. s.Points.Where(p => p.All(double.IsFinite))] }).Where(s => s.Points.Count > 0)] })
            .Where(c => c.Series.Count > 0).ToList();
        return new(tool, title, status, StatusLabel(status), inputs, kpis, eq, defs, summary, t2, c2, notes);
    }
}
