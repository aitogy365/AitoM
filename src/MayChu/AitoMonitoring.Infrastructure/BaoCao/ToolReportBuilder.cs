using System.Globalization;
using AitoMonitoring.Domain.Reporting;
using AitoMonitoring.Domain.Tools;

namespace AitoMonitoring.Infrastructure.BaoCao;

/// <summary>
/// Báo cáo menu Tools (27/11/2026): dựng ReportDocument từ kết quả bài toán – dùng chung bộ xuất PDF/Word/Excel (ReportStyle chuẩn AitoGrout).
/// Không lưu gì: tính lại từ số liệu người dùng gửi lên rồi trả tệp. Song ngữ theo Lx (VI/EN – chủ dự án 28/11/2026).
/// </summary>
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
