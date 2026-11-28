using System.Text.Json;
using AitoMonitoring.Domain.Reporting;
using AitoMonitoring.Domain.Tools;

namespace AitoMonitoring.Infrastructure.BaoCao;

/// <summary>Báo cáo 5 module phân tích – dự báo trong Tools (28/11/2026): dựng từ kết quả JSON của bài toán (không lưu).</summary>
public static partial class ToolReportBuilder
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static JsonElement J(object o) => JsonSerializer.SerializeToElement(o, Web);
    private static double? Dn(JsonElement e, string p) => e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
    private static string? Sx(JsonElement e, string p) => e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static IEnumerable<JsonElement> Arr(JsonElement e, string p) => e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [];
    private static DateTimeOffset Tt(JsonElement e, string p) => e.GetProperty(p).GetDateTimeOffset();
    private static string Dt(DateTimeOffset t) => TimeZoneInfo.ConvertTime(t, TimeZoneInfo.FindSystemTimeZoneById(TimeZone)).ToString(Lx.En ? "yyyy-MM-dd" : "dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);

    private static string CoefGroup(string n) =>
        n.StartsWith("a0") ? "C" : n.Contains("z^") ? "H" : n.Contains("sin") || n.Contains("cos") ? "S" : n.StartsWith("d1") ? "R" : n.Contains('θ') ? "T" : n is "Hmin" or "Hmax" or "τ" ? "D" : "M";
    private static string GroupLabel(string g) => g switch
    {
        "C" => L("Hằng số", "Constant"), "H" => L("Thủy tĩnh", "Hydrostatic"), "S" => L("Mùa", "Seasonal"), "R" => L("Nhiệt độ", "Temperature"),
        "T" => L("Thời gian", "Time"), "D" => L("Miền / độ trễ", "Domain / lag"), _ => L("Tham số mô hình", "Model parameters"),
    };
    /// <summary>5 chữ số có nghĩa; |v| &lt; 1e-3 hoặc ≥ 1e6 → m·10ⁿ.</summary>
    private static string Sig(double? v)
    {
        if (v is not { } x || !double.IsFinite(x)) return "—";
        if (x == 0) return "0";
        var a = Math.Abs(x);
        if (a < 1e-3 || a >= 1e6)
        {
            var e = (int)Math.Floor(Math.Log10(a)); var m = x / Math.Pow(10, e);
            var sup = string.Concat(e.ToString(System.Globalization.CultureInfo.InvariantCulture).Select(ch => ch == '-' ? '⁻' : "⁰¹²³⁴⁵⁶⁷⁸⁹"[ch - '0']));
            return N(m, 4) + "·10" + sup;
        }
        return N(x, Math.Clamp(4 - (int)Math.Floor(Math.Log10(a)), 0, 6));
    }

    public static ReportDocument FcModel(object result, string name, DateTimeOffset now, string? promo)
    {
        var r = J(result); var fit = r.GetProperty("fit"); var v = r.GetProperty("validation");
        var measured = Arr(r, "measured").Select(p => new ChartPoint(Tt(p, "t"), Dn(p, "v"))).ToList();
        var fc = Arr(r, "forecast").ToList();
        var extra = new List<ChartExtraSeries> { new(L("Dự báo", "Forecast"), [.. fc.Select(p => new ChartPoint(Tt(p, "t"), Dn(p, "value")))], true) };
        if (fc.Any(p => Dn(p, "lower") is not null))
        {
            extra.Add(new(L("Cận dưới 90 %", "Lower 90 %"), [.. fc.Select(p => new ChartPoint(Tt(p, "t"), Dn(p, "lower")))], true));
            extra.Add(new(L("Cận trên 90 %", "Upper 90 %"), [.. fc.Select(p => new ChartPoint(Tt(p, "t"), Dn(p, "upper")))], true));
        }
        var chart = new ChartBlock(L("Số đo và dự báo theo kịch bản", "Measurements and scenario forecast"), "", L("Số đo", "Measured"), measured,
            L("Nét đứt: dự báo (và khoảng 90 % nếu đã hiệu chỉnh).", "Dashed: forecast (and 90 % band when calibrated).")) { Extra = extra };
        // hệ số nhóm theo thành phần mô hình, giá trị theo 5 chữ số có nghĩa (lũy thừa khi rất nhỏ/lớn) – 28/11/2026
        var cl = Arr(fit, "coefficients").Select(c => (Name: Sx(c, "name") ?? "", V: Dn(c, "value"))).ToList();
        var groups = new[] { "C", "H", "S", "R", "T", "M", "D" };
        var coef = new TableBlock(L("Tham số mô hình", "Model parameters"), [L("Thành phần", "Component"), L("Số hạng", "Term"), L("Giá trị", "Value")],
            [.. groups.SelectMany(g => cl.Where(c => CoefGroup(c.Name) == g).Select((c, i) => new object?[] { i == 0 ? GroupLabel(g) : "", c.Name, Sig(c.V) }))], []);
        var buckets = new TableBlock(L("Kiểm định cuộn theo thời hạn", "Rolling validation by horizon"),
            [L("Thời hạn (ngày)", "Horizon (days)"), "n", "MAE", "RMSE", L("RMSE đối chứng", "Baseline RMSE"), "q90"],
            [.. Arr(v, "buckets").Select(b => new object?[] { Dn(b, "horizonDays"), Dn(b, "n"), Dn(b, "mae"), Dn(b, "rmse"), Dn(b, "baselineRmse"), Dn(b, "q90") })], [0, 1, 2, 3, 4, 5]);
        var table = new TableBlock(L("Giá trị dự báo", "Forecast values"), [L("Ngày", "Date"), L("Dự báo", "Forecast"), L("Cận dưới", "Lower"), L("Cận trên", "Upper"), L("Ghi chú", "Note")],
            [.. fc.Select(p => new object?[] { Dt(Tt(p, "t")), Dn(p, "value"), Dn(p, "lower"), Dn(p, "upper"),
                string.Join("; ", new[] { p.GetProperty("outOfScope").GetBoolean() ? L("ngoài thời hạn kiểm định", "beyond validated horizon") : null, p.GetProperty("outOfDomain").GetBoolean() ? L("ngoại suy", "extrapolation") : null }.Where(x => x is not null)) })], [1, 2, 3]);
        var blocks = new List<Block> { coef, buckets };
        if (r.TryGetProperty("compare", out var cmp) && cmp.ValueKind == JsonValueKind.Array)
            blocks.Add(new TableBlock(L("So sánh các mô hình (kiểm định cuộn)", "Model comparison (rolling validation)"), [L("Mô hình", "Model"), "RMSE", "MAE", L("RMSE đối chứng", "Baseline RMSE"), L("Độ phủ 90 %", "Coverage 90 %"), L("Ghi chú", "Note")],
                [.. cmp.EnumerateArray().Select(c => new object?[] { Sx(c, "name"), Dn(c, "rmse"), Dn(c, "mae"), Dn(c, "baselineRmse"), Dn(c, "coverage90") is { } cv ? cv * 100 : null, Sx(c, "error") })], [1, 2, 3, 4]));
        return Doc("TOOLS_DU_BAO_" + (Sx(r, "module") ?? ""), L("Phân tích – dự báo: ", "Analysis – forecast: ") + Sx(r, "moduleName"), name, now,
        [
            Sec("THONG_TIN", L("Thông tin bài toán", "Problem"), Kv((L("Module", "Module"), Sx(r, "moduleName") ?? ""), (L("Thuật toán", "Algorithm"), Sx(r, "algorithmName") ?? ""),
                (L("Đối tượng", "Object"), Obj(name)), (L("Gốc dự báo", "Forecast origin"), $"{Dt(Tt(fit, "origin"))} ({N(Dn(fit, "originValue"))})"),
                (L("Số mẫu", "Samples"), N(Dn(fit, "n"), 0)), ("σ", N(Dn(fit, "sigma"), 4)), ("R²", N(Dn(fit, "r2"), 4)),
                (L("Trạng thái", "Status"), Sx(r, "statusLabel") ?? ""), (L("RMSE kiểm định / đối chứng", "Validation / baseline RMSE"), $"{N(Dn(v, "rmse"), 4)} / {N(Dn(v, "baselineRmse"), 4)}"),
                (L("Độ phủ 90 %", "Coverage 90 %"), Dn(v, "coverage90") is { } c9 ? $"{N(c9 * 100, 1)} %" : "—"))),
            Sec("MO_HINH", L("Mô hình và kiểm định", "Model and validation"), [.. blocks, .. Arr(fit, "notes").Select(n => Para(n.GetString() ?? ""))]),
            Sec("BIEU_DO", L("Biểu đồ", "Chart"), chart),
            Sec("DU_BAO", L("Dự báo theo kịch bản", "Scenario forecast"), [table, .. Arr(r, "assumptions").Select(a => Para(a.GetString() ?? ""))]),
            Sec("DANH_GIA", L("Nhận xét", "Notes"), [.. Arr(r, "warnings").Select(w => (Block)new ParagraphBlock(w.GetString() ?? "", "note")), .. Arr(r, "reasons").Select(w => Para(w.GetString() ?? "")), Para(Sx(r, "caution") ?? ""), Expert()]),
        ], promo);
    }

    public static ReportDocument FcSpatial(object result, string name, DateTimeOffset now, string? promo)
    {
        var r = J(result);
        var rows = new TableBlock(L("Lún theo mốc", "Settlement by mark"), [L("Mốc", "Mark"), "x", "y", L("Cách mép (m)", "Offset (m)"), L("Ngày", "Date"), L("Lún (mm)", "Settlement (mm)"), L("Tốc độ (mm/ngày)", "Rate (mm/day)")],
            [.. Arr(r, "rows").Select(x => new object?[] { Sx(x, "code"), Dn(x, "x"), Dn(x, "y"), Dn(x, "offset"), x.TryGetProperty("at", out var a) && a.ValueKind == JsonValueKind.String ? Dt(a.GetDateTimeOffset()) : "—", Dn(x, "value"), Dn(x, "ratePerDay") })], [1, 2, 3, 5, 6]);
        var diff = new TableBlock(L("Lún lệch giữa các cặp mốc (độ dốc dây cung lớn nhất)", "Differential settlement between mark pairs (largest chord slopes)"),
            [L("Mốc A", "Mark A"), L("Mốc B", "Mark B"), L("Khoảng cách (m)", "Distance (m)"), L("Lún lệch (mm)", "Differential (mm)"), L("Độ dốc", "Slope")],
            [.. Arr(r, "differential").Take(30).Select(d => new object?[] { Sx(d, "a"), Sx(d, "b"), Dn(d, "l"), Dn(d, "delta"), Dn(d, "slope") is { } s ? $"1/{N(1 / Math.Max(1e-12, Math.Abs(s)), 0)}" : "—" })], [2, 3]);
        var blocks = new List<Block> { rows, diff };
        if (r.TryGetProperty("plane", out var pl) && pl.ValueKind == JsonValueKind.Object)
            blocks.Add(Kv([.. pl.EnumerateObject().Where(p => p.Value.ValueKind is JsonValueKind.Number or JsonValueKind.String).Select(p => (L("Mặt phẳng: ", "Plane: ") + p.Name, p.Value.ValueKind == JsonValueKind.Number ? N(p.Value.GetDouble(), 6) : p.Value.GetString() ?? ""))]));
        var hist = new ChartBlock(L("Lún theo thời gian từng mốc", "Settlement history per mark"), "mm", "", [], null)
            { Extra = [.. Arr(r, "history").Take(12).Select(h => new ChartExtraSeries(Sx(h, "code") ?? "", [.. Arr(h, "points").Select(p => new ChartPoint(Tt(p, "t"), Dn(p, "v")))]))] };
        var charts = new List<Block> { hist };
        var prof = Arr(r, "profile").ToList();
        if (prof.Count > 0)
        {
            var emp = Arr(r, "empirical").Take(3).ToList();
            charts.Add(new ChartBlock(L("Mặt cắt lún theo khoảng cách tới mép hố đào", "Settlement profile versus distance to the excavation edge"), "mm", L("Số đo", "Measured"),
                [.. prof.Select(p => ChartPoint.Num(Dn(p, "d") ?? 0, Dn(p, "s")))], L("Nét đứt: 3 đường kinh nghiệm khớp tốt nhất (hệ số cần đối chiếu bản gốc).", "Dashed: the 3 best-fitting empirical profiles (coefficients must be checked against the originals)."))
            { XName = L("Khoảng cách (m)", "Distance (m)"), Markers = true, Extra = [.. emp.Select(e => new ChartExtraSeries(Sx(e, "method") ?? "", [.. Arr(e, "curve").Select(c => ChartPoint.Num(Dn(c, "d") ?? 0, Dn(c, "s")))], true))] });
            blocks.Add(new TableBlock(L("Đường lún kinh nghiệm", "Empirical profiles"), [L("Phương pháp", "Method"), "δvm (mm)", "RMSE (mm)", L("Giới hạn tham khảo (mm)", "Reference envelope (mm)")],
                [.. Arr(r, "empirical").Select(e => new object?[] { Sx(e, "method"), Dn(e, "deltaVm"), Dn(e, "rmse"), Dn(e, "envelopeMm") })], [1, 2, 3]));
        }
        return Doc("TOOLS_LUN_KHONG_GIAN", L("Phân tích lún theo mốc", "Settlement analysis by mark"), name, now,
        [
            Sec("KET_QUA", L("Kết quả", "Results"), [.. blocks]),
            Sec("BIEU_DO", L("Biểu đồ", "Charts"), [.. charts]),
            Sec("DANH_GIA", L("Nhận xét", "Notes"), [.. Arr(r, "notes").Select(n => Para(n.GetString() ?? "")), Para(Sx(r, "caution") ?? ""), Expert()]),
        ], promo);
    }
}
