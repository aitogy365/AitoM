using AitoMonitoring.Api.Access;
using AitoMonitoring.Domain.Forecast;
using AitoMonitoring.Domain.Tools;
using AitoMonitoring.Infrastructure.BaoCao;
using AitoMonitoring.Infrastructure.Persistence;

namespace AitoMonitoring.Api.Tools;

public sealed record FcPt(DateTimeOffset T, double V);
public sealed record FcSeriesIn(string Name, List<FcPt> Points);
public sealed record FcScenarioIn(string Kind, double? Value = null, List<FcPt>? Points = null);
/// <summary>Module dự báo trong Tools (chủ dự án 28/11/2026 – để ngoài Tools, tự đủ, không lưu số liệu). Drivers: khóa vai trò → tên chuỗi (H, T, LOAD, GW, D, RAIN, HD).</summary>
public sealed record FcModelIn(string Module, string Algorithm, string Target, List<FcSeriesIn> Series, Dictionary<string, string>? Drivers = null,
    double ValidationHorizonDays = 30, int HDegree = 3, int Harmonics = 2, bool Trend = true, double? LengthM = null, double? DamHeight = null, double? BaseElevation = null,
    double? SensorHeight = null, AcceptanceCriteria? Acceptance = null, double HorizonDays = 90, double? StepDays = null, Dictionary<string, FcScenarioIn>? Scenario = null,
    bool Compare = false, string? Name = null, string? Unit = null);
public sealed record FcMarkIn(string Code, double? X = null, double? Y = null, double? Offset = null);
public sealed record FcReadingIn(string Code, DateTimeOffset T, double V);
public sealed record FcSpatialIn(List<FcMarkIn> Marks, List<FcReadingIn> Readings, string Kind = "SETTLEMENT", DateTimeOffset? BaseEpoch = null, DateTimeOffset? At = null,
    double RateDays = 30, double? He = null, double? DeltaVm = null, string? Name = null);
public sealed record FcGradientIn(FcSeriesIn A, FcSeriesIn B, double L, string? Name = null);
public sealed record FcLagIn(FcSeriesIn Y, FcSeriesIn X, int MaxLagDays = 30);

public static partial class ToolsEndpoints
{
    public sealed record FcAlgo(string Code, string Name, string Family, string[] Requires);
    private static readonly string[] Ml = [Gpr.Name, Gbt.Name, SeqNet.Lstm, SeqNet.GruCode, SeqNet.TransformerCode];
    private static string L2(string vi, string en) => Lx.T(vi, en);

    public static IReadOnlyList<(string Code, string Name, FcAlgo[] Algos)> FcCatalog() =>
    [
        ("DAM_DISPLACEMENT", L2("Chuyển vị đập (HST)", "Dam displacement (HST)"), [
            new("HST", "HST", "STAT", ["H"]), new("HTT", "HTT", "STAT", ["H", "T"]), new("HST_DYNAMIC", L2("HST động (độ trễ τ)", "Dynamic HST (lag τ)"), "STAT", ["H"]),
            new("ARX", "ARX", "DYN", []), new("KALMAN", L2("Không gian trạng thái / Kalman", "State space / Kalman"), "DYN", []),
            .. MlAlgos(), new(Physics.Cantilever, L2("Cơ học: dầm công-xôn", "Mechanics: cantilever"), "PHYS", ["H"]), new(Physics.Hybrid, L2("Lai: công-xôn + GPR phần dư", "Hybrid: cantilever + GPR residual"), "PHYS", ["H"])]),
        ("DAM_SEEPAGE", L2("Thấm và áp lực nước lỗ rỗng", "Seepage and Pore Water Pressure"), [
            new("ARX", "ARX / ARIMAX", "DYN", []), new("KALMAN", "Kalman", "DYN", []), new("HST", "HST", "STAT", ["H"]), new("HST_DYNAMIC", L2("HST động", "Dynamic HST"), "STAT", ["H"]),
            .. MlAlgos(), new(Physics.Seepage, L2("Vật lý: thấm khuếch tán 1D", "Physics: 1D diffusion seepage"), "PHYS", ["H"]), new(Physics.Hybrid, L2("Lai: thấm + GPR phần dư", "Hybrid: seepage + GPR residual"), "PHYS", ["H"])]),
        ("SETTLEMENT_EMBANKMENT", L2("Lún nền đắp trên đất yếu", "Embankment settlement"), SettleAlgos()),
        ("SETTLEMENT_STRUCTURE", L2("Lún công trình", "Structure settlement"), SettleAlgos()),
        ("SETTLEMENT_EXCAVATION", L2("Lún quanh hố đào sâu", "Deep excavation settlement"), SettleAlgos()),
    ];
    private static FcAlgo[] MlAlgos() => [new(Gpr.Name, "Gaussian Process (GPR)", "ML", []), new(Gbt.Name, "XGBoost / LightGBM (Gradient Boosting)", "ML", []),
        new(SeqNet.Lstm, "LSTM", "ML", []), new(SeqNet.GruCode, "GRU", "ML", []), new(SeqNet.TransformerCode, "Transformer", "ML", [])];
    private static FcAlgo[] SettleAlgos() => [new(Asymptotic.Hyperbolic, L2("Hyperbol", "Hyperbolic"), "CURVE", []), new(Asymptotic.Exponential, L2("Hàm mũ", "Exponential"), "CURVE", []),
        new(Asymptotic.Gompertz, "Gompertz", "CURVE", []), new("ARX", "ARX / ARIMAX", "DYN", []), new("KALMAN", "Kalman", "DYN", []), .. MlAlgos(),
        new(Physics.Consolidation, L2("Vật lý: cố kết Terzaghi theo lịch tải", "Physics: Terzaghi consolidation with load history"), "PHYS", ["LOAD"]),
        new(Physics.Hybrid, L2("Lai: cố kết + GPR phần dư", "Hybrid: consolidation + GPR residual"), "PHYS", ["LOAD"])];

    private static ModelFitter FcFitter(FcModelIn r, string algo, IReadOnlyList<string> drivers) => algo switch
    {
        Asymptotic.Hyperbolic or Asymptotic.Exponential or Asymptotic.Gompertz => Asymptotic.Fitter(algo),
        "HST" or "HTT" or "HST_DYNAMIC" => Hydrostatic.Fitter(algo, new Hydrostatic.Options(Math.Clamp(r.HDegree, 1, 4), Math.Clamp(r.Harmonics, 0, 2))),
        "ARX" => Arx.Fitter(drivers),
        "KALMAN" => Kalman.Fitter(drivers, r.Trend),
        Gpr.Name => new Gpr().Fitter(drivers),
        Gbt.Name => new Gbt().Fitter(drivers),
        SeqNet.Lstm or SeqNet.GruCode or SeqNet.TransformerCode => new SeqNet(algo).Fitter(drivers),
        Physics.Seepage => Physics.Fitter(Physics.Seepage, "H", r.LengthM),
        Physics.Consolidation => Physics.Fitter(Physics.Consolidation, "LOAD", r.LengthM),
        Physics.Cantilever => Physics.CantileverFitter(r.DamHeight ?? 0, r.BaseElevation ?? 0, r.SensorHeight ?? 0),
        Physics.Hybrid => Physics.HybridFitter(r.Module switch
        {
            "DAM_DISPLACEMENT" => Physics.CantileverFitter(r.DamHeight ?? 0, r.BaseElevation ?? 0, r.SensorHeight ?? 0),
            "DAM_SEEPAGE" => Physics.Fitter(Physics.Seepage, "H", r.LengthM),
            _ => Physics.Fitter(Physics.Consolidation, "LOAD", r.LengthM),
        }, drivers),
        _ => throw new ToolException(L2("Thuật toán không hỗ trợ.", "Unsupported algorithm.")),
    };

    private static (SeriesSet Data, List<string> Drivers) FcData(FcModelIn r)
    {
        var by = (r.Series ?? []).ToDictionary(s => s.Name, s => (IReadOnlyList<ObsPoint>)[.. s.Points.Where(p => double.IsFinite(p.V)).Select(p => new ObsPoint(p.T, p.V))]);
        if (!by.TryGetValue(r.Target, out var y)) throw new ToolException(L2("Chưa chọn chuỗi cần dự báo.", "No target series selected."));
        var drv = new Dictionary<string, IReadOnlyList<ObsPoint>>();
        foreach (var (k, name) in r.Drivers ?? [])
            if (!string.IsNullOrWhiteSpace(name) && by.TryGetValue(name, out var s)) drv[k] = s;
        return (new SeriesSet(y, drv), [.. drv.Keys]);
    }

    private static Scenario FcScenario(SeriesSet data, Dictionary<string, FcScenarioIn>? sc, DateTimeOffset origin, DateTimeOffset end, List<string> assumptions)
    {
        var fns = new Dictionary<string, Func<DateTimeOffset, double?>>();
        foreach (var (key, series) in data.Drivers)
        {
            var hist = Align.Clean(series); var last = hist.LastOrDefault(q => q.T <= origin)?.V ?? hist.LastOrDefault()?.V;
            var s = sc is not null && sc.TryGetValue(key, out var x) ? x : new FcScenarioIn("HOLD");
            switch (s.Kind)
            {
                case "LINEAR":
                    var target = s.Value ?? last ?? 0; var a0 = last ?? target;
                    fns[key] = t => a0 + (target - a0) * Math.Clamp((t - origin).TotalDays / Math.Max(1e-9, (end - origin).TotalDays), 0, 1);
                    assumptions.Add(L2($"{key}: tuyến tính {a0:0.###} → {target:0.###} tới cuối thời hạn.", $"{key}: linear {a0:0.###} → {target:0.###} to the horizon end.")); break;
                case "SERIES":
                    var pts = (s.Points ?? []).OrderBy(q => q.T).ToList();
                    if (pts.Count == 0) throw new ToolException(L2($"Kịch bản chuỗi {key} trống.", $"Series scenario {key} is empty."));
                    fns[key] = t => { if (t <= pts[0].T) return pts[0].V; if (t >= pts[^1].T) return pts[^1].V; var i = pts.FindIndex(q => q.T >= t); var f = (t - pts[i - 1].T).TotalDays / (pts[i].T - pts[i - 1].T).TotalDays; return pts[i - 1].V + f * (pts[i].V - pts[i - 1].V); };
                    assumptions.Add(L2($"{key}: theo chuỗi kịch bản {pts.Count} mốc (nội suy giữa các mốc kịch bản).", $"{key}: scenario series of {pts.Count} points (interpolated between scenario points).")); break;
                case "CLIMATOLOGY":
                    var byDoy = hist.GroupBy(q => q.T.UtcDateTime.DayOfYear).ToDictionary(g => g.Key, g => g.Average(q => q.V!.Value));
                    if (byDoy.Count < 300) throw new ToolException(L2($"{key}: cần ≥ 1 năm số liệu cho trung bình nhiều năm.", $"{key}: ≥ 1 year of data is needed for climatology."));
                    fns[key] = t => { var d = t.UtcDateTime.DayOfYear; for (var k = 0; k < 10; k++) { if (byDoy.TryGetValue(d - k, out var v) || byDoy.TryGetValue(d + k, out v)) return v; } return null; };
                    assumptions.Add(L2($"{key}: trung bình theo ngày trong năm của lịch sử (giả định).", $"{key}: historical day-of-year mean (assumption).")); break;
                default:
                    fns[key] = _ => last; assumptions.Add(L2($"{key}: giữ giá trị cuối {last:0.###}.", $"{key}: held at the last value {last:0.###}.")); break;
            }
        }
        return (d, t) => fns.TryGetValue(d, out var f) ? f(t) : null;
    }

    /// <summary>Lập mô hình + kiểm định + dự báo theo kịch bản (một lần gọi – không lưu).</summary>
    public static object SolveFc(FcModelIn r)
    {
        var mod = FcCatalog().FirstOrDefault(x => x.Code == r.Module);
        if (mod.Code is null) throw new ToolException(L2("Module không hợp lệ.", "Unknown module."));
        var algo = mod.Algos.FirstOrDefault(a => a.Code == r.Algorithm) ?? throw new ToolException(L2("Thuật toán không thuộc module.", "Algorithm not in this module."));
        if (!(r.HorizonDays is > 0 and <= 3650) || !(r.ValidationHorizonDays is > 0 and <= 365)) throw new ToolException(L2("Thời hạn dự báo 1–3650 ngày; kiểm định 1–365 ngày.", "Forecast horizon 1–3650 days; validation 1–365 days."));
        var (data, drivers) = FcData(r);
        foreach (var need in algo.Requires) if (!data.Drivers.ContainsKey(need)) throw new ToolException(L2($"Thuật toán {algo.Name} cần chuỗi điều khiển {need}.", $"{algo.Name} needs the driver series {need}."));
        var y = Align.Clean(data.Y);
        if (y.Count < 5) throw new ToolException(L2("Chuỗi cần dự báo quá ít số liệu.", "The target series has too little data."));
        var origin = y[^1].T;
        var fitter = FcFitter(r, algo.Code, drivers);
        var m = fitter(data, origin);
        var heavy = algo.Family is "ML" or "PHYS";
        var v = ModelValidation.Rolling(fitter, data, r.ValidationHorizonDays, heavy ? 6 : 20);
        var (status, reasons) = ModelValidation.Accept(v, r.Acceptance);
        var step = r.StepDays is > 0 ? r.StepDays.Value : Math.Max(1, Math.Round(r.HorizonDays / 60));
        var times = Enumerable.Range(1, (int)Math.Ceiling(r.HorizonDays / step)).Select(k => origin.AddDays(k * step)).ToList();
        var assumptions = new List<string>(); var sc = FcScenario(data, r.Scenario, origin, times[^1], assumptions);
        var values = m.Forecast(times, sc);
        var calibrated = r.Acceptance?.MinCoverage90 is { } need2 && v.Coverage90 >= need2;
        var coef = m.Coefficients.ToDictionary(c => c.Name, c => c.Value);
        var anyOut = false; var warnings = new List<string>();
        var series = times.Select((t, i) =>
        {
            var d = (t - origin).TotalDays; var q = v.Buckets.FirstOrDefault(b => b.HorizonDays >= d - 1e-9)?.Q90;
            var outDom = coef.TryGetValue("Hmin", out var hmin) && coef.TryGetValue("Hmax", out var hmax) && sc(Hydrostatic.H, t) is { } hv && (hv < hmin - 1e-9 || hv > hmax + 1e-9);
            anyOut |= outDom;
            return new { t, value = values[i], lower = calibrated && q is { } a ? values[i] - a : (double?)null, upper = calibrated && q is { } b ? values[i] + b : (double?)null, days = d, outOfScope = d > v.MaxValidatedDays + 1e-9, outOfDomain = outDom };
        }).ToList();
        if (anyOut) warnings.Add(L2("Kịch bản mực nước ra ngoài miền đã quan trắc – NGOẠI SUY.", "The water level scenario leaves the observed range – EXTRAPOLATION."));
        if (!calibrated) warnings.Add(L2("Khoảng dự báo chưa hiệu chỉnh (chưa có/chưa đạt tiêu chí độ phủ) – không vẽ khoảng.", "Interval not calibrated (no/unmet coverage criterion) – no band drawn."));
        if (times[^1] > origin.AddDays(v.MaxValidatedDays)) warnings.Add(L2($"Sau {v.MaxValidatedDays:0} ngày: ngoài thời hạn đã kiểm định.", $"Beyond {v.MaxValidatedDays:0} days: outside the validated horizon."));
        if (heavy && algo.Family == "ML" && v.Rmse is { } rm && v.BaselineRmse is { } br && rm >= br) warnings.Add(L2("Mô hình học máy KHÔNG tốt hơn đối chứng – không nên chọn.", "The ML model is NOT better than the baseline – do not select it."));
        object? compare = null;
        if (r.Compare)
            compare = mod.Algos.Where(a => a.Family is not "ML" && a.Code != Physics.Hybrid && a.Requires.All(data.Drivers.ContainsKey)).Select(a =>
            {
                try { var vv = ModelValidation.Rolling(FcFitter(r, a.Code, drivers), data, r.ValidationHorizonDays, a.Family == "PHYS" ? 6 : 15); return (object)new { algorithm = a.Code, name = a.Name, vv.Rmse, vv.Mae, vv.BaselineRmse, vv.Coverage90, vv.Samples, error = (string?)null }; }
                catch (Exception e) when (e is ForecastException or ToolException) { return new { algorithm = a.Code, name = a.Name, Rmse = (double?)null, Mae = (double?)null, BaselineRmse = (double?)null, Coverage90 = (double?)null, Samples = 0, error = (string?)e.Message }; }
            }).ToList();
        var st2 = Math.Max(1, y.Count / 800);
        return new
        {
            module = mod.Code, moduleName = mod.Name, algorithm = algo.Code, algorithmName = algo.Name, family = algo.Family,
            fit = new { m.Code, origin, originValue = m.OriginValue, coefficients = m.Coefficients.Select(c => new { name = c.Name, value = c.Value }), m.Sigma, m.R2, m.N, m.Notes, drivers = m.Drivers },
            validation = v, status, statusLabel = ForecastStatus.Label(anyOut ? ForecastStatus.OutOfDomain : status), reasons, forecast = series, assumptions, warnings, compare,
            measured = y.Where((_, i) => i % st2 == 0 || i == y.Count - 1).Select(q => new { t = q.T, v = q.V }),
            caution = L2("Kết quả là ước lượng thống kê/cơ học đơn giản từ số liệu bạn nhập – không phải kết luận an toàn; cần kỹ sư có thẩm quyền đánh giá.",
                "Statistical/simplified-mechanics estimates from your data – not a safety conclusion; must be reviewed by an authorised engineer."),
        };
    }

    /// <summary>Lún không gian theo mốc (ST01–ST03, EX04, EX05): lún mỗi mốc theo thời gian (cao độ → lún theo kỳ gốc), tốc độ, lún lệch, mặt phẳng, mặt cắt + đường lún kinh nghiệm.</summary>
    public static object SolveFcSpatial(FcSpatialIn r)
    {
        var marks = (r.Marks ?? []).Where(m => !string.IsNullOrWhiteSpace(m.Code)).GroupBy(m => m.Code.Trim()).ToDictionary(g => g.Key, g => g.Last());
        var rd = (r.Readings ?? []).Where(x => double.IsFinite(x.V) && !string.IsNullOrWhiteSpace(x.Code)).GroupBy(x => x.Code.Trim()).ToDictionary(g => g.Key, g => g.OrderBy(x => x.T).ToList());
        if (rd.Count == 0) throw new ToolException(L2("Chưa có số đo mốc.", "No mark readings."));
        var elev = r.Kind == "ELEVATION";
        var series = new Dictionary<string, List<(DateTimeOffset T, double S)>>(); var notes = new List<string>();
        foreach (var (code, list) in rd)
        {
            if (elev)
            {
                var b = r.BaseEpoch is { } be ? list.Where(x => Math.Abs((x.T - be).TotalDays) <= 1).OrderBy(x => Math.Abs((x.T - be).TotalDays)).FirstOrDefault() : list[0];
                if (b is null) { notes.Add(L2($"{code}: không có số đo ở kỳ gốc.", $"{code}: no reading at the base epoch.")); continue; }
                series[code] = [.. list.Select(x => (x.T, 1000 * (b.V - x.V)))];
            }
            else series[code] = [.. list.Select(x => (x.T, x.V))];
        }
        if (elev) notes.Add(L2(r.BaseEpoch is null ? "Kỳ gốc = lần đo đầu của từng mốc (do người dùng chọn chế độ cao độ, không khai báo kỳ gốc)." : "Lún = 1000·(Z kỳ gốc − Z) mm.",
            r.BaseEpoch is null ? "Base epoch = each mark's first reading (elevation mode without a declared base epoch)." : "Settlement = 1000·(Z base − Z) mm."));
        var at = r.At ?? series.Values.SelectMany(s => s).Max(x => x.T);
        var rows = series.Select(kv =>
        {
            var last = kv.Value.LastOrDefault(x => x.T <= at); var prev = kv.Value.LastOrDefault(x => x.T <= last.T.AddDays(-r.RateDays));
            double? rate = last.T != default && prev.T != default && last.T > prev.T ? (last.S - prev.S) / (last.T - prev.T).TotalDays : null;
            marks.TryGetValue(kv.Key, out var mk);
            return new { code = kv.Key, x = mk?.X, y = mk?.Y, offset = mk?.Offset, at = last.T == default ? (DateTimeOffset?)null : last.T, value = last.T == default ? (double?)null : last.S, ratePerDay = rate };
        }).OrderBy(x => x.code).ToList();
        var pv = rows.Where(x => x.x is not null && x.y is not null && x.value is not null).Select(x => new PointValue(x.code, x.x!.Value, x.y!.Value, x.value!.Value)).ToList();
        object? plane = null;
        try { if (pv.Count >= 3) plane = Spatial.Plane(pv); else notes.Add(L2("Cần ≥ 3 mốc có tọa độ x/y cho mặt phẳng nghiêng.", "≥ 3 marks with x/y are needed for the tilt plane.")); } catch (ForecastException e) { notes.Add(e.Message); }
        var diffs = Spatial.Differential(pv).OrderByDescending(d => Math.Abs(d.Slope)).Take(100).ToList();
        var prof = rows.Where(x => x.offset is not null && x.value is not null).Select(x => (D: x.offset!.Value, S: x.value!.Value)).OrderBy(x => x.D).ToList();
        object? empirical = null;
        if (r.He is > 0 && prof.Count > 0)
        {
            empirical = ExcavationProfiles.Fit(prof, r.He.Value, r.DeltaVm).Select(f => new { method = f.Method, deltaVm = f.DeltaVm, rmse = f.Rmse, envelopeMm = f.EnvelopeMm, curve = f.Curve.Select(c => new { d = c.D, s = c.S }) });
            notes.Add(L2("Đường lún kinh nghiệm: hệ số mặc định theo dạng phổ biến – PHẢI đối chiếu bản gốc Peck (1969), Clough & O'Rourke (1990), Hsieh & Ou (1998) và miền áp dụng theo loại đất.",
                "Empirical profiles: default coefficients in their common form – MUST be checked against Peck (1969), Clough & O'Rourke (1990), Hsieh & Ou (1998) and soil-type scope."));
        }
        var vals = rows.Where(x => x.value is not null).ToList();
        return new
        {
            at, rows, notes, plane, differential = diffs, profile = prof.Select(p => new { d = p.D, s = p.S }), empirical,
            history = series.Select(kv => new { code = kv.Key, points = kv.Value.Select(p => new { t = p.T, v = p.S }) }),
            summary = new { count = vals.Count, max = vals.MaxBy(x => x.value), mean = vals.Count > 0 ? vals.Average(x => x.value) : null },
            caution = L2("Độ dốc dây cung ≠ biến dạng góc kết cấu; lún trung bình không đại diện toàn công trình; không nội suy bề mặt khi thiếu điểm.",
                "The chord slope is not a structural angular distortion; the mean does not represent the whole structure; no surface is interpolated with too few points."),
        };
    }

    private static int FcCount(FcModelIn r) => (r.Series ?? []).Sum(s => s.Points?.Count ?? 0);

    public static IEndpointRouteBuilder MapFcToolsEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/tools/fc").AllowAnonymous().RequireCsrfHeaderOnWrites();
        g.MapGet("/catalog", (HttpContext http) =>
        {
            UseLang(http);
            return Results.Ok(FcCatalog().Select(m => new { code = m.Code, name = m.Name, algorithms = m.Algos }));
        });
        g.MapPost("/model", (HttpContext http, FcModelIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "fc-" + (r.Module ?? "").ToLowerInvariant(), ct, lim => { Check(FcCount(r), x => x.HstRows * 4, Readings, lim); return Results.Ok(SolveFc(r)); }));
        g.MapPost("/spatial", (HttpContext http, FcSpatialIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "fc-spatial", ct, lim => { Check(r.Readings?.Count ?? 0, x => x.HstRows * 4, Readings, lim); return Results.Ok(SolveFcSpatial(r)); }));
        g.MapPost("/gradient", (HttpContext http, FcGradientIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "fc-gradient", ct, lim =>
            {
                Check((r.A?.Points.Count ?? 0) + (r.B?.Points.Count ?? 0), x => x.HstRows * 4, Readings, lim);
                if (!(r.L > 0)) throw new ToolException(L2("Khoảng cách L phải dương (m).", "L must be positive (m)."));
                var a = Align.Clean(r.A!.Points.Select(p => new ObsPoint(p.T, p.V))); var b = Align.Clean(r.B!.Points.Select(p => new ObsPoint(p.T, p.V)));
                if (a.Count == 0 || b.Count == 0) throw new ToolException(L2("Hai chuỗi cột nước phải có số liệu.", "Both head series need data."));
                var from = a[0].T < b[0].T ? a[0].T : b[0].T; var to = a[^1].T > b[^1].T ? a[^1].T : b[^1].T;
                var s = Align.Daily(a, from, to).Zip(Align.Daily(b, from, to)).Where(z => z.First.V is not null && z.Second.V is not null)
                    .Select(z => new { t = z.First.T, ha = z.First.V, hb = z.Second.V, i = Spatial.Gradient(z.First.V!.Value, z.Second.V!.Value, r.L) }).ToList();
                return Results.Ok(new { series = s, l = r.L, caution = L2("So sánh CAO ĐỘ CỘT NƯỚC (m), không so sánh kPa; chỉ có ý nghĩa khi hai điểm cùng miền thủy lực.", "Compare piezometric HEADS (m), not kPa; meaningful only within one hydraulic domain.") });
            }));
        g.MapPost("/lag", (HttpContext http, FcLagIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            Run(http, db, rl, clock, "fc-lag", ct, lim =>
            {
                Check((r.Y?.Points.Count ?? 0) + (r.X?.Points.Count ?? 0), x => x.HstRows * 4, Readings, lim);
                var lags = LagCorrelation.Compute([.. r.Y!.Points.Select(p => new ObsPoint(p.T, p.V))], [.. r.X!.Points.Select(p => new ObsPoint(p.T, p.V))], Math.Clamp(r.MaxLagDays, 0, 120));
                return Results.Ok(new { lags, best = lags.Where(q => q.R is not null).MaxBy(q => Math.Abs(q.R!.Value)), caution = L2("Tương quan sai phân ngày – chỉ dấu thống kê, không suy diễn nhân quả.", "Correlation of daily differences – statistical indication, not causation.") });
            }));
        g.MapPost("/model/report", (HttpContext http, string? format, FcModelIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            FcReport(http, format, db, rl, clock, ct, "fc-model-report", FcCount(r), (now, promo) => ToolReportBuilder.FcModel(SolveFc(r), r.Name ?? "", now, promo)));
        g.MapPost("/spatial/report", (HttpContext http, string? format, FcSpatialIn r, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct) =>
            FcReport(http, format, db, rl, clock, ct, "fc-spatial-report", r.Readings?.Count ?? 0, (now, promo) => ToolReportBuilder.FcSpatial(SolveFcSpatial(r), r.Name ?? "", now, promo)));
        return app;
    }

    private static Task<IResult> FcReport(HttpContext http, string? format, AitoDbContext db, ToolsRateLimiter rl, TimeProvider clock, CancellationToken ct, string tool, int n,
        Func<DateTimeOffset, string?, AitoMonitoring.Infrastructure.BaoCao.ReportDocument> build)
    {
        UseLang(http);
        var fmt = (format ?? "pdf").ToLowerInvariant();
        return Run(http, db, rl, clock, tool, ct, lim =>
        {
            Check(n, x => x.HstRows * 4, Readings, lim);
            if (fmt is not ("pdf" or "docx" or "xlsx")) throw new ToolException(L2("Định dạng báo cáo: pdf, docx hoặc xlsx.", "Report format: pdf, docx or xlsx."));
            if (fmt != "pdf" && !lim.Office) throw new ToolLimitException(L2("Xuất Word / Excel dành cho người dùng đã để lại email (miễn phí).", "Word / Excel export is for users who left an email (free)."));
            var now = clock.GetUtcNow();
            var doc = build(now, lim.Promo ? PromoText : null);
            var name = $"AitoMonitoring-Tools-{tool}-{now:yyyyMMdd-HHmm}";
            return fmt switch
            {
                "docx" => Results.File(OfficeReportRenderer.Docx(doc, false, false), "application/vnd.openxmlformats-officedocument.wordprocessingml.document", name + ".docx"),
                "xlsx" => Results.File(OfficeReportRenderer.Xlsx(doc), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name + ".xlsx"),
                _ => Results.File(PdfReportRenderer.Render(doc, false, false, true), "application/pdf", name + ".pdf"),
            };
        });
    }
}
