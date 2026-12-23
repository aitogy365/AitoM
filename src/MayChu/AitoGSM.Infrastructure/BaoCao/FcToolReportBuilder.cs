using System.Text.Json;
using AitoGSM.Domain.Reporting;
using AitoGSM.Domain.Tools;

namespace AitoGSM.Infrastructure.BaoCao;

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
        var concl = new List<Block>();
        if (Sx(r, "equation") is { } eq)
        {
            concl.Add(Para(L("Phương trình mô hình (hệ số đã khớp):", "Model equation (fitted coefficients):")));
            concl.Add(Para(eq));
        }
        var defs = Arr(r, "equationDefs").Select(d => d.GetString() ?? "").Where(d => d.Length > 0).ToList();
        if (defs.Count > 0) concl.Add(Kv([.. defs.Select((d, i) => (i == 0 && Sx(r, "equation") is not null ? L("Ký hiệu", "Symbols") : "", d))]));
        var sm = Arr(r, "summary").Select(d => d.GetString() ?? "").Where(d => d.Length > 0).ToList();
        if (sm.Count > 0) concl.Add(new TableBlock(L("Kết luận dự báo", "Forecast conclusions"), [L("STT", "No."), L("Nội dung", "Statement")], [.. sm.Select((x, i) => new object?[] { (double)(i + 1), x })], [0]));
        return Doc("TOOLS_DU_BAO_" + (Sx(r, "module") ?? ""), L("Phân tích – dự báo: ", "Analysis – forecast: ") + Sx(r, "moduleName"), name, now,
        [
            Sec("THONG_TIN", L("Thông tin bài toán", "Problem"), Kv((L("Module", "Module"), Sx(r, "moduleName") ?? ""), (L("Thuật toán", "Algorithm"), Sx(r, "algorithmName") ?? ""),
                (L("Đối tượng", "Object"), Obj(name)), (L("Gốc dự báo", "Forecast origin"), $"{Dt(Tt(fit, "origin"))} ({N(Dn(fit, "originValue"))})"),
                (L("Số mẫu", "Samples"), N(Dn(fit, "n"), 0)), ("σ", N(Dn(fit, "sigma"), 4)), ("R²", N(Dn(fit, "r2"), 4)),
                (L("Trạng thái", "Status"), Sx(r, "statusLabel") ?? ""), (L("RMSE kiểm định / đối chứng", "Validation / baseline RMSE"), $"{N(Dn(v, "rmse"), 4)} / {N(Dn(v, "baselineRmse"), 4)}"),
                (L("Độ phủ 90 %", "Coverage 90 %"), Dn(v, "coverage90") is { } c9 ? $"{N(c9 * 100, 1)} %" : "—"))),
            Sec("KET_LUAN", L("Kết quả dự báo – tóm tắt dễ hiểu", "Forecast result – plain summary"), [.. concl]),
            Sec("MO_HINH", L("Mô hình và kiểm định", "Model and validation"), [.. blocks, .. Arr(fit, "notes").Select(n => Para(n.GetString() ?? ""))]),
            Sec("BIEU_DO", L("Biểu đồ", "Chart"), chart),
            Sec("DU_BAO", L("Dự báo theo kịch bản", "Scenario forecast"), [table, .. Arr(r, "assumptions").Select(a => Para(a.GetString() ?? ""))]),
            Sec("DANH_GIA", L("Nhận xét", "Notes"), [.. Arr(r, "warnings").Select(w => (Block)new ParagraphBlock(w.GetString() ?? "", "note")), .. Arr(r, "reasons").Select(w => Para(w.GetString() ?? "")), Para(Sx(r, "caution") ?? ""), Expert()]),
        ], promo);
    }

    /// <summary>Hướng theo phương vị (từ Bắc, theo chiều kim đồng hồ) → tên 8 hướng.</summary>
    public static string Compass(double deg)
    {
        string[] vi = ["Bắc", "Đông Bắc", "Đông", "Đông Nam", "Nam", "Tây Nam", "Tây", "Tây Bắc"], en = ["North", "North-East", "East", "South-East", "South", "South-West", "West", "North-West"];
        var i = (int)Math.Round(((deg % 360) + 360) % 360 / 45.0) % 8;
        return Lx.En ? en[i] : vi[i];
    }

    /// <summary>Mặt phẳng lún s = a + b·x + c·y in thành PHƯƠNG TRÌNH bằng số + diễn giải dễ hiểu (30/11/2026 – thay bảng tên biến).</summary>
    private static IEnumerable<Block> PlaneBlocks(JsonElement pl)
    {
        double a = Dn(pl, "a") ?? 0, b = Dn(pl, "b") ?? 0, c = Dn(pl, "c") ?? 0;
        var grad = Math.Sqrt(b * b + c * c); var dir = Dn(pl, "directionDeg"); var n = (int)(Dn(pl, "n") ?? 0); var sigma = Dn(pl, "sigma");
        // TL-21: hệ trục (X Bắc – VN-2000 hoặc x Đông) + σ độ nghiêng / hướng
        var xn = pl.TryGetProperty("xNorth", out var xv) && xv.ValueKind == JsonValueKind.True;
        string ax = xn ? "X" : "x", ay = xn ? "Y" : "y";
        var sT = Dn(pl, "sigmaTiltRatio"); var sD = Dn(pl, "sigmaDirectionDeg");
        string Sg(double v, int dp) => (v < 0 ? " − " : " + ") + N(Math.Abs(v), dp);
        string Trend(double v, string axis) => Math.Abs(v) < 1e-9 ? L($"không đổi theo trục {axis}", $"constant along the {axis} axis")
            : v > 0 ? L($"tăng {N(v, 3)} mm mỗi mét theo chiều dương trục {axis}", $"increases {N(v, 3)} mm per metre along +{axis}")
                    : L($"giảm {N(-v, 3)} mm mỗi mét theo chiều dương trục {axis}", $"decreases {N(-v, 3)} mm per metre along +{axis}");
        yield return new ParagraphBlock(L("Mặt phẳng lún khớp theo bình phương nhỏ nhất qua các mốc – tách phần lún đều và phần lún nghiêng của công trình:",
            "Settlement plane fitted by least squares through the marks – separates uniform settlement from tilt:"));
        yield return new ParagraphBlock($"s = {N(a, 3)}{Sg(b, 4)}·{ax}{Sg(c, 4)}·{ay}        " + (xn
            ? L("(s: độ lún, mm; X, Y: tọa độ mốc, m – X hướng Bắc, Y hướng Đông, VN-2000)", "(s: settlement, mm; X, Y: mark coordinates, m – X North, Y East, VN-2000)")
            : L("(s: độ lún, mm; x, y: tọa độ mốc, m – x hướng Đông, y hướng Bắc)", "(s: settlement, mm; x, y: mark coordinates, m – x East, y North)")));
        yield return Kv(
            (xn ? L("Theo trục X (Bắc)", "Along X (North)") : L("Theo trục x (Đông)", "Along x (East)"), L("Độ lún ", "Settlement ") + Trend(b, ax)),
            (xn ? L("Theo trục Y (Đông)", "Along Y (East)") : L("Theo trục y (Bắc)", "Along y (North)"), L("Độ lún ", "Settlement ") + Trend(c, ay)),
            (L("Độ nghiêng của mặt lún", "Tilt of the settlement plane"), grad < 1e-9 ? L("Không nghiêng (lún đều)", "No tilt (uniform settlement)")
                : $"√(b² + c²) = {N(grad, 3)}" + (sT is { } st ? $" ± {N(st * 1000, 3)}" : "") + $" mm/m ≈ 1/{N(1000 / grad, 0)} (θ = {N(Math.Atan(grad / 1000) * 180 / Math.PI, 4)}°)"),
            (L("Hướng lún nhiều hơn", "Direction of greater settlement"), dir is { } d && double.IsFinite(d) ? $"{Compass(d)} – {L("phương vị", "azimuth")} {N(d, 1)}°" + (sD is { } sd ? $" ± {N(sd, 1)}°" : "") + " "
                + L("(tính từ hướng Bắc theo chiều kim đồng hồ)", "(from North, clockwise)") : "—"),
            (L("Lún trung bình / lớn nhất", "Mean / maximum settlement"), $"{N(Dn(pl, "meanValue"), 1)} mm / {N(Dn(pl, "maxValue"), 1)} mm " + L($"(mốc {Sx(pl, "maxPoint")})", $"(mark {Sx(pl, "maxPoint")})")),
            (L("Sai lệch các mốc so với mặt phẳng", "Deviation of marks from the plane"), sigma is { } sg ? $"σ = ±{N(sg, 2)} mm ({n} {L("mốc", "marks")}, {L("bậc dư", "redundancy")} {n - 3}); " +
                L($"mốc lệch quá ±{N(2.5 * sg, 1)} mm (≈ 2,5σ) là lún cục bộ hoặc nghi số đo", $"marks beyond ±{N(2.5 * sg, 1)} mm (≈ 2.5σ) indicate local settlement or suspect readings")
                : L($"{n} mốc – mặt phẳng đi qua đúng các mốc, không có độ dư", $"{n} marks – the plane passes exactly through the marks, no redundancy")));
        yield return new ParagraphBlock(xn
            ? L("Hệ số a là độ lún của mặt phẳng tại gốc tọa độ (X = 0, Y = 0) – chỉ là hằng số của phương trình; hướng tính theo hệ trục đã chọn: X hướng Bắc, Y hướng Đông (VN-2000).",
                "Coefficient a is the plane's settlement at the coordinate origin (X = 0, Y = 0) – only an equation constant; the direction uses the selected axes: X North, Y East (VN-2000).")
            : L("Hệ số a là độ lún của mặt phẳng tại gốc tọa độ (x = 0, y = 0) – chỉ là hằng số của phương trình; hướng tính theo hệ trục đã chọn: x hướng Đông, y hướng Bắc.",
                "Coefficient a is the plane's settlement at the coordinate origin (x = 0, y = 0) – only an equation constant; the direction uses the selected axes: x East, y North."), "note");
    }

    private static string Ratio(double? v) => v is { } s ? (Math.Abs(s) < 1e-12 ? "0" : $"{(s < 0 ? "−" : "")}1/{N(1 / Math.Abs(s), 0)}") : "—";

    /// <summary>TR-03: số cặp lún lệch in tối đa trong một báo cáo (bảng dài hơn – hàng trăm trang); màn hình và API trả đủ.</summary>
    public const int PrintPairsMax = 2000;
    /// <summary>TR-03: số đường tối đa trên một đồ thị báo cáo – nhiều mốc hơn thì thêm đồ thị (không bỏ mốc).</summary>
    public const int ChartSeriesMax = 12;

    public static ReportDocument FcSpatial(object result, string name, DateTimeOffset now, string? promo)
    {
        var r = J(result);
        // TR-03: in đủ cặp lún lệch (trước chỉ 30 cặp, không báo). Bảng in rất dài (> PrintPairsMax cặp – hàng trăm trang) → in các cặp lớn nhất và GHI RÕ tổng số.
        var allDiff = Arr(r, "differential").ToList();
        var shownDiff = allDiff.Take(PrintPairsMax).ToList();
        var rows = new TableBlock(L("Lún theo mốc", "Settlement by mark"), [L("Mốc", "Mark"), "x", "y", L("Cách mép (m)", "Offset (m)"), L("Ngày", "Date"), L("Lún (mm)", "Settlement (mm)"), L("Tốc độ (mm/ngày)", "Rate (mm/day)")],
            [.. Arr(r, "rows").Select(x => new object?[] { Sx(x, "code"), Dn(x, "x"), Dn(x, "y"), Dn(x, "offset"), x.TryGetProperty("at", out var a) && a.ValueKind == JsonValueKind.String ? Dt(a.GetDateTimeOffset()) : "—", Dn(x, "value"), Dn(x, "ratePerDay") })], [1, 2, 3, 5, 6]);
        var diff = new TableBlock(L("Lún lệch giữa các cặp mốc (độ dốc dây cung lớn nhất)", "Differential settlement between mark pairs (largest chord slopes)"),
            [L("Mốc A", "Mark A"), L("Mốc B", "Mark B"), L("Khoảng cách (m)", "Distance (m)"), L("Lún lệch (mm)", "Differential (mm)"), L("Độ dốc dây cung Δs/L", "Chord slope Δs/L"),
             L("Biến dạng góc β = Δs/L − ω", "Angular distortion β = Δs/L − ω")],
            [.. shownDiff.Select(d => new object?[] { Sx(d, "a"), Sx(d, "b"), Dn(d, "l"), Dn(d, "delta"), Ratio(Dn(d, "slope")), Ratio(Dn(d, "angularDistortion")) })], [2, 3],
            L("ω – nghiêng cứng của mặt phẳng lún dọc cặp mốc; β – phần lún lệch còn lại sau khi trừ nghiêng cứng (TL-22).",
              "ω – rigid tilt of the settlement plane along the pair; β – differential settlement remaining after removing the rigid tilt (TL-22).")
            + (allDiff.Count > shownDiff.Count ? L($" In {shownDiff.Count:N0} cặp có độ dốc lớn nhất trên tổng {allDiff.Count:N0} cặp; đầy đủ trên màn hình kết quả.",
                $" Printing the {shownDiff.Count:N0} steepest pairs of {allDiff.Count:N0}; all pairs are on the result screen.") : ""));
        var blocks = new List<Block> { rows, diff };
        if (r.TryGetProperty("planeEpoch", out var pe) && pe.ValueKind == JsonValueKind.String)
        {
            var ex = Arr(r, "planeExcluded").Select(x => x.GetString()).Where(x => !string.IsNullOrEmpty(x)).ToList();
            blocks.Add(new ParagraphBlock(L($"Mặt phẳng lún và lún lệch tính ở kỳ đo chung {Dt(pe.GetDateTimeOffset())}", $"Settlement plane and differential settlement computed at the common epoch {Dt(pe.GetDateTimeOffset())}")
                + (ex.Count > 0 ? L($"; loại các mốc không đo ở kỳ này: {string.Join(", ", ex)}.", $"; marks not measured at this epoch excluded: {string.Join(", ", ex)}.") : "."), "note"));
        }
        if (r.TryGetProperty("plane", out var pl) && pl.ValueKind == JsonValueKind.Object) blocks.AddRange(PlaneBlocks(pl));
        // TR-03: mọi mốc (trước chỉ 12 mốc đầu) – chia nhiều đồ thị, mỗi đồ thị ≤ ChartSeriesMax đường để đọc được
        var histAll = Arr(r, "history").Select(h => new ChartExtraSeries(Sx(h, "code") ?? "", [.. Arr(h, "points").Select(p => new ChartPoint(Tt(p, "t"), Dn(p, "v")))])).ToList();
        var groups = histAll.Chunk(ChartSeriesMax).ToList();
        var charts = new List<Block>();
        for (var gi = 0; gi < Math.Max(1, groups.Count); gi++)
            charts.Add(new ChartBlock(L("Lún theo thời gian từng mốc", "Settlement history per mark") + (groups.Count > 1 ? $" ({gi + 1}/{groups.Count})" : ""), "mm", "", [], null)
                { Extra = groups.Count > 0 ? [.. groups[gi]] : [] });
        return Doc("TOOLS_LUN_KHONG_GIAN", L("Phân tích lún theo mốc", "Settlement analysis by mark"), name, now,
        [
            Sec("KET_QUA", L("Kết quả", "Results"), [.. blocks]),
            Sec("BIEU_DO", L("Biểu đồ", "Charts"), [.. charts]),
            Sec("DANH_GIA", L("Nhận xét", "Notes"), [.. Arr(r, "notes").Select(n => Para(n.GetString() ?? "")), Para(Sx(r, "caution") ?? ""), Expert()]),
        ], promo);
    }
}
