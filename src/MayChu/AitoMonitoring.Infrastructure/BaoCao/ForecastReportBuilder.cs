using System.Globalization;
using System.Text.Json;
using AitoMonitoring.Domain.Forecast;
using AitoMonitoring.Domain.Reporting;
using AitoMonitoring.Domain.Tools;
using AitoMonitoring.Infrastructure.Persistence;

namespace AitoMonitoring.Infrastructure.BaoCao;

/// <summary>
/// Báo cáo một lần dự báo (Đợt 1: Asaoka R02 – ICD §9): siêu dữ liệu dự án/điểm, cửa sổ + Δt, phương trình, bảng cặp (kiểm toán), đồ thị Asaoka 45°,
/// lún – thời gian (đo / dự báo), kiểm định cuốn chiếu, trạng thái kiểm định + phê duyệt, cảnh báo và giới hạn. Phân biệt rõ số đo, số nội suy,
/// hệ số tính toán, dự báo và giả định. Không ghi đè: mỗi báo cáo gắn model_version_id + run_id + fingerprint snapshot.
/// </summary>
public static class ForecastReportBuilder
{
    private static string L(string vi, string en) => Lx.T(vi, en);
    private static CultureInfo Cu => CultureInfo.GetCultureInfo(Lx.En ? "en-US" : "vi-VN");
    private static string N(double? v, int dp = 2) => v is { } x && double.IsFinite(x) ? x.ToString("N" + dp, Cu) : "—";
    private static string Dt(DateTimeOffset t, TimeZoneInfo tz) => TimeZoneInfo.ConvertTime(t, tz).ToString(Lx.En ? "yyyy-MM-dd HH:mm" : "dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
    private static double? D(JsonElement e, string p) => e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
    private static DateTimeOffset? T(JsonElement e, string p) => e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetDateTimeOffset() : null;

    public static ReportDocument Asaoka(Project project, string? customer, ModelVersion m, ForecastRun run, string measurementCode, string? pointCode, DateTimeOffset now)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(project.Timezone);
        var res = m.Result.RootElement; var fit = res.GetProperty("fit"); var val = res.GetProperty("validation"); var outs = run.Outputs.RootElement;
        var step = m.Params.RootElement.GetProperty("stepDays").GetDouble();
        var kv = new KeyValueBlock([
            new(L("Bài toán", "Problem"), L("Dự báo lún nền đắp trên đất yếu – phương pháp Asaoka (1978), bản R02", "Settlement forecast of an embankment on soft ground – Asaoka (1978), R02")),
            new(L("Điểm / phép đo", "Point / measurement"), $"{pointCode ?? "—"} / {measurementCode}"),
            new(L("Cửa sổ phân tích (giai đoạn giữ tải)", "Analysis window (load-holding stage)"), $"{Dt(m.WindowFrom, tz)} → {Dt(m.WindowTo, tz)}"),
            new(L("Bước thời gian Δt", "Time step Δt"), $"{N(step, 2)} {L("ngày", "days")}"),
            new(L("Phiên bản thuật toán", "Algorithm version"), m.AlgorithmVersion),
            new(L("Mã mô hình / lần dự báo", "Model / run id"), $"{m.ModelId} / {run.RunId}"),
            new(L("Snapshot dữ liệu", "Data snapshot"), $"{Dt(m.DataCutoff, tz)} · {m.InputFingerprint[..16]}…"),
            new(L("Trạng thái kiểm định", "Validation status"), ForecastStatus.Label(m.ValidStatus)),
            new(L("Phê duyệt kỹ thuật", "Engineering approval"), m.ApprovalStatus == ApprovalStatuses.Approved ? L($"ĐÃ DUYỆT – {Dt(m.ApprovedAt!.Value, tz)}", $"APPROVED – {Dt(m.ApprovedAt!.Value, tz)}")
                : m.ApprovalStatus == ApprovalStatuses.Rejected ? L("TỪ CHỐI", "REJECTED") : L("CHƯA DUYỆT", "NOT APPROVED")),
            new(L("Trạng thái lần dự báo", "Forecast status"), ForecastStatus.Label(run.Status)),
        ]);
        var eq = new KeyValueBlock([
            new(L("Phương trình", "Equation"), $"S(k) = {N(D(fit, "beta0"), 4)} + {N(D(fit, "beta1"), 6)}·S(k−1)"),
            new(L("β1 (khoảng tin cậy 95 %)", "β1 (95 % confidence)"), $"{N(D(fit, "beta1"), 6)} [{N(D(fit, "beta1Lo"), 6)}; {N(D(fit, "beta1Hi"), 6)}]"),
            new(L("Lún cuối ước tính S∞ = β0/(1−β1)", "Estimated final settlement S∞ = β0/(1−β1)"), $"{N(D(fit, "sInf"))} ± {N(D(fit, "sInfSigma"))} mm"),
            new(L("Lún hiện tại S_n (lần đo thật cuối)", "Current settlement S_n (last real reading)"), $"{N(D(fit, "sn"))} mm – {(T(fit, "tn") is { } tn ? Dt(tn, tz) : "—")}"),
            new(L("Lún còn lại S∞ − S_n", "Remaining settlement S∞ − S_n"), $"{N(D(fit, "remaining"))} mm"),
            new(L("Tỷ lệ theo mô hình S_n/S∞", "Model ratio S_n/S∞"), D(fit, "ratio") is { } r ? $"{N(r * 100, 1)} % ({L("không phải độ cố kết U khi chưa chứng minh cùng mốc tải", "not the degree of consolidation U unless the same load stage is proven")})" : "—"),
            new(L("R² hồi quy cặp · số cặp · nút nội suy", "Pair regression R² · pairs · interpolated nodes"),
                $"{N(D(fit, "r2"), 4)} · {fit.GetProperty("pairs").GetArrayLength()} · {fit.GetProperty("resampledCount").GetInt32()}"),
        ]);
        var pairs = fit.GetProperty("pairs").EnumerateArray().ToList();
        var pairTable = new TableBlock(L("Bảng kiểm toán cặp (S(k−1), S(k))", "Pair audit table (S(k−1), S(k))"),
            ["k", L("Ngày k−1", "Date k−1"), L("Ngày k", "Date k"), "S(k−1) (mm)", "S(k) (mm)", "Ŝ(k) (mm)", L("Phần dư (mm)", "Residual (mm)"), L("Nguồn", "Source")],
            [.. pairs.Select(p => new object?[] { (long)p.GetProperty("k").GetInt32(), Dt(p.GetProperty("tPrev").GetDateTimeOffset(), tz), Dt(p.GetProperty("t").GetDateTimeOffset(), tz),
                N(D(p, "sPrev")), N(D(p, "s")), N(D(p, "fit")), N(D(p, "residual"), 3), p.GetProperty("resampled").GetBoolean() ? L("NỘI SUY", "INTERPOLATED") : L("đo thật", "measured") })],
            [0, 3, 4, 5, 6], L("Ŝ(k) = β0 + β1·S(k−1). Giá trị NỘI SUY không phải số đo gốc.", "Ŝ(k) = β0 + β1·S(k−1). INTERPOLATED values are not original readings."));
        double lo = pairs.Count > 0 ? pairs.Min(p => Math.Min(D(p, "sPrev")!.Value, D(p, "s")!.Value)) : 0, hi = pairs.Count > 0 ? pairs.Max(p => Math.Max(D(p, "sPrev")!.Value, D(p, "s")!.Value)) : 1;
        if (D(fit, "sInf") is { } si && si > hi && si < hi + 3 * (hi - lo + 1)) hi = si;
        double b0 = D(fit, "beta0") ?? 0, b1 = D(fit, "beta1") ?? 0;
        var asa = new ChartBlock(L("Đồ thị Asaoka S(k) theo S(k−1)", "Asaoka plot S(k) versus S(k−1)"), "mm", L("Cặp đo", "Pairs"),
            [.. pairs.Select(p => ChartPoint.Num(D(p, "sPrev")!.Value, D(p, "s")))], L("Giao điểm đường hồi quy với đường 45° là S∞.", "The regression meets the 45° line at S∞."))
        {
            XName = "S(k−1) (mm)", YName = "S(k)", Markers = true,
            Extra = [new ChartExtraSeries(L("Hồi quy", "Regression"), [ChartPoint.Num(lo, b0 + b1 * lo), ChartPoint.Num(hi, b0 + b1 * hi)]),
                     new ChartExtraSeries(L("Đường 45°", "45° line"), [ChartPoint.Num(lo, lo), ChartPoint.Num(hi, hi)], true)],
        };
        var nodes = fit.GetProperty("nodes").EnumerateArray().Where(n => n.GetProperty("s").ValueKind == JsonValueKind.Number && !n.GetProperty("resampled").GetBoolean()).ToList();
        var series = run.Series.RootElement.EnumerateArray().ToList();
        var extra = new List<ChartExtraSeries>
        {
            new(L("Dự báo (neo tại S_n)", "Forecast (anchored at S_n)"),
                [new ChartPoint(run.OriginAt, D(outs, "originSettlementMm")), .. series.Select(p => new ChartPoint(p.GetProperty("t").GetDateTimeOffset(), D(p, "value")))], true),
        };
        if (series.Any(p => D(p, "lower") is not null))
        {
            extra.Add(new(L("Cận dưới 90 %", "Lower 90 %"), [.. series.Select(p => new ChartPoint(p.GetProperty("t").GetDateTimeOffset(), D(p, "lower")))], true));
            extra.Add(new(L("Cận trên 90 %", "Upper 90 %"), [.. series.Select(p => new ChartPoint(p.GetProperty("t").GetDateTimeOffset(), D(p, "upper")))], true));
        }
        var time = new ChartBlock(L("Lún tích lũy theo thời gian – đo và dự báo", "Cumulative settlement versus time – measured and forecast"), "mm", L("Lún đo (nút lưới, đo thật)", "Measured (grid nodes, real readings)"),
            [.. nodes.Select(n => new ChartPoint(n.GetProperty("t").GetDateTimeOffset(), D(n, "s")))],
            L("Nét đứt: dự báo; khoảng dự báo chỉ vẽ khi độ phủ đã được hiệu chỉnh theo tiêu chí kỹ sư.", "Dashed: forecast; the interval is drawn only when its coverage is calibrated against the engineer's criteria."))
            { YName = L("Độ lún", "Settlement"), Extra = extra };
        var fcTable = new TableBlock(L("Chuỗi dự báo", "Forecast series"), [L("Thời điểm", "Time"), L("Bước", "Step"), L("Lún dự báo (mm)", "Forecast (mm)"), L("Cận dưới (mm)", "Lower (mm)"), L("Cận trên (mm)", "Upper (mm)"), L("Ghi chú", "Note")],
            [.. series.Select(p => new object?[] { Dt(p.GetProperty("t").GetDateTimeOffset(), tz), N(D(p, "stepsAhead"), 0), N(D(p, "value")), N(D(p, "lower")), N(D(p, "upper")),
                p.GetProperty("outOfScope").GetBoolean() ? L("ngoài thời hạn đã kiểm định", "outside the validated horizon") : "" })], [1, 2, 3, 4]);
        var valTable = new TableBlock(L("Kiểm định cuốn chiếu (ngoài mẫu) và mô hình đối chứng", "Rolling-origin validation (out of sample) and baseline"),
            ["h", "n", "MAE (mm)", "RMSE (mm)", "Bias (mm)", L("RMSE đối chứng (mm)", "Baseline RMSE (mm)")],
            [.. val.GetProperty("byHorizon").EnumerateArray().Select(h => new object?[] { (long)h.GetProperty("h").GetInt32(), (long)h.GetProperty("n").GetInt32(), N(D(h, "mae"), 3), N(D(h, "rmse"), 3), N(D(h, "bias"), 3), N(D(h, "baselineRmse"), 3) })],
            [0, 1, 2, 3, 4, 5], L("Đối chứng = giữ giá trị đo gần nhất. Không dùng R² một mình làm tiêu chí chấp nhận.", "Baseline = keep the last reading. R² alone is not an acceptance criterion."));
        var warnings = res.GetProperty("warnings").EnumerateArray().Select(w => w.GetProperty("message").GetString() ?? "")
            .Concat(run.Warnings.RootElement.EnumerateArray().Select(w => w.GetProperty("message").GetString() ?? ""))
            .Concat(res.GetProperty("acceptanceReasons").EnumerateArray().Select(x => x.GetString() ?? "")).Where(s => s.Length > 0).Distinct().ToList();
        var notes = new List<Block>(warnings.Select(w => (Block)new ParagraphBlock(w, "note")))
        {
            new ParagraphBlock(L("Phân biệt: số đo (ClickHouse, qua Cổng QA) · giá trị NỘI SUY (nếu có, gắn cờ) · hệ số tính toán · dự báo (nét đứt) · giả định (giữ nguyên tải trong giai đoạn).",
                "Distinguished: readings (via the QA gate) · INTERPOLATED values (flagged, if any) · computed coefficients · forecast (dashed) · assumptions (constant load during the stage).")),
            new ParagraphBlock(L("Công thức Cv từ β1 chưa hiển thị (chưa đối chiếu bản gốc Asaoka 1978). Không tự kết luận đủ điều kiện dỡ tải, nghiệm thu nền hoặc an toàn công trình.",
                "Cv from β1 is not reported (not yet checked against Asaoka 1978). No conclusion on unloading, ground acceptance or safety is drawn."), "note"),
            new ParagraphBlock(L("Kết quả là ước lượng thống kê từ số liệu quan trắc – cần kỹ sư có thẩm quyền đánh giá trước khi dùng cho quyết định kỹ thuật.",
                "These are statistical estimates from monitoring data – they must be reviewed by an authorised engineer before any technical decision."), "expert"),
        };
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, tz).DateTime);
        var period = new ResolvedPeriod("FORECAST", today, today.AddDays(1), now, now, now, true, L("Lần dự báo", "Forecast run"), project.Timezone);
        return new ReportDocument("DU_BAO_ASAOKA", L("Dự báo lún – Asaoka R02", "Settlement forecast – Asaoka R02"), project.Code, project.Name, customer, period, now, run.CreatedAt, "STANDARD",
        [
            new ReportSection("THONG_TIN", L("Thông tin và truy nguyên", "Information and traceability"), SectionStatus.HasData, [kv]),
            new ReportSection("KET_QUA", L("Kết quả mô hình", "Model results"), SectionStatus.HasData, [eq, asa, time]),
            new ReportSection("DU_BAO", L("Dự báo", "Forecast"), SectionStatus.HasData, [fcTable]),
            new ReportSection("KIEM_DINH", L("Kiểm định", "Validation"), SectionStatus.HasData, [valTable]),
            new ReportSection("CAP", L("Bảng kiểm toán cặp", "Pair audit table"), SectionStatus.HasData, [pairTable]),
            new ReportSection("GIOI_HAN", L("Cảnh báo, giả định và giới hạn", "Warnings, assumptions and limits"), SectionStatus.HasData, notes),
        ], []) { En = Lx.En };
    }
}
