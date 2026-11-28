using System.Collections.Concurrent;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Domain.Tools;
using AitoMonitoring.Infrastructure.BaoCao;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.Tools;

public sealed record HstRowIn(DateOnly Date, double H, double Y);
public sealed record HstIn(List<HstRowIn> Rows, int HDegree = 4, int Harmonics = 2, bool TimeLinear = true, bool TimeLog = true, string? Name = null, string? Unit = null);
public sealed record LevelObsIn(string From, string To, double Dh, double LengthKm);
public sealed record LevelFixedIn(string Point, double Height);
public sealed record LevelIn(List<LevelObsIn> Observations, List<LevelFixedIn>? Fixed = null, double SigmaKmMm = 1.0, double ApproxHeight = 0, string? Name = null);
public sealed record StabilityIn(List<LevelObsIn> Epoch1, List<LevelObsIn> Epoch2, List<string>? Reference = null, double SigmaKmMm = 1.0, string? Name = null);
public sealed record HzIn(List<HzPointIn>? Points, List<HzObs> Observations, double SigmaDirSec = 2, double SigmaDistMm = 2, double SigmaDistPpm = 2, string? Name = null);
public sealed record HzStabilityIn(List<HzPointIn>? Points, List<HzObs> Epoch1, List<HzObs> Epoch2, List<string>? Reference = null,
    double SigmaDirSec = 2, double SigmaDistMm = 2, double SigmaDistPpm = 2, string? Name = null);
/// <summary>
/// Lưới độ cao kiểu HHMaps (28/11/2026). HUnit/DhUnit: đơn vị số liệu nhập ("m" | "mm"). ByStation: trọng số theo số trạm (Weight = số trạm) –
/// false: theo chiều dài (Weight = km). Định dạng kết quả (đơn vị + số lẻ) chỉ dùng cho báo cáo.
/// </summary>
public sealed record LnObsIn(string From, string To, double Dh, double Weight);
public sealed record LnBenchIn(string Point, double H);
public sealed record LnIn(List<LnObsIn> Observations, List<LnBenchIn>? Benchmarks = null, List<List<string>>? Routes = null, bool ByStation = true,
    double ClosureCoef = 2, double StabilityMm = 1, bool AutoDatum = true, bool AutoRoutes = true, int MaxRoutePoints = 30, bool CheckInvalid = true,
    bool PreferForward = true, string HUnit = "m", string DhUnit = "m", string? Grade = null, string? Name = null,
    string ResHUnit = "m", int ResHDec = 4, string ResDhUnit = "m", int ResDhDec = 4, int ResErrDec = 2);
/// <summary>
/// Lưới mặt bằng kiểu HHMaps (28/11/2026). Góc/phương vị: độ thập phân (giao diện tự đổi từ đpg, D.MMSS, DMS, gon). Projection: none · hn72 · utm3 · utm6;
/// Surface: none · ellipsoid · height. Định dạng kết quả (SecDec, MDec) chỉ dùng cho báo cáo.
/// </summary>
public sealed record PnIn(List<PnPoint>? Points, List<PnAngle>? Angles, List<PnDist>? Distances, List<PnAzimuth>? Azimuths = null,
    double SigmaAngleSec = 5, double DistAMm = 3, double DistBPpm = 2, double SigmaAzSec = 1, string Projection = "none", string Surface = "none",
    double MeanHeightM = 0, double SurfaceHeightM = 0, double StabilityMm = 5, bool AutoDatum = true, string? Grade = null, string? Name = null, int SecDec = 2, int MDec = 3,
    bool Slope = false, double RefractionK = 0.13);
/// <summary>Lún bồn chứa API 653 Phụ lục B (28/11/2026). ElevUnit: m | mm cho cao độ điểm thành bồn; góc trống = chia đều từ StartAngleDeg.</summary>
public sealed record TkIn(List<TkShellPoint>? Points, List<TkEdge>? Edges = null, List<TkBulge>? Bulges = null, double DiameterM = 0, double HeightM = 0,
    double YieldMPa = 206.8, double EMPa = 199_948, bool RemoveWorst = true, double StartAngleDeg = 0, bool Clockwise = true, string ElevUnit = "m", string? Name = null,
    List<TkShapeReading>? Shape = null, bool NewConstruction = false, double? RefCircumferenceM = null);
public sealed record SettleRowIn(DateOnly Date, double S);
public sealed record SettleIn(List<SettleRowIn> Rows, DateOnly? Start = null, double? DrainageM = null, int AsaokaStepDays = 0, string? Name = null,
    DateOnly? AsaokaFrom = null, bool AsaokaResample = false);
public sealed record RegisterIn(string Email, string? Name, string? Organization, string? Phone, bool Consent, string? Tool);

/// <summary>Giới hạn theo bậc (chủ dự án 27/11/2026 – miễn phí 3 bậc).</summary>
/// <summary>HzObs: số trị đo tối đa của lưới mặt bằng. Lưới mặt bằng kiểu HHMaps giải hệ thưa (Cholesky trong bao): 3 600 điểm / 17 760 trị đo ≈ 1,3 s
/// (đo 28/11/2026) – trần khách hàng 20 000 (chủ dự án hỏi "tại sao giới hạn 1500").</summary>
/// <remarks>API 653 (tank-653) tính theo số DÒNG bảng (HstRows: 500 / 5 000 / 20 000) – số liệu mẫu 82 dòng phải chạy được cho khách vãng lai.</remarks>
public sealed record ToolLimits(string Tier, string Label, int HstRows, int LevelObs, int SettleRows, int PerHour, bool Office, bool Promo, int HzObs = 0);

/// <summary>Đếm lượt dùng theo IP trong 1 giờ trượt (trong bộ nhớ – không ghi IP vào CSDL).</summary>
public sealed class ToolsRateLimiter
{
    private readonly ConcurrentDictionary<string, Queue<DateTimeOffset>> _hits = new();
    public bool TryHit(string key, int perHour, DateTimeOffset now)
    {
        var q = _hits.GetOrAdd(key, _ => new Queue<DateTimeOffset>());
        lock (q)
        {
            while (q.Count > 0 && now - q.Peek() > TimeSpan.FromHours(1)) q.Dequeue();
            if (q.Count >= perHour) return false;
            q.Enqueue(now);
            if (_hits.Count > 50_000) foreach (var k in _hits.Where(kv => kv.Value.Count == 0).Select(kv => kv.Key).Take(10_000).ToList()) _hits.TryRemove(k, out _);
            return true;
        }
    }
}

/// <summary>
/// Menu Tools CÔNG KHAI (chủ dự án 27/11/2026): ai có link đều dùng, không cần đăng nhập. Người dùng nhập số liệu → máy chủ giải → kết quả / báo cáo.
/// KHÔNG lưu số liệu tính toán (tính xong trả về); chỉ đếm lượt dùng ẩn danh theo ngày/bài toán/bậc và lưu email người tự nguyện để lại.
/// Miễn phí 3 bậc: VANG_LAI (không đăng nhập), EMAIL (để lại email – mã truy cập lưu bản băm), KHACH_HANG (tài khoản AitoMonitoring).
/// </summary>
public static partial class ToolsEndpoints
{
    public const string KeyHeader = "X-Tools-Key";
    public static readonly ToolLimits Guest = new("VANG_LAI", "Khách vãng lai", 500, 80, 300, 30, false, true, 80);
    public static readonly ToolLimits Email = new("EMAIL", "Đã để lại email", 5000, 600, 3000, 200, true, false, 600);
    public static readonly ToolLimits Customer = new("KHACH_HANG", "Khách hàng AitoMonitoring", 20000, 5000, 20000, 1000, true, false, 20000);
    public static string PromoText => Lx.T("Tạo miễn phí bởi AitoMonitoring Tools · monitoring.aitogy.vn · Aitogy Co.,Ltd · +84 867 751 331",
        "Generated free by AitoMonitoring Tools · monitoring.aitogy.vn · Aitogy Co.,Ltd · +84 867 751 331");

    /// <summary>Ngôn ngữ thông điệp theo yêu cầu: ?lang=en hoặc Accept-Language bắt đầu "en" (chủ dự án 28/11/2026). Đặt ĐẦU mỗi yêu cầu.</summary>
    private static void UseLang(HttpContext http)
    {
        var q = http.Request.Query["lang"].ToString();
        Lx.En = q.Length > 0 ? q.StartsWith("en", StringComparison.OrdinalIgnoreCase)
            : http.Request.Headers.AcceptLanguage.ToString().TrimStart().StartsWith("en", StringComparison.OrdinalIgnoreCase);
        // số trong thông điệp theo ngôn ngữ (30.471 / 30,471) – CurrentCulture chỉ ảnh hưởng luồng của yêu cầu này
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(Lx.En ? "en-US" : "vi-VN");
    }

    private static ToolLimits Localized(ToolLimits l) => l with
    {
        Label = l.Tier switch { "VANG_LAI" => Lx.T("Khách vãng lai", "Guest"), "EMAIL" => Lx.T("Đã để lại email", "Email registered"), _ => Lx.T("Khách hàng AitoMonitoring", "AitoMonitoring customer") },
    };

    public static object[] Catalog => Lx.En ? CatalogEn : CatalogVi;
    private static readonly object[] CatalogEn =
    [
        new { id = "hst", name = "HST model for dam data", field = "Dams – reservoirs", summary = "Multiple regression separating water level (polynomial), seasonal (harmonic) and time (irreversible trend) effects; statistical tests and outlier detection." },
        new { id = "level-fixed", name = "Levelling network – dependent adjustment", field = "Surveying – settlement", summary = "Rigorous least-squares adjustment on fixed benchmarks, weights by stations or length; heights, standard errors, closure checks of loops and routes (HHMaps-style report)." },
        new { id = "level-free", name = "Levelling network – free adjustment & benchmark stability", field = "Surveying – settlement", summary = "Free network positioned on the stable benchmarks; benchmark stability (stable / subsidence / uplift) per TCVN 9360:2024, heights, errors, closure checks." },
        new { id = "plan-fixed", name = "Horizontal network – dependent adjustment", field = "Surveying – displacement", summary = "Angles, distances and azimuths on fixed points; UTM/Gauss distance reduction; coordinates, Mx/My/Mp, relative positions, angle/triangle closures (HHMaps-style report)." },
        new { id = "plan-free", name = "Horizontal network – free adjustment & benchmark stability", field = "Surveying – displacement", summary = "Free network positioned on the benchmarks, unstable ones removed step by step; Dx/Dy/Ds stability per TCVN 9399:2012, coordinates, errors, closures." },
        new { id = "settlement", name = "Consolidation settlement forecast", field = "Geotechnics – soft ground", summary = "Hyperbolic, Asaoka (R02: real reading pairs, anchored at the last reading), Terzaghi fit: final settlement, model settlement ratio, Cv, time to 90 %." },
        new { id = "tank-653", name = "Storage tank settlement – API 653 Annex B", field = "Tanks – oil & gas", summary = "Minimum survey points, optimum cosine curve (uniform + planar tilt, R² ≥ 0.9), out-of-plane Si vs Smax, edge settlement Be/Bew, localized bottom settlement; Leica Cyclone 3DR-style report." },
    ];
    private static readonly object[] CatalogVi =
    [
        new { id = "hst", name = "Mô hình HST số liệu đập", field = "Đập – hồ chứa", summary = "Hồi quy bội tách ảnh hưởng mực nước (đa thức), mùa (điều hòa), thời gian (xu thế không hồi phục); kiểm định thống kê, phát hiện lần đo bất thường." },
        new { id = "level-fixed", name = "Bình sai lưới độ cao phụ thuộc", field = "Trắc địa – lún", summary = "Bình sai chặt chẽ theo điểm gốc, trọng số theo số trạm hoặc chiều dài; độ cao, sai số trung phương, kiểm tra sai số khép tuyến (báo cáo như HHMaps)." },
        new { id = "level-free", name = "Bình sai lưới độ cao tự do – ổn định mốc chuẩn", field = "Trắc địa – lún", summary = "Lưới tự do định vị theo các mốc chuẩn ổn định; đánh giá ổn định mốc (ổn định / lún / trồi) theo TCVN 9360:2024, độ cao, sai số, sai số khép." },
        new { id = "plan-fixed", name = "Bình sai lưới mặt bằng phụ thuộc", field = "Trắc địa – chuyển dịch", summary = "Góc, cạnh, phương vị theo điểm gốc; cải chính cạnh UTM/Gauss; tọa độ, Mx/My/Mp, tương hỗ vị trí điểm, sai số khép vòng/tam giác (báo cáo như HHMaps)." },
        new { id = "plan-free", name = "Bình sai lưới mặt bằng tự do – ổn định mốc chuẩn", field = "Trắc địa – chuyển dịch", summary = "Lưới tự do định vị theo các mốc chuẩn, loại dần mốc không ổn định; đánh giá Dx/Dy/Ds theo TCVN 9399:2012, tọa độ, sai số, sai số khép." },
        new { id = "settlement", name = "Dự báo lún cố kết", field = "Địa kỹ thuật – nền đất yếu", summary = "Hyperbol, Asaoka (R02: cặp đo thật, neo lần đo cuối), khớp lời giải Terzaghi: độ lún cuối cùng, tỷ lệ lún theo mô hình, hệ số Cv, thời điểm đạt 90 %." },
        new { id = "tank-653", name = "Lún bồn chứa theo API 653 Phụ lục B", field = "Bồn chứa – dầu khí", summary = "Số điểm đo tối thiểu, đường cosin tối ưu (lún đều + nghiêng phẳng, R² ≥ 0,9), lún lệch Si so với Smax, lún mép Be/Bew, lún cục bộ đáy; báo cáo kiểu Leica Cyclone 3DR." },
    ];

    public static IEndpointRouteBuilder MapToolsEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/tools").AllowAnonymous().RequireCsrfHeaderOnWrites();

        g.MapGet("/catalog", async (HttpContext http, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            UseLang(http);
            var (lim, lead) = await TierAsync(http, db, clock, ct);
            return Results.Ok(new { tier = Localized(lim), email = lead?.Email, tools = Catalog });
        });

        g.MapPost("/hst", (HttpContext http, HstIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "hst", ct, lim => { Check(r.Rows?.Count ?? 0, x => x.HstRows, Readings, lim); return Results.Ok(SolveHst(r)); }));
        g.MapPost("/leveling", (HttpContext http, LevelIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "leveling", ct, lim => { Check(r.Observations?.Count ?? 0, x => x.LevelObs, Observations, lim); return Results.Ok(SolveLevel(r)); }));
        g.MapPost("/stability", (HttpContext http, StabilityIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "stability", ct, lim => { Check((r.Epoch1?.Count ?? 0) + (r.Epoch2?.Count ?? 0), x => x.LevelObs * 2, Observations2, lim); return Results.Ok(SolveStability(r)); }));
        g.MapPost("/level-fixed", (HttpContext http, LnIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "level-fixed", ct, lim => { Check(r.Observations?.Count ?? 0, x => x.LevelObs, Observations, lim); return Results.Ok(SolveLn(r, false)); }));
        g.MapPost("/level-free", (HttpContext http, LnIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "level-free", ct, lim => { Check(r.Observations?.Count ?? 0, x => x.LevelObs, Observations, lim); return Results.Ok(SolveLn(r, true)); }));
        g.MapPost("/horizontal", (HttpContext http, HzIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "horizontal", ct, lim => { Check(r.Observations?.Count ?? 0, x => x.HzObs, Observations, lim); return Results.Ok(SolveHz(r)); }));
        g.MapPost("/hstability", (HttpContext http, HzStabilityIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "hstability", ct, lim => { Check((r.Epoch1?.Count ?? 0) + (r.Epoch2?.Count ?? 0), x => x.HzObs * 2, Observations2, lim); return Results.Ok(SolveHzStability(r)); }));
        g.MapPost("/plan-fixed", (HttpContext http, PnIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "plan-fixed", ct, lim => { Check(PnCount(r), x => x.HzObs, Observations, lim); return Results.Ok(SolvePn(r, false)); }));
        g.MapPost("/plan-free", (HttpContext http, PnIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "plan-free", ct, lim => { Check(PnCount(r), x => x.HzObs, Observations, lim); return Results.Ok(SolvePn(r, true)); }));
        g.MapPost("/tank-653", (HttpContext http, TkIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "tank-653", ct, lim => { Check(TkCount(r), x => x.HstRows, Readings, lim); return Results.Ok(SolveTk(r)); }));
        g.MapPost("/settlement", (HttpContext http, SettleIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "settlement", ct, lim => { Check(r.Rows?.Count ?? 0, x => x.SettleRows, Readings, lim); return Results.Ok(SolveSettle(r)); }));

        // Báo cáo: tính lại từ số liệu gửi lên (không lưu) → PDF (mọi bậc) / Word / Excel (bậc có email trở lên)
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
                    "hst" => await http.Request.ReadFromJsonAsync<HstIn>(opts, ct), "leveling" => await http.Request.ReadFromJsonAsync<LevelIn>(opts, ct),
                    "stability" => await http.Request.ReadFromJsonAsync<StabilityIn>(opts, ct), "settlement" => await http.Request.ReadFromJsonAsync<SettleIn>(opts, ct),
                    "level-fixed" or "level-free" => await http.Request.ReadFromJsonAsync<LnIn>(opts, ct),
                    "plan-fixed" or "plan-free" => await http.Request.ReadFromJsonAsync<PnIn>(opts, ct),
                    "tank-653" => await http.Request.ReadFromJsonAsync<TkIn>(opts, ct),
                    "horizontal" => await http.Request.ReadFromJsonAsync<HzIn>(opts, ct), "hstability" => await http.Request.ReadFromJsonAsync<HzStabilityIn>(opts, ct),
                    _ => null,
                };
            }
            catch (System.Text.Json.JsonException) { return ApiProblem.Of(http, 422, "TOOL_INPUT", Lx.T("Số liệu gửi lên không đúng định dạng.", "The submitted data is not in the expected format.")); }
            if (body is null) return ApiProblem.NotFound(http);
            return await Run(http, db, rl, clock, tool + "-report", ct, lim =>
            {
                if (fmt != "pdf" && !lim.Office) throw new ToolLimitException(Lx.T("Xuất Word / Excel dành cho người dùng đã để lại email (miễn phí). Bấm \"Mở khóa miễn phí\" để nhận.", "Word / Excel export is for users who left an email (free). Click \"Unlock for free\"."));
                var now = clock.GetUtcNow();
                var promo = lim.Promo ? PromoText : null;
                ReportDocument doc;
                switch (body)
                {
                    case HstIn h: Check(h.Rows?.Count ?? 0, x => x.HstRows, Readings, lim);
                        var (ho, hr) = SolveHstRaw(h); doc = ToolReportBuilder.Hst(hr, ho, h.Name ?? "", string.IsNullOrWhiteSpace(h.Unit) ? Lx.T("đơn vị đo", "unit") : h.Unit!, now, promo); break;
                    case LevelIn l: Check(l.Observations?.Count ?? 0, x => x.LevelObs, Observations, lim);
                        doc = ToolReportBuilder.Leveling(SolveLevel(l), LOpt(l.SigmaKmMm, l.ApproxHeight), l.Name ?? "", now, promo); break;
                    case StabilityIn s: Check((s.Epoch1?.Count ?? 0) + (s.Epoch2?.Count ?? 0), x => x.LevelObs * 2, Observations2, lim);
                        doc = ToolReportBuilder.Stability(SolveStability(s), LOpt(s.SigmaKmMm, 0), s.Name ?? "", now, promo); break;
                    case LnIn ln: Check(ln.Observations?.Count ?? 0, x => x.LevelObs, Observations, lim);
                        doc = ToolReportBuilder.LevelNet(SolveLn(ln, tool == "level-free"), LnFmt(ln), ln.Name ?? "", ln.Grade, now, promo); break;
                    case PnIn pn: Check(PnCount(pn), x => x.HzObs, Observations, lim);
                        doc = ToolReportBuilder.PlanNet(SolvePn(pn, tool == "plan-free"), new PlanNetFormat(pn.SecDec, pn.MDec), pn.Name ?? "", pn.Grade, now, promo); break;
                    case HzIn hz: Check(hz.Observations?.Count ?? 0, x => x.HzObs, Observations, lim);
                        doc = ToolReportBuilder.Horizontal(SolveHz(hz), HzOpt(hz.SigmaDirSec, hz.SigmaDistMm, hz.SigmaDistPpm), hz.Name ?? "", now, promo); break;
                    case HzStabilityIn hs: Check((hs.Epoch1?.Count ?? 0) + (hs.Epoch2?.Count ?? 0), x => x.HzObs * 2, Observations2, lim);
                        doc = ToolReportBuilder.HzStability(SolveHzStability(hs), HzOpt(hs.SigmaDirSec, hs.SigmaDistMm, hs.SigmaDistPpm), hs.Name ?? "", now, promo); break;
                    case TkIn tk: Check(TkCount(tk), x => x.HstRows, Readings, lim);
                        doc = ToolReportBuilder.Tank653(SolveTk(tk), tk.Name ?? "", now, promo); break;
                    case SettleIn st: Check(st.Rows?.Count ?? 0, x => x.SettleRows, Readings, lim);
                        var so = SOpt(st);
                        doc = ToolReportBuilder.Settlement(SolveSettle(st), so, [.. st.Rows!.Select(x => new SettleRow(x.Date, x.S))], st.Name ?? "", now, promo); break;
                    default: throw new ToolException(Lx.T("Bài toán không hỗ trợ.", "Unsupported tool."));
                }
                var name = $"AitoMonitoring-Tools-{tool}-{now:yyyyMMdd-HHmm}";
                return fmt switch
                {
                    "docx" => Results.File(OfficeReportRenderer.Docx(doc, false, false), "application/vnd.openxmlformats-officedocument.wordprocessingml.document", name + ".docx"),
                    "xlsx" => Results.File(OfficeReportRenderer.Xlsx(doc), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name + ".xlsx"),
                    _ => Results.File(PdfReportRenderer.Render(doc, false, false, true), "application/pdf", name + ".pdf"),
                };
            });
        });

        // Bậc 2: để lại email (tự nguyện, có đồng ý) → mã truy cập (chỉ lưu bản băm). Cùng email → cấp mã mới (mã cũ hết hiệu lực).
        g.MapPost("/register", async (HttpContext http, RegisterIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
        {
            UseLang(http);
            var ip = http.Connection.RemoteIpAddress?.ToString() ?? "?";
            if (!rl.TryHit("reg|" + ip, 10, clock.GetUtcNow())) return ApiProblem.Of(http, 429, "TOOL_RATE_LIMIT", Lx.T("Đăng ký quá nhiều lần – thử lại sau 1 giờ.", "Too many registrations – try again in 1 hour."));
            var email = (r.Email ?? "").Trim().ToLowerInvariant();
            if (email.Length is < 5 or > 200 || !MailAddress.TryCreate(email, out var ma) || ma.Address != email || !email.Contains('.'))
                return ApiProblem.Of(http, 422, "TOOL_INPUT", Lx.T("Email không hợp lệ.", "Invalid email."));
            if (!r.Consent) return ApiProblem.Of(http, 422, "TOOL_INPUT", Lx.T("Cần đồng ý để Aitogy liên hệ qua email này.", "Consent is needed for Aitogy to contact you at this email."));
            static string? Clip(string? s, int n) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(n, s.Trim().Length)];
            var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
            var now = clock.GetUtcNow();
            var lead = await db.ToolLeads.SingleOrDefaultAsync(x => x.Email == email, ct);
            if (lead is null)
            {
                lead = new ToolLead { LeadId = Guid.CreateVersion7(), Email = email, FirstTool = Clip(r.Tool, 40) ?? "", KeyHash = Hash(key), CreatedAt = now, LastSeenAt = now, Consent = true };
                db.ToolLeads.Add(lead);
            }
            else { lead.KeyHash = Hash(key); lead.LastSeenAt = now; lead.Consent = true; }
            lead.Name = Clip(r.Name, 120) ?? lead.Name; lead.Organization = Clip(r.Organization, 160) ?? lead.Organization; lead.Phone = Clip(r.Phone, 30) ?? lead.Phone;
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { key, tier = Localized(Email) });
        });
        return app;
    }

    private sealed class ToolLimitException(string message) : Exception(message);

    private static void Check(int n, Func<ToolLimits, int> max, string what, ToolLimits lim)
    {
        if (n > max(lim)) throw new ToolLimitException(lim.Tier == Guest.Tier
            ? Lx.T($"Bậc miễn phí cho khách vãng lai: tối đa {max(lim)} {what} mỗi lần tính (đang có {n}). Để lại email (miễn phí) để tăng lên {max(Email)}.",
                   $"Free guest tier: at most {max(lim)} {what} per run (you have {n}). Leave an email (free) to raise it to {max(Email)}.")
            : Lx.T($"Tối đa {max(lim)} {what} mỗi lần tính (đang có {n}).", $"At most {max(lim)} {what} per run (you have {n})."));
    }

    private static string Readings => Lx.T("lần đo", "readings");
    private static string Observations => Lx.T("trị đo", "observations");
    private static string Observations2 => Lx.T("trị đo (hai chu kỳ)", "observations (two epochs)");

    private static async Task<IResult> Run(HttpContext http, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, string tool, CancellationToken ct, Func<ToolLimits, IResult> work)
    {
        UseLang(http);
        var (lim, lead) = await TierAsync(http, db, clock, ct);
        var ip = http.Connection.RemoteIpAddress?.ToString() ?? "?";
        var who = lead is not null ? "lead|" + lead.LeadId : lim.Tier == Customer.Tier ? "acct|" + http.User.AccountId() : "ip|" + ip;
        if (!rl.TryHit(who, lim.PerHour, clock.GetUtcNow()))
            return ApiProblem.Of(http, 429, "TOOL_RATE_LIMIT", lim.Tier == Guest.Tier
                ? Lx.T($"Đã dùng {lim.PerHour} lượt trong 1 giờ (bậc khách vãng lai). Để lại email (miễn phí) để dùng tới {Email.PerHour} lượt/giờ.",
                       $"{lim.PerHour} runs used in the last hour (guest tier). Leave an email (free) to get {Email.PerHour} runs/hour.")
                : Lx.T($"Đã dùng {lim.PerHour} lượt trong 1 giờ – thử lại sau.", $"{lim.PerHour} runs used in the last hour – try again later."));
        IResult res;
        try { res = work(lim); }
        catch (ToolLimitException e) { return ApiProblem.Of(http, 403, "TOOL_LIMIT", e.Message); }
        catch (ToolException e) { return ApiProblem.Of(http, 422, "TOOL_INPUT", e.Message); }
        catch (ArgumentException e) { return ApiProblem.Of(http, 422, "TOOL_INPUT", e.Message); }
        // đếm lượt ẩn danh (lỗi đếm không làm hỏng kết quả)
        try
        {
            var day = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO ops.tool_usage (day, tool, tier, count) VALUES ({day}, {tool}, {lim.Tier}, 1) ON CONFLICT (day, tool, tier) DO UPDATE SET count = ops.tool_usage.count + 1", ct);
            if (lead is not null) await db.ToolLeads.Where(x => x.LeadId == lead.LeadId).ExecuteUpdateAsync(u => u.SetProperty(x => x.Uses, x => x.Uses + 1).SetProperty(x => x.LastSeenAt, clock.GetUtcNow()), ct);
        }
        catch (Exception e) when (e is DbUpdateException or Npgsql.NpgsqlException or InvalidOperationException) { /* bỏ qua */ }
        return res;
    }

    private static async Task<(ToolLimits Lim, ToolLead? Lead)> TierAsync(HttpContext http, AitoDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (http.User.Identity?.IsAuthenticated == true && await http.ScopeAsync() is not null) return (Customer, null);
        var key = http.Request.Headers[KeyHeader].ToString();
        if (key.Length is > 10 and < 100)
        {
            var h = Hash(key);
            var lead = await db.ToolLeads.AsNoTracking().SingleOrDefaultAsync(x => x.KeyHash == h, ct);
            if (lead is not null) return (Email, lead);
        }
        return (Guest, null);
    }

    private static string Hash(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    private static LevelOptions LOpt(double sigma, double approx) => new(SigmaKmMm: sigma, ApproxHeight: approx);
    private static SettleOptions SOpt(SettleIn r) => new(r.Start, r.DrainageM, Math.Clamp(r.AsaokaStepDays, 0, 3650), r.AsaokaFrom, r.AsaokaResample);

    private static (HstOptions, HstResult) SolveHstRaw(HstIn r)
    {
        var o = new HstOptions(r.HDegree, r.Harmonics, r.TimeLinear, r.TimeLog);
        return (o, HstModel.Fit([.. (r.Rows ?? []).Select(x => new HstRow(x.Date, x.H, x.Y))], o));
    }
    private static HstResult SolveHst(HstIn r) => SolveHstRaw(r).Item2;
    private static List<LevelObs> Obs(List<LevelObsIn>? l) => [.. (l ?? []).Select(x => new LevelObs((x.From ?? "").Trim(), (x.To ?? "").Trim(), x.Dh, x.LengthKm))];
    private static LevelResult SolveLevel(LevelIn r) =>
        LevelingNetwork.Adjust(Obs(r.Observations), [.. (r.Fixed ?? []).Where(f => !string.IsNullOrWhiteSpace(f.Point)).Select(f => new LevelFixed(f.Point.Trim(), f.Height))], LOpt(r.SigmaKmMm, r.ApproxHeight));
    private static StabilityResult SolveStability(StabilityIn r) =>
        LevelingNetwork.Stability(Obs(r.Epoch1), Obs(r.Epoch2), r.Reference?.Select(x => x.Trim()).Where(x => x.Length > 0).ToList(), LOpt(r.SigmaKmMm, 0));
    private static HzOptions HzOpt(double dir, double a, double b) => new(dir, a, b);
    private static double Unit(string? u) => string.Equals(u, "mm", StringComparison.OrdinalIgnoreCase) ? 0.001 : 1;
    private static LnResult SolveLn(LnIn r, bool free) =>
        LevelNet.Adjust([.. (r.Observations ?? []).Select(x => new LnObs(x.From, x.To, x.Dh * Unit(r.DhUnit), x.Weight))],
            [.. (r.Benchmarks ?? []).Where(b => !string.IsNullOrWhiteSpace(b.Point)).Select(b => new LnBenchmark(b.Point, b.H * Unit(r.HUnit)))],
            r.Routes is { Count: > 0 } rt ? [.. rt.Select(x => new LnRoute(x ?? []))] : null,
            new LnOptions(free, r.ByStation, r.ClosureCoef, r.StabilityMm, r.AutoDatum, r.AutoRoutes, Math.Clamp(r.MaxRoutePoints, 3, 200), r.CheckInvalid, r.PreferForward));
    private static LevelNetFormat LnFmt(LnIn r) => new(r.ResHUnit == "mm", Math.Clamp(r.ResHDec, 0, 6), r.ResDhUnit == "mm", Math.Clamp(r.ResDhDec, 0, 6), Math.Clamp(r.ResErrDec, 0, 4));
    private static HzResult SolveHz(HzIn r) => HorizontalNetwork.Adjust(r.Points ?? [], r.Observations ?? [], HzOpt(r.SigmaDirSec, r.SigmaDistMm, r.SigmaDistPpm));
    private static HzStabilityResult SolveHzStability(HzStabilityIn r) =>
        HorizontalNetwork.Stability(r.Points ?? [], r.Epoch1 ?? [], r.Epoch2 ?? [], r.Reference?.Select(x => x.Trim()).Where(x => x.Length > 0).ToList(), HzOpt(r.SigmaDirSec, r.SigmaDistMm, r.SigmaDistPpm));
    private static int PnCount(PnIn r) => (r.Angles?.Count ?? 0) + (r.Distances?.Count ?? 0) + (r.Azimuths?.Count ?? 0);
    private static PnResult SolvePn(PnIn r, bool free) =>
        PlanNet.Adjust(r.Points ?? [], r.Angles ?? [], r.Distances ?? [], r.Azimuths ?? [],
            new PnOptions(free, r.SigmaAngleSec, r.DistAMm, r.DistBPpm, r.SigmaAzSec, r.Projection ?? "none", r.Surface ?? "none", r.MeanHeightM, r.SurfaceHeightM, r.StabilityMm, r.AutoDatum,
                r.Slope, Math.Clamp(r.RefractionK, 0, 1)));
    private static int TkCount(TkIn r) => (r.Points?.Count ?? 0) + (r.Edges?.Count ?? 0) + (r.Bulges?.Count ?? 0) + (r.Shape?.Count ?? 0);
    private static TkResult SolveTk(TkIn r)
    {
        var k = Unit(r.ElevUnit);
        return Tank653.Evaluate([.. (r.Points ?? []).Select(x => x with { ElevM = x.ElevM * k, InitialM = x.InitialM * k })], r.Edges, r.Bulges,
            new TkOptions(r.DiameterM, r.HeightM, r.YieldMPa, r.EMPa, r.RemoveWorst, 0.9, r.StartAngleDeg, r.Clockwise, r.NewConstruction, r.RefCircumferenceM), r.Shape);
    }
    private static SettleResult SolveSettle(SettleIn r) => SettlementForecast.Forecast([.. (r.Rows ?? []).Select(x => new SettleRow(x.Date, x.S))], SOpt(r));
}
