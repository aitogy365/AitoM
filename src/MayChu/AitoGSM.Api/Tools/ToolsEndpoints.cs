using System.Collections.Concurrent;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using AitoGSM.Api.Access;
using AitoGSM.Domain.GeoConvert;
using AitoGSM.Domain.Tools;
using AitoGSM.Infrastructure.BaoCao;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.Tools;

public sealed record HstRowIn(DateOnly Date, double H, double Y);
public sealed record HstIn(List<HstRowIn> Rows, int HDegree = 4, int Harmonics = 2, bool TimeLinear = true, bool TimeLog = true, string? Name = null, string? Unit = null);
/// <summary>
/// Lưới độ cao kiểu HHMaps (28/11/2026). HUnit/DhUnit: đơn vị số liệu nhập ("m" | "mm"). ByStation: trọng số theo số trạm (Weight = số trạm) –
/// false: theo chiều dài (Weight = km). Định dạng kết quả (đơn vị + số lẻ) chỉ dùng cho báo cáo.
/// </summary>
/// <summary>KT3 (R04): số trạm máy (ByStation) hoặc chiều dài tuyến km – trọng số P = 1/n hoặc 1/L do máy chủ tính.
/// "weight" là tên cũ (dễ hiểu nhầm là P) – vẫn nhận trong một phiên bản, sẽ bỏ.</summary>
public sealed record LnObsIn(string From, string To, double Dh, double? Weight = null, double? Stations = null, double? LengthKm = null)
{
    public double Measure => Stations ?? LengthKm ?? Weight ?? throw new ArgumentException($"Tuyến {From}–{To}: thiếu số trạm (stations) hoặc chiều dài (lengthKm)");
}
public sealed record LnBenchIn(string Point, double H);
public sealed record LnIn(List<LnObsIn> Observations, List<LnBenchIn>? Benchmarks = null, List<List<string>>? Routes = null, bool ByStation = true,
    double ClosureCoef = 2, double StabilityMm = 1, bool AutoDatum = true, bool AutoRoutes = true, int MaxRoutePoints = 30, bool CheckInvalid = true,
    bool PreferForward = true, string HUnit = "m", string DhUnit = "m", string? Grade = null, string? Name = null,
    string ResHUnit = "m", int ResHDec = 4, string ResDhUnit = "m", int ResDhDec = 4, int ResErrDec = 2, bool AcceptPartial = false, double? PrevSigmaMm = null);
/// <summary>
/// Lưới mặt bằng kiểu HHMaps (28/11/2026). Góc/phương vị: độ thập phân (giao diện tự đổi từ đpg, D.MMSS, DMS, gon). Projection: none · hn72 · utm3 · utm6;
/// Surface: none · ellipsoid · height. Định dạng kết quả (SecDec, MDec) chỉ dùng cho báo cáo.
/// </summary>
public sealed record PnIn(List<PnPoint>? Points, List<PnAngle>? Angles, List<PnDist>? Distances, List<PnAzimuth>? Azimuths = null,
    double SigmaAngleSec = 5, double DistAMm = 3, double DistBPpm = 2, double SigmaAzSec = 1, string Projection = "none", string Surface = "none",
    double MeanHeightM = 0, double SurfaceHeightM = 0, double StabilityMm = 5, bool AutoDatum = true, string? Grade = null, string? Name = null, int SecDec = 2, int MDec = 3,
    bool Slope = false, double RefractionK = 0.13, bool AcceptPartial = false, bool AzimuthGeodetic = true, double PrevSigmaMm = 0,
    bool DistQuadratic = false, double GeoidN = 0, List<PnDirection>? Directions = null, double SigmaDirSec = 0, string? Province = null);
// TL-24: Province – tỉnh chọn từ bảng kinh tuyến trục VN-2000 (Thông tư 973/2001/TT-TCĐC) khi Projection = utm3; chỉ để ghi vào báo cáo
// (cải chính cạnh tính theo khoảng cách tới kinh tuyến trục Y − 500 000, không đổi theo tỉnh).
/// <summary>API 653 (rút gọn 04/12/2026 – 2 thẻ): Points – lún quanh chân thành (đường cosin tối ưu; ElevUnit m | mm, góc trống = chia đều từ StartAngleDeg);
/// Coords – tọa độ các vòng trên vỏ bồn/tháp (độ nghiêng, lồi lõm; DiameterM/HeightM &gt; 0 thì dùng làm đường kính danh định / chiều cao thân).</summary>
public sealed record TkIn(List<TkShellPoint>? Points, List<TkCoord>? Coords = null, double DiameterM = 0, double HeightM = 0,
    double YieldMPa = 206.8, double EMPa = 199_948, bool RemoveWorst = true, double StartAngleDeg = 0, bool Clockwise = true, string ElevUnit = "m", string? Name = null,
    double? BaseZ = null, string Criterion = "API653", double? CustomN = null, string Method = "LSQ", bool XNorth = true, double SigmaMm = 2.0);
public sealed record SettleRowIn(DateOnly Date, double S);
public sealed record SettleIn(List<SettleRowIn> Rows, DateOnly? Start = null, double? DrainageM = null, double AsaokaStepDays = 0, string? Name = null,
    DateOnly? AsaokaFrom = null, bool AsaokaResample = false, DateOnly? HyperFrom = null, DateOnly? HyperTo = null);
public sealed record RegisterIn(string Email, string? Name, string? Organization, string? Phone, bool Consent, string? Tool);

/// <summary>Giới hạn theo bậc (chủ dự án 27/11/2026 – miễn phí 3 bậc).</summary>
/// <summary>HzObs: số trị đo tối đa của lưới mặt bằng. Lưới mặt bằng kiểu HHMaps giải hệ thưa (Cholesky trong bao): 3 600 điểm / 17 760 trị đo ≈ 1,3 s
/// (đo 28/11/2026) – trần khách hàng 20 000 (chủ dự án hỏi "tại sao giới hạn 1500").</summary>
/// <remarks>API 653 (tank-653) tính theo số DÒNG bảng (HstRows: 500 / 5 000 / 20 000) – số liệu mẫu 82 dòng phải chạy được cho khách vãng lai.</remarks>
/// <remarks>TR-07: MaxSeconds – thời gian tối đa MỘT lần tính (0 = không giới hạn – chỉ khách hàng có tài khoản).</remarks>
public sealed record ToolLimits(string Tier, string Label, int HstRows, int LevelObs, int SettleRows, int PerHour, bool Office, bool Promo, int HzObs = 0, int MaxSeconds = 0);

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
/// Miễn phí 3 bậc: VANG_LAI (không đăng nhập), EMAIL (để lại email – mã truy cập lưu bản băm), KHACH_HANG (tài khoản AitoGSM).
/// </summary>
public static partial class ToolsEndpoints
{
    public const string KeyHeader = "X-Tools-Key";
    // TR-02 (chủ dự án 23/12/2026 «không có rào cản hay trần dữ liệu»): bỏ trần số liệu theo bậc (0 = không giới hạn) và mở Word / Excel cho mọi bậc.
    // Chỉ giữ chống lạm dụng: số lượt tính mỗi giờ (theo IP / email / tài khoản) để một người gửi dồn không làm treo máy chủ.
    // TR-07 (chủ dự án 23/12/2026): «chỉ khách hàng có tài khoản mới được tính toán lâu, còn khách vãng lai chỉ được 2 phút» – bậc chưa đăng nhập
    // (vãng lai, để lại email) tối đa 2 phút mỗi lần tính; khách hàng có tài khoản không giới hạn thời gian.
    public const int FreeSeconds = 120;
    public static readonly ToolLimits Guest = new("VANG_LAI", "Khách vãng lai", 0, 0, 0, 120, true, true, 0, FreeSeconds);
    public static readonly ToolLimits Email = new("EMAIL", "Đã để lại email", 0, 0, 0, 600, true, false, 0, FreeSeconds);
    public static readonly ToolLimits Customer = new("KHACH_HANG", "Khách hàng AitoGSM", 0, 0, 0, 3000, true, false, 0, 0);
    public static string PromoText => Lx.T("Tạo miễn phí bởi AitoGSM Tools · monitoring.aitogy.vn · Aitogy Co.,Ltd · +84 867 751 331",
        "Generated free by AitoGSM Tools · monitoring.aitogy.vn · Aitogy Co.,Ltd · +84 867 751 331");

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
        Label = l.Tier switch { "VANG_LAI" => Lx.T("Khách vãng lai", "Guest"), "EMAIL" => Lx.T("Đã để lại email", "Email registered"), _ => Lx.T("Khách hàng AitoGSM", "AitoGSM customer") },
    };

    public static object[] Catalog => Lx.En ? CatalogEn : CatalogVi;
    private static readonly object[] CatalogEn =
    [
        new { id = "hst", name = "Dams – HST analysis and displacement forecast", field = "Dams – reservoirs", summary = "Multiple regression separating water level (polynomial), seasonal (harmonic) and time (irreversible trend) effects; statistical tests and outlier detection." },
        new { id = "level-fixed", name = "Levelling network – dependent adjustment", field = "Surveying – settlement", summary = "Rigorous least-squares adjustment on fixed benchmarks, weights by stations or length; heights, standard errors, closure checks of loops and routes (HHMaps-style report)." },
        new { id = "level-free", name = "Levelling network – free adjustment & benchmark stability", field = "Surveying – settlement", summary = "Free network positioned on the stable benchmarks; benchmark stability (stable / subsidence / uplift) per TCVN 9360:2024, heights, errors, closure checks." },
        new { id = "plan-fixed", name = "Horizontal network – dependent adjustment", field = "Surveying – displacement", summary = "Angles, distances and azimuths on fixed points; UTM/Gauss distance reduction; coordinates, Mx/My/Mp, relative positions, angle/triangle closures (HHMaps-style report)." },
        new { id = "plan-free", name = "Horizontal network – free adjustment & benchmark stability", field = "Surveying – displacement", summary = "Free network positioned on the benchmarks, unstable ones removed step by step; Dx/Dy/Ds stability per TCVN 9399:2012, coordinates, errors, closures." },
        new { id = "settlement", name = "Embankment settlement – Asaoka, hyperbolic and forecast", field = "Geotechnics – soft ground", summary = "Hyperbolic, Asaoka (R02: real reading pairs, anchored at the last reading), Terzaghi fit: final settlement, model settlement ratio, Cv, time to 90 %." },
        new { id = "tank-653", name = "Storage tank – API 653 settlement & tilt", field = "Tanks – oil & gas", summary = "Two tabs: (1) tank bottom settlement by the optimum cosine curve from settlement around the shell (R² ≥ 0.9, Si vs Smax); (2) tank / tower tilt and shell bulges from ring coordinates – best-fit circles (Kåsa, Pratt, Taubin, Hyper, geometric and robust least squares), ring centres and radii, axis tilt, ovality." },
    ];
    private static readonly object[] CatalogVi =
    [
        new { id = "hst", name = "Đập – phân tích HST và dự báo chuyển vị", field = "Đập – hồ chứa", summary = "Hồi quy bội tách ảnh hưởng mực nước (đa thức), mùa (điều hòa), thời gian (xu thế không hồi phục); kiểm định thống kê, phát hiện lần đo bất thường." },
        new { id = "level-fixed", name = "Bình sai lưới độ cao phụ thuộc", field = "Trắc địa – lún", summary = "Bình sai chặt chẽ theo điểm gốc, trọng số theo số trạm hoặc chiều dài; độ cao, sai số trung phương, kiểm tra sai số khép tuyến (báo cáo như HHMaps)." },
        new { id = "level-free", name = "Bình sai lưới độ cao tự do – ổn định mốc chuẩn", field = "Trắc địa – lún", summary = "Lưới tự do định vị theo các mốc chuẩn ổn định; đánh giá ổn định mốc (ổn định / lún / trồi) theo TCVN 9360:2024, độ cao, sai số, sai số khép." },
        new { id = "plan-fixed", name = "Bình sai lưới mặt bằng phụ thuộc", field = "Trắc địa – chuyển dịch", summary = "Góc, cạnh, phương vị theo điểm gốc; cải chính cạnh UTM/Gauss; tọa độ, Mx/My/Mp, tương hỗ vị trí điểm, sai số khép vòng/tam giác (báo cáo như HHMaps)." },
        new { id = "plan-free", name = "Bình sai lưới mặt bằng tự do – ổn định mốc chuẩn", field = "Trắc địa – chuyển dịch", summary = "Lưới tự do định vị theo các mốc chuẩn, loại dần mốc không ổn định; đánh giá Dx/Dy/Ds theo TCVN 9399:2012, tọa độ, sai số, sai số khép." },
        new { id = "settlement", name = "Lún nền đắp – Asaoka, Hyperbol và dự báo", field = "Địa kỹ thuật – nền đất yếu", summary = "Hyperbol, Asaoka (R02: cặp đo thật, neo lần đo cuối), khớp lời giải Terzaghi: độ lún cuối cùng, tỷ lệ lún theo mô hình, hệ số Cv, thời điểm đạt 90 %." },
        new { id = "tank-653", name = "Bồn chứa API 653 – lún và độ nghiêng", field = "Bồn chứa – dầu khí", summary = "Hai thẻ: (1) dự đoán lún đáy bồn bằng đường cosin tối ưu từ số liệu lún quanh bồn (R² ≥ 0,9, Si so với Smax); (2) độ nghiêng bồn bể / tháp và độ lồi lõm vỏ từ tọa độ các vòng – vòng tròn tối ưu (Kåsa, Pratt, Taubin, Hyper, bình phương nhỏ nhất hình học và bền vững), tâm, bán kính, độ nghiêng trục, độ ô-van." },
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

        // TL-24: bảng kinh tuyến trục VN-2000 theo tỉnh (Thông tư 973/2001/TT-TCĐC, múi 3°, k0 = 0,9999) – chỉ các dòng đã đối chiếu
        g.MapGet("/vn2000-meridians", (HttpContext http) => { UseLang(http); return Results.Ok(MeridianTable()); });
        g.MapPost("/hst", (HttpContext http, HstIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "hst", ct, lim => { Check(r.Rows?.Count ?? 0, x => x.HstRows, Readings, lim); return Results.Ok(SolveHst(r)); }));
        g.MapPost("/level-fixed", (HttpContext http, LnIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "level-fixed", ct, lim => { Check(r.Observations?.Count ?? 0, x => x.LevelObs, Observations, lim); return Results.Json(SolveLn(r, false), ToolJson.Options); }));
        g.MapPost("/level-free", (HttpContext http, LnIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "level-free", ct, lim => { Check(r.Observations?.Count ?? 0, x => x.LevelObs, Observations, lim); return Results.Json(SolveLn(r, true), ToolJson.Options); }));
        g.MapPost("/plan-fixed", (HttpContext http, PnIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "plan-fixed", ct, lim => { Check(PnCount(r), x => x.HzObs, Observations, lim); PnProvince(r); return Results.Json(SolvePn(r, false), ToolJson.Options); }));
        g.MapPost("/plan-free", (HttpContext http, PnIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "plan-free", ct, lim => { Check(PnCount(r), x => x.HzObs, Observations, lim); PnProvince(r); return Results.Json(SolvePn(r, true), ToolJson.Options); }));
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
                    "hst" => await http.Request.ReadFromJsonAsync<HstIn>(opts, ct),
                    "settlement" => await http.Request.ReadFromJsonAsync<SettleIn>(opts, ct),
                    "level-fixed" or "level-free" => await http.Request.ReadFromJsonAsync<LnIn>(opts, ct),
                    "plan-fixed" or "plan-free" => await http.Request.ReadFromJsonAsync<PnIn>(opts, ct),
                    "tank-653" => await http.Request.ReadFromJsonAsync<TkIn>(opts, ct),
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
                    case LnIn ln: Check(ln.Observations?.Count ?? 0, x => x.LevelObs, Observations, lim);
                        doc = ToolReportBuilder.LevelNet(SolveLn(ln, tool == "level-free"), LnFmt(ln), ln.Name ?? "", ln.Grade, now, promo); break;
                    case PnIn pn: Check(PnCount(pn), x => x.HzObs, Observations, lim);
                        doc = ToolReportBuilder.PlanNet(SolvePn(pn, tool == "plan-free"), new PlanNetFormat(pn.SecDec, pn.MDec), pn.Name ?? "", pn.Grade, now, promo, PnProvince(pn)); break;
                    case TkIn tk: Check(TkCount(tk), x => x.HstRows, Readings, lim);
                        doc = ToolReportBuilder.Tank653(SolveTk(tk), tk.Name ?? "", now, promo); break;
                    case SettleIn st: Check(st.Rows?.Count ?? 0, x => x.SettleRows, Readings, lim);
                        var so = SOpt(st);
                        doc = ToolReportBuilder.Settlement(SolveSettle(st), so, [.. st.Rows!.Select(x => new SettleRow(x.Date, x.S))], st.Name ?? "", now, promo); break;
                    default: throw new ToolException(Lx.T("Bài toán không hỗ trợ.", "Unsupported tool."));
                }
                var name = $"AitoGSM-Tools-{tool}-{now:yyyyMMdd-HHmm}";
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

    /// <summary>Trần số liệu theo bậc – 0 = không giới hạn (TR-02: mọi bậc hiện đều 0; giữ hàm để có thể đặt lại khi chủ dự án quyết định).</summary>
    private static void Check(int n, Func<ToolLimits, int> max, string what, ToolLimits lim)
    {
        if (max(lim) > 0 && n > max(lim)) throw new ToolLimitException(lim.Tier == Guest.Tier
            ? Lx.T($"Bậc miễn phí cho khách vãng lai: tối đa {max(lim)} {what} mỗi lần tính (đang có {n}). Để lại email (miễn phí) để tăng lên {max(Email)}.",
                   $"Free guest tier: at most {max(lim)} {what} per run (you have {n}). Leave an email (free) to raise it to {max(Email)}.")
            : Lx.T($"Tối đa {max(lim)} {what} mỗi lần tính (đang có {n}).", $"At most {max(lim)} {what} per run (you have {n})."));
    }

    private static string Readings => Lx.T("lần đo", "readings");
    private static string Observations => Lx.T("trị đo", "observations");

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
        try { res = await ToolBudget.RunAsync(() => work(lim), lim.MaxSeconds > 0 ? TimeSpan.FromSeconds(lim.MaxSeconds) : null, ct); } // TR-07
        catch (ToolTimeoutException)
        {
            return ApiProblem.Of(http, 403, "TOOL_TIME_LIMIT", Lx.T(
                $"Khách chưa đăng nhập được tính tối đa {lim.MaxSeconds / 60} phút mỗi lần – phép tính đã dừng. Đăng nhập tài khoản AitoGSM để tính không giới hạn thời gian, hoặc chia nhỏ số liệu.",
                $"Visitors without an account get at most {lim.MaxSeconds / 60} minutes per run – the computation was stopped. Sign in with an AitoGSM account for unlimited run time, or split the data."));
        }
        catch (ToolLimitException e) { return ApiProblem.Of(http, 403, "TOOL_LIMIT", e.Message); }
        catch (NetNeedsConfirmException e)
        {
            // 03/12/2026: một phần lưới không đủ điều kiện – hỏi người dùng (bình sai phần đạt / quay lại sửa), kèm vị trí cần sửa
            return Results.Problem(detail: e.Message, statusCode: 409, title: "NET_NEEDS_CONFIRM",
                extensions: new Dictionary<string, object?> { ["code"] = "NET_NEEDS_CONFIRM", ["correlationId"] = http.TraceIdentifier, ["screen"] = e.Screen });
        }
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

    private static SettleOptions SOpt(SettleIn r) => new(r.Start, r.DrainageM, double.IsFinite(r.AsaokaStepDays) ? Math.Clamp(r.AsaokaStepDays, 0, 3650) : 0, r.AsaokaFrom, r.AsaokaResample, r.HyperFrom, r.HyperTo);

    private static (HstOptions, HstResult) SolveHstRaw(HstIn r)
    {
        var o = new HstOptions(r.HDegree, r.Harmonics, r.TimeLinear, r.TimeLog);
        return (o, HstModel.Fit([.. (r.Rows ?? []).Select(x => new HstRow(x.Date, x.H, x.Y))], o));
    }
    private static HstResult SolveHst(HstIn r) => SolveHstRaw(r).Item2;
    private static double Unit(string? u) => string.Equals(u, "mm", StringComparison.OrdinalIgnoreCase) ? 0.001 : 1;
    private static LnResult SolveLn(LnIn r, bool free) =>
        LevelNet.Adjust([.. (r.Observations ?? []).Select(x => new LnObs(x.From, x.To, x.Dh * Unit(r.DhUnit), x.Measure))],
            [.. (r.Benchmarks ?? []).Where(b => !string.IsNullOrWhiteSpace(b.Point)).Select(b => new LnBenchmark(b.Point, b.H * Unit(r.HUnit)))],
            r.Routes is { Count: > 0 } rt ? [.. rt.Select(x => new LnRoute(x ?? []))] : null,
            new LnOptions(free, r.ByStation, r.ClosureCoef, r.StabilityMm, r.AutoDatum, r.AutoRoutes, Math.Clamp(r.MaxRoutePoints, 3, 200), r.CheckInvalid, r.PreferForward, r.AcceptPartial,
                PrevSigmaMm: r.PrevSigmaMm is { } ps && double.IsFinite(ps) && ps >= 0 ? ps : null)); // TL-13: sai số độ cao chu kỳ trước (trống = cùng độ chính xác chu kỳ này)
    private static LevelNetFormat LnFmt(LnIn r) => new(r.ResHUnit == "mm", Math.Clamp(r.ResHDec, 0, 6), r.ResDhUnit == "mm", Math.Clamp(r.ResDhDec, 0, 6), Math.Clamp(r.ResErrDec, 0, 4));
    private static int PnCount(PnIn r) => (r.Angles?.Count ?? 0) + (r.Distances?.Count ?? 0) + (r.Azimuths?.Count ?? 0) + (r.Directions?.Count ?? 0);
    /// <summary>TL-24: tỉnh (bảng kinh tuyến trục TT 973) chỉ có nghĩa với VN-2000 múi 3°; tỉnh không có trong bảng / chưa xác minh → báo lỗi, không đoán.</summary>
    private static ProvinceMeridian? PnProvince(PnIn r)
    {
        if (string.IsNullOrWhiteSpace(r.Province) || !string.Equals(r.Projection, "utm3", StringComparison.OrdinalIgnoreCase)) return null;
        var p = Vn2000Meridians.Find(r.Province);
        if (Vn2000Meridians.Validate(r.Province, p?.Decimal ?? 0, Vn2000Meridians.ScaleFactor) is { } err) throw new ToolException(err);
        return p;
    }
    internal static object MeridianTable() => new
    {
        source = Lx.T(Vn2000Meridians.Source, Vn2000Meridians.SourceEn), scaleFactor = Vn2000Meridians.ScaleFactor,
        falseEasting = Vn2000Meridians.FalseEasting, falseNorthing = Vn2000Meridians.FalseNorthing,
        rows = Vn2000Meridians.Selectable.Select(x => new { no = x.No, province = x.Province, degrees = x.Degrees, minutes = x.Minutes, centralMeridian = x.Decimal, dms = x.Dms }),
    };
    private static PnResult SolvePn(PnIn r, bool free) =>
        PlanNet.Adjust(r.Points ?? [], r.Angles ?? [], r.Distances ?? [], r.Azimuths ?? [],
            new PnOptions(free, r.SigmaAngleSec, r.DistAMm, r.DistBPpm, r.SigmaAzSec, r.Projection ?? "none", r.Surface ?? "none", r.MeanHeightM, r.SurfaceHeightM, r.StabilityMm, r.AutoDatum,
                r.Slope, Math.Clamp(r.RefractionK, 0, 1), r.AcceptPartial, AzimuthGeodetic: r.AzimuthGeodetic, PrevSigmaMm: r.PrevSigmaMm,
                DistQuadratic: r.DistQuadratic, GeoidN: r.GeoidN, SigmaDirSec: r.SigmaDirSec), r.Directions);
    private static int TkCount(TkIn r) => (r.Points?.Count ?? 0) + (r.Coords?.Count ?? 0);
    private static TkOut SolveTk(TkIn r)
    {
        if ((r.Points?.Count ?? 0) == 0 && (r.Coords?.Count ?? 0) == 0)
            throw new ToolException(Lx.T("Chưa có số liệu (lún quanh bồn hoặc tọa độ các vòng).", "No data entered (settlement around the tank or ring coordinates)."));
        var k = Unit(r.ElevUnit);
        var settle = r.Points is { Count: > 0 } p
            ? Tank653.Evaluate([.. p.Select(x => x with { ElevM = x.ElevM * k, InitialM = x.InitialM * k })],
                new TkOptions(r.DiameterM, r.HeightM, r.YieldMPa, r.EMPa, r.RemoveWorst, 0.9, r.StartAngleDeg, r.Clockwise, r.SigmaMm > 0 ? r.SigmaMm : 2.0))
            : null;
        var tilt = r.Coords is { Count: > 0 } c
            ? TankTilt.Evaluate(c, new TkTiltOptions(r.HeightM > 0 ? r.HeightM : null, r.DiameterM > 0 ? r.DiameterM : null, r.BaseZ, r.Criterion, r.CustomN, r.Method, r.XNorth))
            : null;
        return new TkOut(settle, tilt);
    }
    private static SettleResult SolveSettle(SettleIn r) => SettlementForecast.Forecast([.. (r.Rows ?? []).Select(x => new SettleRow(x.Date, x.S))], SOpt(r));
}
