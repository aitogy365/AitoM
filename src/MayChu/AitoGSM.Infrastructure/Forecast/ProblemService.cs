using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AitoGSM.Domain.Access;
using AitoGSM.Domain.Forecast;
using AitoGSM.Domain.Tools;
using AitoGSM.Infrastructure.Analytics;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Infrastructure.Forecast;

public sealed record AlgoDef(string Code, string Name, bool Enabled, string? Reason, string[] Drivers);
public sealed record ProblemDef(string Code, string Name, string Group, string[] Targets, string[] Drivers, AlgoDef[] Algorithms, string[] Analyses);

public sealed record ModelRequest(string Problem, string Algorithm, Guid TargetMeasurementId, Dictionary<string, Guid>? Drivers, DateTimeOffset? From, DateTimeOffset? To,
    double ValidationHorizonDays = 30, int HDegree = 3, int Harmonics = 2, bool Trend = true, AcceptanceCriteria? Acceptance = null, double ToleranceDays = 1);
public sealed record DriverScenario(string Kind, double? Value = null, List<ScenarioPoint>? Points = null);
public sealed record ScenarioPoint(DateTimeOffset T, double V);
public sealed record RunRequest(double HorizonDays, double? StepDays, Dictionary<string, DriverScenario>? Drivers);

/// <summary>
/// Dịch vụ bài toán dùng chung cho 5 module (G0-TONG/02 §3): danh mục bài toán → mục tiêu/điều khiển theo VAI TRÒ chuỗi → thuật toán (bật / chưa kích hoạt
/// có lý do – Q-09, Q-10) → mô hình bất biến (snapshot cutoff + fingerprint mục tiêu và điều khiển) → lần dự báo theo kịch bản điều khiển.
/// Đơn vị hiển thị theo vai trò: lún/chuyển vị mm; mực nước/cao độ/cột nước m; áp lực kPa; nhiệt độ °C; mưa mm.
/// </summary>
public sealed class ProblemService(AitoDbContext db, AnalyticsService analytics, ForecastService asaoka, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };
    private static string L(string vi, string en) => Lx.T(vi, en);

    private static AlgoDef[] Disabled() =>
    [
        new("GPR", "Gaussian Process", false, L("Chưa kích hoạt (Q-09): chỉ bật khi có dữ liệu thật đủ dài và mô hình đối chứng/ARX chứng minh chưa đủ.", "Not enabled (Q-09): only when long real data exist and the baseline/ARX is shown insufficient."), []),
        new("XGBOOST", "XGBoost / LightGBM", false, L("Chưa kích hoạt (Q-09): cần nền học máy (ML.NET/ONNX hoặc dịch vụ Python) và dữ liệu đủ lớn.", "Not enabled (Q-09): needs an ML runtime (ML.NET/ONNX or a Python service) and large data."), []),
        new("LSTM", "LSTM / GRU / CNN-LSTM", false, L("Chưa kích hoạt (Q-09): mô hình học sâu chỉ chọn khi cải thiện ngoài mẫu có ý nghĩa so với đối chứng.", "Not enabled (Q-09): deep models only when out-of-sample gains over baselines are significant."), []),
        new("TRANSFORMER", "Transformer", false, L("Chưa kích hoạt (Q-09).", "Not enabled (Q-09)."), []),
        new("PHYSICS", L("Mô hình vật lý / FEM / lai", "Physics / FEM / hybrid"), false, L("Không kích hoạt (Q-10): cần ground model, hình học, điều kiện biên và tham số đã kiểm chứng.", "Not enabled (Q-10): needs a verified ground model, geometry, boundary conditions and parameters."), []),
    ];

    public static IReadOnlyList<ProblemDef> Catalog() =>
    [
        new("SETTLEMENT_EMBANKMENT", L("Lún nền đắp trên đất yếu", "Embankment settlement on soft ground"), "LUN", ["SETTLEMENT", "MARK_ELEVATION"], ["EMBANKMENT_HEIGHT", "GROUNDWATER", "LOAD"],
            [new("ASAOKA", "Asaoka (R02)", true, null, []), new(Asymptotic.Hyperbolic, L("Hyperbol", "Hyperbolic"), true, null, []), new(Asymptotic.Exponential, L("Hàm mũ", "Exponential"), true, null, []),
             new(Asymptotic.Gompertz, "Gompertz", true, null, []), new(Arx.Code, "ARX", true, null, ["EMBANKMENT_HEIGHT", "GROUNDWATER"]), new(Kalman.Code, "Kalman", true, null, []), .. Disabled()],
            ["SNAPSHOT", "LAG"]),
        new("SETTLEMENT_STRUCTURE", L("Lún công trình (nhà, nhà máy, móng thiết bị, bồn, silo)", "Structure settlement (buildings, plants, foundations, tanks, silos)"), "LUN", ["SETTLEMENT", "MARK_ELEVATION"], ["LOAD", "GROUNDWATER"],
            [new(Asymptotic.Hyperbolic, L("Hyperbol", "Hyperbolic"), true, null, []), new(Asymptotic.Exponential, L("Hàm mũ", "Exponential"), true, null, []), new(Asymptotic.Gompertz, "Gompertz", true, null, []),
             new(Arx.Code, "ARX / ARIMAX", true, null, ["LOAD", "GROUNDWATER"]), new(Kalman.Code, L("Không gian trạng thái / Kalman", "State space / Kalman"), true, null, []), .. Disabled()],
            ["SNAPSHOT", "LAG"]),
        new("SETTLEMENT_EXCAVATION", L("Lún quanh hố đào sâu", "Settlement around a deep excavation"), "LUN", ["SETTLEMENT", "MARK_ELEVATION"], ["EXCAVATION_DEPTH", "GROUNDWATER", "WALL_DISP"],
            [new(Arx.Code, L("Hồi quy động theo giai đoạn đào (ARX)", "Staged dynamic regression (ARX)"), true, null, ["EXCAVATION_DEPTH", "GROUNDWATER"]), new(Kalman.Code, "Kalman", true, null, []),
             new(Asymptotic.Hyperbolic, L("Hyperbol", "Hyperbolic"), true, null, []), new(Asymptotic.Exponential, L("Hàm mũ", "Exponential"), true, null, []),
             new("EMPIRICAL_PROFILE", "Peck / Clough & O'Rourke / Hsieh & Ou", false, L("CHƯA ĐỦ ĐIỀU KIỆN (Q-12): chưa có bản gốc để đối chiếu hệ số và miền áp dụng.", "NOT ELIGIBLE (Q-12): originals not yet available to verify coefficients and scope."), []), .. Disabled()],
            ["SNAPSHOT", "PROFILE", "LAG"]),
        new("DAM_DISPLACEMENT", L("Chuyển vị đập (HST)", "Dam displacement (HST)"), "DAP", ["DISP_X", "DISP_Y", "DISP_Z"], ["RESERVOIR_UP", "AIR_TEMP", "CONCRETE_TEMP", "RESERVOIR_DOWN"],
            [new(Hydrostatic.Hst, "HST", true, null, ["RESERVOIR_UP"]), new(Hydrostatic.Htt, "HTT", true, null, ["RESERVOIR_UP", "AIR_TEMP|CONCRETE_TEMP"]), new(Hydrostatic.HstDynamic, L("HST động (độ trễ τ)", "Dynamic HST (lag τ)"), true, null, ["RESERVOIR_UP"]),
             new(Arx.Code, "ARX", true, null, ["RESERVOIR_UP"]), new(Kalman.Code, L("Không gian trạng thái (A06, thử nghiệm)", "State space (A06, experimental)"), true, null, ["RESERVOIR_UP"]), .. Disabled()],
            ["LAG"]),
        new("DAM_SEEPAGE", L("Thấm và áp lực nước lỗ rỗng", "Seepage and Pore Water Pressure"), "DAP", ["PORE_PRESSURE", "HEAD", "GROUNDWATER"], ["RESERVOIR_UP", "RESERVOIR_DOWN", "RAIN"],
            [new(Arx.Code, "ARX / ARIMAX (M01)", true, null, ["RESERVOIR_UP"]), new(Kalman.Code, "Kalman (M02)", true, null, ["RESERVOIR_UP"]), new(Hydrostatic.Hst, "HST", true, null, ["RESERVOIR_UP"]),
             new(Hydrostatic.HstDynamic, L("HST động (độ trễ τ)", "Dynamic HST (lag τ)"), true, null, ["RESERVOIR_UP"]), .. Disabled()],
            ["GRADIENT", "LAG"]),
    ];

    /// <summary>Đơn vị hiển thị theo vai trò.</summary>
    public static string DisplayUnit(string role) => role switch
    {
        "SETTLEMENT" or "DISP_X" or "DISP_Y" or "DISP_Z" or "WALL_DISP" or "RAIN" => "mm",
        "PORE_PRESSURE" or "BAROMETRIC" => "kPa",
        "AIR_TEMP" or "CONCRETE_TEMP" => "°C",
        _ => "m",
    };

    /// <summary>Đọc chuỗi theo vai trò (qua Cổng QA, cutoff), đổi về đơn vị hiển thị × dấu. MARK_ELEVATION làm mục tiêu lún → chuyển lún (cần baseline).</summary>
    public async Task<(List<ObsPoint> Points, string Role, string Unit, string Fp)> RoleSeriesAsync(Guid projectId, Guid measurementId, DateTimeOffset from, DateTimeOffset to,
        DateTimeOffset cutoff, bool asSettlement, CancellationToken ct)
    {
        var role = await db.SeriesRoleSet.AsNoTracking().Where(r => r.MeasurementId == measurementId && r.ProjectId == projectId && r.SupersededAt == null)
            .OrderByDescending(r => r.EffectiveFrom).FirstOrDefaultAsync(ct) ?? throw new ForecastException("MISSING_ROLE", L("Phép đo chưa được gắn vai trò chuỗi.", "The measurement has no series role."));
        if (asSettlement && role.Role is "SETTLEMENT" or "MARK_ELEVATION")
        {
            var s = await asaoka.SeriesAsync(projectId, measurementId, from, to, cutoff, ct);
            return ([.. s.Points], "SETTLEMENT", "mm", s.Fingerprint);
        }
        var (pts, unit, _, _, _) = await analytics.SeriesAsync(projectId, measurementId, from, to, cutoff, new AnalysisParams(), ct);
        var disp = DisplayUnit(role.Role);
        var units = await db.Units.AsNoTracking().Where(u => u.Code == unit || u.Code == disp).ToListAsync(ct);
        var src = units.FirstOrDefault(u => u.Code == unit) ?? throw new ForecastException("INVALID_UNIT", $"{unit}");
        var dst = units.FirstOrDefault(u => u.Code == disp && u.Dimension == src.Dimension) ?? src; // khác thứ nguyên (vd. GROUNDWATER kPa) → giữ đơn vị gốc
        var outp = pts.Where(p => p.Included && p.Value is { } v && double.IsFinite(v)).OrderBy(p => p.MeasuredAt)
            .Select(p => new ObsPoint(p.MeasuredAt, role.Sign * ((p.Value!.Value * src.ToSiFactor + src.ToSiOffset - dst.ToSiOffset) / dst.ToSiFactor))).ToList();
        var fp = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", outp.Select(o => $"{o.T.UtcTicks}|{o.V:R}")) + $"|{role.Role}|{role.Sign}|{dst.Code}")));
        return (outp, role.Role, dst.Code, fp);
    }

    private static string DriverKey(string algo, string role) => algo is Hydrostatic.Hst or Hydrostatic.Htt or Hydrostatic.HstDynamic
        ? role == "RESERVOIR_UP" ? Hydrostatic.H : role is "AIR_TEMP" or "CONCRETE_TEMP" ? Hydrostatic.Temp : role : role;

    private async Task<(SeriesSet Data, string TargetRole, string Unit, string Fp, Dictionary<string, Guid> Drivers)> LoadAsync(Guid projectId, ModelRequest r, ProblemDef p, AlgoDef a,
        DateTimeOffset from, DateTimeOffset to, DateTimeOffset cutoff, CancellationToken ct)
    {
        var settle = p.Group == "LUN";
        var (y, role, unit, fp) = await RoleSeriesAsync(projectId, r.TargetMeasurementId, from, to, cutoff, settle, ct);
        if (!settle && !p.Targets.Contains(role)) throw new ForecastException("INVALID_TARGET", L($"Vai trò {role} không phải mục tiêu của bài toán này ({string.Join(", ", p.Targets)}).", $"Role {role} is not a target of this problem ({string.Join(", ", p.Targets)})."));
        var drivers = new Dictionary<string, IReadOnlyList<ObsPoint>>(); var used = new Dictionary<string, Guid>(); var fps = new StringBuilder(fp);
        // điều khiển: lấy từ yêu cầu, thiếu thì tự chọn phép đo DUY NHẤT có vai trò đó trong dự án
        var need = a.Drivers.SelectMany(d => d.Split('|').Take(1)).ToList();
        foreach (var (k, v) in r.Drivers ?? []) if (!need.Contains(k)) need.Add(k);
        foreach (var dr in need)
        {
            Guid? mid = r.Drivers is not null && r.Drivers.TryGetValue(dr, out var g) ? g : null;
            if (mid is null)
            {
                var alts = a.Drivers.FirstOrDefault(d => d.Split('|').Contains(dr))?.Split('|') ?? [dr];
                var cands = await db.SeriesRoleSet.AsNoTracking().Where(x => x.ProjectId == projectId && x.SupersededAt == null && alts.Contains(x.Role)).Select(x => x.MeasurementId).Distinct().ToListAsync(ct);
                if (cands.Count == 1) mid = cands[0];
                else if (cands.Count > 1) throw new ForecastException("DRIVER_AMBIGUOUS", L($"Dự án có {cands.Count} chuỗi vai trò {dr} – chọn một.", $"The project has {cands.Count} series with role {dr} – choose one."));
                else throw new ForecastException("MISSING_DRIVER", L($"Thiếu chuỗi điều khiển vai trò {dr} (Cài đặt › Dự án › Phân tích – dự báo › Vai trò chuỗi).", $"Missing driver series with role {dr}."));
            }
            var (x, xrole, _, xfp) = await RoleSeriesAsync(projectId, mid.Value, from.AddDays(-400), to.AddDays(400) < cutoff ? to.AddDays(400) : cutoff, cutoff, false, ct);
            var key = DriverKey(a.Code, xrole);
            drivers[key] = x.Where(q => q.T <= to.AddDays(1)).ToList(); used[dr] = mid.Value; fps.Append('|').Append(xfp);
        }
        var fpAll = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(fps.ToString())));
        return (new SeriesSet(y, drivers, r.ToleranceDays), role, unit, fpAll, used);
    }

    private static ModelFitter Fitter(AlgoDef a, ModelRequest r, IEnumerable<string> driverKeys) => a.Code switch
    {
        Asymptotic.Hyperbolic or Asymptotic.Exponential or Asymptotic.Gompertz => Asymptotic.Fitter(a.Code),
        Hydrostatic.Hst or Hydrostatic.Htt or Hydrostatic.HstDynamic => Hydrostatic.Fitter(a.Code, new Hydrostatic.Options(Math.Clamp(r.HDegree, 1, 4), Math.Clamp(r.Harmonics, 0, 2))),
        Arx.Code => Arx.Fitter([.. driverKeys]),
        Kalman.Code => Kalman.Fitter([.. driverKeys], r.Trend),
        _ => throw new ForecastException("NOT_SUPPORTED", a.Code),
    };

    public async Task<ModelVersion> CreateAsync(Guid projectId, ModelRequest r, string actor, CancellationToken ct)
    {
        var p = Catalog().FirstOrDefault(x => x.Code == r.Problem) ?? throw new ForecastException("NOT_SUPPORTED", L("Bài toán không hợp lệ.", "Unknown problem."));
        var a = p.Algorithms.FirstOrDefault(x => x.Code == r.Algorithm) ?? throw new ForecastException("NOT_SUPPORTED", L("Thuật toán không thuộc bài toán.", "Algorithm not in this problem."));
        if (!a.Enabled) throw new ForecastException("ALGORITHM_DISABLED", a.Reason ?? "");
        if (a.Code == "ASAOKA") throw new ForecastException("USE_ASAOKA", L("Asaoka dùng luồng riêng (/forecast/asaoka).", "Asaoka uses its own flow (/forecast/asaoka)."));
        if (!(r.ValidationHorizonDays is > 0 and <= 365)) throw new ForecastException(ForecastCodes.StepInvalid, L("Thời hạn kiểm định 1–365 ngày.", "Validation horizon 1–365 days."));
        var cutoff = clock.GetUtcNow();
        var from = r.From ?? DateTimeOffset.UnixEpoch; var to = r.To is { } t1 && t1 < cutoff ? t1 : cutoff;
        var (data, role, unit, fp, used) = await LoadAsync(projectId, r, p, a, from, to, cutoff, ct);
        var fitter = Fitter(a, r, data.Drivers.Keys);
        var m = fitter(data, to);
        var v = ModelValidation.Rolling(fitter, data, r.ValidationHorizonDays);
        var (status, reasons) = ModelValidation.Accept(v, r.Acceptance);
        var y = Align.Clean(data.Y);
        var step = Math.Max(1, y.Count / 800);
        var result = new
        {
            fit = new { m.Code, origin = m.Origin, originValue = m.OriginValue, coefficients = m.Coefficients.Select(c => new { name = c.Name, value = c.Value }), m.Sigma, m.R2, m.N, m.Notes, drivers = m.Drivers },
            validation = v, acceptanceReasons = reasons, target = new { role, unit, points = y.Where((_, i) => i % step == 0 || i == y.Count - 1).Select(q => new { t = q.T, v = q.V }) },
            driverMeasurements = used,
        };
        var mv = new ModelVersion
        {
            ModelId = Guid.CreateVersion7(), ProjectId = projectId, Problem = p.Code, Algorithm = a.Code, AlgorithmVersion = "FC-R03-1.0.0", MeasurementId = r.TargetMeasurementId,
            WindowFrom = y.Count > 0 ? y[0].T : from, WindowTo = to > (y.Count > 0 ? y[0].T : from) ? to : from.AddDays(1),
            Params = JsonSerializer.SerializeToDocument(r with { Drivers = used, From = from, To = to }, Json), DataCutoff = cutoff, InputFingerprint = fp,
            Result = JsonSerializer.SerializeToDocument(result, Json), Acceptance = r.Acceptance is null ? null : JsonSerializer.SerializeToDocument(r.Acceptance, Json),
            ValidStatus = status, ApprovalStatus = ApprovalStatuses.Draft, CreatedBy = actor, CreatedAt = cutoff,
        };
        db.ModelVersions.Add(mv);
        await db.SaveChangesAsync(ct);
        return mv;
    }

    /// <summary>Kịch bản điều khiển: HOLD giữ giá trị cuối · LINEAR tuyến tính tới Value ở cuối thời hạn · SERIES nội suy các mốc kịch bản (giả định, ghi rõ)
    /// · CLIMATOLOGY trung bình theo ngày-trong-năm của lịch sử (chỉ cho nhiệt độ/mưa – giả định).</summary>
    private static Scenario BuildScenario(SeriesSet data, Dictionary<string, DriverScenario>? sc, DateTimeOffset origin, DateTimeOffset end, List<string> assumptions)
    {
        var fns = new Dictionary<string, Func<DateTimeOffset, double?>>();
        foreach (var (key, series) in data.Drivers)
        {
            var hist = Align.Clean(series); var last = hist.LastOrDefault(q => q.T <= origin)?.V ?? hist.LastOrDefault()?.V;
            var s = sc is not null && sc.TryGetValue(key, out var x) ? x : new DriverScenario("HOLD");
            switch (s.Kind)
            {
                case "LINEAR":
                    var target = s.Value ?? last ?? 0; var a0 = last ?? target;
                    fns[key] = t => a0 + (target - a0) * Math.Clamp((t - origin).TotalDays / Math.Max(1e-9, (end - origin).TotalDays), 0, 1);
                    assumptions.Add(L($"{key}: tăng/giảm tuyến tính {a0:0.###} → {target:0.###} tới cuối thời hạn.", $"{key}: linear {a0:0.###} → {target:0.###} to the horizon end."));
                    break;
                case "SERIES":
                    var pts = (s.Points ?? []).OrderBy(q => q.T).ToList();
                    if (pts.Count == 0) throw new ForecastException("SCENARIO_EMPTY", L($"Kịch bản chuỗi {key} trống.", $"Series scenario {key} is empty."));
                    fns[key] = t =>
                    {
                        if (t <= pts[0].T) return pts[0].V;
                        if (t >= pts[^1].T) return pts[^1].V;
                        var i = pts.FindIndex(q => q.T >= t); var f = (t - pts[i - 1].T).TotalDays / (pts[i].T - pts[i - 1].T).TotalDays;
                        return pts[i - 1].V + f * (pts[i].V - pts[i - 1].V);
                    };
                    assumptions.Add(L($"{key}: theo chuỗi kịch bản ({pts.Count} mốc, nội suy tuyến tính giữa các mốc kịch bản).", $"{key}: scenario series ({pts.Count} points, linear between scenario points)."));
                    break;
                case "CLIMATOLOGY":
                    var byDoy = hist.GroupBy(q => q.T.UtcDateTime.DayOfYear).ToDictionary(g => g.Key, g => g.Average(q => q.V!.Value));
                    if (byDoy.Count < 300) throw new ForecastException("INSUFFICIENT_DATA", L($"{key}: cần ≥ 1 năm lịch sử để lấy trung bình nhiều năm.", $"{key}: ≥ 1 year of history is needed for climatology."));
                    fns[key] = t => { var d = t.UtcDateTime.DayOfYear; for (var k = 0; k < 10; k++) { if (byDoy.TryGetValue(d - k, out var v) || byDoy.TryGetValue(d + k, out v)) return v; } return null; };
                    assumptions.Add(L($"{key}: trung bình theo ngày trong năm của lịch sử (giả định khí hậu).", $"{key}: historical day-of-year mean (climatology assumption)."));
                    break;
                default:
                    fns[key] = _ => last;
                    assumptions.Add(L($"{key}: giữ nguyên giá trị cuối {last:0.###}.", $"{key}: held at the last value {last:0.###}."));
                    break;
            }
        }
        return (d, t) => fns.TryGetValue(d, out var f) ? f(t) : null;
    }

    public async Task<ForecastRun> RunAsync(Guid modelId, RunRequest rq, string actor, CancellationToken ct)
    {
        var m = await db.ModelVersions.AsNoTracking().SingleOrDefaultAsync(x => x.ModelId == modelId, ct) ?? throw new ForecastException("NOT_FOUND", "");
        if (m.Algorithm == "ASAOKA") return await asaoka.RunAsync(modelId, rq.HorizonDays, actor, ct);
        if (!(rq.HorizonDays is > 0 and <= 3650)) throw new ForecastException(ForecastCodes.StepInvalid, L("Thời hạn 1 ngày – 10 năm.", "Horizon 1 day – 10 years."));
        var r = JsonSerializer.Deserialize<ModelRequest>(m.Params.RootElement.GetRawText(), Json)!;
        var p = Catalog().Single(x => x.Code == m.Problem); var a = p.Algorithms.Single(x => x.Code == m.Algorithm);
        var (data, _, unit, fp, _) = await LoadAsync(m.ProjectId, r, p, a, r.From!.Value, r.To!.Value, m.DataCutoff, ct);
        if (fp != m.InputFingerprint) throw new ForecastException("SOURCE_REVISION_CHANGED", L("Dữ liệu nguồn đã thay đổi so với snapshot – lập mô hình mới.", "Source data changed since the snapshot – create a new model."));
        var fit = Fitter(a, r, data.Drivers.Keys)(data, r.To!.Value);
        var step = rq.StepDays is > 0 ? rq.StepDays.Value : Math.Max(1, Math.Round(rq.HorizonDays / 60));
        var times = Enumerable.Range(1, (int)Math.Ceiling(rq.HorizonDays / step)).Select(k => fit.Origin.AddDays(k * step)).ToList();
        var assumptions = new List<string>();
        var scenario = BuildScenario(data, rq.Drivers, fit.Origin, times[^1], assumptions);
        var values = fit.Forecast(times, scenario);
        var v = m.Result.RootElement.GetProperty("validation");
        var buckets = v.GetProperty("buckets").EnumerateArray().Select(b => (H: b.GetProperty("horizonDays").GetDouble(), Q: b.TryGetProperty("q90", out var q) && q.ValueKind == JsonValueKind.Number ? q.GetDouble() : (double?)null)).ToList();
        var maxDays = v.GetProperty("maxValidatedDays").GetDouble();
        var acc = m.Acceptance is null ? null : JsonSerializer.Deserialize<AcceptanceCriteria>(m.Acceptance.RootElement.GetRawText(), Json);
        double? cov = v.TryGetProperty("coverage90", out var c9) && c9.ValueKind == JsonValueKind.Number ? c9.GetDouble() : null;
        var calibrated = acc?.MinCoverage90 is { } need && cov >= need;
        var warnings = new List<ForecastWarning>();
        // ngoài miền: HST – mực nước kịch bản ngoài miền huấn luyện
        var coef = m.Result.RootElement.GetProperty("fit").GetProperty("coefficients").EnumerateArray().ToDictionary(c => c.GetProperty("name").GetString()!, c => c.GetProperty("value").GetDouble());
        var series = new List<object>(); var anyOut = false;
        for (var i = 0; i < times.Count; i++)
        {
            var d = (times[i] - fit.Origin).TotalDays; var q = buckets.FirstOrDefault(b => b.H >= d - 1e-9).Q;
            var outDom = false;
            if (coef.TryGetValue("Hmin", out var hmin) && coef.TryGetValue("Hmax", out var hmax) && scenario(Hydrostatic.H, times[i]) is { } hv && (hv < hmin - 1e-9 || hv > hmax + 1e-9)) { outDom = true; anyOut = true; }
            series.Add(new { t = times[i], value = values[i], lower = calibrated && q is { } qq ? values[i] - qq : (double?)null, upper = calibrated && q is { } q2 ? values[i] + q2 : (double?)null,
                stepsAhead = d, outOfScope = d > maxDays + 1e-9, outOfDomain = outDom });
        }
        if (anyOut) warnings.Add(new(ForecastCodes.ForecastOutOfScope, L("Kịch bản mực nước ra ngoài miền đã quan trắc – NGOẠI SUY, không phải dự báo vận hành.", "The water level scenario leaves the observed range – EXTRAPOLATION, not an operational forecast.")));
        if (!calibrated) warnings.Add(new(ForecastCodes.IntervalNotCalibrated, L("Khoảng dự báo chưa hiệu chỉnh (chưa có/ chưa đạt tiêu chí độ phủ của kỹ sư).", "Interval not calibrated (no/unmet engineer coverage criterion).")));
        if (times[^1] > fit.Origin.AddDays(maxDays)) warnings.Add(new(ForecastCodes.ForecastOutOfScope, L($"Sau {maxDays:0} ngày: ngoài thời hạn đã kiểm định.", $"Beyond {maxDays:0} days: outside the validated horizon.")));
        var status = m.ApprovalStatus == ApprovalStatuses.Approved && m.ValidStatus == ForecastStatus.ModelValid && !anyOut ? ForecastStatus.ValidatedForecast
            : anyOut ? ForecastStatus.OutOfDomain : ForecastStatus.ExperimentalForecast;
        var run = new ForecastRun
        {
            RunId = Guid.CreateVersion7(), ProjectId = m.ProjectId, ModelId = m.ModelId, OriginAt = fit.Origin, HorizonDays = rq.HorizonDays, Status = status,
            Series = JsonSerializer.SerializeToDocument(series, Json),
            Outputs = JsonSerializer.SerializeToDocument(new { originSettlementMm = fit.OriginValue, originValue = fit.OriginValue, unit, targetAt = times[^1], predictedSettlementMm = values[^1], predictedValue = values[^1],
                predictedChangeMm = values[^1] - fit.OriginValue, predictedChange = values[^1] - fit.OriginValue, assumptions, scenario = rq.Drivers, coverage90 = cov, maxValidatedDays = maxDays }, Json),
            Warnings = JsonSerializer.SerializeToDocument(warnings, Json), CreatedBy = actor, CreatedAt = clock.GetUtcNow(),
        };
        db.ForecastRuns.Add(run);
        await db.SaveChangesAsync(ct);
        return run;
    }

    // ---------------------------------------------------------------- phân tích không gian
    public sealed record SnapshotRow(Guid MeasurementId, string Code, string? Point, double? X, double? Y, double? Offset, string? Section, DateTimeOffset? At, double? Value, double? RatePerDay);

    /// <summary>ST01/ST02/ST03/EX04/EX05 tại một thời điểm: lún mỗi mốc (lần đo gần nhất ≤ at), tốc độ trong RateDays, lún lệch các cặp, mặt phẳng nghiêng, mặt cắt theo offset.</summary>
    public async Task<object> SnapshotAsync(Guid projectId, string? groupCode, DateTimeOffset at, double rateDays, CancellationToken ct)
    {
        var roles = await (from r in db.SeriesRoleSet.AsNoTracking()
                           join m in db.Measurements.AsNoTracking() on r.MeasurementId equals m.MeasurementId
                           join pt in db.MonitoringPoints.AsNoTracking() on m.PointId equals pt.PointId into pj
                           from pt in pj.DefaultIfEmpty()
                           where r.ProjectId == projectId && r.SupersededAt == null && (r.Role == "SETTLEMENT" || r.Role == "MARK_ELEVATION") && (groupCode == null || r.GroupCode == groupCode)
                           select new { r.MeasurementId, m.Code, m.PointId, Point = pt == null ? null : pt.Code }).ToListAsync(ct);
        var pids = roles.Where(x => x.PointId != null).Select(x => x.PointId!.Value).ToList();
        var attrs = await db.PointAttrs.AsNoTracking().Where(a => pids.Contains(a.PointId) && a.SupersededAt == null).ToDictionaryAsync(a => a.PointId, ct);
        var rows = new List<SnapshotRow>(); var notes = new List<string>();
        foreach (var x in roles)
        {
            List<ObsPoint> s;
            try { s = (await RoleSeriesAsync(projectId, x.MeasurementId, at.AddDays(-Math.Max(rateDays, 1) - 400), at, clock.GetUtcNow(), true, ct)).Points; }
            catch (ForecastException e) { notes.Add($"{x.Code}: {e.Message}"); continue; }
            var last = s.LastOrDefault(); var prev = last is null ? null : s.LastOrDefault(q => q.T <= last.T.AddDays(-rateDays));
            double? rate = last is not null && prev is not null && last.T > prev.T ? (last.V - prev.V) / (last.T - prev.T).TotalDays : null;
            attrs.TryGetValue(x.PointId ?? Guid.Empty, out var a);
            rows.Add(new SnapshotRow(x.MeasurementId, x.Code, x.Point, a?.X, a?.Y, a?.OffsetM, a?.SectionCode, last?.T, last?.V, rate));
        }
        var withXy = rows.Where(q => q.X is not null && q.Y is not null && q.Value is not null).Select(q => new PointValue(q.Point ?? q.Code, q.X!.Value, q.Y!.Value, q.Value!.Value)).ToList();
        if (rows.Count > withXy.Count) notes.Add(L($"{rows.Count - withXy.Count} mốc chưa có tọa độ x/y (Thuộc tính điểm) – không vào lún lệch/mặt phẳng.", $"{rows.Count - withXy.Count} marks lack x/y (point attributes) – excluded from differential/plane."));
        object? plane = null;
        try { if (withXy.Count >= 3) plane = Spatial.Plane(withXy); else notes.Add(L("Cần ≥ 3 mốc có tọa độ để tính mặt phẳng nghiêng.", "≥ 3 marks with coordinates are needed for the tilt plane.")); }
        catch (ForecastException e) { notes.Add(e.Message); }
        // TR-03: trả TẤT CẢ cặp (trước chỉ 200 cặp đầu, không báo); nhiều mốc → cặp lân cận, có ghi chú
        var (dPairs, dNeighbour) = Spatial.AutoPairs(withXy);
        var diffs = Spatial.Differential(withXy, dPairs).OrderByDescending(d => Math.Abs(d.Slope)).ToList();
        if (dNeighbour) notes.Add(L($"{withXy.Count} mốc (> {Spatial.AllPairsMaxPoints}): lún lệch xét các cặp LÂN CẬN – mỗi mốc với 8 mốc gần nhất ({diffs.Count} cặp).",
            $"{withXy.Count} marks (> {Spatial.AllPairsMaxPoints}): differential settlement uses NEIGHBOUR pairs – each mark with its 8 nearest ({diffs.Count} pairs)."));
        var prof = Spatial.Profile(rows.Where(q => q.Offset is not null && q.Value is not null).Select(q => new ProfilePoint(q.Point ?? q.Code, q.Offset!.Value, q.Value!.Value)));
        var vals = rows.Where(q => q.Value is not null).ToList();
        return new
        {
            at, rows, notes, plane, differential = diffs, profile = prof.Points, profileMax = prof.Max,
            summary = new { count = vals.Count, max = vals.MaxBy(q => q.Value), mean = vals.Count > 0 ? vals.Average(q => q.Value) : null, maxAbsDiff = diffs.MaxBy(d => d.AbsDelta), maxSlope = diffs.MaxBy(d => Math.Abs(d.Slope)) },
            caution = L("Độ dốc dây cung không phải biến dạng góc kết cấu; lún trung bình không đại diện lún toàn công trình; không tô bề mặt nội suy khi thiếu điểm.",
                "The chord slope is not a structural angular distortion; the mean is not the settlement of the whole structure; no interpolated surface is drawn with too few points."),
        };
    }

    /// <summary>SP04: gradient i(t) = (H_A − H_B)/L theo ngày (cột nước m; L 3D từ thuộc tính điểm). Người dùng khẳng định cùng miền thủy lực.</summary>
    public async Task<object> GradientAsync(Guid projectId, Guid a, Guid b, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var pa = await PointAttrOf(a, ct); var pb = await PointAttrOf(b, ct);
        if (pa?.X is null || pb?.X is null || pa.Y is null || pb.Y is null) throw new ForecastException("MISSING_GEOMETRY", L("Cả hai điểm cần tọa độ x/y (và z nếu có) trong Thuộc tính điểm.", "Both points need x/y (and z) in point attributes."));
        var l = Math.Sqrt(Math.Pow(pa.X.Value - pb.X!.Value, 2) + Math.Pow(pa.Y.Value - pb.Y!.Value, 2) + Math.Pow((pa.Z ?? 0) - (pb.Z ?? 0), 2));
        var now = clock.GetUtcNow();
        var (sa, ra, ua, _) = await RoleSeriesAsync(projectId, a, from, to, now, false, ct); var (sb, rb, ub, _) = await RoleSeriesAsync(projectId, b, from, to, now, false, ct);
        if (ua != "m" || ub != "m") throw new ForecastException("INVALID_UNIT", L("Gradient cần cao độ cột nước (vai trò HEAD, m) – so sánh cột nước, không so sánh kPa.", "The gradient needs piezometric head (role HEAD, m) – compare heads, not kPa."));
        var da = Align.Daily(sa, from, to); var dbs = Align.Daily(sb, from, to);
        var series = da.Zip(dbs).Where(z => z.First.V is not null && z.Second.V is not null).Select(z => new { t = z.First.T, ha = z.First.V, hb = z.Second.V, i = Spatial.Gradient(z.First.V!.Value, z.Second.V!.Value, l) }).ToList();
        return new { l, roles = new[] { ra, rb }, series, caution = L("Chỉ có ý nghĩa khi hai điểm cùng miền thủy lực và L đúng hướng phân tích – không suy diễn đường bão hòa từ điểm rời rạc.", "Meaningful only if both points share a hydraulic domain and L follows the analysis direction – no Phreatic Line is inferred from discrete points.") };
    }

    public async Task<object> LagAsync(Guid projectId, Guid target, Guid driver, DateTimeOffset from, DateTimeOffset to, int maxLag, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var (y, ry, uy, _) = await RoleSeriesAsync(projectId, target, from, to, now, false, ct); var (x, rx, ux, _) = await RoleSeriesAsync(projectId, driver, from, to, now, false, ct);
        var lags = LagCorrelation.Compute(y, x, Math.Clamp(maxLag, 0, 120));
        var best = lags.Where(q => q.R is not null).MaxBy(q => Math.Abs(q.R!.Value));
        return new { lags, best, roles = new[] { ry, rx }, units = new[] { uy, ux }, caution = L("Tương quan trên sai phân ngày – chỉ dấu thống kê, không suy diễn nhân quả.", "Correlation of daily differences – a statistical indication, not causation.") };
    }

    private async Task<PointAttr?> PointAttrOf(Guid measurementId, CancellationToken ct)
    {
        var pid = await db.Measurements.AsNoTracking().Where(m => m.MeasurementId == measurementId).Select(m => m.PointId).SingleOrDefaultAsync(ct);
        return pid is null ? null : await db.PointAttrs.AsNoTracking().SingleOrDefaultAsync(a => a.PointId == pid && a.SupersededAt == null, ct);
    }
}
