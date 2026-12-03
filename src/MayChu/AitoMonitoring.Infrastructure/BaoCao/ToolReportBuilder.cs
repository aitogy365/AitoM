using System.Globalization;
using AitoMonitoring.Domain.Reporting;
using AitoMonitoring.Domain.Tools;

namespace AitoMonitoring.Infrastructure.BaoCao;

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
                new TableBlock(null, [L("Số TT", "No."), L("Tên điểm", "Point"), $"{L("Độ cao", "Height")} H({hU})", L("Độ lệch (mm)", "Deviation (mm)"), L("Sai số (mm)", "Std. error (mm)"), L("Kết quả phân tích", "Result")],
                    [.. r.Stability.Select((s, i) => new object?[] { Stt(i + 1), s.Point, Hm(s.HM, f), F(s.DevMm, 2), F(s.SigmaMm, f.ErrDec), s.Status })], [2, 3, 4],
                    L("Độ lệch = độ cao sau bình sai − độ cao khởi tính (chu kỳ trước); âm = lún, dương = trồi.", "Deviation = adjusted − initial (previous epoch) height; negative = subsidence, positive = uplift.")),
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
            if (r.RoutesGenerated) rb.Add(new ParagraphBlock(L("Các tuyến kiểm tra do hệ thống tự tạo (vòng khép cơ bản và tuyến nối các điểm gốc).", "Check routes generated automatically (basic loops and routes between reference points)."), "note"));
            foreach (var x in r.Routes)
            {
                rb.Add(Para($"{x.Index}. {L("Tuyến", "Route")}: {string.Join(" → ", x.Points)}"));
                var rows = new List<(string, string)>
                {
                    (L("a. Số đoạn đo", "a. Number of segments"), $"N = {x.Segments}"),
                    (r.ByStation ? L("b. Tổng số trạm đo", "b. Total stations") : L("b. Tổng chiều dài", "b. Total length"), r.ByStation ? $"[N] = {F(x.SumWeight, 0)}" : $"[L] = {F(x.SumWeight, 3)} km"),
                    (L("c. Sai số khép độ cao", "c. Height closure"), x.WhMm is { } wh ? $"Wh = {F(wh, 2)} (mm)" : x.Note ?? "—"),
                    (L("d. Sai số khép giới hạn", "d. Closure tolerance"), $"Wh(gh) = ±{F(x.LimitMm, 2)} (mm)" + (x.WhMm is null ? "" : x.Ok ? L(" – Đạt", " – Passed") : L(" – VƯỢT HẠN", " – EXCEEDED"))),
                };
                rb.Add(Kv([.. rows]));
                if (x.Suspects.Count > 0)
                    rb.Add(new ParagraphBlock(L("KIỂM TRA CÁC ĐOẠN ĐO SAU: ", "CHECK THE FOLLOWING SEGMENTS: ") + string.Join("; ", x.Suspects), "expert"));
            }
            sections.Add(Sec("KHEP", L("Kết quả kiểm tra sai số khép", "Closure checks"), [.. rb]));
        }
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

    public static ReportDocument PlanNet(PnResult r, PlanNetFormat f, string name, string? grade, DateTimeOffset now, string? promo)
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
            (L("Sai số trung phương đo cạnh", "Distance standard error"), $"{Inv(r.DistAMm)}+{Inv(r.DistBPpm)}ppm(mm)"),
            (L("Loại cạnh đo", "Distance type"), r.Slope
                ? L($"Cạnh nghiêng – quy về cạnh ngang (theo góc thiên đỉnh: độ cong Trái Đất, chiết quang k = {Inv(r.RefractionK)}; theo chênh cao: √(S² − Δh²))",
                    $"Slope – reduced to horizontal (zenith angle: earth curvature, refraction k = {Inv(r.RefractionK)}; height difference: √(S² − Δh²))")
                : L("Cạnh ngang", "Horizontal")),
        };
        if (r.AzimuthCount > 0) info.Add((L("Sai số trung phương đo phương vị", "Azimuth standard error"), F(r.SigmaAzSec, 2) + "″"));
        info.Add((L("Phương pháp bình sai", "Adjustment method"), r.Free ? L("Tự do – định vị theo các điểm có tọa độ", "Free – positioned on the points with coordinates") : L("Phụ thuộc", "Dependent")));
        if (r.K0 > 0) info.Add((L("Hệ tọa độ", "Coordinate system"), r.Projection switch
        {
            "utm3" => L($"VN-2000 (UTM múi chiếu 3°) K = {Inv(r.K0)}", $"VN-2000 (UTM 3° zone) K = {Inv(r.K0)}"),
            "utm6" => L($"VN-2000 (UTM múi chiếu 6°) K = {Inv(r.K0)}", $"VN-2000 (UTM 6° zone) K = {Inv(r.K0)}"),
            _ => "HN-72 (Gauss) K = 1",
        }));
        if (r.Surface != "none") info.Add((L("Cải chính cạnh về", "Distances reduced to"), r.Surface == "ellipsoid"
            ? L($"mặt ellipsoid (độ cao trung bình {F(r.MeanHeightM, 1)} m)", $"the ellipsoid (mean height {F(r.MeanHeightM, 1)} m)")
            : L($"mặt có độ cao {F(r.SurfaceHeightM, 1)} m (độ cao trung bình {F(r.MeanHeightM, 1)} m)", $"the {F(r.SurfaceHeightM, 1)} m surface (mean height {F(r.MeanHeightM, 1)} m)")));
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
        if (r.Free)
        {
            var blocks = new List<Block>
            {
                new TableBlock(null, [L("Số TT", "No."), L("Tên điểm", "Point"), "Dx(m)", "Dy(m)", "Ds(m)", L("Kết quả phân tích", "Result"), L("Định vị", "Positioning")],
                    [.. r.Stability.Select((s, i) => new object?[] { Stt(i + 1), s.Point, M(s.Dx), M(s.Dy), M(s.Ds), s.Status, s.InDatum ? "x" : "" })], [2, 3, 4],
                    L("D = tọa độ sau bình sai − tọa độ khởi tính (chu kỳ trước); Ds = √(Dx² + Dy²). Cột \"Định vị\" đánh dấu x: mốc dùng để định vị lưới tự do.",
                      "D = adjusted − initial (previous epoch) coordinates; Ds = √(Dx² + Dy²). \"Positioning\" marked x: benchmarks used to position the free network.")),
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
        if (r.AngleRes.Count > 0)
            sections.Add(Sec("GOC", L("Bảng trị đo, số hiệu chỉnh và trị bình sai góc", "Angles: observed, corrections and adjusted values"), new TableBlock(null,
                [L("Số TT", "No."), L("Đỉnh trái", "Left"), L("Đỉnh giữa", "Middle"), L("Đỉnh phải", "Right"), L("Góc đo (° ′ ″)", "Observed (° ′ ″)"), "SHC(″)", L("Góc sau BS (° ′ ″)", "Adjusted (° ′ ″)")],
                [.. r.AngleRes.Select(x => new object?[] { Stt(x.Index), x.Left, x.Mid, x.Right, DmsSp(x.ObsDeg, sd), S(x.VSec), DmsSp(x.AdjDeg, sd) })], [4, 5, 6])));
        if (r.DistRes.Count > 0 && r.Slope)
            sections.Add(Sec("CANH", L("Bảng trị đo, số hiệu chỉnh và trị bình sai cạnh", "Distances: observed, corrections and adjusted values"), new TableBlock(null,
                [L("Số TT", "No."), L("Điểm đầu", "From"), L("Điểm cuối", "To"), L("Cạnh nghiêng (m)", "Slope (m)"), L("Cải chính nghiêng", "Slope corr."), L("Cải chính Elip", "Ellipsoid corr."), L("Cải chính UTM", "Projection corr."), "SHC(m)", L("Cạnh BS (m)", "Adjusted (m)")],
                [.. r.DistRes.Select(x => new object?[] { Stt(x.Index), x.From, x.To, M(x.ObsM), x.CorrSlope is { } cs ? M(cs) : "-----", x.CorrEll is { } ce ? M(ce) : "-----", x.CorrProj is { } cp ? M(cp) : "-----", M(x.VM), M(x.AdjM) })], [3, 4, 5, 6, 7, 8])));
        else if (r.DistRes.Count > 0)
            sections.Add(Sec("CANH", L("Bảng trị đo, số hiệu chỉnh và trị bình sai cạnh", "Distances: observed, corrections and adjusted values"), new TableBlock(null,
                [L("Số TT", "No."), L("Điểm đầu", "From"), L("Điểm cuối", "To"), L("Cạnh đo (m)", "Observed (m)"), L("Cải chính Elip", "Ellipsoid corr."), L("Cải chính UTM", "Projection corr."), "SHC(m)", L("Cạnh BS (m)", "Adjusted (m)")],
                [.. r.DistRes.Select(x => new object?[] { Stt(x.Index), x.From, x.To, M(x.ObsM), x.CorrEll is { } ce ? M(ce) : "-----", x.CorrProj is { } cp ? M(cp) : "-----", M(x.VM), M(x.AdjM) })], [3, 4, 5, 6, 7])));
        if (r.AzimuthRes.Count > 0)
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
            (L("Asaoka: bước Δt / cửa sổ", "Asaoka: step Δt / window"), $"{r.AsaokaStep} {L("ngày", "days")} / " + (r.AsaokaFrom is { } af ? $"{D(af)} → {D(r.Last)}" : "—") + (o.AsaokaResample ? L(" (cho phép nội suy nút thiếu)", " (missing nodes interpolated)") : ""))));

        // ---- 2. cơ sở tính toán
        var basis = Sec("CO_SO", L("2. Cơ sở tính toán", "2. Calculation basis"),
            Para(L("Quy ước: S – độ lún đo (mm, lún xuống dương); t – thời gian kể từ bắt đầu cố kết (ngày); ΔS = S − S₀. Độ cố kết U = (S − S₀)/(S∞ − S₀).",
                   "Convention: S – measured settlement (mm, downward positive); t – time since consolidation start (days); ΔS = S − S₀. Degree of consolidation U = (S − S₀)/(S∞ − S₀).")),
            Para(L("Phương pháp Hyperbol (Tan và cs.): t/ΔS = α + β·t (hồi quy tuyến tính bình phương nhỏ nhất) ⇒ ΔS(t) = t/(α + β·t); ΔS∞ = 1/β; S∞ = S₀ + 1/β; thời điểm đạt U: t_U = α·U/[β·(1 − U)].",
                   "Hyperbolic method (Tan et al.): t/ΔS = α + β·t (linear least squares) ⇒ ΔS(t) = t/(α + β·t); ΔS∞ = 1/β; S∞ = S₀ + 1/β; time to U: t_U = α·U/[β·(1 − U)].")),
            Para(L("Phương pháp Asaoka (1978): các lần đo cách đều Δt, S(k) = β₀ + β₁·S(k−1) ⇒ S∞ = β₀/(1 − β₁) (giao với đường 45°); dự báo Ŝ(t) = S∞ + β₁^((t − t_n)/Δt)·(S_n − S∞) neo tại lần đo cuối của cửa sổ; khoảng tin cậy 95 % của β₁ và sai số S∞ từ ma trận hiệp phương sai; Cv = −4H²·ln β₁/(π²·Δt) chỉ để tham khảo.",
                   "Asaoka method (1978): readings at equal Δt, S(k) = β₀ + β₁·S(k−1) ⇒ S∞ = β₀/(1 − β₁) (intersection with the 45° line); forecast Ŝ(t) = S∞ + β₁^((t − t_n)/Δt)·(S_n − S∞) anchored at the last reading of the window; 95 % confidence interval of β₁ and S∞ error from the covariance matrix; Cv = −4H²·ln β₁/(π²·Δt) for reference only.")),
            Para(L("Lời giải cố kết một chiều Terzaghi: S(t) = S₀ + A·U(T_v), T_v = C_v·t/H², U(T_v) = 1 − Σ 2/M²·exp(−M²T_v), M = π(2m+1)/2; khớp hai tham số A (= ΔS∞) và C_v bằng bình phương nhỏ nhất (dò log C_v + chia vàng).",
                   "Terzaghi one-dimensional consolidation: S(t) = S₀ + A·U(T_v), T_v = C_v·t/H², U(T_v) = 1 − Σ 2/M²·exp(−M²T_v), M = π(2m+1)/2; two parameters A (= ΔS∞) and C_v fitted by least squares (log C_v search + golden section).")));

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
                ("α (" + L("ngày/mm", "days/mm") + ")", N(a, 5)), ("β (1/mm)", N(b, 7)),
                (L("R² đường thẳng t/ΔS – t", "R² of the t/ΔS – t line"), N(r.HyperR2Lin, 4)), (L("R² / RMSE theo độ lún", "R² / RMSE on settlement"), $"{N(hyp.R2, 4)} / {N(hyp.RmseMm, 2)} mm"),
                ("ΔS∞ = 1/β", $"{N(1 / b, 1)} mm"), ("S∞", $"{N(hyp.Ultimate, 1)} mm"), (L("Độ cố kết hiện tại U", "Current degree of consolidation U"), Pc(hyp.DegreeNow)),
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
        if (asa is { Ok: true } && r.AsaokaB0 is { } b0 && r.AsaokaB1 is { } b1)
        {
            asaBlocks.Add(Kv((L("Hàm số nội suy", "Fitted function"), $"S(k) = {N(b0, 3)} + {N(b1, 5)}·S(k−1)"),
                ("β₀ (mm)", N(b0, 4)), ("β₁", $"{N(b1, 5)}   [{N(r.AsaokaB1Lo, 5)}; {N(r.AsaokaB1Hi, 5)}] (95 %)"),
                ("S∞ = β₀/(1 − β₁)", $"{N(asa.Ultimate, 1)} ± {N(r.AsaokaSInfSigma, 1)} mm"),
                (L("Δt / số cặp", "Δt / pairs"), $"{r.AsaokaStep} {L("ngày", "days")} / {I(r.AsaokaRows.Count)}" + (r.AsaokaResampled > 0 ? L($" ({r.AsaokaResampled} nút nội suy)", $" ({r.AsaokaResampled} interpolated)") : "")),
                (L("R² / độ lệch chuẩn phần dư σ", "R² / residual standard deviation σ"), $"{N(r.AsaokaR2, 4)} / {N(r.AsaokaSigma, 3)} mm"),
                ("Durbin–Watson", N(r.AsaokaDurbinWatson, 2)),
                (L("Tỷ lệ S_n/S∞ theo mô hình", "Model ratio S_n/S∞"), Pc(asa.DegreeNow)),
                (L("Thời điểm đạt 90 % S∞", "Time to 90 % of S∞"), Dd(asa.T90, true, asa.DegreeNow)),
                ("Cv (" + L("m²/năm, tham khảo", "m²/year, reference") + ")", N(asa.CvM2PerYear, 3))));
            asaBlocks.Add(new TableBlock(L("Bảng cặp Asaoka", "Asaoka pairs"), ["k", L("Ngày S(k−1)", "Date S(k−1)"), L("Ngày S(k)", "Date S(k)"), "S(k−1) (mm)", "S(k) (mm)", L("S(k) tính (mm)", "S(k) fitted (mm)"), L("Phần dư (mm)", "Residual (mm)"), L("Ghi chú", "Note")],
                [.. r.AsaokaRows.Select(q => new object?[] { (double)q.K, D(q.DPrev), D(q.D), q.SPrev, q.S, q.Fit, q.Residual, q.Resampled ? L("nội suy", "interpolated") : "" })], [0, 3, 4, 5, 6]));
            var xs = r.AsaokaRows.SelectMany(q => new[] { q.SPrev, q.S }).ToList();
            if (xs.Count > 0)
            {
                double lo = xs.Min(), hi = xs.Max(); var sinf = asa.Ultimate;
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
                    ("C_v", $"{N(cv, 4)} m²/{L("năm", "year")}"), ("A = ΔS∞", $"{N(amp, 1)} mm"), ("S∞", $"{N(ter.Ultimate, 1)} mm"),
                    (L("R² / RMSE", "R² / RMSE"), $"{N(ter.R2, 4)} / {N(ter.RmseMm, 2)} mm"), (L("Độ cố kết hiện tại U", "Current degree of consolidation U"), Pc(ter.DegreeNow)),
                    (L("Thời điểm đạt U = 90 % (T_v = 0,848)", "Time to U = 90 % (T_v = 0.848)"), Dd(ter.T90, true, ter.DegreeNow)))
                : new ParagraphBlock($"{ter?.Method}: {ter?.Detail}", "note"));

        // ---- 7. tổng hợp, dự báo, đồ thị
        var methods = new TableBlock(L("Bảng 7.1 – So sánh các phương pháp", "Table 7.1 – Method comparison"),
            [L("Phương pháp", "Method"), L("S∞ (mm)", "S∞ (mm)"), L("U hiện tại (%)", "Current U (%)"), L("Cv (m²/năm)", "Cv (m²/year)"), L("Đạt 90 %", "90 % reached"), "R²", "RMSE (mm)"],
            [.. r.Methods.Select(m => new object?[] { m.Method + (m.Ok ? "" : L(" (không áp dụng)", " (not applicable)")), m.Ultimate, m.DegreeNow is { } u ? u * 100 : null, m.CvM2PerYear,
                m.Ok ? Dd(m.T90, m.Ok, m.DegreeNow) : "—", m.R2, m.RmseMm })], [1, 2, 3, 5, 6],
            L($"S∞ trung bình {N(r.UltimateMean, 1)} mm; chênh lệch giữa các phương pháp {N(r.SpreadPct, 1)} %. Asaoka: U là tỷ lệ S_n/S∞ theo mô hình.",
              $"Mean S∞ {N(r.UltimateMean, 1)} mm; spread between methods {N(r.SpreadPct, 1)} %. Asaoka: U is the model ratio S_n/S∞."));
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
            [methods, ttu, forecast, chart1, .. chart4 is null ? Array.Empty<Block>() : [chart4]]);
        var notes = Sec("DANH_GIA", L("8. Nhận xét", "8. Remarks"), [.. r.Notes.Select(Para), Expert()]);
        return Doc("TOOLS_DU_BAO_LUN", L("Dự báo lún cố kết từ số liệu quan trắc", "Consolidation settlement forecast from monitoring data"), name, now,
            [info, basis, input, hypSec, asaSec, terSec, summary, notes], promo);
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

    // ============================================================ API 653 – kiểm tra thân bồn kiểu Leica Cyclone 3DR (03/12/2026)
    /// <summary>Màu ô theo tỉ lệ |giá trị|/giới hạn: ≤ 50 % xanh, ≤ 75 % xanh nhạt, ≤ 100 % vàng, &gt; 100 % đỏ (như thang màu Cyclone 3DR).</summary>
    private static string? Grade(double v, double lim) => !(lim > 0) ? null : (Math.Abs(v) / lim) switch { <= 0.5 => "CDEFD1", <= 0.75 => "E6F5C9", <= 1.0 => "FFF0B3", _ => "F8C9C4" };
    /// <summary>Thang phân kỳ cho bản đồ độ lệch: âm (vào trong) xanh lam, dương (ra ngoài) cam – đậm dần tới dung sai; vượt dung sai đỏ.</summary>
    private static string Diverge(double v, double tol)
    {
        if (!(tol > 0)) return "FFFFFF";
        var x = Math.Abs(v) / tol;
        if (x > 1) return "F2A39A";
        string[] neg = ["F3F7FD", "DCE8F8", "BFD5F2", "9DBFEA"], pos = ["FDF6EE", "FBE5CC", "F8D1A6", "F4BA7C"];
        var i = Math.Min(3, (int)(x * 4));
        return v < 0 ? neg[i] : pos[i];
    }

    private static List<ReportSection> TankShellSections(TkResult r, TkGeom g, TkShape sh)
    {
        var o = new List<ReportSection>();
        string Pm(double v, double? s, int dp = 1) => s is { } x ? $"{N(v, dp)} ± {N(x, dp)}" : N(v, dp);
        string Sig(bool? b) => b switch { true => L("có ý nghĩa (95 %)", "significant (95 %)"), false => L("không có ý nghĩa thống kê", "not significant"), _ => "—" };
        string Res(bool ok) => ok ? L("Đạt", "OK") : L("Vượt", "Exceeds");
        var stations = sh.Stations.OrderBy(x => x.AngleDeg).ToList();
        var hTop = stations.Max(x => x.TopM); var hBot = stations.Min(x => x.BottomM); var span = Math.Max(1e-6, r.HeightM);

        // ---- 1. tổng hợp (Results summary)
        var rows = new List<object?[]>(); var fill = new List<string?[]>();
        void Add(string item, string val, string lim, bool? ok)
        { rows.Add([item, val, lim, ok is null ? "—" : Res(ok.Value)]); fill.Add([null, null, null, ok is null ? null : ok.Value ? "CDEFD1" : "F8C9C4"]); }
        Add(L("Độ thẳng đứng lớn nhất theo đường sinh", "Largest verticality deviation (generatrix)"), $"{N(sh.MaxPlumbMm, 1)} mm", $"{N(sh.PlumbLimitMm, 1)} mm", sh.PlumbOver == 0);
        if (g.Axis is { } ax)
        {
            Add(L("Độ nghiêng trục thân bồn", "Shell axis tilt"), $"1/{N(1 / Math.Max(ax.Ratio, 1e-12), 0)} · {N(ax.DirDeg, 0)}°{(ax.SigmaDirDeg is { } sd ? $" ± {N(sd, 0)}°" : "")}", "—", null);
            Add(L("Đỉnh lệch so với chân (trục)", "Top offset (axis)"), $"{Pm(ax.TopOffsetMm, ax.SigmaTopMm)} mm", $"{N(ax.LimitMm, 1)} mm", ax.Ok);
        }
        Add(L("Lệch bán kính lớn nhất so với danh định", "Largest radius deviation from nominal"), $"{N(sh.MaxRoundMm, 1)} mm", $"±{N(sh.TolMm, 0)} / ±{N(3 * sh.TolMm, 0)} mm", sh.RoundOver == 0);
        if (g.Rings.Count > 0)
        {
            Add(L("Méo lớn nhất (đã loại lệch tâm)", "Largest distortion (centre offset removed)"), $"{N(g.MaxDevMm, 1)} mm", $"±{N(sh.TolMm, 0)} / ±{N(3 * sh.TolMm, 0)} mm", g.RingOver == 0);
            if (g.Rings.Where(x => x.OvalMm is not null).MaxBy(x => x.OvalMm) is { } bo)
                Add(L("Độ ô-van lớn nhất D_max − D_min", "Largest ovality D_max − D_min"), $"{Pm(bo.OvalMm!.Value, bo.SigmaOvalMm)} mm ({L("vòng", "ring")} {bo.Index}, {Sig(bo.OvalSignificant)})", "—", null);
            rows.Add([L("Số đọc cần kiểm tra lại (phần dư chuẩn hóa > 2,5)", "Readings to re-check (standardized residual > 2.5)"), I(g.Flagged), "0",
                g.Flagged == 0 ? L("Không có", "None") : L("Cần kiểm tra", "Re-check")]);
            fill.Add([null, null, null, g.Flagged == 0 ? "CDEFD1" : "FFF0B3"]);
        }
        o.Add(Sec("TONG_HOP_THAN", L("Tổng hợp kiểm tra thân bồn (bố cục Leica Cyclone 3DR – Tank Inspection)", "Shell inspection summary (Leica Cyclone 3DR Tank Inspection layout)"),
            Kv((L("Bán kính danh định / đường kính", "Nominal radius / diameter"), $"{N(g.RnomM, 4)} m / {N(2 * g.RnomM, 3)} m"),
               (L("Số đường sinh (trạm) / vòng đo", "Generatrices (stations) / rings"), $"{I(stations.Count)} / {I(g.Rings.Count)}"),
               (L("Tiêu chí", "Criteria"), sh.NewConstruction ? L("API 650 7.5: thẳng đứng H/200; dung sai bán kính theo D", "API 650 7.5: plumbness H/200; radius tolerance by D")
                   : L("API 653 10.5.2–10.5.3: thẳng đứng H/100 ≤ 5 in; dung sai bán kính theo D (×3 trên chân thành)", "API 653 10.5.2–10.5.3: plumbness H/100 ≤ 5 in; radius tolerance by D (×3 above the base)")),
               (L("Phương pháp", "Method"), L("Bình phương nhỏ nhất chặt chẽ (Gauss–Newton) cho từng vòng; trục thân bồn: bình phương nhỏ nhất có trọng số theo sai số tâm vòng",
                   "Rigorous least squares (Gauss–Newton) per ring; shell axis: weighted least squares by ring-centre precision"))),
            new TableBlock(L("Kết quả chính", "Key results"), [L("Hạng mục", "Item"), L("Giá trị", "Value"), L("Giới hạn", "Limit"), L("Kết quả", "Result")], rows, []) { Fill = fill }));

        // ---- 2. độ thẳng đứng theo đường sinh (Verticality)
        var vb = new List<Block>();
        double LimAt(double h) => sh.PlumbLimitMm * Math.Max(0, h - hBot) / span;
        foreach (var grp in stations.Select((x, i) => (x, i)).GroupBy(t => t.i / 4))
        {
            var ss = grp.Select(t => t.x).ToList();
            var first = ss[0];
            var cone = new[] { hBot, hTop };
            var ch = new ChartBlock($"{L("Độ thẳng đứng – đường sinh", "Verticality – generatrices")} {string.Join(", ", ss.Select(x => x.Station))}", "m", first.Station,
                [.. first.Levels.OrderBy(v => v.LevelM).Select(v => ChartPoint.Num(v.LeanMm, v.LevelM))],
                L("Trục ngang: độ lệch so với chân (mm, + ra ngoài); trục đứng: cao độ. Nét đứt: giới hạn tăng tuyến tính theo chiều cao tới ±giới hạn ở đỉnh.",
                  "Horizontal: deviation from the base (mm, + outward); vertical: level. Dashed: limit growing linearly with height to ±limit at the top."))
            {
                XName = L("Độ lệch (mm)", "Deviation (mm)"), YName = L("Cao độ", "Level"),
                Extra = [.. ss.Skip(1).Select(x => new ChartExtraSeries(x.Station, [.. x.Levels.OrderBy(v => v.LevelM).Select(v => ChartPoint.Num(v.LeanMm, v.LevelM))])),
                    new ChartExtraSeries(L("+Giới hạn", "+Limit"), [.. cone.Select(h => ChartPoint.Num(LimAt(h), h))], true),
                    new ChartExtraSeries(L("−Giới hạn", "−Limit"), [.. cone.Select(h => ChartPoint.Num(-LimAt(h), h))], true)],
            };
            vb.Add(ch);
        }
        var levels = stations.SelectMany(x => x.Levels.Select(v => Math.Round(v.LevelM, 2))).Distinct().OrderByDescending(x => x).ToList();
        foreach (var chunk in stations.Select((x, i) => (x, i)).GroupBy(t => t.i / 8))
        {
            var cs = chunk.Select(t => t.x).ToList();
            var tr = new List<object?[]>(); var tf = new List<string?[]>();
            foreach (var lv in levels)
            {
                var row = new object?[cs.Count + 1]; var fr = new string?[cs.Count + 1]; row[0] = N(lv, 2);
                for (var j = 0; j < cs.Count; j++)
                {
                    var v = cs[j].Levels.FirstOrDefault(x => Math.Abs(Math.Round(x.LevelM, 2) - lv) < 1e-9);
                    if (v is null) continue;
                    row[j + 1] = v.LeanMm; fr[j + 1] = lv <= hBot + 1e-9 ? null : Grade(v.LeanMm, LimAt(v.LevelM));
                }
                tr.Add(row); tf.Add(fr);
            }
            vb.Add(new TableBlock(L("Bảng độ thẳng đứng (mm) – cao độ × đường sinh", "Verticality table (mm) – level × generatrix"),
                [L("Cao độ (m)", "Level (m)"), .. cs.Select(x => $"{x.Station} ({N(x.AngleDeg, 0)}°)")], tr, [.. Enumerable.Range(1, cs.Count)],
                L("Màu theo tỉ lệ so với giới hạn tại cao độ đó: xanh ≤ 50 %, xanh nhạt ≤ 75 %, vàng ≤ 100 %, đỏ vượt.", "Colour by ratio to the limit at that level: green ≤ 50 %, light green ≤ 75 %, yellow ≤ 100 %, red exceeds.")) { Fill = tf });
        }
        o.Add(Sec("THANG_DUNG_DS", L("Độ thẳng đứng theo đường sinh (Verticality)", "Verticality by generatrix"), [.. vb]));

        // ---- 3. độ tròn theo mặt cắt (Roundness / ovality)
        if (g.Rings.Count > 0)
        {
            var rb = new List<Block>();
            foreach (var ring in g.Rings)
            {
                rb.Add(new PolarBlock($"{L("Mặt cắt", "Section")} {ring.Index} – {L("cao độ", "level")} {N(ring.LevelM, 2)} m", "mm",
                    [new PolarSeries(L("Méo so với vòng tròn khớp", "Distortion from fitted circle"), [.. ring.Points.Select(x => new[] { x.AngleDeg, x.DevMm })]),
                     new PolarSeries(L("Lệch so với bán kính danh định", "Deviation from nominal radius"), [.. ring.Points.Select(x => new[] { x.AngleDeg, x.DevNomMm })])],
                    ring.TolMm, L("0° ở trên, góc tăng theo chiều kim đồng hồ; vòng đen = độ lệch 0, nét đứt đỏ = ±dung sai; độ lệch phóng đại.",
                        "0° at the top, clockwise; black circle = zero deviation, red dashed = ±tolerance; deviations exaggerated.")));
                rb.Add(Kv((L("Bán kính khớp R", "Fitted radius R"), $"{N(ring.RFitM, 4)} m{(ring.SigmaRMm is { } sr ? $" ± {N(sr, 1)} mm" : "")} ({L("đường kính", "diameter")} {N(2 * ring.RFitM, 4)} m)"),
                    (L("Lệch tâm vòng", "Ring centre offset"), $"{Pm(ring.CenterMm, ring.SigmaCenterMm)} mm {L("về", "towards")} {N(ring.CenterDirDeg, 0)}°"),
                    (L("Ô-van D_max − D_min / trục lớn", "Ovality D_max − D_min / axis"), ring.OvalMm is { } ov ? $"{Pm(ov, ring.SigmaOvalMm)} mm / {N(ring.OvalAxisDeg ?? 0, 0)}° – {Sig(ring.OvalSignificant)}" : L("cần ≥ 5 trạm", "needs ≥ 5 stations")),
                    (L("Méo lớn nhất / cục bộ", "Max distortion / local"), $"{N(ring.MaxDevMm, 1)} / {(ring.MaxLocalMm is { } lm ? N(lm, 1) : "—")} mm ({L("dung sai", "tolerance")} ±{N(ring.TolMm, 0)} mm) – {Res(ring.Ok)}"),
                    (L("μ / bậc tự do / số lần lặp", "μ / DoF / iterations"), $"{(ring.MuMm is { } mu ? N(mu, 2) + " mm" : "—")} / {I(ring.Dof)} / {I(ring.Iterations)}")));
                rb.Add(new TableBlock(null, [L("Trạm", "Station"), L("Góc (°)", "Angle (°)"), "R (m)", L("ΔR danh định (mm)", "ΔR nominal (mm)"), L("Méo (mm)", "Distortion (mm)"),
                        L("Cục bộ (mm)", "Local (mm)"), L("Phần dư chuẩn hóa", "Std. residual"), L("Ghi chú", "Note")],
                    [.. ring.Points.Select(x => new object?[] { x.Station, N(x.AngleDeg, 1), N(x.RadiusM, 4), x.DevNomMm, x.DevMm, x.LocalMm, x.StdRes,
                        x.Flag ? L("kiểm tra lại", "re-check") : "" })], [1, 2, 3, 4, 5, 6])
                    { Fill = [.. ring.Points.Select(x => new string?[] { null, null, null, Grade(x.DevNomMm, ring.TolMm), Grade(x.DevMm, ring.TolMm), null, x.Flag ? "F8C9C4" : null, x.Flag ? "F8C9C4" : null })] });
            }
            o.Add(Sec("DO_TRON_MC", L("Độ tròn và độ méo theo mặt cắt (Roundness / Ovality)", "Roundness and distortion by section"), [.. rb]));

            // ---- 4. bản đồ độ lệch thân bồn trải phẳng (Shell deviation map – unrolled)
            var mr = new List<object?[]>(); var mf = new List<string?[]>(); var maps = new List<Block>();
            var ringsDesc = g.Rings.OrderByDescending(x => x.LevelM).ToList();
            foreach (var chunk in stations.Select((x, i) => (x, i)).GroupBy(t => t.i / 8))
            {
                var cs = chunk.Select(t => t.x.Station).ToList();
                mr = []; mf = [];
                foreach (var ring in ringsDesc)
                {
                    var row = new object?[cs.Count + 1]; var fr = new string?[cs.Count + 1]; row[0] = N(ring.LevelM, 2);
                    for (var j = 0; j < cs.Count; j++) if (ring.Points.FirstOrDefault(x => x.Station == cs[j]) is { } pt) { row[j + 1] = pt.DevNomMm; fr[j + 1] = Diverge(pt.DevNomMm, ring.TolMm); }
                    mr.Add(row); mf.Add(fr);
                }
                maps.Add(new TableBlock(null, [L("Cao độ (m)", "Level (m)"), .. chunk.Select(t => $"{t.x.Station} ({N(t.x.AngleDeg, 0)}°)")], mr, [.. Enumerable.Range(1, cs.Count)],
                        L("Hàng trên cùng là vòng cao nhất. Xanh lam: thành lõm vào trong; cam: phình ra ngoài; màu đậm dần tới dung sai; đỏ: vượt dung sai bán kính.",
                          "Top row is the highest ring. Blue: shell inward; orange: outward; darker towards the tolerance; red: beyond the radius tolerance.")) { Fill = mf });
            }
            o.Add(Sec("BAN_DO_LECH", L("Bản đồ độ lệch thân bồn trải phẳng (so với bán kính danh định)", "Unrolled shell deviation map (vs nominal radius)"), [.. maps]));

            // ---- 5. phụ lục thống kê bình sai
            var st = new TableBlock(L("Thống kê bình sai từng vòng", "Adjustment statistics per ring"),
                [L("Vòng", "Ring"), L("Cao độ (m)", "Level (m)"), "n", L("Bậc tự do", "DoF"), L("Lặp", "Iter."), "μ (mm)", "σR (mm)", L("σ tâm (mm)", "σ centre (mm)"), L("σ ô-van (mm)", "σ ovality (mm)"), L("Ô-van", "Ovality"), L("Số đọc kiểm tra lại", "Flagged")],
                [.. g.Rings.Select(x => new object?[] { Stt(x.Index), N(x.LevelM, 2), (long)x.N, (long)x.Dof, (long)x.Iterations, x.MuMm, x.SigmaRMm, x.SigmaCenterMm, x.SigmaOvalMm, Sig(x.OvalSignificant), (long)x.Flagged })],
                [1, 2, 3, 4, 5, 6, 7, 8, 10],
                L("μ = √([vv]/(n − k)); σ tham số = μ·√Qxx; ô-van kiểm định đồng thời (p, q) với F₀.₉₅(2, n − k); phần dư chuẩn hóa wᵢ = vᵢ/(μ·√q_vv,ii).",
                  "μ = √([vv]/(n − k)); parameter σ = μ·√Qxx; ovality joint test of (p, q) against F₀.₉₅(2, n − k); standardized residual wᵢ = vᵢ/(μ·√q_vv,ii)."));
            var blocks = new List<Block> { st };
            if (g.Axis is { } a2)
                blocks.Add(Kv((L("Trục thân bồn – phương pháp", "Shell axis – method"), a2.Weighted ? L("bình phương nhỏ nhất có trọng số 1/σ²(tâm vòng)", "weighted least squares 1/σ²(ring centre)") : L("bình phương nhỏ nhất không trọng số", "unweighted least squares")),
                    (L("Độ nghiêng", "Tilt"), $"{N(a2.Ratio * 1000, 3)}{(a2.SigmaRatio is { } s2 ? $" ± {N(s2 * 1000, 3)}" : "")} mm/m (1/{N(1 / Math.Max(a2.Ratio, 1e-12), 0)})"),
                    (L("Hướng ngả", "Direction"), $"{N(a2.DirDeg, 1)}°{(a2.SigmaDirDeg is { } s3 ? $" ± {N(s3, 1)}°" : "")}"),
                    (L("Kiểm định χ² (95 %)", "χ² test (95 %)"), Sig(a2.Significant)),
                    (L("Số vòng dùng", "Rings used"), I(a2.Rings))));
            o.Add(Sec("THONG_KE_BS", L("Phụ lục – thống kê bình sai", "Appendix – adjustment statistics"), [.. blocks]));
        }
        return o;
    }

    public static ReportDocument Tank653(TkResult r, string name, DateTimeOffset now, string? promo)
    {
        const double ft = Domain.Tools.Tank653.Ft, inch = Domain.Tools.Tank653.In;
        string Ff(double m) => $"{N(m, 2)} m ({N(m / ft, 1)} ft)";
        var info = Kv((L("Bài toán", "Problem"), L("Đánh giá bồn chứa thép theo API 653: lún (Phụ lục B – lún thành, lún mép, lún cục bộ đáy), độ thẳng đứng và độ tròn thành bồn",
                "Steel storage tank evaluation per API 653: settlement (Annex B – shell, edge, localized bottom), shell plumbness and roundness")),
            (L("Bồn chứa", "Tank"), Obj(name)), (L("Đường kính D", "Diameter D"), Ff(r.DiameterM)), (L("Chiều cao thành H", "Shell height H"), Ff(r.HeightM)),
            (L("Giới hạn chảy Y", "Yield strength Y"), $"{N(r.YieldMPa, 1)} MPa ({N(r.YieldMPa * 145.0377, 0)} psi)"),
            (L("Mô-đun đàn hồi E", "Elastic modulus E"), $"{N(r.EMPa, 0)} MPa ({N(r.EMPa * 145.0377 / 1e6, 1)}·10⁶ psi)"),
            (L("Số liệu thành bồn", "Shell data"), r.Points.Count == 0 ? L("Không có", "None") : r.BySettlement ? L("Độ lún = cao độ đo − cao độ ban đầu", "Settlement = measured − initial elevation") : L("Cao độ đo (như Leica Cyclone 3DR)", "Measured elevations (as in Leica Cyclone 3DR)")),
            (L("Kết luận chung", "Overall conclusion"), Domain.Tools.Tank653.VerdictText(r.Verdict)));
        var plan = Kv((L("Điểm thành tối thiểu", "Minimum shell points"), $"N ≥ max(8, D/10 ft) = {I(r.Plan.ShellMin)} {L("điểm", "points")}, {L("khoảng cách", "spacing")} {N(r.Plan.ShellSpacingM, 2)} m ≤ 32 ft ({N(r.Plan.MaxSpacingM, 2)} m)"),
            (L("Điểm thành đã đo", "Shell points measured"), I(r.Points.Count)),
            (L("Lưới điểm đáy (B.2)", "Bottom grid (B.2)"), $"{I(r.Plan.Radii)} {L("bán kính", "radii")} ({I(r.Plan.Radii / 2)} {L("đường kính", "diameters")}) × {I(r.Plan.PointsPerRadius)} {L("điểm, cách", "points at")} {N(r.Plan.RadialSpacingM, 2)} m ≤ 10 ft → {I(r.Plan.BottomPoints)} {L("điểm (kể cả tâm)", "points (incl. centre)")}"));
        var sections = new List<ReportSection>
        {
            Sec("THONG_TIN", L("Thông tin bồn chứa và số điểm đo (API 653 mục 12.5.2, Hình B.1, B.2)", "Tank data and survey points (API 653 §12.5.2, Figures B.1, B.2)"), info, plan),
        };
        if (r.Cosine is { } c && r.Points.Count > 0)
        {
            var mm = r.BySettlement; // giá trị dạng độ lún (mm) hay cao độ (m)
            string V(double m) => mm ? N(m * 1000, 1) : N(m, 4);
            var cos = Kv((L("Đường cosin tối ưu", "Optimum cosine curve"), $"U(θ) = A₀ + B·cosθ + C·sinθ; A₀ = {V(c.A0M)} {(mm ? "mm" : "m")}, B = {N(c.BM * 1000, 2)} mm, C = {N(c.CM * 1000, 2)} mm"),
                (L("Nghiêng phẳng", "Planar tilt"), $"{L("biên độ", "amplitude")} {N(c.AmpM * 1000, 1)} mm · {L("độ nghiêng", "tilt")} 2A/D = {(c.Tilt > 0 ? $"1/{N(1 / c.Tilt, 0)}" : "0")} · {L("điểm thấp nhất ở góc", "lowest point at")} {N(c.LowDirDeg, 1)}°"),
                (L("Hệ số xác định R²", "Coefficient of determination R²"), c.Removed.Count > 0 ? $"{N(c.R2All, 3)} → {N(c.R2, 3)}" : N(c.R2, 3)),
                (L("Điểm dùng khớp / bỏ", "Points used / removed"), $"{I(c.Used)} / {(c.Removed.Count == 0 ? "0" : string.Join(", ", c.Removed))}"),
                (L("Hợp lệ (R² ≥ 0,9)", "Valid (R² ≥ 0.9)"), c.Valid ? L("Có", "Yes") : L("Không – cần đánh giá chặt chẽ hơn", "No – rigorous evaluation needed")));
            var table = new TableBlock(null,
                [L("Số TT", "No."), L("Điểm", "Point"), L("Góc (°)", "Angle (°)"), mm ? L("Độ lún (mm)", "Settlement (mm)") : L("Cao độ (m)", "Elevation (m)"),
                 mm ? L("Mặt nghiêng (mm)", "Tilt plane (mm)") : L("Cao độ mặt nghiêng (m)", "Tilt plane elevation (m)"), "Ui (mm)", "Si (mm)", "L (m)", "Smax (mm)", L("Kết quả", "Result")],
                [.. r.Points.Select(x => new object?[] { Stt(x.Index), x.Removed ? x.Point + " *" : x.Point, N(x.AngleDeg, 1), V(x.ValueM), V(x.TiltM), N(x.UiMm, 1), N(x.SiMm, 1), N(x.ArcM, 2), N(x.SmaxMm, 1),
                    x.Ok ? L("Đạt", "OK") : L("Vượt", "Exceeds") })], [2, 3, 4, 5, 6, 7, 8],
                L("Ui = giá trị đo − giá trị trên mặt nghiêng (đường cosin); Si = Ui − ½(Ui−1 + Ui+1); Smax = L²·Y·11/(2·E·H), L – cung ngắn hơn trong hai cung kề. (*) điểm bỏ khỏi khớp cosin (Leica tô vàng).",
                  "Ui = measured − tilt plane (cosine curve); Si = Ui − ½(Ui−1 + Ui+1); Smax = L²·Y·11/(2·E·H), L – the shorter adjacent arc. (*) point removed from the cosine fit (yellow in Leica)."));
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
            sections.Add(Sec("COSIN", L("Lún thành bồn – đường cosin tối ưu và lún lệch từng điểm (API 653 B.2.2, B.3.2)", "Shell settlement – optimum cosine curve and differential settlement per point (API 653 B.2.2, B.3.2)"), cos, table));
            sections.Add(Sec("BIEU_DO", L("Biểu đồ lún thành bồn", "Shell settlement charts"), ch1, ch2));
        }
        var bottom = new List<Block>();
        if (r.Edges.Count > 0)
            bottom.Add(new TableBlock(L("Lún mép (API 653 B.2.3, Hình B.11 – Bew, B.12 – Be)", "Edge settlement (API 653 B.2.3, Figures B.11 – Bew, B.12 – Be)"),
                [L("Số TT", "No."), L("Vùng", "Area"), L("Góc (°)", "Angle (°)"), "R (m)", "R (ft)", "B (mm)", "B (in)", L("Loại", "Type"), L("Cho phép (mm)", "Allowable (mm)"), "B/Allow (%)", L("Kết quả", "Result")],
                [.. r.Edges.Select(e => new object?[] { (long)e.Index, e.Area, e.AngleDeg is { } a ? N(a, 1) : "—", N(e.RM, 2), N(e.RM / ft, 2), N(e.BMm, 1), N(e.BMm / 1000 / inch, 2), e.Kind,
                    e.AllowMm is { } al ? N(al, 1) : "—", e.Ratio is { } q ? N(q * 100, 0) : "—", e.Status })], [2, 3, 4, 5, 6, 8, 9],
                L("Bew: có mối hàn chồng đáy gần song song (±20°) với thành; Be: không có mối hàn, chỉ hàn giáp mối, hoặc mối hàn chồng gần vuông góc. Giới hạn tra đồ thị theo R và đường kính bồn. ≥ 75 % giới hạn và > 2 in: kiểm tra VT + MT/PT mối hàn.",
                  "Bew: bottom lap weld essentially parallel (±20°) to the shell; Be: no welds, butt welds only, or lap welds essentially perpendicular. Limits are read from the figures for R and the tank diameter. ≥ 75 % of the limit and > 2 in: VT + MT/PT of the welds.")));
        if (r.Bulges.Count > 0)
            bottom.Add(new TableBlock(L("Lún cục bộ đáy xa thành (API 653 B.2.5, B.3.3)", "Localized bottom settlement remote from the shell (API 653 B.2.5, B.3.3)"),
                [L("Số TT", "No."), L("Vùng", "Area"), "R (m)", "R (ft)", "B (mm)", L("Cho phép 0,37·R (mm)", "Allowable 0.37·R (mm)"), "B/BB (%)", L("Kết quả", "Result")],
                [.. r.Bulges.Select(b => new object?[] { (long)b.Index, b.Area, N(b.RM, 2), N(b.RM / ft, 2), N(b.BMm, 1), N(b.AllowMm, 1), N(b.Ratio * 100, 0), b.Ok ? L("Đạt", "OK") : L("Vượt", "Exceeds") })], [2, 3, 4, 5, 6],
                L("BB (in) = 0,37·R (ft) – R: bán kính vòng tròn nội tiếp vùng lõm/phồng.", "BB (in) = 0.37·R (ft) – R: radius of the inscribed circle of the depression/bulge.")));
        if (bottom.Count > 0) sections.Add(Sec("LUN_DAY", L("Lún mép và lún cục bộ đáy bồn", "Edge and localized bottom settlement"), [.. bottom]));
        if (r.Shape is { } sh)
        {
            var kv = Kv((L("Tiêu chí thẳng đứng", "Plumbness criterion"), sh.NewConstruction ? $"API 650 7.5.2: H/200 = {N(sh.PlumbLimitMm, 1)} mm" : $"API 653 10.5.2: H/100 ≤ 5 in → {N(sh.PlumbLimitMm, 1)} mm"),
                (L("Dung sai bán kính", "Radius tolerance"), $"±{N(sh.TolMm, 0)} mm {L("ở 1 ft trên mối hàn chân (h ≤ 0,5 m)", "at 1 ft above the bottom weld (h ≤ 0.5 m)")}, ±{N(3 * sh.TolMm, 0)} mm {L("ở cao hơn", "higher")} ({L("D", "D")} = {N(r.DiameterM, 2)} m – API 650 7.5.3, API 653 10.5.3)"),
                (L("Bán kính danh định", "Nominal radius"), $"{N(sh.RnomM, 4)} m"),
                (L("Số trạm đo / tối thiểu", "Stations / minimum"), $"{I(sh.Stations.Count)} / {I(sh.MinStations)} (ISO 7507-2 {L("Bảng 1", "Table 1")}, ≤ 32 ft)"),
                (L("Lớn nhất: nghiêng / lệch bán kính", "Largest: lean / radius deviation"), $"{N(sh.MaxPlumbMm, 1)} mm / {N(sh.MaxRoundMm, 1)} mm"));
            var summary = new TableBlock(L("Tổng hợp theo trạm", "Summary per station"),
                [L("Số TT", "No."), L("Trạm", "Station"), L("Góc (°)", "Angle (°)"), L("Chân (m)", "Bottom (m)"), L("Đỉnh (m)", "Top (m)"), L("Nghiêng (mm)", "Lean (mm)"), L("Thẳng đứng", "Plumbness"),
                 L("|ΔR| max (mm)", "|ΔR| max (mm)"), L("Độ tròn", "Roundness")],
                [.. sh.Stations.Select(x => new object?[] { Stt(x.Index), x.Station, N(x.AngleDeg, 1), N(x.BottomM, 2), N(x.TopM, 2), N(x.PlumbMm, 1), x.PlumbOk ? L("Đạt", "OK") : L("Vượt", "Exceeds"),
                    N(x.MaxRoundMm, 1), x.RoundOk ? L("Đạt", "OK") : L("Vượt", "Exceeds") })], [2, 3, 4, 5, 7],
                L("Nghiêng = số đọc ở độ cao lớn nhất − số đọc thấp nhất (+ ra ngoài). ΔR = R(h) − R danh định, R(h) = x + d(h), x = R tham chiếu − d tham chiếu.",
                  "Lean = highest reading − lowest reading (+ outward). ΔR = R(h) − nominal R, R(h) = x + d(h), x = reference R − reference d."));
            var detail = new TableBlock(L("Số đọc chi tiết", "Detailed readings"),
                [L("Trạm", "Station"), L("Độ cao h (m)", "Level h (m)"), "d (mm)", "R(h) (m)", "ΔR (mm)", L("Dung sai (mm)", "Tolerance (mm)"), L("Nghiêng (mm)", "Lean (mm)"), L("Độ tròn", "Roundness")],
                [.. sh.Stations.SelectMany(x => x.Levels.Select(v => new object?[] { x.Station, N(v.LevelM, 2), N(v.DistMm, 1), N(v.RadiusM, 4), N(v.DevRMm, 1), "±" + N(v.TolMm, 0), N(v.LeanMm, 1), v.RoundOk ? L("Đạt", "OK") : L("Vượt", "Exceeds") }))], [1, 2, 3, 4, 5, 6]);
            var chp = new ChartBlock(L("Độ nghiêng thành theo trạm và giới hạn", "Shell lean per station and limits"), "mm", L("Nghiêng", "Lean"),
                [.. sh.Stations.Select(x => ChartPoint.Num(x.AngleDeg, x.PlumbMm))], null)
                { XName = L("Góc trạm (°)", "Station angle (°)"), Markers = true, YName = L("Nghiêng", "Lean"),
                  Extra = [new ChartExtraSeries(L("+Giới hạn", "+Limit"), [ChartPoint.Num(0, sh.PlumbLimitMm), ChartPoint.Num(360, sh.PlumbLimitMm)], true),
                           new ChartExtraSeries(L("−Giới hạn", "−Limit"), [ChartPoint.Num(0, -sh.PlumbLimitMm), ChartPoint.Num(360, -sh.PlumbLimitMm)], true)] };
            sections.Add(Sec("THANG_DUNG", L("Độ thẳng đứng và độ tròn thành bồn (API 653 10.5.2, 10.5.3 · API 650 7.5)", "Shell plumbness and roundness (API 653 10.5.2, 10.5.3 · API 650 7.5)"), kv, summary, chp, detail));
        }
        if (r.Geometry is { } g && (g.Rings.Count > 0 || g.Axis is not null) && r.Shape is { } shp)
            sections.AddRange(TankShellSections(r, g, shp));
        sections.Add(Sec("DANH_GIA", L("Đánh giá và kiến nghị", "Evaluation and recommendations"),
            [Kv((L("Kết luận chung", "Overall conclusion"), Domain.Tools.Tank653.VerdictText(r.Verdict))), .. r.Conclusions.Select(Para), .. r.Warnings.Select(w => (Block)new ParagraphBlock(w, "note")), Expert()]));
        return Doc("TOOLS_API653", L("Đánh giá bồn chứa theo API 653 – lún, độ thẳng đứng, độ tròn, độ nghiêng, độ méo", "Storage tank evaluation per API 653 – settlement, plumbness, roundness, tilt, distortion"), name, now, sections, promo, [.. r.Warnings]);
    }
}
