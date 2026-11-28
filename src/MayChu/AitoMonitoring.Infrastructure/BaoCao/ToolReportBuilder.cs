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

public static class ToolReportBuilder
{
    public const string TimeZone = "Asia/Ho_Chi_Minh";
    private static string L(string vi, string en) => Lx.T(vi, en);
    private static CultureInfo Cu => CultureInfo.GetCultureInfo(Lx.En ? "en-US" : "vi-VN");
    private static string N(double v, int dp = 3) => v.ToString("N" + dp, Cu);
    private static string N(double? v, int dp = 3) => v is { } x ? N(x, dp) : "—";
    private static string I(int v) => v.ToString(Cu);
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
            (L("Mực nước hồ", "Reservoir level"), $"{N(r.HMin, 2)} – {N(r.HMax, 2)} m"), (L("Đơn vị giá trị quan trắc", "Unit of measured value"), unit),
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

    // ============================================================ Bình sai thủy chuẩn
    private static string Test(bool ok) => ok ? L("ĐẠT", "PASSED") : L("KHÔNG ĐẠT", "FAILED");
    private static string Chi(double chi2, double lo, double hi, bool ok) =>
        L($"χ² = {N(chi2, 3)}, khoảng chấp nhận [{N(lo, 3)}; {N(hi, 3)}] – {Test(ok)}", $"χ² = {N(chi2, 3)}, acceptance region [{N(lo, 3)}; {N(hi, 3)}] – {Test(ok)}");
    private static string ResidualFlag(bool suspect, bool over) => suspect ? L("Nghi sai số thô", "Suspected blunder") : over ? L("Vượt tới hạn (ảnh hưởng lan)", "Over critical (spill-over)") : "";

    private static IEnumerable<Block> LevelBlocks(LevelResult r, LevelOptions o, string title)
    {
        yield return new TableBlock(L("Độ cao sau bình sai", "Adjusted heights") + title, [L("Điểm", "Point"), L("Độ cao (m)", "Height (m)"), L("Sai số trung phương (mm)", "Std. deviation (mm)"), L("Loại", "Type")],
            [.. r.Points.Select(p => new object?[] { p.Point, p.Height.ToString("0.00000", CultureInfo.InvariantCulture), p.Fixed ? null : p.SigmaMm, p.Fixed ? L("Gốc cố định", "Fixed") : L("Cần xác định", "Unknown") })], [2]);
        yield return Kv((L("Số trị đo / số ẩn / bậc tự do", "Obs. / unknowns / dof"), $"{r.N} / {r.Unknowns} / {r.Dof}"),
            (L("Lưới", "Network"), r.FreeNetwork ? L("Tự do (gốc = trọng tâm các điểm)", "Free (datum = centroid of all points)") : L("Có điểm gốc cố định", "With fixed points")),
            (L("s0 hậu nghiệm", "A-posteriori s0"), N(r.S0, 3)),
            (L("Kiểm định toàn cục χ²", "Global χ² test"), Chi(r.Chi2, r.Chi2Lo, r.Chi2Hi, r.GlobalTestPassed) + $" (α = {o.Alpha.ToString(Cu)}, σ km = {o.SigmaKmMm.ToString(Cu)} mm/√km)"));
        yield return new TableBlock(L("Trị đo, số hiệu chỉnh và phép thử sai số thô", "Observations, residuals and blunder test") + title,
            ["#", L("Từ", "From"), L("Đến", "To"), L("Chênh cao đo (m)", "Measured Δh (m)"), "L (km)", "v (mm)", L("Chênh cao bình sai (m)", "Adjusted Δh (m)"), L("Số dư thừa r", "Redundancy r"), "w", L("Kết luận", "Conclusion")],
            [.. r.Residuals.Select(x => new object?[] { (long)x.Index, x.From, x.To, x.Dh.ToString("0.00000", CultureInfo.InvariantCulture), x.LengthKm, x.VMm,
                x.AdjustedDh.ToString("0.00000", CultureInfo.InvariantCulture), x.Redundancy, x.W, ResidualFlag(x.Suspect, x.OverCritical) })], [4, 5, 7, 8],
            L($"w = v/σ_v (Baarda), tới hạn {r.WCritical.ToString(Cu)}; r < 0,1: trị đo ít được kiểm tra.", $"w = v/σ_v (Baarda), critical {r.WCritical.ToString(Cu)}; r < 0.1: poorly controlled observation."));
    }

    public static ReportDocument Leveling(LevelResult r, LevelOptions o, string name, DateTimeOffset now, string? promo) =>
        Doc("TOOLS_BINH_SAI", L("Bình sai lưới thủy chuẩn", "Levelling network adjustment"), name, now,
        [
            Sec("THONG_TIN", L("Thông tin bài toán", "Problem"), Kv((L("Bài toán", "Problem"), L("Bình sai lưới độ cao theo phương pháp bình phương nhỏ nhất, trọng số p = 1/(σ_km²·L)",
                    "Height network adjustment by least squares, weights p = 1/(σ_km²·L)")),
                (L("Đối tượng", "Object"), Obj(name)), (L("Số điểm", "Points"), I(r.Points.Count)), (L("Số trị đo", "Observations"), I(r.N)),
                (L("Điểm gốc", "Fixed points"), r.FreeNetwork ? L("Không (lưới tự do)", "None (free network)") : string.Join(", ", r.Points.Where(p => p.Fixed).Select(p => p.Point))))),
            Sec("KET_QUA", L("Kết quả bình sai", "Adjustment results"), [.. LevelBlocks(r, o, "")]),
            Sec("DANH_GIA", L("Nhận xét", "Notes"), [.. r.Notes.Select(Para), Expert()]),
        ], promo);

    private static Block StabilityTable(IReadOnlyList<StabilityPoint> pts, string unit) => new TableBlock(null,
        [L("Điểm", "Point"), L($"Chuyển dịch ({unit})", $"Displacement ({unit})"), L($"Sai số ({unit})", $"Std. dev. ({unit})"), "T", L("F tới hạn", "Critical F"), L("Kết luận", "Conclusion")],
        [.. pts.Select(p => new object?[] { p.Point, p.DisplacementMm, p.SigmaMm, p.TestValue, p.Critical, p.Status })], [1, 2, 3, 4],
        L("Chuyển dịch so với trọng tâm các mốc ổn định; dương = đi lên, âm = lún.", "Displacement relative to the centroid of the stable benchmarks; positive = up, negative = settlement."));

    public static ReportDocument Stability(StabilityResult r, LevelOptions o, string name, DateTimeOffset now, string? promo) =>
        Doc("TOOLS_ON_DINH_MOC", L("Kiểm định ổn định mốc giữa hai chu kỳ đo", "Benchmark stability test between two epochs"), name, now,
        [
            Sec("THONG_TIN", L("Thông tin bài toán", "Problem"), Kv((L("Bài toán", "Problem"), L("Phân tích biến dạng lưới độ cao: phép thử đồng dạng (F) trên tập mốc gốc, định vị mốc dịch chuyển, thử từng điểm",
                    "Height network deformation analysis: congruence (F) test on the reference benchmarks, localization of moved benchmarks, single-point tests")),
                (L("Đối tượng", "Object"), Obj(name)),
                (L("Chu kỳ 1", "Epoch 1"), $"{r.Epoch1.N} {L("trị đo", "observations")}, s0 = {N(r.Epoch1.S0, 3)}, f = {r.Epoch1.Dof}"),
                (L("Chu kỳ 2", "Epoch 2"), $"{r.Epoch2.N} {L("trị đo", "observations")}, s0 = {N(r.Epoch2.S0, 3)}, f = {r.Epoch2.Dof}"),
                (L("s0 gộp / bậc tự do", "Pooled s0 / dof"), $"{N(r.S0Pooled, 3)} / {r.DofPooled}"), (L("Mốc ổn định (gốc)", "Stable benchmarks (datum)"), string.Join(", ", r.Datum)),
                (L("Mốc gốc bị loại", "Excluded benchmarks"), r.Unstable.Count == 0 ? L("Không", "None") : string.Join(", ", r.Unstable)))),
            Sec("KIEM_DINH", L("Các bước kiểm định", "Test steps"), [.. r.Steps.Select(Para)]),
            Sec("KET_QUA", L("Chuyển dịch và kết luận từng điểm", "Displacement and conclusion per point"), StabilityTable(r.Points, "mm")),
            Sec("CHU_KY", L("Bình sai từng chu kỳ (lưới tự do)", "Adjustment of each epoch (free network)"),
                [.. LevelBlocks(r.Epoch1, o, L(" – chu kỳ 1", " – epoch 1")), .. LevelBlocks(r.Epoch2, o, L(" – chu kỳ 2", " – epoch 2"))]),
            Sec("DANH_GIA", L("Nhận xét", "Notes"), [.. r.Notes.Concat(r.Epoch1.Notes.Select(n => L("Chu kỳ 1: ", "Epoch 1: ") + n)).Concat(r.Epoch2.Notes.Select(n => L("Chu kỳ 2: ", "Epoch 2: ") + n)).Select(Para), Expert()]),
        ], promo);

    // ============================================================ Lưới mặt bằng 2D
    private static string KindName(string k) => k switch { "DIR" => L("Hướng", "Direction"), "ANGLE" => L("Góc", "Angle"), _ => L("Cạnh", "Distance") };
    private static string Dms(double deg)
    {
        var t = Math.Round(deg * 36000) / 36000; var d = (int)Math.Floor(t); var mf = (t - d) * 60; var m = (int)Math.Floor(mf + 1e-9); var s = (mf - m) * 60;
        if (s >= 59.95) { s = 0; m++; } if (m >= 60) { m = 0; d++; }
        return $"{d % 360}°{m:00}′{s.ToString("00.0", CultureInfo.InvariantCulture)}″";
    }
    private static string Precision(HzOptions o) => L($"hướng {o.SigmaDirSec.ToString(Cu)}″ (góc √2·σ), cạnh {o.SigmaDistMm.ToString(Cu)} mm + {o.SigmaDistPpm.ToString(Cu)} ppm",
        $"direction {o.SigmaDirSec.ToString(Cu)}″ (angle √2·σ), distance {o.SigmaDistMm.ToString(Cu)} mm + {o.SigmaDistPpm.ToString(Cu)} ppm");

    private static IEnumerable<Block> HzBlocks(HzResult r, HzOptions o, string title)
    {
        yield return new TableBlock(L("Tọa độ sau bình sai và elip sai số", "Adjusted coordinates and error ellipses") + title,
            [L("Điểm", "Point"), "E / Y (m)", "N / X (m)", "mE (mm)", "mN (mm)", "mP (mm)", L("Elip A (mm)", "Ellipse A (mm)"), L("Elip B (mm)", "Ellipse B (mm)"), L("Phương vị A (°)", "Azimuth A (°)"), L("Loại", "Type")],
            [.. r.Points.Select(p => new object?[] { p.Point, p.E.ToString("0.000", CultureInfo.InvariantCulture), p.N.ToString("0.000", CultureInfo.InvariantCulture),
                p.Fixed ? null : p.SigmaEMm, p.Fixed ? null : p.SigmaNMm, p.Fixed ? null : p.SigmaPMm, p.Fixed ? null : p.EllAMm, p.Fixed ? null : p.EllBMm, p.Fixed ? null : p.EllAzDeg,
                p.Fixed ? L("Gốc", "Fixed") : p.Provisional ? L("Mới *", "New *") : L("Mới", "New") })], [3, 4, 5, 6, 7, 8],
            L("Elip sai số chuẩn (1σ, s0 hậu nghiệm); phương vị trục lớn tính từ hướng Bắc theo chiều kim đồng hồ. * tọa độ gần đúng tự tính từ trị đo.",
              "Standard error ellipse (1σ, a-posteriori s0); azimuth of the major axis clockwise from North. * approximate coordinates computed from the observations."));
        yield return Kv((L("Trị đo / ẩn / thiếu hạng / f", "Obs. / unknowns / defect / dof"), $"{r.N} / {r.Unknowns} / {r.Defect} / {r.Dof}"),
            (L("Lưới", "Network"), r.FreeNetwork ? L("Tự do (ràng buộc trọng tâm, không xoay)", "Free (centroid constraint, no rotation)") : L("Có điểm gốc cố định", "With fixed points")),
            (L("Số lần lặp", "Iterations"), I(r.Iterations)),
            (L("s0 hậu nghiệm", "A-posteriori s0"), N(r.S0, 3)),
            (L("Kiểm định toàn cục χ²", "Global χ² test"), Chi(r.Chi2, r.Chi2Lo, r.Chi2Hi, r.GlobalTestPassed) + $" (α = {o.Alpha.ToString(Cu)})"));
        if (r.Stations.Count > 0)
            yield return new TableBlock(L("Ẩn định hướng các trạm", "Station orientation unknowns") + title, [L("Trạm", "Station"), L("Định hướng", "Orientation"), L("Sai số (″)", "Std. dev. (″)")],
                [.. r.Stations.Select(s => new object?[] { s.Station, Dms(s.OrientationDeg), s.SigmaSec })], [2]);
        yield return new TableBlock(L("Trị đo, số hiệu chỉnh và phép thử sai số thô", "Observations, residuals and blunder test") + title,
            ["#", L("Loại", "Kind"), L("Trạm", "Station"), L("Ngắm sau", "Backsight"), L("Tới", "To"), L("Trị đo", "Observed"), L("Trị bình sai", "Adjusted"), "v", "σ", "r", "w", L("Kết luận", "Conclusion")],
            [.. r.Residuals.Select(x => new object?[] { (long)x.Index, KindName(x.Kind), x.At, x.From ?? "", x.To,
                x.Kind == "DIST" ? x.Observed.ToString("0.0000", CultureInfo.InvariantCulture) : Dms(x.Observed), x.Kind == "DIST" ? x.Adjusted.ToString("0.0000", CultureInfo.InvariantCulture) : Dms(x.Adjusted),
                x.V, x.Sigma, x.Redundancy, x.W, ResidualFlag(x.Suspect, x.OverCritical) })], [7, 8, 9, 10],
            L($"v, σ: giây (″) với hướng/góc, mm với cạnh. w = v/σ_v (Baarda), tới hạn {r.WCritical.ToString(Cu)}; r < 0,1: trị đo ít được kiểm tra.",
              $"v, σ: arc-seconds (″) for directions/angles, mm for distances. w = v/σ_v (Baarda), critical {r.WCritical.ToString(Cu)}; r < 0.1: poorly controlled observation."));
    }

    public static ReportDocument Horizontal(HzResult r, HzOptions o, string name, DateTimeOffset now, string? promo) =>
        Doc("TOOLS_LUOI_MAT_BANG", L("Bình sai lưới mặt bằng", "Horizontal network adjustment"), name, now,
        [
            Sec("THONG_TIN", L("Thông tin bài toán", "Problem"), Kv((L("Bài toán", "Problem"), L("Bình sai lưới mặt bằng 2D (hướng, góc, cạnh) theo bình phương nhỏ nhất phi tuyến, lặp Gauss–Newton",
                    "2D horizontal network adjustment (directions, angles, distances) by non-linear least squares, Gauss–Newton iteration")),
                (L("Đối tượng", "Object"), Obj(name)), (L("Số điểm", "Points"), I(r.Points.Count)),
                (L("Trị đo", "Observations"), L($"{r.Residuals.Count(x => x.Kind == "DIR")} hướng, {r.Residuals.Count(x => x.Kind == "ANGLE")} góc, {r.Residuals.Count(x => x.Kind == "DIST")} cạnh",
                    $"{r.Residuals.Count(x => x.Kind == "DIR")} directions, {r.Residuals.Count(x => x.Kind == "ANGLE")} angles, {r.Residuals.Count(x => x.Kind == "DIST")} distances")),
                (L("Độ chính xác tiên nghiệm", "A-priori precision"), Precision(o)),
                (L("Điểm gốc", "Fixed points"), r.FreeNetwork ? L("Không (lưới tự do)", "None (free network)") : string.Join(", ", r.Points.Where(p => p.Fixed).Select(p => p.Point))))),
            Sec("KET_QUA", L("Kết quả bình sai", "Adjustment results"), [.. HzBlocks(r, o, "")]),
            Sec("DANH_GIA", L("Nhận xét", "Notes"), [.. r.Notes.Select(Para), Expert()]),
        ], promo);

    public static ReportDocument HzStability(HzStabilityResult r, HzOptions o, string name, DateTimeOffset now, string? promo) =>
        Doc("TOOLS_ON_DINH_MAT_BANG", L("Kiểm định ổn định mốc mặt bằng giữa hai chu kỳ đo", "Horizontal benchmark stability test between two epochs"), name, now,
        [
            Sec("THONG_TIN", L("Thông tin bài toán", "Problem"), Kv((L("Bài toán", "Problem"), L("Phân tích biến dạng lưới mặt bằng: phép thử đồng dạng (F) khử tịnh tiến và xoay trên tập mốc gốc, định vị mốc dịch chuyển, thử từng điểm F(2, f)",
                    "Horizontal network deformation analysis: congruence (F) test removing translation and rotation on the reference set, localization of moved benchmarks, single-point tests F(2, f)")),
                (L("Đối tượng", "Object"), Obj(name)), (L("Độ chính xác tiên nghiệm", "A-priori precision"), Precision(o)),
                (L("Chu kỳ 1", "Epoch 1"), $"{r.Epoch1.N} {L("trị đo", "observations")}, s0 = {N(r.Epoch1.S0, 3)}, f = {r.Epoch1.Dof}"),
                (L("Chu kỳ 2", "Epoch 2"), $"{r.Epoch2.N} {L("trị đo", "observations")}, s0 = {N(r.Epoch2.S0, 3)}, f = {r.Epoch2.Dof}"),
                (L("s0 gộp / bậc tự do", "Pooled s0 / dof"), $"{N(r.S0Pooled, 3)} / {r.DofPooled}"), (L("Mốc ổn định (gốc)", "Stable benchmarks (datum)"), string.Join(", ", r.Datum)),
                (L("Mốc gốc bị loại", "Excluded benchmarks"), r.Unstable.Count == 0 ? L("Không", "None") : string.Join(", ", r.Unstable)))),
            Sec("KIEM_DINH", L("Các bước kiểm định", "Test steps"), [.. r.Steps.Select(Para)]),
            Sec("KET_QUA", L("Chuyển dịch ngang và kết luận từng điểm", "Horizontal displacement and conclusion per point"), new TableBlock(null,
                [L("Điểm", "Point"), "ΔE (mm)", "ΔN (mm)", L("Chuyển dịch (mm)", "Displacement (mm)"), L("Phương vị (°)", "Azimuth (°)"), L("Sai số (mm)", "Std. dev. (mm)"), "T", L("F tới hạn", "Critical F"), L("Kết luận", "Conclusion")],
                [.. r.Points.Select(p => new object?[] { p.Point, p.DEMm, p.DNMm, p.DisplacementMm, p.AzimuthDeg, p.SigmaMm, p.TestValue, p.Critical, p.Status })], [1, 2, 3, 4, 5, 6, 7],
                L("Chuyển dịch so với các mốc ổn định (đã khử tịnh tiến và xoay); phương vị tính từ hướng Bắc theo chiều kim đồng hồ.", "Displacement relative to the stable benchmarks (translation and rotation removed); azimuth clockwise from North."))),
            Sec("CHU_KY", L("Bình sai từng chu kỳ (lưới tự do)", "Adjustment of each epoch (free network)"),
                [.. HzBlocks(r.Epoch1, o, L(" – chu kỳ 1", " – epoch 1")), .. HzBlocks(r.Epoch2, o, L(" – chu kỳ 2", " – epoch 2"))]),
            Sec("DANH_GIA", L("Nhận xét", "Notes"), [.. r.Notes.Concat(r.Epoch1.Notes.Select(n => L("Chu kỳ 1: ", "Epoch 1: ") + n)).Concat(r.Epoch2.Notes.Select(n => L("Chu kỳ 2: ", "Epoch 2: ") + n)).Select(Para), Expert()]),
        ], promo);

    // ============================================================ Lưới độ cao kiểu HHMaps (28/11/2026)
    private static string F(double v, int dp) => v.ToString("F" + dp, CultureInfo.InvariantCulture);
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
                [.. r.Initial.Select((b, i) => new object?[] { (long)(i + 1), b.Point, Hm(b.HM, f), "" })], [2])),
        };
        if (r.Free)
        {
            var blocks = new List<Block>
            {
                new TableBlock(null, [L("Số TT", "No."), L("Tên điểm", "Point"), $"{L("Độ cao", "Height")} H({hU})", L("Độ lệch (mm)", "Deviation (mm)"), L("Sai số (mm)", "Std. error (mm)"), L("Kết quả phân tích", "Result")],
                    [.. r.Stability.Select((s, i) => new object?[] { (long)(i + 1), s.Point, Hm(s.HM, f), F(s.DevMm, 2), F(s.SigmaMm, f.ErrDec), s.Status })], [2, 3, 4],
                    L("Độ lệch = độ cao sau bình sai − độ cao khởi tính (chu kỳ trước); âm = lún, dương = trồi.", "Deviation = adjusted − initial (previous epoch) height; negative = subsidence, positive = uplift.")),
                Para(L($"Tiêu chuẩn đánh giá độ ổn định: Smax = {F(r.StabilityMm, 2)} (mm)", $"Stability criterion: Smax = {F(r.StabilityMm, 2)} (mm)")),
            };
            blocks.AddRange(r.Steps.Select(Para));
            sections.Add(Sec("ON_DINH", L("Bảng phân tích độ ổn định mốc cơ sở sau bình sai", "Benchmark stability analysis after adjustment"), [.. blocks]));
        }
        var newPts = r.Points.Where(p => !p.Benchmark).ToList();
        sections.Add(Sec("THANH_QUA", L("Bảng thành quả độ cao sau bình sai", "Adjusted heights"), new TableBlock(null,
            [L("Số TT", "No."), L("Tên điểm", "Point"), $"{L("Độ cao", "Height")} H({hU})", L("Sai số TP (mm)", "Std. error (mm)"), L("Ghi chú", "Note")],
            [.. newPts.Select((p, i) => new object?[] { (long)(i + 1), p.Point, Hm(p.HM, f), F(p.SigmaMm, f.ErrDec), "" })], [2, 3])));
        sections.Add(Sec("TRI_DO", L("Bảng trị đo, số hiệu chỉnh trị bình sai chênh cao", "Observations, corrections and adjusted height differences"), new TableBlock(null,
            [L("Số TT", "No."), L("Điểm đầu", "From"), L("Điểm cuối", "To"), $"{L("Trị đo", "Observed")} ({dU})", $"SHC ({dU})", $"{L("Trị BS", "Adjusted")} ({dU})", "SSTP (mm)", wName],
            [.. r.Residuals.Select(x => new object?[] { (long)x.Index, x.From, x.To, Dm(x.DhM, f), Dm(x.VM, f), Dm(x.AdjM, f), F(x.SigmaMm, f.ErrDec),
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
            [.. r.Initial.Select((b, i) => new object?[] { (long)(i + 1), b.Point, M(b.X), M(b.Y), "" })], [2, 3]) };
        foreach (var z in r.AzimuthRes) init.Add(Para(L($"Phương vị gốc ({z.From}-{z.To}): {Dms2(z.ObsDeg, sd)}", $"Reference azimuth ({z.From}-{z.To}): {Dms2(z.ObsDeg, sd)}")));
        var sections = new List<ReportSection>
        {
            Sec("THONG_TIN", L("Chỉ tiêu kỹ thuật lưới", "Network specifications"), Kv([.. info])),
            Sec("KHOI_TINH", L("Số liệu tọa độ khởi tính", "Initial coordinates"), [.. init]),
            Sec("THANH_QUA", L("Bảng thành quả tọa độ bình sai", "Adjusted coordinates"), new TableBlock(null,
                [L("Số TT", "No."), L("Tên điểm", "Point"), "X(m)", "Y(m)", "Mx(m)", "My(m)", "Mp(m)"],
                [.. r.Points.Select((p, i) => new object?[] { (long)(i + 1), p.Point, M(p.X), M(p.Y), M(p.Mx), M(p.My), M(p.Mp) })], [2, 3, 4, 5, 6])),
        };
        if (r.Free)
        {
            var blocks = new List<Block>
            {
                new TableBlock(null, [L("Số TT", "No."), L("Tên điểm", "Point"), "Dx(m)", "Dy(m)", "Ds(m)", L("Kết quả phân tích", "Result"), L("Định vị", "Positioning")],
                    [.. r.Stability.Select((s, i) => new object?[] { (long)(i + 1), s.Point, M(s.Dx), M(s.Dy), M(s.Ds), s.Status, s.InDatum ? "x" : "" })], [2, 3, 4],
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
                [.. r.AngleRes.Select(x => new object?[] { (long)x.Index, x.Left, x.Mid, x.Right, DmsSp(x.ObsDeg, sd), S(x.VSec), DmsSp(x.AdjDeg, sd) })], [4, 5, 6])));
        if (r.DistRes.Count > 0 && r.Slope)
            sections.Add(Sec("CANH", L("Bảng trị đo, số hiệu chỉnh và trị bình sai cạnh", "Distances: observed, corrections and adjusted values"), new TableBlock(null,
                [L("Số TT", "No."), L("Điểm đầu", "From"), L("Điểm cuối", "To"), L("Cạnh nghiêng (m)", "Slope (m)"), L("Cải chính nghiêng", "Slope corr."), L("Cải chính Elip", "Ellipsoid corr."), L("Cải chính UTM", "Projection corr."), "SHC(m)", L("Cạnh BS (m)", "Adjusted (m)")],
                [.. r.DistRes.Select(x => new object?[] { (long)x.Index, x.From, x.To, M(x.ObsM), x.CorrSlope is { } cs ? M(cs) : "-----", x.CorrEll is { } ce ? M(ce) : "-----", x.CorrProj is { } cp ? M(cp) : "-----", M(x.VM), M(x.AdjM) })], [3, 4, 5, 6, 7, 8])));
        else if (r.DistRes.Count > 0)
            sections.Add(Sec("CANH", L("Bảng trị đo, số hiệu chỉnh và trị bình sai cạnh", "Distances: observed, corrections and adjusted values"), new TableBlock(null,
                [L("Số TT", "No."), L("Điểm đầu", "From"), L("Điểm cuối", "To"), L("Cạnh đo (m)", "Observed (m)"), L("Cải chính Elip", "Ellipsoid corr."), L("Cải chính UTM", "Projection corr."), "SHC(m)", L("Cạnh BS (m)", "Adjusted (m)")],
                [.. r.DistRes.Select(x => new object?[] { (long)x.Index, x.From, x.To, M(x.ObsM), x.CorrEll is { } ce ? M(ce) : "-----", x.CorrProj is { } cp ? M(cp) : "-----", M(x.VM), M(x.AdjM) })], [3, 4, 5, 6, 7])));
        if (r.AzimuthRes.Count > 0)
            sections.Add(Sec("PHUONG_VI", L("Bảng trị đo, số hiệu chỉnh và trị bình sai phương vị", "Azimuths: observed, corrections and adjusted values"), new TableBlock(null,
                [L("Số TT", "No."), L("Điểm đầu", "From"), L("Điểm cuối", "To"), L("Phương vị đo (° ′ ″)", "Observed (° ′ ″)"), "SHC(″)", L("Phương vị BS (° ′ ″)", "Adjusted (° ′ ″)")],
                [.. r.AzimuthRes.Select(x => new object?[] { (long)x.Index, x.From, x.To, DmsSp(x.ObsDeg, sd), S(x.VSec), DmsSp(x.AdjDeg, sd) })], [3, 4, 5])));
        var kb = new List<Block>();
        void Group(string kind, string title, Func<PnClosure, string> label)
        {
            var list = r.Closures.Where(c => c.Kind == kind).ToList();
            if (list.Count == 0) return;
            kb.Add(Para(title));
            kb.Add(new TableBlock(null, [L("Số TT", "No."), L("Nội dung", "Item"), "W(″)", L("Giới hạn (″)", "Limit (″)"), L("Đánh giá", "Result")],
                [.. list.Select((c, i) => new object?[] { (long)(i + 1), label(c), S(c.WSec), "±" + S(c.LimitSec),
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

    // ============================================================ Lún
    public static ReportDocument Settlement(SettleResult r, SettleOptions o, IReadOnlyList<SettleRow> rows, string name, DateTimeOffset now, string? promo)
    {
        var measured = rows.OrderBy(x => x.Date).Select(x => new ChartPoint(T(x.Date), x.S)).ToList();
        var chart = new ChartBlock(L("Độ lún đo và đường dự báo", "Measured settlement and forecast curves"), "mm", L("Độ lún đo", "Measured settlement"), measured,
            L("Nét đứt: đường dự báo của từng phương pháp.", "Dashed: forecast curve of each method."))
            { YName = L("Độ lún", "Settlement"), Extra = [.. r.Methods.Where(m => m.Ok && m.Curve.Count > 0).Select(m => new ChartExtraSeries(m.Method, [.. m.Curve.Select(p => new ChartPoint(T(p.Date), p.S))], true))] };
        var methods = new TableBlock(L("So sánh các phương pháp", "Method comparison"),
            [L("Phương pháp", "Method"), L("Độ lún cuối (mm)", "Final settlement (mm)"), L("Cố kết hiện tại (%)", "Current consolidation (%)"), L("Cv (m²/năm)", "Cv (m²/year)"), L("Đạt U = 90 %", "U = 90 % at"), "R²", "RMSE (mm)"],
            [.. r.Methods.Select(m => new object?[] { m.Method, m.Ultimate, m.DegreeNow is { } u ? u * 100 : null, m.CvM2PerYear, m.T90 is { } t ? D(t) : m.Ok && m.Ultimate is not null ? L("> 100 năm", "> 100 years") : null,
                m.R2, m.RmseMm })], [1, 2, 3, 5, 6]);
        var details = r.Methods.Select(m => (Block)new ParagraphBlock($"{m.Method}: {m.Detail}", m.Ok ? "normal" : "note")).ToList();
        return Doc("TOOLS_DU_BAO_LUN", L("Dự báo lún cố kết từ số liệu quan trắc", "Consolidation settlement forecast from monitoring data"), name, now,
        [
            Sec("THONG_TIN", L("Thông tin bài toán", "Problem"), Kv((L("Bài toán", "Problem"), L("Dự báo độ lún cuối cùng và tiến trình cố kết: Hyperbol, Asaoka, khớp lời giải Terzaghi",
                    "Forecast of final settlement and consolidation progress: hyperbolic, Asaoka, Terzaghi fit")),
                (L("Đối tượng", "Object"), Obj(name)), (L("Bắt đầu cố kết", "Consolidation start"), $"{D(r.Start)} (S₀ = {N(r.S0, 1)} mm)"),
                (L("Lần đo cuối", "Last reading"), $"{D(r.Last)} (S = {N(r.SLast, 1)} mm)"), (L("Số lần đo dùng", "Readings used"), I(r.Used)),
                (L("Chiều dài đường thấm H", "Drainage path length H"), o.DrainageM is { } h ? $"{N(h, 2)} m" : L("Không nhập", "Not entered")),
                (L("Bước Δt Asaoka", "Asaoka step Δt"), $"{r.AsaokaStep} {L("ngày", "days")}"))),
            Sec("KET_QUA", L("Kết quả", "Results"), [methods, .. details, Kv((L("Độ lún cuối trung bình", "Mean final settlement"), r.UltimateMean is { } m ? $"{N(m, 1)} mm" : "—"),
                (L("Chênh lệch giữa các phương pháp", "Spread between methods"), r.SpreadPct is { } sp ? $"{N(sp, 1)} %" : "—"))]),
            Sec("BIEU_DO", L("Biểu đồ", "Chart"), chart),
            Sec("DANH_GIA", L("Nhận xét", "Notes"), [.. r.Notes.Select(Para), Expert()]),
            Sec("SO_LIEU", L("Số liệu đo", "Measured data"), new TableBlock(null, [L("Ngày", "Date"), L("Độ lún (mm)", "Settlement (mm)")], [.. rows.OrderBy(x => x.Date).Select(x => new object?[] { D(x.Date), x.S })], [1])),
        ], promo);
    }
}
