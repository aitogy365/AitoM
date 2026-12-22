using System.Globalization;
using AitoGSM.Domain.GeoConvert;
using AitoGSM.Domain.Reporting;
using AitoGSM.Domain.Tools;

namespace AitoGSM.Infrastructure.BaoCao;

/// <summary>
/// Báo cáo menu Tools (27/11/2026): dựng ReportDocument từ kết quả bài toán – dùng chung bộ xuất PDF/Word/Excel (ReportStyle chuẩn AitoGrout).
/// Không lưu gì: tính lại từ số liệu người dùng gửi lên rồi trả tệp. Song ngữ theo Lx (VI/EN – chủ dự án 28/11/2026).
/// </summary>
/// <summary>Định dạng kết quả lưới độ cao: đơn vị (m/mm) và số chữ số lẻ của độ cao, chênh cao, sai số.</summary>
public sealed record LevelNetFormat(bool HMm = false, int HDec = 4, bool DhMm = false, int DhDec = 4, int ErrDec = 2);
/// <summary>Định dạng kết quả lưới mặt bằng: số lẻ giây của góc/phương vị, số lẻ mét của tọa độ/cạnh (như HHMaps "0.00(″)", "0.000m").</summary>
public sealed record PlanNetFormat(int SecDec = 2, int MDec = 3);

public static partial class ToolReportBuilder
{
    public const string TimeZone = "Asia/Ho_Chi_Minh";
    private static string L(string vi, string en) => Lx.T(vi, en);
    private static CultureInfo Cu => CultureInfo.GetCultureInfo(Lx.En ? "en-US" : "vi-VN");
    private static string N(double v, int dp = 3) => v.ToString("N" + dp, Cu);
    private static string N(double? v, int dp = 3) => v is { } x ? N(x, dp) : "—";
    private static string I(int v) => v.ToString(Cu);
    /// <summary>Số thứ tự: không tách hàng nghìn (03/12/2026 – "2.418" bị đọc nhầm là số thập phân).</summary>
    private static string Stt(int v) => v.ToString(CultureInfo.InvariantCulture);
    private static string D(DateOnly d) => d.ToString(Lx.En ? "yyyy-MM-dd" : "dd/MM/yyyy", CultureInfo.InvariantCulture);
    private static DateTimeOffset T(DateOnly d) => new(d.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7));
    private static string Obj(string name) => string.IsNullOrWhiteSpace(name) ? "—" : name;

    private static ReportDocument Doc(string code, string title, string name, DateTimeOffset now, List<ReportSection> sections, string? promo, List<string>? warnings = null)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(TimeZone)).DateTime);
        var period = new ResolvedPeriod("TOOL", today, today.AddDays(1), now, now, now, true, L("Kết quả tính toán", "Calculation results"), TimeZone);
        return new ReportDocument(code, title, "TOOLS", string.IsNullOrWhiteSpace(name) ? title : name.Trim(), null, period, now, now, "STANDARD", sections, warnings ?? [])
            { Tool = true, Promo = promo, En = Lx.En };
    }

    private static ReportSection Sec(string id, string title, params Block[] blocks) => new(id, title, SectionStatus.HasData, [.. blocks]);
    private static KeyValueBlock Kv(params (string K, string V)[] rows) => new([.. rows.Select(r => new KeyValuePair<string, string>(r.K, r.V))]);
    private static ParagraphBlock Expert() => new(L("Kết quả là tính toán thống kê/số học từ số liệu do người dùng nhập – cần kỹ sư chuyên ngành đánh giá trước khi dùng cho quyết định kỹ thuật.",
        "These are statistical/numerical results from user-supplied data – have them reviewed by a qualified engineer before any technical decision."), "expert");
    private static Block Para(string s) => new ParagraphBlock(s);
    // 11/12/2026 (chuẩn quốc tế, sửa từ AitoMap): mục "Kiểm định thống kê" – χ² toàn cục + Baarda từng trị đo
    private static ReportSection TestSection(GlobalTest g, IReadOnlyList<ObsTest> t, int dof, string sigmaText)
    {
        var kv = new List<(string, string)>
        {
            (L("Kiểm định toàn cục χ² (mức tin cậy 95 %)", "Global χ² test (95 % confidence)"), g.Ok ? L("Đạt", "Passed") : L("KHÔNG ĐẠT", "FAILED")),
            (L("Giá trị thống kê Σ(v/σ)²", "Test statistic Σ(v/σ)²"), F(g.Stat, 3) + L($"  (bậc tự do {I(dof)})", $"  ({I(dof)} degrees of freedom)")),
            (L("Khoảng chấp nhận", "Acceptance interval"), "[" + F(g.Lo, 3) + "; " + F(g.Hi, 3) + "]"),
            (L("Hệ số phương sai σ̂0² / σ0²", "Variance factor σ̂0² / σ0²"), F(g.Variance, 3)),
            (L("Sai số tiên nghiệm σ0", "A-priori standard deviation σ0"), sigmaText),
            (L("Phát hiện sai số thô", "Blunder detection"), L("Baarda: |w| > 3,29 (α0 = 0,1 %, β0 = 80 %, δ0 = 4,13); MDB = 4,13·σ/√r", "Baarda: |w| > 3.29 (α0 = 0.1 %, β0 = 80 %, δ0 = 4.13); MDB = 4.13·σ/√r")),
        };
        var rows = new List<object?[]>(); var bad = 0;
        for (var k = 0; k < t.Count; k++)
        {
            var x = t[k]; if (x.Outlier) bad++;
            var u = x.Kind is "DIST" or "DH" ? "mm" : "″";
            rows.Add([Stt(k + 1), x.Label, F(x.V, 2) + u, F(x.Sigma, 2) + u, F(x.R, 3), F(x.W, 2), double.IsFinite(x.Mdb) ? F(x.Mdb, 1) + u : "—",
                x.Outlier ? L("NGHI SAI SỐ THÔ", "SUSPECTED BLUNDER") : x.Spill ? L("CÓ THỂ DO ẢNH HƯỞNG LAN", "POSSIBLE SPILL-OVER") : x.R < 0.1 ? L("Ít được kiểm tra", "Poorly controlled") : L("Đạt", "Passed")]);
        }
        kv.Add((L("Số trị đo nghi sai số thô", "Suspected blunders"), I(bad)));
        return Sec("KIEM_DINH", L("Kiểm định thống kê (chuẩn quốc tế)", "Statistical testing (international practice)"), Kv([.. kv]),
            new TableBlock(null, [L("Số TT", "No."), L("Trị đo", "Observation"), "v", "σ", L("Số thừa r", "Redundancy r"), "w", "MDB", L("Đánh giá", "Result")], [.. rows], [2, 3, 4, 5, 6],
                L("v: số hiệu chỉnh; σ: sai số tiên nghiệm; r: số thừa (Σr = bậc tự do); w = v / (σ·√r); MDB: sai số thô nhỏ nhất phát hiện được.",
                  "v: correction; σ: a-priori standard deviation; r: redundancy number (Σr = degrees of freedom); w = v / (σ·√r); MDB: minimal detectable bias.")));
    }

    // ============================================================ HST
    public static ReportDocument Hst(HstResult r, HstOptions o, string name, string unit, DateTimeOffset now, string? promo)
    {
        var pts = r.Points;
        var general = Sec("THONG_TIN", L("Thông tin bài toán", "Problem"), Kv(
            (L("Bài toán", "Problem"), L("Mô hình thống kê HST (Thủy tĩnh – Mùa – Thời gian) cho số liệu quan trắc đập", "HST statistical model (Hydrostatic – Seasonal – Time) for dam monitoring data")),
            (L("Đối tượng", "Object"), Obj(name)),
            (L("Số lần đo", "Readings"), I(r.N)), (L("Khoảng thời gian", "Period"), $"{D(pts[0].Date)} – {D(pts[^1].Date)}"),
            (L("Mực nước hồ", "Reservoir Water Level"), $"{N(r.HMin, 2)} – {N(r.HMax, 2)} m"), (L("Đơn vị giá trị quan trắc", "Unit of measured value"), unit),
            (L("Mô hình", "Model"), L($"y = a0 + Σaᵢ·zⁱ (bậc {o.HDegree}) + {o.Harmonics} cặp điều hòa mùa", $"y = a0 + Σaᵢ·zⁱ (degree {o.HDegree}) + {o.Harmonics} seasonal harmonic pairs")
                + (o.TimeLinear ? " + c1·θ" : "") + (o.TimeLog ? " + c2·ln θ" : "")),
            (L("Ký hiệu", "Notation"), L("z = (Hmax − H)/(Hmax − Hmin); S = 2π·ngày trong năm/365,25; θ = (số ngày kể từ lần đo đầu + 1)/100",
                "z = (Hmax − H)/(Hmax − Hmin); S = 2π·day of year/365.25; θ = (days since the first reading + 1)/100")),
            (L("Số hệ số / bậc tự do", "Coefficients / dof"), $"{r.P} / {r.Dof}")));
        var coef = new TableBlock(L("Hệ số hồi quy", "Regression coefficients"), [L("Hệ số", "Term"), L("Thành phần", "Component"), L("Giá trị", "Value"), L("Sai số chuẩn", "Std. error"), "t", "p", L("Có ý nghĩa", "Significant")],
            [.. r.Terms.Select(t => new object?[] { t.Name, t.Group, t.Value, t.StdError, t.T, t.PValue, t.Significant ? L("Có", "Yes") : L("Không", "No") })], [2, 3, 4, 5],
            L($"Có ý nghĩa: |t| > t tới hạn (α = {o.Alpha.ToString(Cu)}, hai phía).", $"Significant: |t| > critical t (α = {o.Alpha.ToString(Cu)}, two-sided)."));
        var stats = Kv((L("R² / R² hiệu chỉnh", "R² / adjusted R²"), $"{N(r.R2, 4)} / {N(r.AdjR2, 4)}"), (L("Độ lệch chuẩn phần dư σ", "Residual standard deviation σ"), $"{N(r.Sigma, 4)} {unit}"),
            (L("Kiểm định F toàn mô hình", "Overall F test"), $"F = {N(r.FStat, 2)}, p = {r.FPValue.ToString("0.###E+0", CultureInfo.InvariantCulture)}"),
            ("Durbin–Watson", N(r.DurbinWatson, 2)),
            (L("Tỷ trọng biến thiên", "Variance share"), L($"Thủy tĩnh {r.ShareHydro * 100:0}% · Mùa {r.ShareSeason * 100:0}% · Thời gian {r.ShareTime * 100:0}%",
                $"Hydrostatic {r.ShareHydro * 100:0}% · Seasonal {r.ShareSeason * 100:0}% · Time {r.ShareTime * 100:0}%")),
            (L("Xu thế thời gian hiện tại", "Current time trend"), $"{N(r.TimeTrendPerYear, 3)} {unit}/{L("năm", "year")}"));
        var fit = new ChartBlock(L("Giá trị đo và mô hình HST", "Measured values and HST model"), unit, L("Đo", "Measured"), [.. pts.Select(p => new ChartPoint(T(p.Date), p.Y))],
            L("Đường cam: giá trị mô hình (thủy tĩnh + mùa + thời gian).", "Orange line: model value (hydrostatic + seasonal + time)."))
            { YName = L("Giá trị", "Value"), Extra = [new(L("Mô hình HST", "HST model"), [.. pts.Select(p => new ChartPoint(T(p.Date), p.Fit))])] };
        var comp = new ChartBlock(L("Các thành phần của mô hình", "Model components"), unit, L("Thủy tĩnh", "Hydrostatic"), [.. pts.Select(p => new ChartPoint(T(p.Date), p.Hydro))],
            L("Mỗi thành phần tính riêng (chưa cộng hằng số a0).", "Each component separately (constant a0 not added)."))
            {
                YName = L("Thành phần", "Component"),
                Extra = [new(L("Mùa", "Seasonal"), [.. pts.Select(p => new ChartPoint(T(p.Date), p.Season))]), new(L("Thời gian", "Time"), [.. pts.Select(p => new ChartPoint(T(p.Date), p.Time))])],
            };
        var res = new ChartBlock(L("Phần dư (đo − mô hình)", "Residuals (measured − model)"), unit, L("Phần dư", "Residual"), [.. pts.Select(p => new ChartPoint(T(p.Date), p.Residual))],
            L("Đường đứt: ±2σ và ±3σ – điểm vượt 3σ là bất thường so với quy luật mô hình.", "Dashed lines: ±2σ and ±3σ – points beyond 3σ are outliers relative to the model."))
        {
            YName = L("Phần dư", "Residual"),
            Extra = [new("+2σ", [new(T(pts[0].Date), 2 * r.Sigma), new(T(pts[^1].Date), 2 * r.Sigma)], true), new("−2σ", [new(T(pts[0].Date), -2 * r.Sigma), new(T(pts[^1].Date), -2 * r.Sigma)], true),
                new("+3σ", [new(T(pts[0].Date), 3 * r.Sigma), new(T(pts[^1].Date), 3 * r.Sigma)], true), new("−3σ", [new(T(pts[0].Date), -3 * r.Sigma), new(T(pts[^1].Date), -3 * r.Sigma)], true)],
        };
        var flagged = pts.Where(p => p.Level > 0).ToList();
        var anomalies = flagged.Count == 0 ? Para(L("Không có lần đo nào lệch quá 2σ so với mô hình.", "No reading deviates more than 2σ from the model."))
            : new TableBlock(L("Lần đo lệch nhiều so với mô hình", "Readings deviating from the model"),
                [L("Ngày", "Date"), "H (m)", L("Đo", "Measured"), L("Mô hình", "Model"), L("Phần dư", "Residual"), L("Phần dư chuẩn hóa", "Standardized residual"), L("Đánh giá", "Assessment")],
                [.. flagged.Select(p => new object?[] { D(p.Date), p.H, p.Y, p.Fit, p.Residual, p.StdResidual, p.Flag })], [1, 2, 3, 4, 5]);
        var detail = new TableBlock(null, [L("Ngày", "Date"), "H (m)", L("Đo", "Measured"), L("Mô hình", "Model"), L("Thủy tĩnh", "Hydrostatic"), L("Mùa", "Seasonal"), L("Thời gian", "Time"), L("Phần dư", "Residual")],
            [.. pts.Take(3000).Select(p => new object?[] { D(p.Date), p.H, p.Y, p.Fit, p.Hydro, p.Season, p.Time, p.Residual })], [1, 2, 3, 4, 5, 6, 7],
            pts.Count > 3000 ? L($"Chỉ in 3 000/{pts.Count} dòng đầu.", $"Only the first 3,000/{pts.Count} rows are printed.") : null);
        return Doc("TOOLS_HST", L("Phân tích HST số liệu quan trắc đập", "HST analysis of dam monitoring data"), name, now,
        [
            general,
            Sec("KET_QUA", L("Kết quả hồi quy", "Regression results"), stats, coef),
            Sec("BIEU_DO", L("Biểu đồ", "Charts"), fit, comp, res),
            Sec("DANH_GIA", L("Nhận xét và lần đo bất thường", "Notes and outlying readings"), [.. r.Notes.Select(Para), anomalies, Expert()]),
            Sec("SO_LIEU", L("Bảng số liệu và kết quả tách thành phần", "Data and component separation"), detail),
        ], promo);
    }


    // ============================================================ Lưới độ cao kiểu HHMaps (28/11/2026)
    // 03/12/2026: số âm rất nhỏ làm tròn về 0 in "0.0000", không in "-0.0000"
    private static string F(double v, int dp) { var t = v.ToString("F" + dp, CultureInfo.InvariantCulture); return t.StartsWith('-') && t.Trim('-', '0', '.').Length == 0 ? t[1..] : t; }
    private static string Hm(double m, LevelNetFormat f) => f.HMm ? F(m * 1000, f.HDec) : F(m, f.HDec);
    private static string Dm(double m, LevelNetFormat f) => f.DhMm ? F(m * 1000, f.DhDec) : F(m, f.DhDec);

    /// <summary>
    /// Báo cáo bình sai lưới độ cao bố cục như HHMaps 2019: chỉ tiêu kỹ thuật lưới, số liệu khởi tính, (tự do) phân tích ổn định mốc cơ sở,
    /// thành quả độ cao, trị đo – số hiệu chỉnh – trị bình sai, đánh giá độ chính xác, kiểm tra sai số khép từng tuyến; ký Người đo đạc / tính toán / kiểm tra.
    /// </summary>
    public static ReportDocument LevelNet(LnResult r, LevelNetFormat f, string name, string? grade, DateTimeOffset now, string? promo)
    {
        var hU = f.HMm ? "mm" : "m"; var dU = f.DhMm ? "mm" : "m";
        var wName = r.ByStation ? L("Trạm đo", "Stations") : L("Chiều dài (km)", "Length (km)");
        var sqrt = r.ByStation ? "SQRT(N)" : "SQRT(L)";
        var moUnit = r.ByStation ? L("mm/trạm", "mm/station") : "mm/√km";
        var info = new List<(string, string)>
        {
            (L("Số lượng điểm gốc", "Number of reference points"), I(r.Benchmarks)),
            (L("Số lượng điểm mới lập", "Number of new points"), I(r.NewPoints)),
            (L("Số chênh cao đo", "Number of measured height differences"), I(r.Observations)),
            (L("Sai số khép giới hạn", "Closure tolerance"), $"{F(r.ClosureCoef, 2).TrimEnd('0').TrimEnd('.')} x {sqrt} mm"),
            (L("Phương pháp bình sai", "Adjustment method"), r.Free ? L("Tự do", "Free") : L("Phụ thuộc", "Dependent")),
            (L("Trọng số trị đo", "Observation weights"), r.ByStation ? L("Theo số trạm máy (P = 1/n)", "By number of stations (P = 1/n)") : L("Theo chiều dài tuyến (P = 1/L)", "By line length (P = 1/L)")),
        };
        if (!string.IsNullOrWhiteSpace(grade)) info.Insert(0, (L("Cấp lưới", "Network grade"), grade!));
        var sections = new List<ReportSection>
        {
            Sec("THONG_TIN", L("Chỉ tiêu kỹ thuật lưới", "Network specifications"), Kv([.. info])),
            Sec("KHOI_TINH", L("Số liệu độ cao khởi tính", "Initial reference heights"), new TableBlock(null, [L("Số TT", "No."), L("Tên điểm", "Point"), $"{L("Độ cao", "Height")} H({hU})", L("Ghi chú", "Note")],
                [.. r.Initial.Select((b, i) => new object?[] { Stt(i + 1), b.Point, Hm(b.HM, f), "" })], [2])),
        };
        if (r.Free)
        {
            var blocks = new List<Block>
            {
                new TableBlock(null, [L("Số TT", "No."), L("Tên điểm", "Point"), $"{L("Độ cao", "Height")} H({hU})", L("Độ lệch (mm)", "Deviation (mm)"), L("Sai số (mm)", "Std. error (mm)"), L("Kết quả phân tích", "Result"),
                        L("σ độ lệch (mm)", "σ deviation (mm)"), "T", L("F tới hạn", "Critical F"), L("Kiểm định F", "F test")],
                    [.. r.Stability.Select((s, i) => new object?[] { Stt(i + 1), s.Point, Hm(s.HM, f), F(s.DevMm, 2), F(s.SigmaMm, f.ErrDec), s.Status,
                        s.SigmaDevMm is { } sd ? F(sd, f.ErrDec) : "—", s.T is { } t ? F(t, 2) : "—", s.FCrit is { } fc ? F(fc, 2) : "—",
                        s.Moved is null ? "—" : s.Moved.Value ? L("Dịch chuyển có ý nghĩa", "Significant movement") : L("Chưa đủ căn cứ dịch chuyển", "No significant movement") })], [2, 3, 4, 6, 7, 8],
                    L("Độ lệch = độ cao sau bình sai − độ cao khởi tính (chu kỳ trước); âm = lún, dương = trồi. Kết quả phân tích theo tiêu chuẩn S (TCVN 9360:2024); kiểm định F: T = δ²/σδ² so với F(1 − α; 1, f), σδ gồm sai số chu kỳ này và chu kỳ trước.",
                      "Deviation = adjusted − initial (previous epoch) height; negative = subsidence, positive = uplift. Result by the S criterion (TCVN 9360:2024); F test: T = δ²/σδ² against F(1 − α; 1, f), σδ includes this and the previous epoch's errors.")),
                Para(L($"Tiêu chuẩn đánh giá độ ổn định: Smax = {F(r.StabilityMm, 2)} (mm)", $"Stability criterion: Smax = {F(r.StabilityMm, 2)} (mm)")),
            };
            blocks.AddRange(r.Steps.Select(Para));
            sections.Add(Sec("ON_DINH", L("Bảng phân tích độ ổn định mốc cơ sở sau bình sai", "Benchmark stability analysis after adjustment"), [.. blocks]));
        }
        var newPts = r.Points.Where(p => !p.Benchmark).ToList();
        sections.Add(Sec("THANH_QUA", L("Bảng thành quả độ cao sau bình sai", "Adjusted heights"), new TableBlock(null,
            [L("Số TT", "No."), L("Tên điểm", "Point"), $"{L("Độ cao", "Height")} H({hU})", L("Sai số TP (mm)", "Std. error (mm)"), L("Ghi chú", "Note")],
            [.. newPts.Select((p, i) => new object?[] { Stt(i + 1), p.Point, Hm(p.HM, f), F(p.SigmaMm, f.ErrDec), "" })], [2, 3])));
        sections.Add(Sec("TRI_DO", L("Bảng trị đo, số hiệu chỉnh trị bình sai chênh cao", "Observations, corrections and adjusted height differences"), new TableBlock(null,
            [L("Số TT", "No."), L("Điểm đầu", "From"), L("Điểm cuối", "To"), $"{L("Trị đo", "Observed")} ({dU})", $"SHC ({dU})", $"{L("Trị BS", "Adjusted")} ({dU})", "SSTP (mm)", wName],
            [.. r.Residuals.Select(x => new object?[] { Stt(x.Index), x.From, x.To, Dm(x.DhM, f), Dm(x.VM, f), Dm(x.AdjM, f), F(x.SigmaMm, f.ErrDec),
                r.ByStation ? F(x.Weight, 0) : F(x.Weight, 3) })], [3, 4, 5, 6, 7])));
        var acc = new List<(string, string)> { (L("1. Sai số trung phương trọng số đơn vị", "1. Standard error of unit weight"), $"Mo = {F(r.Mo, f.ErrDec)} ({moUnit})") };
        if (r.MaxH is { } mx) acc.Add((L("2. Sai số trung phương độ cao lớn nhất", "2. Largest height standard error"), $"({mx.Point}) = {F(mx.SigmaMm, f.ErrDec)} (mm)"));
        if (r.MinH is { } mn) acc.Add((L("3. Sai số trung phương độ cao nhỏ nhất", "3. Smallest height standard error"), $"({mn.Point}) = {F(mn.SigmaMm, f.ErrDec)} (mm)"));
        if (r.MaxDh is { } md) acc.Add((L("4. Sai số trị đo chênh cao lớn nhất", "4. Largest height-difference standard error"), $"({md.From} → {md.To}) = {F(md.SigmaMm, f.ErrDec)} (mm)"));
        if (r.MinDh is { } nd) acc.Add((L("5. Sai số trị đo chênh cao nhỏ nhất", "5. Smallest height-difference standard error"), $"({nd.From} → {nd.To}) = {F(nd.SigmaMm, f.ErrDec)} (mm)"));
        if (r.Free)
        {
            acc.Add((L("Số điểm cơ sở ổn định", "Stable benchmarks"), I(r.Stable)));
            acc.Add((L("Số điểm cơ sở không ổn định", "Unstable benchmarks"), I(r.Unstable)));
        }
        acc.Add((L("Bậc tự do", "Degrees of freedom"), I(r.Dof)));
        sections.Add(Sec("DO_CHINH_XAC", L("Kết quả đánh giá độ chính xác lưới", "Network accuracy assessment"), Kv([.. acc])));
        if (r.Routes.Count > 0)
        {
            var rb = new List<Block>();
            if (r.RoutesGenerated) rb.Add(new ParagraphBlock(r.Free ? L("Các tuyến kiểm tra do hệ thống tự tạo: vòng khép cơ bản (kiểm tra hạn sai) và tuyến nối các mốc chuẩn (chỉ so sánh chu kỳ).", "Check routes generated automatically: basic loops (tolerance check) and routes between benchmarks (epoch comparison only).")
                : L("Các tuyến kiểm tra do hệ thống tự tạo (vòng khép cơ bản và tuyến nối các điểm gốc).", "Check routes generated automatically (basic loops and routes between reference points)."), "note"));
            foreach (var x in r.Routes)
            {
                rb.Add(Para($"{x.Index}. {L("Tuyến", "Route")}: {string.Join(" → ", x.Points)}"));
                var rows = new List<(string, string)>
                {
                    (L("a. Số đoạn đo", "a. Number of segments"), $"N = {x.Segments}"),
                    (r.ByStation ? L("b. Tổng số trạm đo", "b. Total stations") : L("b. Tổng chiều dài", "b. Total length"), r.ByStation ? $"[N] = {F(x.SumWeight, 0)}" : $"[L] = {F(x.SumWeight, 3)} km"),
                    (L("c. Sai số khép độ cao", "c. Height closure"), x.WhMm is { } wh ? $"Wh = {F(wh, 2)} (mm)" : x.Note ?? "—"),
                    x.Kind == "COMPARE"
                        ? (L("d. Đánh giá", "d. Assessment"), L("So sánh chu kỳ – không đánh giá đạt / không đạt (độ cao mốc chuẩn là của chu kỳ trước)", "Epoch comparison – no pass / fail (benchmark heights are from the previous epoch)"))
                        : (L("d. Sai số khép giới hạn", "d. Closure tolerance"), $"Wh(gh) = ±{F(x.LimitMm, 2)} (mm)" + (x.WhMm is null ? "" : x.Ok ? L(" – Đạt", " – Passed") : L(" – VƯỢT HẠN", " – EXCEEDED"))),
                };
                rb.Add(Kv([.. rows]));
                if (x.Suspects.Count > 0)
                    rb.Add(new ParagraphBlock(L("KIỂM TRA CÁC ĐOẠN ĐO SAU: ", "CHECK THE FOLLOWING SEGMENTS: ") + string.Join("; ", x.Suspects), "expert"));
            }
            sections.Add(Sec("KHEP", L("Kết quả kiểm tra sai số khép", "Closure checks"), [.. rb]));
        }
        if (r.Standard && r.Global is { } lg) sections.Add(TestSection(lg, r.Tests!, r.Dof, F(r.SigmaPrioriMm, 2) + (r.ByStation ? L(" mm / 1 trạm", " mm / station") : " mm / 1 km") + L(" (= hệ số sai số khép / 2)", " (= closure coefficient / 2)")));
        if (r.Warnings.Count > 0) sections.Add(Sec("LUU_Y", L("Lưu ý về số liệu", "Data notes"), [.. r.Warnings.Select(w => (Block)new ParagraphBlock(w, "note")), Expert()]));
        else sections.Add(Sec("LUU_Y", L("Lưu ý", "Note"), Expert()));
        var title = L("Thành quả tính toán bình sai lưới độ cao", "Levelling network adjustment results");
        var doc = Doc(r.Free ? "TOOLS_LUOI_DO_CAO_TU_DO" : "TOOLS_LUOI_DO_CAO_PHU_THUOC", title,
            string.IsNullOrWhiteSpace(name) ? L("LƯỚI KHỐNG CHẾ ĐỘ CAO", "HEIGHT CONTROL NETWORK") : name, now, sections, promo);
        return doc with { Continuous = true, Signers = Lx.En ? ["SURVEYOR", "CALCULATED BY", "CHECKED BY"] : ["NGƯỜI ĐO ĐẠC", "NGƯỜI TÍNH TOÁN", "NGƯỜI KIỂM TRA"] };
    }

    // ============================================================ Lưới mặt bằng kiểu HHMaps
    /// <summary>Góc dạng HHMaps "171 14 52.61" (độ phút giây cách nhau dấu cách).</summary>
    public static string DmsSp(double deg, int dec)
    {
        var unit = Math.Pow(10, dec);
        var tot = Math.Round(Math.Abs(deg) * 3600 * unit) / unit;
        var d = (long)Math.Floor(tot / 3600 + 1e-12); var rem = tot - d * 3600; var m = (long)Math.Floor(rem / 60 + 1e-12); var sec = Math.Max(0, rem - m * 60);
        var ss = sec.ToString(dec > 0 ? "00." + new string('0', dec) : "00", CultureInfo.InvariantCulture);
        return $"{(deg < 0 ? "-" : "")}{d % 360} {m:00} {ss}";
    }

    /// <summary>Góc dạng 43°06′59.00″.</summary>
    private static string Dms2(double deg, int dec)
    {
        var p = DmsSp(deg, dec).Split(' ');
        return $"{p[0]}°{p[1]}′{p[2]}″";
    }

    public static ReportDocument PlanNet(PnResult r, PlanNetFormat f, string name, string? grade, DateTimeOffset now, string? promo, ProvinceMeridian? province = null)
    {
        int sd = Math.Clamp(f.SecDec, 0, 4), md = Math.Clamp(f.MDec, 0, 5);
        string M(double v) => F(Math.Round(v, md) == 0 ? 0 : v, md);   // không in "-0.000"
        string S(double v) => F(Math.Round(v, sd) == 0 ? 0 : v, sd);
        static string Inv(double x) => x.ToString(CultureInfo.InvariantCulture);
        var info = new List<(string, string)>
        {
            (L("Số lượng điểm gốc", "Number of reference points"), I(r.Known)),
            (L("Số lượng điểm mới lập", "Number of new points"), I(r.NewPoints)),
            (L("Số lượng góc đo", "Number of measured angles"), I(r.Angles)),
            (L("Số lượng cạnh đo", "Number of measured distances"), I(r.Distances)),
            (L("Số phương vị đo", "Number of measured azimuths"), I(r.AzimuthCount)),
            (L("Sai số trung phương đo góc", "Angle standard error"), F(r.SigmaAngleSec, 2) + "″"),
            (L("Sai số trung phương đo cạnh", "Distance standard error"), r.DistQuadratic ? $"√({Inv(r.DistAMm)}² + ({Inv(r.DistBPpm)}ppm·D)²) (mm)" : $"{Inv(r.DistAMm)}+{Inv(r.DistBPpm)}ppm(mm)"),
            (L("Loại cạnh đo", "Distance type"), r.Slope
                ? L($"Cạnh nghiêng – quy về cạnh ngang (theo góc thiên đỉnh: độ cong Trái Đất, chiết quang k = {Inv(r.RefractionK)}; theo chênh cao: √(S² − Δh²))",
                    $"Slope – reduced to horizontal (zenith angle: earth curvature, refraction k = {Inv(r.RefractionK)}; height difference: √(S² − Δh²))")
                : L("Cạnh ngang", "Horizontal")),
        };
        if (r.DirectionCount > 0) info.Insert(3, (L("Số lượng hướng đo (số vòng)", "Number of directions (sets)"), $"{I(r.DirectionCount)} ({I(r.SetCount)})"));
        if (r.AzimuthCount > 0) info.Add((L("Sai số trung phương đo phương vị", "Azimuth standard error"), F(r.SigmaAzSec, 2) + "″"));
        if (r.GeoidN != 0 && r.Surface == "ellipsoid") info.Add((L("Dị thường độ cao N (h = H + N)", "Geoid undulation N (h = H + N)"), F(r.GeoidN, 3) + " m"));
        info.Add((L("Phương pháp bình sai", "Adjustment method"), r.Free ? L("Tự do – định vị theo các điểm có tọa độ", "Free – positioned on the points with coordinates") : L("Phụ thuộc", "Dependent")));
        if (r.K0 > 0) info.Add((L("Hệ tọa độ", "Coordinate system"), r.Projection switch
        {
            // TL-24: tỉnh chọn từ bảng kinh tuyến trục (TT 973/2001/TT-TCĐC) – ghi rõ L0 + tỉnh + văn bản; không chọn thì giữ dòng cũ
            "utm3" => L($"VN-2000 (UTM múi chiếu 3°) K = {Inv(r.K0)}", $"VN-2000 (UTM 3° zone) K = {Inv(r.K0)}") + (province is null ? "" : "; " + Vn2000Meridians.ReportLine(province)),
            "utm6" => L($"VN-2000 (UTM múi chiếu 6°) K = {Inv(r.K0)}", $"VN-2000 (UTM 6° zone) K = {Inv(r.K0)}"),
            _ => "HN-72 (Gauss) K = 1",
        }));
        if (r.Surface != "none") info.Add((L("Cải chính cạnh về", "Distances reduced to"), r.Surface == "ellipsoid"
            ? L($"mặt ellipsoid (độ cao trung bình {F(r.MeanHeightM, 1)} m)", $"the ellipsoid (mean height {F(r.MeanHeightM, 1)} m)")
            : L($"mặt có độ cao {F(r.SurfaceHeightM, 1)} m (độ cao trung bình {F(r.MeanHeightM, 1)} m)", $"the {F(r.SurfaceHeightM, 1)} m surface (mean height {F(r.MeanHeightM, 1)} m)")));
        if (r.Standard && r.K0 > 0)
            info.Add((L("Mô hình cải chính", "Reduction model"), L($"Chính xác trên ellipsoid {r.Ellipsoid}: cạnh ngang ở độ cao trung bình cạnh → ellipsoid theo bán kính cong R_α (dây cung → cung) → mặt chiếu theo tỷ lệ cạnh (cạnh trắc địa / dây cung lưới); cải chính hướng cho góc"
                + (r.AzimuthGeodetic ? "; phương vị trắc địa → phương vị lưới (góc hội tụ kinh tuyến + cải chính hướng)" : ""),
                $"Rigorous on the {r.Ellipsoid} ellipsoid: horizontal distance at the line mean height → ellipsoid with the radius R_α (chord → arc) → grid via the exact line scale (geodesic / grid chord); arc-to-chord correction for angles"
                + (r.AzimuthGeodetic ? "; geodetic → grid azimuth (meridian convergence + arc-to-chord)" : ""))));
        else if (r.Standard && r.Surface != "none")
            info.Add((L("Mô hình cải chính", "Reduction model"), L("Không phép chiếu: cạnh quy về mặt theo bán kính Trái Đất trung bình 6 371 km", "No projection: distances reduced with the mean Earth radius 6,371 km")));
        if (!string.IsNullOrWhiteSpace(grade)) info.Insert(0, (L("Cấp lưới", "Network grade"), grade!));

        var init = new List<Block> { new TableBlock(null, [L("Số TT", "No."), L("Tên điểm", "Point"), "X(m)", "Y(m)", L("Ghi chú", "Note")],
            [.. r.Initial.Select((b, i) => new object?[] { Stt(i + 1), b.Point, M(b.X), M(b.Y), "" })], [2, 3]) };
        foreach (var z in r.AzimuthRes) init.Add(Para(L($"Phương vị gốc ({z.From}-{z.To}): {Dms2(z.ObsDeg, sd)}", $"Reference azimuth ({z.From}-{z.To}): {Dms2(z.ObsDeg, sd)}")));
        var sections = new List<ReportSection>
        {
            Sec("THONG_TIN", L("Chỉ tiêu kỹ thuật lưới", "Network specifications"), Kv([.. info])),
            Sec("KHOI_TINH", L("Số liệu tọa độ khởi tính", "Initial coordinates"), [.. init]),
            Sec("THANH_QUA", L("Bảng thành quả tọa độ bình sai", "Adjusted coordinates"), new TableBlock(null,
                [L("Số TT", "No."), L("Tên điểm", "Point"), "X(m)", "Y(m)", "Mx(m)", "My(m)", "Mp(m)"],
                [.. r.Points.Select((p, i) => new object?[] { Stt(i + 1), p.Point, M(p.X), M(p.Y), M(p.Mx), M(p.My), M(p.Mp) })], [2, 3, 4, 5, 6])),
        };
        if (r.Standard)
            sections.Add(Sec("ELIP", L("Bảng elip sai số điểm", "Point error ellipses"), new TableBlock(null,
                [L("Số TT", "No."), L("Tên điểm", "Point"), "a (m)", "b (m)", L("Phương vị trục a (° ′ ″)", "Azimuth of a (° ′ ″)"), "a 95 % (m)", "b 95 % (m)"],
                [.. r.Points.Select((p, i) => new object?[] { Stt(i + 1), p.Point, M(p.Ea), M(p.Eb), DmsSp(p.Eaz, 0), M(p.Ea * 2.4477), M(p.Eb * 2.4477) })], [2, 3, 5, 6],
                L("a, b: bán trục lớn, nhỏ của elip sai số chuẩn (1σ); elip 95 % = 2,4477 × elip chuẩn.", "a, b: semi-major / semi-minor axes of the standard (1σ) error ellipse; 95 % ellipse = 2.4477 × standard."))));
        if (r.Free)
        {
            // TL-16: chế độ chuẩn có kiểm định thống kê – thêm σDs, T, F(95 %)
            var blocks = new List<Block>
            {
                r.Congruence is null
                ? new TableBlock(null, [L("Số TT", "No."), L("Tên điểm", "Point"), "Dx(m)", "Dy(m)", "Ds(m)", L("Kết quả phân tích", "Result"), L("Định vị", "Positioning")],
                    [.. r.Stability.Select((s, i) => new object?[] { Stt(i + 1), s.Point, M(s.Dx), M(s.Dy), M(s.Ds), s.Status, s.InDatum ? "x" : "" })], [2, 3, 4],
                    L("D = tọa độ sau bình sai − tọa độ khởi tính (chu kỳ trước); Ds = √(Dx² + Dy²). Cột \"Định vị\" đánh dấu x: mốc dùng để định vị lưới tự do.",
                      "D = adjusted − initial (previous epoch) coordinates; Ds = √(Dx² + Dy²). \"Positioning\" marked x: benchmarks used to position the free network."))
                : new TableBlock(null, [L("Số TT", "No."), L("Tên điểm", "Point"), "Dx(m)", "Dy(m)", "Ds(m)", "σDs(m)", "T", "F(95 %)", L("Kết quả phân tích", "Result"), L("Định vị", "Positioning")],
                    [.. r.Stability.Select((s, i) => new object?[] { Stt(i + 1), s.Point, M(s.Dx), M(s.Dy), M(s.Ds), M(s.SigmaDs), F(s.TStat, 2), F(s.FCrit, 2), s.Status, s.InDatum ? "x" : "" })], [2, 3, 4, 5, 6, 7],
                    L($"D = tọa độ sau bình sai − tọa độ chu kỳ trước; Ds = √(Dx² + Dy²); σDs – sai số trung phương của Ds theo phương dịch chuyển (gồm sai số tọa độ chu kỳ trước {F(r.Congruence.PrevSigmaMm, 1)} mm). T = dᵀQ⁻¹d / (2·Mo²) so với F(95 %; 2, {r.Dof}): T > F – dịch chuyển có ý nghĩa thống kê; mốc thuộc nhóm đã qua kiểm định tương thích toàn cục được coi là ổn định. Tiêu chuẩn Ds là tiêu chí phụ.",
                      $"D = adjusted − previous-epoch coordinates; Ds = √(Dx² + Dy²); σDs – standard deviation of Ds along the movement (incl. previous-epoch accuracy {F(r.Congruence.PrevSigmaMm, 1)} mm). T = dᵀQ⁻¹d / (2·Mo²) vs F(95 %; 2, {r.Dof}): T > F – significant movement; members of the congruent group are stable. The Ds criterion is secondary.")),
                Para(L($"Tiêu chuẩn đánh giá ổn định Ds: {F(r.StabilityMm, 1)} (mm)", $"Stability criterion Ds: {F(r.StabilityMm, 1)} (mm)")),
            };
            blocks.AddRange(r.Steps.Select(Para));
            sections.Add(Sec("ON_DINH", L("Bảng kết quả đánh giá độ ổn định của mốc cơ sở", "Benchmark stability assessment"), [.. blocks]));
        }
        sections.Add(Sec("TUONG_HO", L("Bảng tương hỗ vị trí điểm", "Relative point positions"), new TableBlock(null,
            [L("Điểm đầu", "From"), L("Điểm cuối", "To"), L("Chiều dài (m)", "Length (m)"), "ms(m)", "ms/S", L("Phương vị (° ′ ″)", "Azimuth (° ′ ″)"), "mα(″)"],
            [.. r.Relative.Select(x => new object?[] { x.From, x.To, M(x.S), M(x.Ms), double.IsFinite(x.RelInv) ? $"1/ {x.RelInv:0}" : "—", DmsSp(x.AzDeg, sd), S(x.MaSec) })], [2, 3, 5, 6])));
        var acc = new List<(string, string)> { (L("1. Sai số trung phương trọng số đơn vị", "1. Standard error of unit weight"), $"Mo = {F(r.Mo, 4)}") };
        if (r.WeakPoint is { } wp) acc.Add((L("2. Sai số trung phương vị trí điểm yếu nhất", "2. Weakest point position error"), $"({wp.Point}) = {M(wp.Mp)}(m)"));
        if (r.BestPoint is { } bp) acc.Add((L("3. Sai số trung phương vị trí điểm nhỏ nhất", "3. Smallest point position error"), $"({bp.Point}) = {M(bp.Mp)}(m)"));
        if (r.WeakSide is { } ws) acc.Add((L("4. Sai số trung phương tương đối cạnh yếu nhất", "4. Weakest relative side error"), $"({ws.From} - {ws.To}) = 1/ {ws.RelInv:0}"));
        if (r.BestSide is { } bs) acc.Add((L("5. Sai số trung phương tương đối cạnh nhỏ nhất", "5. Smallest relative side error"), $"({bs.From} - {bs.To}) = 1/ {bs.RelInv:0}"));
        if (r.WeakAz is { } wa) acc.Add((L("6. Sai số trung phương phương vị yếu nhất", "6. Weakest azimuth error"), $"({wa.From} - {wa.To}) = {S(wa.MaSec)}(″)"));
        if (r.BestAz is { } ba) acc.Add((L("7. Sai số trung phương phương vị nhỏ nhất", "7. Smallest azimuth error"), $"({ba.From} - {ba.To}) = {S(ba.MaSec)}(″)"));
        if (r.Free) { acc.Add((L("Số mốc cơ sở ổn định", "Stable benchmarks"), I(r.Stable))); acc.Add((L("Số mốc cơ sở không ổn định", "Unstable benchmarks"), I(r.Unstable))); }
        acc.Add((L("Bậc tự do", "Degrees of freedom"), I(r.Dof)));
        sections.Add(Sec("DO_CHINH_XAC", L("Kết quả đánh giá độ chính xác lưới", "Network accuracy assessment"), Kv([.. acc])));
        if (r.AngleRes.Count > 0 && r.Standard && r.AngleRes.Any(x => x.CorrSec != 0))
            sections.Add(Sec("GOC", L("Bảng trị đo, số hiệu chỉnh và trị bình sai góc", "Angles: observed, corrections and adjusted values"), new TableBlock(null,
                [L("Số TT", "No."), L("Đỉnh trái", "Left"), L("Đỉnh giữa", "Middle"), L("Đỉnh phải", "Right"), L("Góc đo (° ′ ″)", "Observed (° ′ ″)"), L("Cải chính hướng (″)", "Arc-to-chord (″)"), "SHC(″)", L("Góc sau BS (° ′ ″)", "Adjusted (° ′ ″)")],
                [.. r.AngleRes.Select(x => new object?[] { Stt(x.Index), x.Left, x.Mid, x.Right, DmsSp(x.ObsDeg, sd), F(x.CorrSec, sd + 1), S(x.VSec), DmsSp(x.AdjDeg, sd) })], [4, 5, 6, 7],
                L("Cải chính hướng: quy góc đo trên ellipsoid về góc giữa các dây cung trên mặt chiếu. Góc sau BS = góc đo + cải chính hướng + SHC.",
                  "Arc-to-chord: reduces the ellipsoidal angle to the angle between grid chords. Adjusted = observed + arc-to-chord + correction."))));
        else if (r.AngleRes.Count > 0)
            sections.Add(Sec("GOC", L("Bảng trị đo, số hiệu chỉnh và trị bình sai góc", "Angles: observed, corrections and adjusted values"), new TableBlock(null,
                [L("Số TT", "No."), L("Đỉnh trái", "Left"), L("Đỉnh giữa", "Middle"), L("Đỉnh phải", "Right"), L("Góc đo (° ′ ″)", "Observed (° ′ ″)"), "SHC(″)", L("Góc sau BS (° ′ ″)", "Adjusted (° ′ ″)")],
                [.. r.AngleRes.Select(x => new object?[] { Stt(x.Index), x.Left, x.Mid, x.Right, DmsSp(x.ObsDeg, sd), S(x.VSec), DmsSp(x.AdjDeg, sd) })], [4, 5, 6])));
        if (r.DirRes is { Count: > 0 } dr)
            sections.Add(Sec("HUONG", L("Bảng trị đo, số hiệu chỉnh và trị bình sai hướng", "Directions: observed, corrections and adjusted values"), new TableBlock(null,
                [L("Số TT", "No."), L("Trạm đo", "Station"), L("Điểm ngắm", "Target"), L("Vòng", "Set"), L("Hướng đo (° ′ ″)", "Observed (° ′ ″)"), L("Cải chính hướng (″)", "Arc-to-chord (″)"), "SHC(″)", L("Hướng sau BS (° ′ ″)", "Adjusted (° ′ ″)"), L("Định hướng z (° ′ ″)", "Orientation z (° ′ ″)")],
                [.. dr.Select(x => new object?[] { Stt(x.Index), x.Station, x.Target, x.Set, DmsSp(x.ObsDeg, sd), F(x.CorrSec, sd + 1), S(x.VSec), DmsSp(x.AdjDeg, sd), DmsSp(x.OrientDeg, sd) })], [4, 5, 6, 7, 8],
                L("Mỗi vòng hướng (trạm, vòng) có một ẩn định hướng z: hướng = phương vị − z (mô hình Gauss–Markov, ẩn định hướng khử theo Schreiber). Hướng sau BS = hướng đo + cải chính hướng + SHC.",
                  "Each direction set (station, set) has one orientation unknown z: direction = azimuth − z (Gauss–Markov, orientation eliminated by Schreiber reduction). Adjusted = observed + arc-to-chord + correction."))));
        if (r.DistRes.Count > 0 && r.Slope)
            sections.Add(Sec("CANH", L("Bảng trị đo, số hiệu chỉnh và trị bình sai cạnh", "Distances: observed, corrections and adjusted values"), new TableBlock(null,
                [L("Số TT", "No."), L("Điểm đầu", "From"), L("Điểm cuối", "To"), L("Cạnh nghiêng (m)", "Slope (m)"), L("Cải chính nghiêng", "Slope corr."), L("Cải chính Elip", "Ellipsoid corr."), r.Projection == "hn72" && r.Standard ? L("Cải chính Gauss", "Projection corr.") : L("Cải chính UTM", "Projection corr."), "SHC(m)", L("Cạnh BS (m)", "Adjusted (m)")],
                [.. r.DistRes.Select(x => new object?[] { Stt(x.Index), x.From, x.To, M(x.ObsM), x.CorrSlope is { } cs ? M(cs) : "-----", x.CorrEll is { } ce ? M(ce) : "-----", x.CorrProj is { } cp ? M(cp) : "-----", M(x.VM), M(x.AdjM) })], [3, 4, 5, 6, 7, 8])));
        else if (r.DistRes.Count > 0)
            sections.Add(Sec("CANH", L("Bảng trị đo, số hiệu chỉnh và trị bình sai cạnh", "Distances: observed, corrections and adjusted values"), new TableBlock(null,
                [L("Số TT", "No."), L("Điểm đầu", "From"), L("Điểm cuối", "To"), L("Cạnh đo (m)", "Observed (m)"), L("Cải chính Elip", "Ellipsoid corr."), r.Projection == "hn72" && r.Standard ? L("Cải chính Gauss", "Projection corr.") : L("Cải chính UTM", "Projection corr."), "SHC(m)", L("Cạnh BS (m)", "Adjusted (m)")],
                [.. r.DistRes.Select(x => new object?[] { Stt(x.Index), x.From, x.To, M(x.ObsM), x.CorrEll is { } ce ? M(ce) : "-----", x.CorrProj is { } cp ? M(cp) : "-----", M(x.VM), M(x.AdjM) })], [3, 4, 5, 6, 7])));
        if (r.AzimuthRes.Count > 0 && r.Standard && r.AzimuthGeodetic)
            sections.Add(Sec("PHUONG_VI", L("Bảng trị đo, số hiệu chỉnh và trị bình sai phương vị", "Azimuths: observed, corrections and adjusted values"), new TableBlock(null,
                [L("Số TT", "No."), L("Điểm đầu", "From"), L("Điểm cuối", "To"), L("Phương vị trắc địa đo (° ′ ″)", "Geodetic azimuth (° ′ ″)"), L("Góc hội tụ (″)", "Convergence (″)"), L("Cải chính hướng (″)", "Arc-to-chord (″)"), "SHC(″)", L("Phương vị lưới BS (° ′ ″)", "Adjusted grid azimuth (° ′ ″)")],
                [.. r.AzimuthRes.Select(x => new object?[] { Stt(x.Index), x.From, x.To, DmsSp(x.ObsDeg, sd), F(x.ConvSec, sd), F(x.CorrSec, sd + 1), S(x.VSec), DmsSp(x.AdjDeg, sd) })], [3, 4, 5, 6, 7],
                L("Phương vị lưới = phương vị trắc địa + góc hội tụ kinh tuyến + cải chính hướng + SHC.", "Grid azimuth = geodetic azimuth + meridian convergence + arc-to-chord + correction."))));
        else if (r.AzimuthRes.Count > 0)
            sections.Add(Sec("PHUONG_VI", L("Bảng trị đo, số hiệu chỉnh và trị bình sai phương vị", "Azimuths: observed, corrections and adjusted values"), new TableBlock(null,
                [L("Số TT", "No."), L("Điểm đầu", "From"), L("Điểm cuối", "To"), L("Phương vị đo (° ′ ″)", "Observed (° ′ ″)"), "SHC(″)", L("Phương vị BS (° ′ ″)", "Adjusted (° ′ ″)")],
                [.. r.AzimuthRes.Select(x => new object?[] { Stt(x.Index), x.From, x.To, DmsSp(x.ObsDeg, sd), S(x.VSec), DmsSp(x.AdjDeg, sd) })], [3, 4, 5])));
        var kb = new List<Block>();
        void Group(string kind, string title, Func<PnClosure, string> label)
        {
            var list = r.Closures.Where(c => c.Kind == kind).ToList();
            if (list.Count == 0) return;
            kb.Add(Para(title));
            kb.Add(new TableBlock(null, [L("Số TT", "No."), L("Nội dung", "Item"), "W(″)", L("Giới hạn (″)", "Limit (″)"), L("Đánh giá", "Result")],
                [.. list.Select((c, i) => new object?[] { Stt(i + 1), label(c), S(c.WSec), "±" + S(c.LimitSec),
                    kind == "FIXED" ? (c.Ok ? L("Phù hợp", "Consistent") : L("Lệch – xem ổn định mốc", "Deviates – see benchmark stability")) : c.Ok ? L("Đạt", "Passed") : L("VƯỢT HẠN", "EXCEEDED") })], [2, 3]));
        }
        Group("STATION", L("Kiểm tra sai số khép vòng:", "Station (horizon) closures:"), c => L($"Khép vòng điểm: ({c.Points[0]})", $"Horizon closure at ({c.Points[0]})"));
        Group("FIXED", L("Kiểm tra sai số khép góc cố định:", "Fixed-angle closures:"), c => L($"Góc cố định: ({string.Join("_", c.Points)})", $"Fixed angle: ({string.Join("_", c.Points)})"));
        Group("TRIANGLE", L("Kiểm tra sai số khép tam giác:", "Triangle closures:"), c => L($"Tam giác: {string.Join("  ", c.Points)}", $"Triangle: {string.Join("  ", c.Points)}"));
        if (kb.Count > 0)
        {
            kb.Add(new ParagraphBlock(L("Giới hạn = 2·m·√n (n: số góc tham gia) – sai số giới hạn bằng 2 lần sai số trung phương (TCVN 9398:2012 mục 4.5).",
                "Limit = 2·m·√n (n: number of angles involved) – the limit error is twice the standard error (TCVN 9398:2012 §4.5)."), "note"));
            sections.Add(Sec("KHEP", L("Kết quả kiểm tra sai số khép", "Closure checks"), [.. kb]));
        }
        if (r.Standard && r.Global is { } pg)
            sections.Add(TestSection(pg, r.Tests!, r.Dof, F(r.SigmaAngleSec, 2) + L("″ (góc) · ", "″ (angles) · ") + Inv(r.DistAMm) + " mm + " + Inv(r.DistBPpm) + L(" ppm (cạnh)", " ppm (distances)")
                + (r.AzimuthCount > 0 ? " · " + F(r.SigmaAzSec, 2) + L("″ (phương vị)", "″ (azimuths)") : "")));
        if (r.Warnings.Count > 0) sections.Add(Sec("LUU_Y", L("Lưu ý về số liệu", "Data notes"), [.. r.Warnings.Select(w => (Block)new ParagraphBlock(w, "note")), Expert()]));
        else sections.Add(Sec("LUU_Y", L("Lưu ý", "Note"), Expert()));
        var title = r.Free ? L("Thành quả tính toán bình sai lưới mặt bằng tự do và kiểm định mốc chuẩn", "Free horizontal network adjustment and benchmark verification")
            : L("Thành quả tính toán bình sai lưới mặt bằng", "Horizontal network adjustment results");
        var doc = Doc(r.Free ? "TOOLS_LUOI_MAT_BANG_TU_DO" : "TOOLS_LUOI_MAT_BANG_PHU_THUOC", title,
            string.IsNullOrWhiteSpace(name) ? L("LƯỚI KHỐNG CHẾ MẶT BẰNG", "HORIZONTAL CONTROL NETWORK") : name, now, sections, promo);
        return doc with { Continuous = true, Signers = Lx.En ? ["SURVEYOR", "CALCULATED BY", "CHECKED BY"] : ["NGƯỜI ĐO ĐẠC", "NGƯỜI TÍNH TOÁN", "NGƯỜI KIỂM TRA"] };
    }

    // ============================================================ Lún (báo cáo khoa học – 30/11/2026)
    public static ReportDocument Settlement(SettleResult r, SettleOptions o, IReadOnlyList<SettleRow> rows, string name, DateTimeOffset now, string? promo)
    {
        SettleMethod? M(string code) => r.Methods.FirstOrDefault(m => m.Code == code);
        var hyp = M("HYPERBOLIC"); var asa = M("ASAOKA"); var ter = M("TERZAGHI");
        string Pc(double? v) => v is { } x ? $"{N(x * 100, 1)} %" : "—";
        string Dd(DateOnly? d, bool ok, double? u) => d is { } x ? D(x) : ok && u >= 0.9 ? L("Đã đạt", "Reached") : ok ? L("> 100 năm", "> 100 years") : "—";
        var hasTerz = r.TerzCv is not null;

        // ---- 1. thông tin
        var info = Sec("THONG_TIN", L("1. Thông tin bài toán", "1. Problem data"), Kv(
            (L("Bài toán", "Problem"), L("Dự báo độ lún cuối cùng và tiến trình cố kết nền đất yếu từ số liệu quan trắc lún", "Forecast of final settlement and consolidation progress of soft ground from settlement monitoring")),
            (L("Đối tượng", "Object"), Obj(name)),
            (L("Số lần đo nhập", "Readings entered"), $"{I(rows.Count)} ({D(rows.Min(x => x.Date))} → {D(rows.Max(x => x.Date))})"),
            (L("Bắt đầu cố kết t = 0", "Consolidation start t = 0"), $"{D(r.Start)} – S₀ = {N(r.S0, 1)} mm" + (o.Start is null ? L(" (mặc định: lần đo đầu)", " (default: first reading)") : "")),
            (L("Lần đo cuối", "Last reading"), $"{D(r.Last)} – S = {N(r.SLast, 1)} mm (ΔS = {N(r.SLast - r.S0, 1)} mm)"),
            (L("Số lần đo sau t = 0 dùng để khớp", "Readings after t = 0 used for fitting"), I(r.Used)),
            (L("Chiều dài đường thấm H_dr", "Drainage path length H_dr"), o.DrainageM is { } h ? $"{N(h, 2)} m" : L("Không nhập (không khớp Terzaghi, không tính Cv)", "Not entered (no Terzaghi fit, no Cv)")),
            (L("Asaoka: bước Δt / cửa sổ", "Asaoka: step Δt / window"), $"{r.AsaokaStep.ToString("0.###", Cu)} {L("ngày", "days")} / " + (r.AsaokaFrom is { } af ? $"{D(af)} → {D(r.Last)}" : "—") + (o.AsaokaResample ? L(" (cho phép nội suy nút thiếu)", " (missing nodes interpolated)") : ""))));

        // ---- 2. cơ sở tính toán
        var basis = Sec("CO_SO", L("2. Cơ sở tính toán", "2. Calculation basis"),
            Para(L("Quy ước: S – độ lún đo (mm, lún xuống dương); t – thời gian kể từ bắt đầu cố kết (ngày); ΔS = S − S₀. Độ cố kết U = (S − S₀)/(S∞ − S₀).",
                   "Convention: S – measured settlement (mm, downward positive); t – time since consolidation start (days); ΔS = S − S₀. Degree of consolidation U = (S − S₀)/(S∞ − S₀).")),
            Para(L("Phương pháp Hyperbol (Tan & Chew 1996): t/ΔS = α + β·t chỉ khớp trên ĐOẠN THẲNG của đồ thị t/ΔS – t (ứng với U ≈ 60–90 %; tự dò lặp theo U, kiểm tra độ cong, hoặc chọn tay); "
                   + "độ dốc đoạn thẳng lớn hơn 1/ΔS∞ thật nên ΔS∞ = R_f/β với hệ số hiệu chỉnh R_f ≈ 0,82 (lời giải Terzaghi); S∞ = S₀ + R_f/β. Sau lần đo cuối dự báo theo hyperbol có tiệm cận đã hiệu chỉnh, nối liên tục tại lần đo cuối.",
                   "Hyperbolic method (Tan & Chew 1996): t/ΔS = α + β·t fitted only on the STRAIGHT SEGMENT of the t/ΔS – t plot (U ≈ 60–90 %; auto-detected iteratively with a curvature check, or chosen manually); "
                   + "the slope of the segment exceeds the true 1/ΔS∞, so ΔS∞ = R_f/β with the correction factor R_f ≈ 0.82 (Terzaghi solution); S∞ = S₀ + R_f/β. After the last reading the forecast follows a hyperbola with the corrected asymptote, continuous at the last reading.")),
            Para(L("Phương pháp Asaoka (1978): mô hình bậc 1 S(k) = β₀ + β₁·S(k−1) tương đương hàm mũ liên tục S(t) = S∞ − A·e^(−λt), β₁ = e^(−λΔt), β₀ = S∞·(1 − β₁). "
                   + "Ước lượng chính: khớp S(t) bằng bình phương nhỏ nhất phi tuyến trên thời điểm đo thật của cửa sổ (không cần Δt đều, không chệch do sai số đo ở S(k−1)); "
                   + "khoảng tin cậy 95 % của S∞ và λ theo hợp lý hồ sơ; khoảng rộng hơn ±25 % độ lún cố kết ⇒ không công bố. Đồ thị S(k) theo S(k−1) (hồi quy cặp, Δt chọn theo tín hiệu/nhiễu) chỉ để đối chiếu. "
                   + "Dự báo Ŝ(t) = S∞ + (S_n − S∞)·e^(−λ(t − t_n)) neo tại lần đo cuối; Cv = 4H²·λ/π² chỉ để tham khảo.",
                   "Asaoka method (1978): the first-order model S(k) = β₀ + β₁·S(k−1) is equivalent to the continuous exponential S(t) = S∞ − A·e^(−λt), β₁ = e^(−λΔt), β₀ = S∞·(1 − β₁). "
                   + "Main estimate: S(t) fitted by non-linear least squares on the real reading times of the window (no equal Δt needed, no bias from measurement error in S(k−1)); "
                   + "95 % confidence intervals of S∞ and λ by profile likelihood; an interval wider than ±25 % of the consolidation settlement ⇒ not reported. The S(k) versus S(k−1) plot (pair regression, Δt chosen by signal-to-noise) is for comparison only. "
                   + "Forecast Ŝ(t) = S∞ + (S_n − S∞)·e^(−λ(t − t_n)) anchored at the last reading; Cv = 4H²·λ/π² for reference only.")),
            Para(L("Lời giải cố kết một chiều Terzaghi: S(t) = S₀ + A·U(T_v), T_v = C_v·t/H², U(T_v) = 1 − Σ 2/M²·exp(−M²T_v), M = π(2m+1)/2; khớp hai tham số A (= ΔS∞) và C_v bằng bình phương nhỏ nhất (dò log C_v + chia vàng); "
                   + "khoảng tin cậy 95 % của C_v và S∞ theo hợp lý hồ sơ; không công bố khi khoảng ở mức 99,9 % không đóng (giai đoạn đầu: lún ∝ √t, chỉ xác định được S∞·√C_v) hoặc S∞ rộng hơn ±25 % ΔS∞.",
                   "Terzaghi one-dimensional consolidation: S(t) = S₀ + A·U(T_v), T_v = C_v·t/H², U(T_v) = 1 − Σ 2/M²·exp(−M²T_v), M = π(2m+1)/2; two parameters A (= ΔS∞) and C_v fitted by least squares (log C_v search + golden section); "
                   + "95 % confidence intervals of C_v and S∞ by profile likelihood; not reported when the 99.9 % interval is open (early stage: settlement ∝ √t, only S∞·√C_v is determined) or S∞ is wider than ±25 % of ΔS∞.")));

        // ---- 3. số liệu nhập + bảng tính
        var cols = new List<string> { L("TT", "No."), L("Ngày đo", "Date"), "t (" + L("ngày", "days") + ")", "S (mm)", "ΔS (mm)", "t/ΔS (" + L("ngày/mm", "days/mm") + ")",
            L("S Hyperbol (mm)", "S hyperbolic (mm)"), L("U Hyperbol (%)", "U hyperbolic (%)") };
        if (hasTerz) { cols.Add(L("S Terzaghi (mm)", "S Terzaghi (mm)")); cols.Add(L("U Terzaghi (%)", "U Terzaghi (%)")); }
        var trows = r.Table.Select((x, i) =>
        {
            var row = new List<object?> { (double)(i + 1), D(x.Date), x.T, x.S, x.DS, x.TOverDs, x.SHyp, x.UHyp is { } u ? u * 100 : null };
            if (hasTerz) { row.Add(x.STerz); row.Add(x.UTerz is { } ut ? ut * 100 : null); }
            return row.ToArray();
        }).ToList();
        var numCols = Enumerable.Range(0, cols.Count).Where(i => i != 1).ToList();
        var input = Sec("SO_LIEU", L("3. Số liệu nhập và bảng tính", "3. Input data and calculation table"),
            new TableBlock(null, cols, trows, numCols, L("Dòng trước t = 0 chỉ để tham khảo (không dùng khớp). Giá trị tính theo hàm số nội suy của từng phương pháp tại đúng ngày đo.",
                "Rows before t = 0 are for reference only (not fitted). Computed values follow each method's fitted function at the reading date.")));

        // ---- 4. Hyperbol
        var hypBlocks = new List<Block>();
        if (hyp is { Ok: true } && r.HyperAlpha is { } a && r.HyperBeta is { } b)
        {
            hypBlocks.Add(Kv((L("Hàm số nội suy", "Fitted function"), $"t/ΔS = {N(a, 4)} + {N(b, 6)}·t   ⇒   S(t) = {N(r.S0, 1)} + t/({N(a, 4)} + {N(b, 6)}·t)"),
                (L("Đoạn thẳng đã khớp", "Fitted straight segment"), (r.HyperSegmentFrom is { } sf ? D(sf) : "—") + " → " + (r.HyperSegmentTo is { } st ? D(st) : "—")
                    + $" ({I(r.HyperSegmentCount)} {L("lần đo", "readings")}, " + (r.HyperSegmentAuto ? L("tự dò theo U ≈ 60–90 %", "auto-detected at U ≈ 60–90 %") : L("chọn tay", "chosen manually")) + ")"),
                ("α (" + L("ngày/mm", "days/mm") + ")", N(a, 5)), ("β (1/mm)", N(b, 7)),
                (L("R² đường thẳng t/ΔS – t (trên đoạn)", "R² of the t/ΔS – t line (segment)"), N(r.HyperR2Lin, 4)), (L("R² / RMSE theo độ lún (trên đoạn)", "R² / RMSE on settlement (segment)"), $"{N(hyp.R2, 4)} / {N(hyp.RmseMm, 2)} mm"),
                ("1/β " + L("(chưa hiệu chỉnh)", "(uncorrected)"), $"{N(1 / b, 1)} mm"),
                ($"ΔS∞ = R_f/β, R_f = {N(r.HyperCorrection, 2)} (Tan & Chew 1996)", $"{N(r.HyperCorrection is { } rf ? rf / b : null, 1)} mm"), ("S∞", $"{N(hyp.Ultimate, 1)} mm"),
                (L("Tỷ lệ ΔS/ΔS∞ hiện tại (theo mô hình)", "Current ratio ΔS/ΔS∞ (model)"), Pc(hyp.DegreeNow)),
                (L("Thời điểm đạt U = 90 %", "Time to U = 90 %"), Dd(hyp.T90, true, hyp.DegreeNow))));
            var hp = r.HyperPoints;
            if (hp.Count > 0)
            {
                double x0 = 0, x1 = Math.Max(hp.Max(q => q.X), 1);
                hypBlocks.Add(new ChartBlock(L("Đồ thị 2 – Phương pháp Hyperbol: t/ΔS theo t", "Chart 2 – Hyperbolic method: t/ΔS versus t"), L("ngày/mm", "days/mm"), L("Điểm đo", "Readings"),
                    [.. hp.Select(q => ChartPoint.Num(q.X, q.Y))], L($"Đường thẳng hồi quy t/ΔS = {N(a, 4)} + {N(b, 6)}·t; độ dốc β = 1/ΔS∞.", $"Regression line t/ΔS = {N(a, 4)} + {N(b, 6)}·t; slope β = 1/ΔS∞."))
                {
                    XName = "t (" + L("ngày", "days") + ")", YName = "t/ΔS", Markers = true,
                    Extra = [new ChartExtraSeries(L("Hồi quy", "Regression"), [ChartPoint.Num(x0, a + b * x0), ChartPoint.Num(x1, a + b * x1)])],
                });
            }
        }
        else hypBlocks.Add(new ParagraphBlock($"{hyp?.Method}: {hyp?.Detail}", "note"));
        var hypSec = Sec("HYPERBOL", L("4. Phương pháp Hyperbol", "4. Hyperbolic method"), [.. hypBlocks]);

        // ---- 5. Asaoka
        var asaBlocks = new List<Block>();
        if (asa is { Ok: true } && r.AsaokaLambda is { } lam)
        {
            var eqB1 = Math.Exp(-lam * r.AsaokaStep);
            asaBlocks.Add(Kv((L("Hàm số nội suy (ước lượng chính)", "Fitted function (main estimate)"), $"S(t) = {N(asa.Ultimate, 1)} − {N(r.AsaokaAmplitude, 2)}·e^(−{N(lam, 6)}·(t − t_a)), t_a = {(r.AsaokaOrigin is { } ao ? D(ao) : "—")}"),
                ("S∞ (95 %)", $"{N(asa.Ultimate, 1)} mm   [{N(r.AsaokaSInfLo, 1)}; {N(r.AsaokaSInfHi, 1)}] ({L("hợp lý hồ sơ", "profile likelihood")})"),
                ("λ (1/" + L("ngày", "day") + ")", $"{N(lam, 6)}   [{N(r.AsaokaLambdaLo, 6)}; {N(r.AsaokaLambdaHi, 6)}]"),
                (L($"β₁ tương đương (Δt = {r.AsaokaStep.ToString("0.###", Cu)} ngày)", $"Equivalent β₁ (Δt = {r.AsaokaStep.ToString("0.###", Cu)} days)"), N(eqB1, 5)),
                (L("R² / RMSE / σ của đường mũ", "R² / RMSE / σ of the exponential"), $"{N(asa.R2, 4)} / {N(asa.RmseMm, 2)} mm / {N(r.AsaokaExpSigma, 2)} mm"),
                (L("Hồi quy cặp cổ điển (đối chiếu)", "Classic pair regression (comparison)"), r.AsaokaB0 is { } cb0 && r.AsaokaB1 is { } cb1
                    ? $"S(k) = {N(cb0, 3)} + {N(cb1, 5)}·S(k−1); β₁ [{N(r.AsaokaB1Lo, 5)}; {N(r.AsaokaB1Hi, 5)}]; S∞ = {N(r.AsaokaClassicSInf, 1)} mm; {I(r.AsaokaRows.Count)} {L("cặp", "pairs")}"
                      + (r.AsaokaResampled > 0 ? L($" ({r.AsaokaResampled} nút nội suy)", $" ({r.AsaokaResampled} interpolated)") : "") + $"; R² {N(r.AsaokaR2, 4)}; DW {N(r.AsaokaDurbinWatson, 2)}"
                    : L("không dựng được (không đủ cặp cách đều Δt)", "not available (not enough pairs at equal Δt)")),
                (L("Tỷ lệ S_n/S∞ theo mô hình", "Model ratio S_n/S∞"), Pc(asa.DegreeNow)),
                (L("Thời điểm đạt 90 % S∞", "Time to 90 % of S∞"), Dd(asa.T90, true, asa.DegreeNow)),
                ("Cv (" + L("m²/năm, tham khảo", "m²/year, reference") + ")", N(asa.CvM2PerYear, 3))));
        }
        if (asa is { Ok: true } && r.AsaokaB0 is { } b0 && r.AsaokaB1 is { } b1)
        {
            asaBlocks.Add(new TableBlock(L("Bảng cặp Asaoka", "Asaoka pairs"), ["k", L("Ngày S(k−1)", "Date S(k−1)"), L("Ngày S(k)", "Date S(k)"), "S(k−1) (mm)", "S(k) (mm)", L("S(k) tính (mm)", "S(k) fitted (mm)"), L("Phần dư (mm)", "Residual (mm)"), L("Ghi chú", "Note")],
                [.. r.AsaokaRows.Select(q => new object?[] { (double)q.K, D(q.DPrev), D(q.D), q.SPrev, q.S, q.Fit, q.Residual, q.Resampled ? L("nội suy", "interpolated") : "" })], [0, 3, 4, 5, 6]));
            var xs = r.AsaokaRows.SelectMany(q => new[] { q.SPrev, q.S }).ToList();
            if (xs.Count > 0)
            {
                double lo = xs.Min(), hi = xs.Max(); var sinf = r.AsaokaClassicSInf;
                if (sinf is { } si && si > hi && si < hi + 3 * (hi - lo + 1)) hi = si;
                asaBlocks.Add(new ChartBlock(L("Đồ thị 3 – Phương pháp Asaoka: S(k) theo S(k−1)", "Chart 3 – Asaoka method: S(k) versus S(k−1)"), "mm", L("Cặp đo", "Pairs"),
                    [.. r.AsaokaRows.Select(q => ChartPoint.Num(q.SPrev, q.S))],
                    L($"Đường hồi quy S(k) = {N(b0, 3)} + {N(b1, 5)}·S(k−1) cắt đường 45° tại S∞ = {N(sinf, 1)} mm.", $"Regression line S(k) = {N(b0, 3)} + {N(b1, 5)}·S(k−1) meets the 45° line at S∞ = {N(sinf, 1)} mm."))
                {
                    XName = "S(k−1) (mm)", YName = "S(k)", Markers = true,
                    Extra = [new ChartExtraSeries(L("Hồi quy", "Regression"), [ChartPoint.Num(lo, b0 + b1 * lo), ChartPoint.Num(hi, b0 + b1 * hi)]),
                             new ChartExtraSeries(L("Đường 45°", "45° line"), [ChartPoint.Num(lo, lo), ChartPoint.Num(hi, hi)], true)],
                });
            }
            asaBlocks.Add(new ParagraphBlock(L("Asaoka: tỷ lệ S_n/S∞ là tỷ lệ theo mô hình – chỉ coi là độ cố kết khi chứng minh cùng một cấp tải.", "Asaoka: S_n/S∞ is a model ratio – treat it as degree of consolidation only when the same load stage is proven."), "note"));
        }
        else asaBlocks.Add(new ParagraphBlock($"{asa?.Method}: {asa?.Detail}", "note"));
        var asaSec = Sec("ASAOKA", L("5. Phương pháp Asaoka", "5. Asaoka method"), [.. asaBlocks]);

        // ---- 6. Terzaghi
        var terSec = Sec("TERZAGHI", L("6. Khớp lời giải cố kết Terzaghi", "6. Terzaghi consolidation fit"),
            ter is { Ok: true } && r.TerzCv is { } cv && r.TerzAmplitude is { } amp
                ? Kv((L("Hàm số nội suy", "Fitted function"), $"S(t) = {N(r.S0, 1)} + {N(amp, 2)}·U(T_v), T_v = {N(cv, 4)}·t/(365,25·{N(r.DrainageM ?? 0, 2)}²)"),
                    ("C_v (95 %)", $"{N(cv, 4)} m²/{L("năm", "year")}   [{N(r.TerzCvLo, 4)}; {N(r.TerzCvHi, 4)}]"), ("A = ΔS∞", $"{N(amp, 1)} mm"),
                    ("S∞ (95 %)", $"{N(ter.Ultimate, 1)} mm   [{N(r.TerzSInfLo, 1)}; {N(r.TerzSInfHi, 1)}] ({L("hợp lý hồ sơ", "profile likelihood")})"),
                    (L("R² / RMSE", "R² / RMSE"), $"{N(ter.R2, 4)} / {N(ter.RmseMm, 2)} mm"), (L("Độ cố kết hiện tại U", "Current degree of consolidation U"), Pc(ter.DegreeNow)),
                    (L("Thời điểm đạt U = 90 % (T_v = 0,848)", "Time to U = 90 % (T_v = 0.848)"), Dd(ter.T90, true, ter.DegreeNow)))
                : new ParagraphBlock($"{ter?.Method}: {ter?.Detail}", "note"));

        // ---- 7. tổng hợp, dự báo, đồ thị
        var methods = new TableBlock(L("Bảng 7.1 – So sánh các phương pháp", "Table 7.1 – Method comparison"),
            [L("Phương pháp", "Method"), L("S∞ (mm)", "S∞ (mm)"), L("Sai số chuẩn σ S∞ (mm)", "Standard error σ S∞ (mm)"), L("U hiện tại (%)", "Current U (%)"), L("Cv (m²/năm)", "Cv (m²/year)"), L("Đạt 90 %", "90 % reached"), "R²", "RMSE (mm)"],
            [.. r.Methods.Select(m => new object?[] { m.Method + (m.Ok ? "" : L(" (không áp dụng)", " (not applicable)")), m.Ultimate, m.Ok ? m.UltimateSigma : null, m.DegreeNow is { } u ? u * 100 : null, m.CvM2PerYear,
                m.Ok ? Dd(m.T90, m.Ok, m.DegreeNow) : "—", m.R2, m.RmseMm })], [1, 2, 3, 4, 6, 7],
            // E1 (R04, 16/12/2026) không in giá trị tổng hợp – ĐÃ ĐƯỢC THAY ngày 22/12/2026 theo quyết định chủ dự án (TL-23): in giá trị tổng hợp
            // có trọng số 1/σ² (không phải trung bình cộng) kèm σ, khoảng 95 %, trọng số, kiểm định χ² ngay dưới bảng này; mỗi phương pháp vẫn in riêng.
            L($"Chênh lệch giữa các phương pháp {N(r.SpreadPct, 1)} %. Điều kiện áp dụng: Hyperbol – chuỗi lún dưới tải không đổi, đã qua giai đoạn đầu; "
              + "Asaoka – giai đoạn giữ tải, lún đã vào giai đoạn tắt dần dạng mũ (U là tỷ lệ S_n/S∞ theo mô hình); Terzaghi – cố kết thấm một chiều, cần chiều dài đường thoát nước.",
              $"Spread between methods {N(r.SpreadPct, 1)} %. Conditions of use: Hyperbolic – settlement under constant load, past the initial stage; "
              + "Asaoka – load-holding stage, settlement already in the exponential decay stage (U is the model ratio S_n/S∞); Terzaghi – one-dimensional consolidation, drainage path length required."));
        var ttu = new TableBlock(L("Bảng 7.2 – Thời điểm đạt các mức cố kết", "Table 7.2 – Time to reach degrees of consolidation"),
            ["U", "Hyperbol", "Asaoka (S/S∞)", "Terzaghi"],
            [.. r.TimeToU.Select(x => new object?[] { $"{N(x.U * 100, 0)} %", Dd(x.Hyp, hyp?.Ok == true, null), Dd(x.Asa, asa?.Ok == true, null), Dd(x.Terz, hasTerz, null) })], [],
            L("\"Đã đạt\"/\"> 100 năm\": mức đã vượt tại lần đo cuối hoặc quá xa; \"—\": phương pháp không áp dụng.", "\"Reached\"/\"> 100 years\": already exceeded at the last reading or too far; \"—\": method not applicable."));
        var mcols = new List<string> { L("Mốc", "Milestone"), L("Ngày", "Date"), "t (" + L("ngày", "days") + ")", L("S Hyperbol (mm)", "S hyperbolic (mm)"), L("U Hyperbol (%)", "U hyperbolic (%)"),
            L("S Asaoka (mm)", "S Asaoka (mm)"), "S/S∞ Asaoka (%)" };
        if (hasTerz) { mcols.Add(L("S Terzaghi (mm)", "S Terzaghi (mm)")); mcols.Add(L("U Terzaghi (%)", "U Terzaghi (%)")); }
        var mrows = r.Milestones.Select(x =>
        {
            var row = new List<object?> { x.Label, D(x.Date), x.T, x.SHyp, x.UHyp is { } u ? u * 100 : null, x.SAsa, x.RAsa is { } ra ? ra * 100 : null };
            if (hasTerz) { row.Add(x.STerz); row.Add(x.UTerz is { } ut ? ut * 100 : null); }
            return row.ToArray();
        }).ToList();
        var forecast = new TableBlock(L("Bảng 7.3 – Dự báo độ lún và độ cố kết theo mốc thời gian", "Table 7.3 – Forecast settlement and consolidation at milestones"), mcols, mrows,
            [.. Enumerable.Range(2, mcols.Count - 2)]);
        var measured = rows.OrderBy(x => x.Date).Select(x => new ChartPoint(T(x.Date), x.S)).ToList();
        var chart1 = new ChartBlock(L("Đồ thị 1 – Độ lún theo thời gian: số đo và đường dự báo", "Chart 1 – Settlement versus time: readings and forecast curves"), "mm", L("Độ lún đo", "Measured settlement"), measured,
            L("Chấm: số đo; nét đứt: hàm số nội suy và dự báo của từng phương pháp.", "Dots: readings; dashed: fitted function and forecast of each method."))
            { YName = L("Độ lún S", "Settlement S"), Markers = true, Extra = [.. r.Methods.Where(m => m.Ok && m.Curve.Count > 0).Select(m => new ChartExtraSeries(m.Method, [.. m.Curve.Select(p => new ChartPoint(T(p.Date), p.S))], true))] };
        var uSeries = new List<ChartExtraSeries>();
        foreach (var m in r.Methods.Where(m => m.Ok && m.Curve.Count > 0 && m.Ultimate is not null))
        {
            var su = m.Ultimate!.Value; var asaM = m.Code == "ASAOKA";
            uSeries.Add(new ChartExtraSeries(asaM ? m.Method + " (S/S∞)" : m.Method,
                [.. m.Curve.Select(p => new ChartPoint(T(p.Date), asaM ? (su != 0 ? p.S / su * 100 : null) : (su - r.S0 != 0 ? (p.S - r.S0) / (su - r.S0) * 100 : null)))], asaM));
        }
        Block? chart4 = uSeries.Count == 0 ? null : new ChartBlock(L("Đồ thị 4 – Độ cố kết U theo thời gian", "Chart 4 – Degree of consolidation U versus time"), "%", uSeries[0].Label, uSeries[0].Points,
            L("U = (S − S₀)/(S∞ − S₀) theo hàm số của từng phương pháp; Asaoka: tỷ lệ S/S∞ theo mô hình.", "U = (S − S₀)/(S∞ − S₀) from each method's function; Asaoka: model ratio S/S∞."))
            { YName = "U", Extra = [.. uSeries.Skip(1)] };
        var summary = Sec("KET_QUA", L("7. Tổng hợp kết quả và dự báo", "7. Summary and forecast"),
            [methods, .. SettleCombinedBlocks(r.Combined), ttu, forecast, chart1, .. chart4 is null ? Array.Empty<Block>() : [chart4]]);
        var notes = Sec("DANH_GIA", L("8. Nhận xét", "8. Remarks"), [.. r.Notes.Select(Para), Expert()]);
        return Doc("TOOLS_DU_BAO_LUN", L("Dự báo lún cố kết từ số liệu quan trắc", "Consolidation settlement forecast from monitoring data"), name, now,
            [info, basis, input, hypSec, asaSec, terSec, summary, notes], promo);
    }

    /// <summary>
    /// TL-23 (22/12/2026, thay E1): giá trị tổng hợp S∞ có trọng số nghịch đảo phương sai – S∞ ± σ, khoảng 95 %, phương pháp tham gia và trọng số,
    /// kiểm định χ² độ phù hợp; không phù hợp ⇒ cảnh báo nổi bật không dựa vào giá trị tổng hợp.
    /// </summary>
    private static List<Block> SettleCombinedBlocks(SettleCombined? c)
    {
        var head = new ParagraphBlock(L("Giá trị tổng hợp: trung bình có trọng số nghịch đảo phương sai w = 1/σ² (σ – sai số chuẩn S∞ của từng phương pháp), chỉ gồm các phương pháp áp dụng được; "
            + "σ(S∞) = 1/√Σw. Kiểm định χ² = Σw·(S∞ᵢ − S∞)² với k − 1 bậc tự do xét các phương pháp có phù hợp nhau trong phạm vi sai số của chính chúng hay không.",
            "Combined value: inverse-variance weighted mean w = 1/σ² (σ – standard error of each method's S∞), applicable methods only; "
            + "σ(S∞) = 1/√Σw. The χ² test = Σw·(S∞ᵢ − S∞)² with k − 1 degrees of freedom checks whether the methods agree within their own errors."));
        if (c is null)
            return [head, new ParagraphBlock(L("Không tính được giá trị tổng hợp có trọng số (không phương pháp nào áp dụng được hoặc thiếu sai số chuẩn của S∞).",
                "The weighted combined value cannot be computed (no applicable method or a missing standard error of S∞)."), "note")];
        var test = c.Chi2 is { } x2 && c.Chi2Crit is { } cr
            ? (c.Consistent
                ? L($"χ² = {N(x2, 2)} ≤ χ²₀,₉₅ = {N(cr, 2)} ({I(c.Dof)} bậc tự do) – Phù hợp", $"χ² = {N(x2, 2)} ≤ χ²₀.₉₅ = {N(cr, 2)} ({I(c.Dof)} degrees of freedom) – Consistent")
                : L($"χ² = {N(x2, 2)} > χ²₀,₉₅ = {N(cr, 2)} ({I(c.Dof)} bậc tự do) – KHÔNG phù hợp", $"χ² = {N(x2, 2)} > χ²₀.₉₅ = {N(cr, 2)} ({I(c.Dof)} degrees of freedom) – NOT consistent"))
            : L("Chỉ một phương pháp áp dụng được – không kiểm định", "Only one applicable method – no test");
        var o = new List<Block>
        {
            head,
            Kv((L("S∞ tổng hợp có trọng số (1/σ²)", "Weighted combined S∞ (1/σ²)"), $"{N(c.Ultimate, 1)} ± {N(c.Sigma, 1)} mm"),
                (L("Khoảng tin cậy 95 %", "95 % confidence interval"), $"[{N(c.Lo, 1)}; {N(c.Hi, 1)}] mm"),
                (L("Trọng số từng phương pháp (w/Σw)", "Weight of each method (w/Σw)"),
                    string.Join("; ", c.Methods.Select(m => $"{m.Method} {N(m.Weight * 100, 1)} % (S∞ = {N(m.Ultimate, 1)} ± {N(m.Sigma, 1)} mm)"))),
                (L("Kiểm định χ² độ phù hợp giữa các phương pháp", "χ² consistency test between methods"), test)),
        };
        if (!c.Consistent)
            o.Add(new ParagraphBlock(L("CẢNH BÁO: các phương pháp cho độ lún cuối cùng mâu thuẫn nhau vượt quá sai số thống kê của chính chúng – không nên dựa vào giá trị tổng hợp; "
                + "đọc riêng từng phương pháp theo điều kiện áp dụng (khác biệt thường do giả thiết mô hình, lún từ biến hoặc số liệu còn ở giai đoạn đầu).",
                "WARNING: the methods give final settlements that disagree by more than their own statistical errors – do not rely on the combined value; "
                + "read each method under its conditions of use (the difference usually comes from model assumptions, creep or early-stage data)."), "expert"));
        return o;
    }

    // ============================================================ API 653 – lún bồn chứa (bố cục kết quả như Leica Cyclone 3DR "Differential Settlements")
    /// <summary>Chuỗi theo góc khép kín 0–360°: thêm điểm đầu ở góc +360 để đường giới hạn phủ hết trục.</summary>
    private static List<ChartPoint> Wrap(IEnumerable<(double A, double V)> pts)
    {
        var l = pts.OrderBy(p => p.A).ToList();
        var o = l.Select(p => ChartPoint.Num(p.A, p.V)).ToList();
        if (l.Count > 0 && l[^1].A < 360) o.Add(ChartPoint.Num(l[0].A + 360, l[0].V));
        return o;
    }

    // ============================================================ API 653 – thang màu
    /// <summary>Màu ô theo tỉ lệ |giá trị|/giới hạn: ≤ 50 % xanh, ≤ 75 % xanh nhạt, ≤ 100 % vàng, &gt; 100 % đỏ (như thang màu Cyclone 3DR).</summary>
    private static string? Grade(double v, double lim) => !(lim > 0) ? null : (Math.Abs(v) / lim) switch { <= 0.5 => "CDEFD1", <= 0.75 => "E6F5C9", <= 1.0 => "FFF0B3", _ => "F8C9C4" };
    /// <summary>Thang phân kỳ cho bản đồ độ lệch: âm (lõm vào trong) xanh lam, dương (lồi ra ngoài) cam – đậm dần tới dung sai; vượt dung sai đỏ.</summary>
    private static string Diverge(double v, double tol)
    {
        if (!(tol > 0)) return "FFFFFF";
        var x = Math.Abs(v) / tol;
        if (x > 1) return "F2A39A";
        string[] neg = ["F3F7FD", "DCE8F8", "BFD5F2", "9DBFEA"], pos = ["FDF6EE", "FBE5CC", "F8D1A6", "F4BA7C"];
        var i = Math.Min(3, (int)(x * 4));
        return v < 0 ? neg[i] : pos[i];
    }

    // ============================================================ API 653 – thẻ 1: lún đáy bồn bằng đường cosin tối ưu
    private static List<ReportSection> TankSettleSections(TkResult r)
    {
        const double ft = Domain.Tools.Tank653.Ft;
        string Ff(double m) => $"{N(m, 2)} m ({N(m / ft, 1)} ft)";
        var o = new List<ReportSection>();
        var info = Kv((L("Bài toán", "Problem"), L("Dự đoán lún đáy bồn bằng đường cosin tối ưu từ số liệu đo lún quanh chân thành bồn (API 653 Phụ lục B)",
                "Tank bottom settlement by the optimum cosine curve from settlement measured around the shell (API 653 Annex B)")),
            (L("Đường kính D", "Diameter D"), Ff(r.DiameterM)), (L("Chiều cao thành H", "Shell height H"), Ff(r.HeightM)),
            (L("Giới hạn chảy Y", "Yield strength Y"), $"{N(r.YieldMPa, 1)} MPa ({N(r.YieldMPa * 145.0377, 0)} psi)"),
            (L("Mô-đun đàn hồi E", "Elastic modulus E"), $"{N(r.EMPa, 0)} MPa ({N(r.EMPa * 145.0377 / 1e6, 1)}·10⁶ psi)"),
            (L("Số liệu", "Data"), r.BySettlement ? L("Độ lún = cao độ đo − cao độ ban đầu", "Settlement = measured − initial elevation") : L("Cao độ đo (như Leica Cyclone 3DR)", "Measured elevations (as in Leica Cyclone 3DR)")),
            (L("Kết luận", "Conclusion"), Domain.Tools.Tank653.VerdictText(r.Verdict)));
        var plan = Kv((L("Điểm thành tối thiểu", "Minimum shell points"), $"N ≥ max(8, D/10 ft) = {I(r.Plan.ShellMin)} {L("điểm", "points")}, {L("khoảng cách", "spacing")} {N(r.Plan.ShellSpacingM, 2)} m ≤ 32 ft ({N(r.Plan.MaxSpacingM, 2)} m)"),
            (L("Điểm thành đã đo", "Shell points measured"), I(r.Points.Count)));
        o.Add(Sec("THONG_TIN_LUN", L("Thông tin bồn chứa và số điểm đo (API 653 mục 12.5.2, Hình B.1)", "Tank data and survey points (API 653 §12.5.2, Figure B.1)"), info, plan));
        var c = r.Cosine;
        var mm = r.BySettlement;
        string V(double m) => mm ? N(m * 1000, 1) : N(m, 4);
        var cos = Kv((L("Đường cosin tối ưu", "Optimum cosine curve"), $"U(θ) = A₀ + B·cosθ + C·sinθ; A₀ = {V(c.A0M)} {(mm ? "mm" : "m")}, B = {N(c.BM * 1000, 2)} mm, C = {N(c.CM * 1000, 2)} mm"),
            (L("Nghiêng phẳng", "Planar tilt"), $"{L("biên độ", "amplitude")} {N(c.AmpM * 1000, 1)} mm · {L("độ nghiêng", "tilt")} 2A/D = {(c.Tilt > 0 ? $"1/{N(1 / c.Tilt, 0)}" : "0")} · {L("điểm thấp nhất ở góc", "lowest point at")} {N(c.LowDirDeg, 1)}°"),
            (L("Hệ số xác định R²", "Coefficient of determination R²"), c.Removed.Count > 0 ? $"{N(c.R2All, 3)} → {N(c.R2, 3)}" : N(c.R2, 3)),
            (L("Điểm dùng khớp / bỏ", "Points used / removed"), $"{I(c.Used)} / {(c.Removed.Count == 0 ? "0" : string.Join(", ", c.Removed))}"),
            (L("Hợp lệ (R² ≥ 0,9)", "Valid (R² ≥ 0.9)"), c.Valid ? (c.R2 < 0.9 ? L("Có – bồn không nghiêng đáng kể, R² không áp dụng làm ngưỡng", "Yes – no significant tilt, R² not applied as a gate") : L("Có", "Yes"))
                : L("Không – cần đánh giá chặt chẽ hơn", "No – rigorous evaluation needed")));
        var table = new TableBlock(null,
            [L("Số TT", "No."), L("Điểm", "Point"), L("Góc (°)", "Angle (°)"), mm ? L("Độ lún (mm)", "Settlement (mm)") : L("Cao độ (m)", "Elevation (m)"),
             mm ? L("Mặt nghiêng (mm)", "Tilt plane (mm)") : L("Cao độ mặt nghiêng (m)", "Tilt plane elevation (m)"), "Ui (mm)", "Si (mm)", "L (m)", "Smax (mm)", L("Kết quả", "Result")],
            [.. r.Points.Select(x => new object?[] { Stt(x.Index), x.Removed ? x.Point + " *" : x.Point, N(x.AngleDeg, 1), V(x.ValueM), V(x.TiltM), N(x.UiMm, 1), N(x.SiMm, 1), N(x.ArcM, 2), N(x.SmaxMm, 1),
                x.Ok ? L("Đạt", "OK") : L("Vượt", "Exceeds") })], [2, 3, 4, 5, 6, 7, 8],
            L("Ui = giá trị đo − giá trị trên mặt nghiêng (đường cosin); Si = Ui − [Ui−1·(θi+1 − θi) + Ui+1·(θi − θi−1)]/(θi+1 − θi−1) (nội suy theo cung giữa hai điểm kề; chia đều = Ui − ½(Ui−1 + Ui+1)); Smax = L²·Y·11/(2·E·H), L – cung ngắn hơn trong hai cung kề. (*) điểm bỏ khỏi khớp cosin (Leica tô vàng).",
              "Ui = measured − tilt plane (cosine curve); Si = Ui − [Ui−1·(θi+1 − θi) + Ui+1·(θi − θi−1)]/(θi+1 − θi−1) (arc-length interpolation between the adjacent points; equal spacing = Ui − ½(Ui−1 + Ui+1)); Smax = L²·Y·11/(2·E·H), L – the shorter adjacent arc. (*) point removed from the cosine fit (yellow in Leica)."));
        double Sc(double m) => mm ? m * 1000 : m;
        var curve = Enumerable.Range(0, 73).Select(k => k * 5.0).Select(a => ChartPoint.Num(a, Sc(c.A0M + c.BM * Math.Cos(a * Math.PI / 180) + c.CM * Math.Sin(a * Math.PI / 180)))).ToList();
        var ch1 = new ChartBlock(L("Cao độ đo và mặt nghiêng (đường cosin tối ưu)", "Measured values and tilt plane (optimum cosine curve)"), mm ? "mm" : "m", mm ? L("Độ lún đo", "Measured settlement") : L("Cao độ đo", "Measured elevation"),
            [.. r.Points.Select(x => ChartPoint.Num(x.AngleDeg, Sc(x.ValueM)))], L("Chấm: giá trị đo · đường liền: mặt nghiêng (lún đều + nghiêng phẳng). Khoảng cách dọc giữa chấm và đường là Ui.",
                "Dots: measured · line: tilt plane (uniform + planar tilt). The vertical distance between dot and line is Ui."))
            { XName = L("Góc vị trí điểm (°)", "Point angle (°)"), Markers = true, YName = mm ? L("Độ lún", "Settlement") : L("Cao độ", "Elevation"), Extra = [new ChartExtraSeries(L("Mặt nghiêng (cosin)", "Tilt plane (cosine)"), curve)] };
        var ch2 = new ChartBlock(L("Lún lệch ngoài mặt phẳng Si và giới hạn ±Smax", "Out-of-plane settlement Si and ±Smax limits"), "mm", "Si",
            [.. r.Points.Select(x => ChartPoint.Num(x.AngleDeg, x.SiMm))], null)
            { XName = L("Góc vị trí điểm (°)", "Point angle (°)"), Markers = true, YName = "Si",
              Extra = [new ChartExtraSeries("+Smax", Wrap(r.Points.Select(x => (x.AngleDeg, x.SmaxMm))), true), new ChartExtraSeries("−Smax", Wrap(r.Points.Select(x => (x.AngleDeg, -x.SmaxMm))), true)] };
        o.Add(Sec("COSIN", L("Lún đáy bồn – đường cosin tối ưu và lún lệch từng điểm (API 653 B.2.2, B.3.2)", "Bottom settlement – optimum cosine curve and differential settlement per point (API 653 B.2.2, B.3.2)"), cos, table));
        o.Add(Sec("BIEU_DO", L("Biểu đồ lún quanh bồn", "Settlement charts"), ch1, ch2));
        return o;
    }

    // ============================================================ API 653 – thẻ 2: độ nghiêng và lồi lõm thân bồn/tháp từ tọa độ các vòng
    private static List<ReportSection> TankTiltSections(TkTiltResult t)
    {
        var o = new List<ReportSection>();
        string Pm(double v, double? s, int dp = 1) => s is { } x ? $"{N(v, dp)} ± {N(x, dp)}" : N(v, dp);
        string Rt(double v) => v > 1e-12 ? $"1/{N(1 / v, 0)}" : "0";
        string Res(bool ok) => ok ? L("Đạt", "OK") : L("Vượt", "Exceeds");
        string Sig(bool? b) => b switch { true => L("có ý nghĩa (95 %)", "significant (95 %)"), false => L("không có ý nghĩa thống kê", "not significant"), _ => "—" };
        var critTxt = t.Criterion switch
        {
            "API650" => L($"API 650 7.5.2 – bồn mới/xây lại: H/200 = {N(t.LimitMm, 1)} mm", $"API 650 7.5.2 – new/reconstructed: H/200 = {N(t.LimitMm, 1)} mm"),
            "CUSTOM" => L($"Tự nhập: H/N = {N(t.LimitMm, 1)} mm", $"Custom: H/N = {N(t.LimitMm, 1)} mm"),
            _ => L($"API 653 10.5.2 – bồn đang vận hành: H/100 ≤ 5 in → {N(t.LimitMm, 1)} mm", $"API 653 10.5.2 – in-service: H/100 ≤ 5 in → {N(t.LimitMm, 1)} mm"),
        };
        // ---- 1. thông tin + tổng hợp
        var rows = new List<object?[]>(); var fill = new List<string?[]>();
        void Add(string item, string val, string lim, bool? ok) { rows.Add([item, val, lim, ok is null ? "—" : Res(ok.Value)]); fill.Add([null, null, null, ok is null ? null : ok.Value ? "CDEFD1" : "F8C9C4"]); }
        if (t.Axis is { } ax)
        {
            Add(L("Độ nghiêng trục", "Axis tilt"), $"{Rt(ax.Ratio)} ({Pm(ax.Ratio * 1000, ax.SigmaRatio * 1000, 3)} mm/m)", "—", null);
            Add(L("Hướng ngả (phương vị)", "Tilt direction (azimuth)"), $"{Pm(ax.DirDeg, ax.SigmaDirDeg, 1)}°", "—", null);
            Add(L("Đỉnh lệch so với chân", "Top offset"), $"{Pm(ax.TopOffsetMm, ax.SigmaTopMm)} mm", $"{N(t.LimitMm, 1)} mm", ax.Ok);
            if (t.MaxLineResMm is { } lr) Add(L("Độ cong trục (tâm lệch khỏi trục thẳng)", "Axis straightness (centre off the straight axis)"), $"{N(lr, 1)} mm", "—", null);
        }
        Add(L("Lồi lớn nhất so với vòng tròn khớp", "Largest bulge from the fitted circle"), $"+{N(t.MaxOutMm, 1)} mm", $"±{N(t.TolMm, 0)} / ±{N(3 * t.TolMm, 0)} mm", null);
        Add(L("Lõm lớn nhất so với vòng tròn khớp", "Largest dent from the fitted circle"), $"{N(t.MaxInMm, 1)} mm", $"±{N(t.TolMm, 0)} / ±{N(3 * t.TolMm, 0)} mm", null);
        Add(L("Số vòng vượt dung sai bán kính", "Rings beyond the radius tolerance"), I(t.RingOver), "0", t.RingOver == 0);
        if (t.MaxOvalMm is { } ov) Add(L("Độ ô-van lớn nhất D_max − D_min", "Largest ovality D_max − D_min"), $"{N(ov, 1)} mm", "—", null);
        rows.Add([L("Điểm cần kiểm tra lại", "Points to re-check"), I(t.Flagged), "0", t.Flagged == 0 ? L("Không có", "None") : L("Cần kiểm tra", "Re-check")]);
        fill.Add([null, null, null, t.Flagged == 0 ? "CDEFD1" : "FFF0B3"]);
        o.Add(Sec("NGHIENG_TONG_HOP", L("Độ nghiêng và lồi lõm thân bồn / tháp từ tọa độ các vòng – tổng hợp", "Tank / tower tilt and shell bulges from ring coordinates – summary"),
            Kv((L("Bài toán", "Problem"), L("Ước lượng vòng tròn tối ưu cho từng vòng đo tọa độ; xác định tâm, bán kính, độ nghiêng trục và độ lồi lõm vỏ", "Best-fit circle for each ring of coordinates; centres, radii, axis tilt and shell bulges/dents")),
               (L("Phương pháp chính", "Main method"), Domain.Tools.TankTilt.MethodName(t.Method)),
               (L("Tiêu chí độ nghiêng", "Tilt criterion"), critTxt),
               (L("Chiều cao thân H / cao độ chân", "Height H / base level"), $"{N(t.HeightM, 3)} m / Z = {N(t.BaseZ, 3)} m"),
               (L("Đường kính", "Diameter"), t.RnomM is { } rn ? $"{L("danh định", "nominal")} {N(2 * rn, 3)} m · {L("khớp trung bình", "mean fitted")} {N(t.DMeanM, 3)} m" : $"{L("khớp trung bình", "mean fitted")} {N(t.DMeanM, 3)} m"),
               (L("Dung sai bán kính", "Radius tolerance"), $"±{N(t.TolMm, 0)} mm {L("ở ≤ 0,5 m trên chân", "at ≤ 0.5 m above the base")}, ±{N(3 * t.TolMm, 0)} mm {L("ở cao hơn", "higher")} (API 650 7.5.3, API 653 10.5.3)"),
               (L("Số vòng / số điểm", "Rings / points"), $"{I(t.Rings.Count)} / {I(t.Points)} ({L("khuyến nghị ≥", "recommended ≥")} {I(t.MinPoints)} {L("điểm mỗi vòng", "points per ring")})"),
               (L("Hệ tọa độ", "Coordinates"), t.XNorth ? L("X hướng Bắc, Y hướng Đông; phương vị 0° Bắc theo chiều kim đồng hồ", "X north, Y east; azimuth 0° north, clockwise")
                   : L("X hướng Đông, Y hướng Bắc; phương vị 0° Bắc theo chiều kim đồng hồ", "X east, Y north; azimuth 0° north, clockwise")),
               (L("Kết luận", "Conclusion"), Domain.Tools.Tank653.VerdictText(t.Verdict))),
            new TableBlock(L("Kết quả chính", "Key results"), [L("Hạng mục", "Item"), L("Giá trị", "Value"), L("Giới hạn", "Limit"), L("Kết quả", "Result")], rows, []) { Fill = fill }));

        // ---- 2. trục
        var ab = new List<Block>();
        if (t.AxisMethods.Count > 0)
            ab.Add(new TableBlock(L("Độ nghiêng trục theo các phương pháp", "Axis tilt by method"),
                [L("Phương pháp", "Method"), L("Số liệu", "Data"), L("Độ nghiêng", "Tilt"), "mm/m", L("Phương vị (°)", "Azimuth (°)"), L("Đỉnh lệch (mm)", "Top offset (mm)"), "χ² (95 %)", L("Kết quả", "Result")],
                [.. t.AxisMethods.Select(a => new object?[] { Domain.Tools.TankTilt.MethodName(a.Method), a.Method == "JOINT" ? $"{I(a.N)} {L("điểm", "points")}" : $"{I(a.N)} {L("vòng", "rings")}", Rt(a.Ratio),
                    Pm(a.Ratio * 1000, a.SigmaRatio * 1000, 3), Pm(a.DirDeg, a.SigmaDirDeg, 1), Pm(a.TopOffsetMm, a.SigmaTopMm), Sig(a.Significant), Res(a.Ok) })], [2, 3, 4, 5],
                L("Kết quả chính: tâm các vòng – bình phương nhỏ nhất có trọng số 1/σ²(tâm). Bình sai đồng thời: trục thẳng chung X = X₀ + tₓ·h, Y = Y₀ + t_y·h với bán kính riêng từng vòng, dùng cao độ Z của từng điểm. Đỉnh lệch = độ nghiêng × H.",
                  "Main result: ring centres – weighted least squares 1/σ²(centre). Joint adjustment: common straight axis X = X₀ + tₓ·h, Y = Y₀ + t_y·h with a radius per ring, using each point's Z. Top offset = tilt × H.")));
        ab.Add(new TableBlock(L("Tâm và bán kính các vòng tròn nội suy", "Centres and radii of the fitted circles"),
            [L("Vòng", "Ring"), "Z (m)", "h (m)", "n", "Xc (m)", "Yc (m)", "R (m)", "D (m)", "σXc (mm)", "σYc (mm)", "σR (mm)", "ΔX (mm)", "ΔY (mm)", L("Lệch tâm (mm)", "Offset (mm)"), L("Phương vị (°)", "Azimuth (°)"), L("Lệch trục (mm)", "Off axis (mm)")],
            [.. t.Rings.Select(r => new object?[] { r.Name, N(r.ZM, 3), N(r.HM, 3), (long)r.N, N(r.XcM, 4), N(r.YcM, 4), N(r.RM, 4), N(r.DM, 4), N(r.SigmaXcMm, 1), N(r.SigmaYcMm, 1), N(r.SigmaRMm, 1),
                N(r.DxMm, 1), N(r.DyMm, 1), N(r.OffMm, 1), r.OffMm > 0.05 ? N(r.OffDirDeg, 0) : "—", N(r.LineResMm, 1) })], [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15],
            L("ΔX, ΔY, lệch tâm: tâm vòng so với tâm vòng thấp nhất. Lệch trục: khoảng cách từ tâm vòng tới trục thẳng khớp (độ cong trục).",
              "ΔX, ΔY, offset: ring centre relative to the lowest ring centre. Off axis: distance from the ring centre to the fitted straight axis (axis straightness).")));
        ab.Add(new ChartBlock(L("Tâm vòng lệch theo chiều cao", "Ring centre offset vs height"), "mm", "ΔX", [.. t.Rings.Select(r => ChartPoint.Num(r.DxMm, r.HM))],
            L("Trục ngang: tâm vòng lệch so với tâm vòng thấp nhất (mm); trục đứng: chiều cao trên chân (m). Nét đứt: ±giới hạn tăng tuyến tính tới đỉnh.",
              "Horizontal: ring centre offset from the lowest ring centre (mm); vertical: height above the base (m). Dashed: ±limit growing linearly to the top."))
        {
            XName = L("Lệch tâm (mm)", "Offset (mm)"), YName = L("Chiều cao (m)", "Height (m)"), Markers = true,
            Extra = [new ChartExtraSeries("ΔY", [.. t.Rings.Select(r => ChartPoint.Num(r.DyMm, r.HM))]),
                new ChartExtraSeries(L("+Giới hạn", "+Limit"), [ChartPoint.Num(0, 0), ChartPoint.Num(t.LimitMm, t.HeightM)], true),
                new ChartExtraSeries(L("−Giới hạn", "−Limit"), [ChartPoint.Num(0, 0), ChartPoint.Num(-t.LimitMm, t.HeightM)], true)],
        });
        o.Add(Sec("TRUC", L("Độ nghiêng trục thân bồn / tháp", "Tank / tower axis tilt"), [.. ab]));

        // ---- 3. từng vòng
        var rb = new List<Block>();
        foreach (var r in t.Rings)
        {
            var series = new List<PolarSeries> { new(L("Lệch so với vòng tròn khớp", "Deviation from fitted circle"), [.. r.Points.Select(p => new[] { p.AzDeg, p.DevMm })]) };
            if (r.Points.All(p => p.DevNomMm is not null)) series.Add(new(L("Lệch so với bán kính danh định", "Deviation from nominal radius"), [.. r.Points.Select(p => new[] { p.AzDeg, p.DevNomMm!.Value })]));
            rb.Add(new PolarBlock($"{L("Vòng", "Ring")} {r.Name} – Z = {N(r.ZM, 3)} m", "mm", series, r.TolMm,
                L("0° (Bắc) ở trên, phương vị tăng theo chiều kim đồng hồ; vòng đen = độ lệch 0, nét đứt đỏ = ±dung sai; độ lệch phóng đại. + lồi ra ngoài, − lõm vào trong.",
                  "0° (north) at the top, clockwise; black circle = zero deviation, red dashed = ±tolerance; deviations exaggerated. + outward, − inward.")));
            rb.Add(Kv((L("Tâm", "Centre"), $"Xc = {N(r.XcM, 4)} m{(r.SigmaXcMm is { } sx ? $" ± {N(sx, 1)} mm" : "")}, Yc = {N(r.YcM, 4)} m{(r.SigmaYcMm is { } sy ? $" ± {N(sy, 1)} mm" : "")}"),
                (L("Bán kính / đường kính", "Radius / diameter"), $"{N(r.RM, 4)} m{(r.SigmaRMm is { } sr ? $" ± {N(sr, 1)} mm" : "")} / {N(r.DM, 4)} m"),
                (L("Ô-van D_max − D_min / trục lớn", "Ovality D_max − D_min / major axis"), r.OvalMm is { } ov2 ? $"{N(ov2, 1)} mm / {N(r.OvalAxisDeg ?? 0, 0)}° – {Sig(r.OvalSignificant)}" : L("cần ≥ 5 điểm", "needs ≥ 5 points")),
                (L("Lồi / lõm lớn nhất · cục bộ", "Max bulge / dent · local"), $"+{N(r.MaxOutMm, 1)} / {N(r.MaxInMm, 1)} mm · {N(r.MaxLocalMm, 1)} mm ({L("dung sai", "tolerance")} ±{N(r.TolMm, 0)} mm) – {Res(r.Ok)}"),
                (L("μ / bậc tự do / khoảng trống góc lớn nhất", "μ / DoF / largest angular gap"), $"{N(r.MuMm, 2)} mm / {I(r.Dof)} / {N(r.MaxGapDeg, 0)}°")));
            rb.Add(new TableBlock(L("So sánh các phương pháp ước lượng vòng tròn", "Comparison of circle-fitting methods"),
                [L("Phương pháp", "Method"), "Xc (m)", "Yc (m)", "R (m)", L("Trung phương (mm)", "RMS (mm)"), L("Tâm lệch so với BPNN (mm)", "Centre vs LSQ (mm)"), L("R lệch so với BPNN (mm)", "R vs LSQ (mm)"), "σXc / σYc / σR (mm)"],
                [.. r.Methods.Select(m => new object?[] { Domain.Tools.TankTilt.MethodName(m.Method) + (m.Method == t.Method ? " ★" : ""), N(m.XcM, 4), N(m.YcM, 4), N(m.RM, 4), N(m.RmsMm, 2), N(m.DCenterMm, 2), N(m.DRMm, 2),
                    m.SigmaXcMm is null ? "—" : $"{N(m.SigmaXcMm, 1)} / {N(m.SigmaYcMm, 1)} / {N(m.SigmaRMm, 1)}" })], [1, 2, 3, 4, 5, 6],
                L("★ phương pháp chính. Kåsa – đại số đơn giản (chệch khi điểm chỉ phủ một cung); Pratt, Taubin – đại số chuẩn hóa; Hyper – đại số không chệch bậc hai (Al-Sharadqah & Chernov); BPNN – bình phương nhỏ nhất hình học (khoảng cách trực giao, Levenberg–Marquardt); bền vững – trọng số Tukey, điểm lồi/lõm mạnh không kéo lệch tâm.",
                  "★ main method. Kåsa – simple algebraic (biased on short arcs); Pratt, Taubin – normalized algebraic; Hyper – algebraic without second-order bias (Al-Sharadqah & Chernov); LSQ – geometric least squares (orthogonal distances, Levenberg–Marquardt); robust – Tukey weights, strong bulges/dents do not pull the centre.")));
            var ordered = r.Points.OrderBy(p => p.AzDeg).ToList();
            rb.Add(new TableBlock(null,
                [L("Điểm", "Point"), "X (m)", "Y (m)", "Z (m)", L("Phương vị (°)", "Azimuth (°)"), "ρ (m)", L("Lồi/lõm (mm)", "Bulge/dent (mm)"), L("So danh định (mm)", "vs nominal (mm)"), L("Cục bộ (mm)", "Local (mm)"),
                 L("Phần dư chuẩn hóa", "Std. residual"), L("Trọng số Tukey", "Tukey weight"), L("Kết quả", "Result")],
                [.. ordered.Select(p => new object?[] { p.Point, N(p.X, 4), N(p.Y, 4), N(p.Z, 3), N(p.AzDeg, 1), N(p.RadiusM, 4), N(p.DevMm, 1), N(p.DevNomMm, 1), N(p.LocalMm, 1),
                    N(p.StdRes, 2), N(p.Weight, 2), p.Flag ? L("kiểm tra lại", "re-check") : Res(p.Ok) })], [1, 2, 3, 4, 5, 6, 7, 8, 9, 10])
                { Fill = [.. ordered.Select(p => new string?[] { null, null, null, null, null, null, Grade(p.DevMm, p.TolMm), p.DevNomMm is { } dn ? Grade(dn, p.TolMm) : null, null, p.Flag ? "F8C9C4" : null, null, p.Flag ? "FFF0B3" : p.Ok ? null : "F8C9C4" })] });
        }
        o.Add(Sec("VONG_TRON", L("Vòng tròn tối ưu từng vòng – tâm, bán kính, lồi lõm", "Best-fit circle per ring – centre, radius, bulges/dents"), [.. rb]));

        // ---- 4. bản đồ lồi lõm trải phẳng: cột = cung phương vị
        var counts = t.Rings.Select(r => r.N).OrderBy(v => v).ToList();
        var nsec = Math.Clamp(counts[counts.Count / 2], 8, 36);
        var step = 360.0 / nsec;
        static double DA(double a, double b) => Math.Abs(((a - b) % 360 + 540) % 360 - 180);
        var maps = new List<Block>();
        var ringsDesc = t.Rings.OrderByDescending(r => r.ZM).ToList();
        foreach (var chunk in Enumerable.Range(0, nsec).GroupBy(i => i / 12))
        {
            var cols = chunk.ToList();
            var mr = new List<object?[]>(); var mf = new List<string?[]>();
            foreach (var r in ringsDesc)
            {
                var row = new object?[cols.Count + 1]; var fr = new string?[cols.Count + 1]; row[0] = $"{r.Name} · {N(r.ZM, 2)}";
                for (var j = 0; j < cols.Count; j++)
                {
                    var mid = cols[j] * step;
                    var pt = r.Points.Where(p => DA(p.AzDeg, mid) <= step / 2).MinBy(p => DA(p.AzDeg, mid));
                    if (pt is null) continue;
                    row[j + 1] = N(pt.DevMm, 1); fr[j + 1] = Diverge(pt.DevMm, pt.TolMm);
                }
                mr.Add(row); mf.Add(fr);
            }
            maps.Add(new TableBlock(null, [L("Vòng · Z (m)", "Ring · Z (m)"), .. cols.Select(i => $"{N(i * step, 0)}°")], mr, [.. Enumerable.Range(1, cols.Count)],
                L("Hàng trên cùng là vòng cao nhất; cột = phương vị quanh tâm vòng. Cam: lồi ra ngoài; xanh lam: lõm vào trong; đậm dần tới dung sai; đỏ: vượt dung sai bán kính.",
                  "Top row is the highest ring; columns = azimuth around the ring centre. Orange: outward bulge; blue: inward dent; darker towards the tolerance; red: beyond the radius tolerance.")) { Fill = mf });
        }
        o.Add(Sec("BAN_DO_LECH", L("Bản đồ lồi lõm vỏ trải phẳng (so với vòng tròn khớp, mm)", "Unrolled shell bulge/dent map (vs fitted circle, mm)"), [.. maps]));
        return o;
    }

    public static ReportDocument Tank653(TkOut r, string name, DateTimeOffset now, string? promo)
    {
        var sections = new List<ReportSection>();
        if (r.Settle is { } s) sections.AddRange(TankSettleSections(s));
        if (r.Tilt is { } t) sections.AddRange(TankTiltSections(t));
        string[] vs = [.. new[] { r.Settle?.Verdict, r.Tilt?.Verdict }.OfType<string>()];
        var verdict = vs.Contains("FAIL") ? "FAIL" : vs.Contains("REVIEW") ? "REVIEW" : "PASS";
        var concl = (r.Settle?.Conclusions ?? []).Concat(r.Tilt?.Conclusions ?? []).ToList();
        var warn = (r.Settle?.Warnings ?? []).Concat(r.Tilt?.Warnings ?? []).ToList();
        sections.Add(Sec("DANH_GIA", L("Đánh giá và kiến nghị", "Evaluation and recommendations"),
            [Kv((L("Kết luận chung", "Overall conclusion"), Domain.Tools.Tank653.VerdictText(verdict))), .. concl.Select(Para), .. warn.Select(w => (Block)new ParagraphBlock(w, "note")), Expert()]));
        var title = r.Settle is not null && r.Tilt is not null
            ? L("Bồn chứa theo API 653 – lún đáy bồn (đường cosin tối ưu), độ nghiêng và lồi lõm thân bồn", "Storage tank per API 653 – bottom settlement (optimum cosine), shell tilt and bulges")
            : r.Settle is not null
                ? L("Dự đoán lún đáy bồn bằng đường cosin tối ưu (API 653 Phụ lục B)", "Tank bottom settlement by the optimum cosine curve (API 653 Annex B)")
                : L("Độ nghiêng và lồi lõm thân bồn / tháp từ tọa độ các vòng", "Tank / tower tilt and shell bulges from ring coordinates");
        return Doc("TOOLS_API653", title, name, now, sections, promo, warn);
    }
}
