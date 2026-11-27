using System.Globalization;
using AitoMonitoring.Domain.Reporting;
using AitoMonitoring.Domain.Tools;

namespace AitoMonitoring.Infrastructure.BaoCao;

/// <summary>
/// Báo cáo menu Tools (27/11/2026): dựng ReportDocument từ kết quả bài toán – dùng chung bộ xuất PDF/Word/Excel (ReportStyle chuẩn AitoGrout).
/// Không lưu gì: tính lại từ số liệu người dùng gửi lên rồi trả tệp.
/// </summary>
public static class ToolReportBuilder
{
    public const string TimeZone = "Asia/Ho_Chi_Minh";
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    private static string N(double v, int dp = 3) => v.ToString("N" + dp, Vi);
    private static string N(double? v, int dp = 3) => v is { } x ? N(x, dp) : "—";
    private static string D(DateOnly d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    private static DateTimeOffset T(DateOnly d) => new(d.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7));

    private static ReportDocument Doc(string code, string title, string name, DateTimeOffset now, List<ReportSection> sections, string? promo, List<string>? warnings = null)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(TimeZone)).DateTime);
        var period = new ResolvedPeriod("TOOL", today, today.AddDays(1), now, now, now, true, "Kết quả tính toán", TimeZone);
        return new ReportDocument(code, title, "TOOLS", string.IsNullOrWhiteSpace(name) ? title : name.Trim(), null, period, now, now, "STANDARD", sections, warnings ?? [])
            { Tool = true, Promo = promo };
    }

    private static ReportSection Sec(string id, string title, params Block[] blocks) => new(id, title, SectionStatus.HasData, [.. blocks]);
    private static KeyValueBlock Kv(params (string K, string V)[] rows) => new([.. rows.Select(r => new KeyValuePair<string, string>(r.K, r.V))]);
    private static ParagraphBlock Expert() => new("Kết quả là tính toán thống kê/số học từ số liệu do người dùng nhập – cần kỹ sư chuyên ngành đánh giá trước khi dùng cho quyết định kỹ thuật.", "expert");

    // ============================================================ HST
    public static ReportDocument Hst(HstResult r, HstOptions o, string name, string unit, DateTimeOffset now, string? promo)
    {
        var pts = r.Points;
        var general = Sec("THONG_TIN", "Thông tin bài toán", Kv(
            ("Bài toán", "Mô hình thống kê HST (Thủy tĩnh – Mùa – Thời gian) cho số liệu quan trắc đập"),
            ("Đối tượng", string.IsNullOrWhiteSpace(name) ? "—" : name),
            ("Số lần đo", r.N.ToString(Vi)), ("Khoảng thời gian", $"{D(pts[0].Date)} – {D(pts[^1].Date)}"),
            ("Mực nước hồ", $"{N(r.HMin, 2)} – {N(r.HMax, 2)} m"), ("Đơn vị giá trị quan trắc", unit),
            ("Mô hình", $"y = a0 + Σaᵢ·zⁱ (bậc {o.HDegree}) + {o.Harmonics} cặp điều hòa mùa" + (o.TimeLinear ? " + c1·θ" : "") + (o.TimeLog ? " + c2·ln θ" : "")),
            ("Ký hiệu", "z = (Hmax − H)/(Hmax − Hmin); S = 2π·ngày trong năm/365,25; θ = (số ngày kể từ lần đo đầu + 1)/100"),
            ("Số hệ số / bậc tự do", $"{r.P} / {r.Dof}")));
        var coef = new TableBlock("Hệ số hồi quy", ["Hệ số", "Thành phần", "Giá trị", "Sai số chuẩn", "t", "p", "Có ý nghĩa"],
            [.. r.Terms.Select(t => new object?[] { t.Name, t.Group, t.Value, t.StdError, t.T, t.PValue, t.Significant ? "Có" : "Không" })], [2, 3, 4, 5],
            $"Có ý nghĩa: |t| > t tới hạn (α = {o.Alpha.ToString(Vi)}, hai phía).");
        var stats = Kv(("R² / R² hiệu chỉnh", $"{N(r.R2, 4)} / {N(r.AdjR2, 4)}"), ("Độ lệch chuẩn phần dư σ", $"{N(r.Sigma, 4)} {unit}"),
            ("Kiểm định F toàn mô hình", $"F = {N(r.FStat, 2)}, p = {r.FPValue.ToString("0.###E+0", CultureInfo.InvariantCulture)}"),
            ("Durbin–Watson", N(r.DurbinWatson, 2)),
            ("Tỷ trọng biến thiên", $"Thủy tĩnh {r.ShareHydro * 100:0}% · Mùa {r.ShareSeason * 100:0}% · Thời gian {r.ShareTime * 100:0}%"),
            ("Xu thế thời gian hiện tại", $"{N(r.TimeTrendPerYear, 3)} {unit}/năm"));
        var fit = new ChartBlock("Giá trị đo và mô hình HST", unit, "Đo", [.. pts.Select(p => new ChartPoint(T(p.Date), p.Y))],
            "Đường cam: giá trị mô hình (thủy tĩnh + mùa + thời gian).") { YName = "Giá trị", Extra = [new("Mô hình HST", [.. pts.Select(p => new ChartPoint(T(p.Date), p.Fit))])] };
        var comp = new ChartBlock("Các thành phần của mô hình", unit, "Thủy tĩnh", [.. pts.Select(p => new ChartPoint(T(p.Date), p.Hydro))],
            "Mỗi thành phần tính riêng (chưa cộng hằng số a0).")
            { YName = "Thành phần", Extra = [new("Mùa", [.. pts.Select(p => new ChartPoint(T(p.Date), p.Season))]), new("Thời gian", [.. pts.Select(p => new ChartPoint(T(p.Date), p.Time))])] };
        var res = new ChartBlock("Phần dư (đo − mô hình)", unit, "Phần dư", [.. pts.Select(p => new ChartPoint(T(p.Date), p.Residual))],
            "Đường đứt: ±2σ và ±3σ – điểm vượt 3σ là bất thường so với quy luật mô hình.")
        {
            YName = "Phần dư",
            Extra = [new("+2σ", [new(T(pts[0].Date), 2 * r.Sigma), new(T(pts[^1].Date), 2 * r.Sigma)], true), new("−2σ", [new(T(pts[0].Date), -2 * r.Sigma), new(T(pts[^1].Date), -2 * r.Sigma)], true),
                new("+3σ", [new(T(pts[0].Date), 3 * r.Sigma), new(T(pts[^1].Date), 3 * r.Sigma)], true), new("−3σ", [new(T(pts[0].Date), -3 * r.Sigma), new(T(pts[^1].Date), -3 * r.Sigma)], true)],
        };
        var flagged = pts.Where(p => p.Flag.Length > 0).ToList();
        var anomalies = flagged.Count == 0 ? (Block)new ParagraphBlock("Không có lần đo nào lệch quá 2σ so với mô hình.")
            : new TableBlock("Lần đo lệch nhiều so với mô hình", ["Ngày", "H (m)", "Đo", "Mô hình", "Phần dư", "Phần dư chuẩn hóa", "Đánh giá"],
                [.. flagged.Select(p => new object?[] { D(p.Date), p.H, p.Y, p.Fit, p.Residual, p.StdResidual, p.Flag })], [1, 2, 3, 4, 5]);
        var detail = new TableBlock(null, ["Ngày", "H (m)", "Đo", "Mô hình", "Thủy tĩnh", "Mùa", "Thời gian", "Phần dư"],
            [.. pts.Take(3000).Select(p => new object?[] { D(p.Date), p.H, p.Y, p.Fit, p.Hydro, p.Season, p.Time, p.Residual })], [1, 2, 3, 4, 5, 6, 7],
            pts.Count > 3000 ? $"Chỉ in 3 000/{pts.Count} dòng đầu." : null);
        return Doc("TOOLS_HST", "Phân tích HST số liệu quan trắc đập", name, now,
        [
            general,
            Sec("KET_QUA", "Kết quả hồi quy", stats, coef),
            Sec("BIEU_DO", "Biểu đồ", fit, comp, res),
            Sec("DANH_GIA", "Nhận xét và lần đo bất thường", [.. r.Notes.Select(n => (Block)new ParagraphBlock(n)), anomalies, Expert()]),
            Sec("SO_LIEU", "Bảng số liệu và kết quả tách thành phần", detail),
        ], promo);
    }

    // ============================================================ Bình sai thủy chuẩn
    private static IEnumerable<Block> LevelBlocks(LevelResult r, LevelOptions o, string title)
    {
        yield return new TableBlock($"Độ cao sau bình sai{title}", ["Điểm", "Độ cao (m)", "Sai số trung phương (mm)", "Loại"],
            [.. r.Points.Select(p => new object?[] { p.Point, p.Height.ToString("0.00000", CultureInfo.InvariantCulture), p.Fixed ? null : p.SigmaMm, p.Fixed ? "Gốc cố định" : "Cần xác định" })], [2]);
        yield return Kv(("Số trị đo / số ẩn / bậc tự do", $"{r.N} / {r.Unknowns} / {r.Dof}"), ("Lưới", r.FreeNetwork ? "Tự do (gốc = trọng tâm các điểm)" : "Có điểm gốc cố định"),
            ("Sai số trung phương trọng số đơn vị s0 (hậu nghiệm)", N(r.S0, 3)),
            ("Kiểm định toàn cục χ²", $"{N(r.Chi2, 3)} ∈ [{N(r.Chi2Lo, 3)}; {N(r.Chi2Hi, 3)}] → {(r.GlobalTestPassed ? "ĐẠT" : "KHÔNG ĐẠT")} (α = {o.Alpha.ToString(Vi)}, σ km = {o.SigmaKmMm.ToString(Vi)} mm/√km)"));
        yield return new TableBlock($"Trị đo, số hiệu chỉnh và phép thử sai số thô{title}", ["#", "Từ", "Đến", "Chênh cao đo (m)", "L (km)", "v (mm)", "Chênh cao bình sai (m)", "Số dư thừa r", "w", "Kết luận"],
            [.. r.Residuals.Select(x => new object?[] { (long)x.Index, x.From, x.To, x.Dh.ToString("0.00000", CultureInfo.InvariantCulture), x.LengthKm, x.VMm,
                x.AdjustedDh.ToString("0.00000", CultureInfo.InvariantCulture), x.Redundancy, x.W, x.Suspect ? "Nghi sai số thô" : x.OverCritical ? "Vượt tới hạn (ảnh hưởng lan)" : "" })], [4, 5, 7, 8],
            $"w = v/σ_v (Baarda), tới hạn {r.WCritical.ToString(Vi)}; r < 0,1: trị đo ít được kiểm tra.");
    }

    public static ReportDocument Leveling(LevelResult r, LevelOptions o, string name, DateTimeOffset now, string? promo) =>
        Doc("TOOLS_BINH_SAI", "Bình sai lưới thủy chuẩn", name, now,
        [
            Sec("THONG_TIN", "Thông tin bài toán", Kv(("Bài toán", "Bình sai lưới độ cao theo phương pháp bình phương nhỏ nhất, trọng số p = 1/(σ_km²·L)"),
                ("Đối tượng", string.IsNullOrWhiteSpace(name) ? "—" : name), ("Số điểm", r.Points.Count.ToString(Vi)), ("Số trị đo", r.N.ToString(Vi)),
                ("Điểm gốc", r.FreeNetwork ? "Không (lưới tự do)" : string.Join(", ", r.Points.Where(p => p.Fixed).Select(p => p.Point))))),
            Sec("KET_QUA", "Kết quả bình sai", [.. LevelBlocks(r, o, "")]),
            Sec("DANH_GIA", "Nhận xét", [.. r.Notes.Select(n => (Block)new ParagraphBlock(n)), Expert()]),
        ], promo);

    public static ReportDocument Stability(StabilityResult r, LevelOptions o, string name, DateTimeOffset now, string? promo) =>
        Doc("TOOLS_ON_DINH_MOC", "Kiểm định ổn định mốc giữa hai chu kỳ đo", name, now,
        [
            Sec("THONG_TIN", "Thông tin bài toán", Kv(("Bài toán", "Phân tích biến dạng lưới độ cao: phép thử đồng dạng (F) trên tập mốc gốc, định vị mốc dịch chuyển, thử từng điểm"),
                ("Đối tượng", string.IsNullOrWhiteSpace(name) ? "—" : name),
                ("Chu kỳ 1", $"{r.Epoch1.N} trị đo, s0 = {N(r.Epoch1.S0, 3)}, f = {r.Epoch1.Dof}"), ("Chu kỳ 2", $"{r.Epoch2.N} trị đo, s0 = {N(r.Epoch2.S0, 3)}, f = {r.Epoch2.Dof}"),
                ("s0 gộp / bậc tự do", $"{N(r.S0Pooled, 3)} / {r.DofPooled}"), ("Mốc ổn định (gốc)", string.Join(", ", r.Datum)),
                ("Mốc gốc bị loại", r.Unstable.Count == 0 ? "Không" : string.Join(", ", r.Unstable)))),
            Sec("KIEM_DINH", "Các bước kiểm định", [.. r.Steps.Select(s => (Block)new ParagraphBlock(s))]),
            Sec("KET_QUA", "Chuyển dịch và kết luận từng điểm", new TableBlock(null, ["Điểm", "Chuyển dịch (mm)", "Sai số (mm)", "T", "F tới hạn", "Kết luận"],
                [.. r.Points.Select(p => new object?[] { p.Point, p.DisplacementMm, p.SigmaMm, p.TestValue, p.Critical, p.Status })], [1, 2, 3, 4],
                "Chuyển dịch so với trọng tâm các mốc ổn định; dương = đi lên, âm = lún.")),
            Sec("CHU_KY", "Bình sai từng chu kỳ (lưới tự do)", [.. LevelBlocks(r.Epoch1, o, " – chu kỳ 1"), .. LevelBlocks(r.Epoch2, o, " – chu kỳ 2")]),
            Sec("DANH_GIA", "Nhận xét", [.. r.Notes.Concat(r.Epoch1.Notes.Select(n => "Chu kỳ 1: " + n)).Concat(r.Epoch2.Notes.Select(n => "Chu kỳ 2: " + n)).Select(n => (Block)new ParagraphBlock(n)), Expert()]),
        ], promo);

    // ============================================================ Lún
    public static ReportDocument Settlement(SettleResult r, SettleOptions o, IReadOnlyList<SettleRow> rows, string name, DateTimeOffset now, string? promo)
    {
        var measured = rows.OrderBy(x => x.Date).Select(x => new ChartPoint(T(x.Date), x.S)).ToList();
        var chart = new ChartBlock("Độ lún đo và đường dự báo", "mm", "Độ lún đo", measured, "Nét đứt: đường dự báo của từng phương pháp.")
            { YName = "Độ lún", Extra = [.. r.Methods.Where(m => m.Ok && m.Curve.Count > 0).Select(m => new ChartExtraSeries(m.Method, [.. m.Curve.Select(p => new ChartPoint(T(p.Date), p.S))], true))] };
        var methods = new TableBlock("So sánh các phương pháp", ["Phương pháp", "Độ lún cuối (mm)", "Cố kết hiện tại (%)", "Cv (m²/năm)", "Đạt U = 90 %", "R²", "RMSE (mm)"],
            [.. r.Methods.Select(m => new object?[] { m.Method, m.Ultimate, m.DegreeNow is { } u ? u * 100 : null, m.CvM2PerYear, m.T90 is { } t ? D(t) : m.Ok && m.Ultimate is not null ? "> 100 năm" : null,
                m.R2, m.RmseMm })], [1, 2, 3, 5, 6]);
        var details = r.Methods.Select(m => (Block)new ParagraphBlock($"{m.Method}: {m.Detail}", m.Ok ? "normal" : "note")).ToList();
        return Doc("TOOLS_DU_BAO_LUN", "Dự báo lún cố kết từ số liệu quan trắc", name, now,
        [
            Sec("THONG_TIN", "Thông tin bài toán", Kv(("Bài toán", "Dự báo độ lún cuối cùng và tiến trình cố kết: Hyperbol, Asaoka, khớp lời giải Terzaghi"),
                ("Đối tượng", string.IsNullOrWhiteSpace(name) ? "—" : name), ("Bắt đầu cố kết", $"{D(r.Start)} (S₀ = {N(r.S0, 1)} mm)"),
                ("Lần đo cuối", $"{D(r.Last)} (S = {N(r.SLast, 1)} mm)"), ("Số lần đo dùng", r.Used.ToString(Vi)),
                ("Chiều dài đường thấm H", o.DrainageM is { } h ? $"{N(h, 2)} m" : "Không nhập"), ("Bước Δt Asaoka", $"{r.AsaokaStep} ngày"))),
            Sec("KET_QUA", "Kết quả", [methods, .. details, Kv(("Độ lún cuối trung bình", r.UltimateMean is { } m ? $"{N(m, 1)} mm" : "—"),
                ("Chênh lệch giữa các phương pháp", r.SpreadPct is { } sp ? $"{N(sp, 1)} %" : "—"))]),
            Sec("BIEU_DO", "Biểu đồ", chart),
            Sec("DANH_GIA", "Nhận xét", [.. r.Notes.Select(n => (Block)new ParagraphBlock(n)), Expert()]),
            Sec("SO_LIEU", "Số liệu đo", new TableBlock(null, ["Ngày", "Độ lún (mm)"], [.. rows.OrderBy(x => x.Date).Select(x => new object?[] { D(x.Date), x.S })], [1])),
        ], promo);
    }
}
