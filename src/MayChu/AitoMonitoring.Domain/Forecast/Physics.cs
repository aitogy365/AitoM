using AitoMonitoring.Domain.Tools;

namespace AitoMonitoring.Domain.Forecast;

/// <summary>
/// Mô hình vật lý tối giản có tham số hiệu chỉnh theo số liệu ("hộp xám" – SP M07, ST M08, A07) và mô hình lai (SP M08, ST M09):
/// • Thấm khuếch tán 1D: u(t) = a + b·[H0 + Σ ΔHᵢ·erfc(√(τ/(t − tᵢ)))], τ = L²/(4D) (lời giải nửa vô hạn – chồng nghiệm theo biến đổi mực nước).
/// • Cố kết Terzaghi theo lịch tải: s(t) = a + m·Σ ΔPᵢ·U((t − tᵢ)/T), T = H_dr²/c_v (chồng nghiệm từng bước tải).
/// • Dầm công-xôn đập chịu áp lực thủy tĩnh tam giác: u = a + c·f(h) + mùa + c1·θ, f(h) = độ võng tại cao độ đo với EI đơn vị.
/// Giả định đơn giản hóa (đồng nhất, tuyến tính, 1D) được ghi rõ – không thay thế mô hình FEM có địa tầng và điều kiện biên đã kiểm chứng.
/// </summary>
public static class Physics
{
    public const string Seepage = "PHYSICS_SEEPAGE", Consolidation = "PHYSICS_CONSOLIDATION", Cantilever = "PHYSICS_CANTILEVER", Hybrid = "HYBRID";

    /// <summary>erfc – Abramowitz &amp; Stegun 7.1.26 (sai số ≤ 1,5·10⁻⁷).</summary>
    public static double Erfc(double x)
    {
        if (x < 0) return 2 - Erfc(-x);
        var t = 1 / (1 + 0.3275911 * x);
        var y = t * (0.254829592 + t * (-0.284496736 + t * (1.421413741 + t * (-1.453152027 + t * 1.061405429))));
        return y * Math.Exp(-x * x);
    }

    /// <summary>Chuỗi điều khiển theo ngày, điền tiến (trạng thái trước lần đo đầu = giá trị đầu – giả định cân bằng ban đầu).</summary>
    private static (DateTimeOffset D0, double[] V) DailyFilled(IReadOnlyList<ObsPoint> s, DateTimeOffset from, DateTimeOffset to)
    {
        var d = Align.Daily(Align.Clean(s), from, to); var v = new double[d.Count]; double? last = d.FirstOrDefault(p => p.V is not null)?.V;
        if (last is null) throw new ForecastException("MISSING_DRIVER", Lx.T("Chuỗi điều khiển rỗng.", "The driver series is empty."));
        for (var i = 0; i < d.Count; i++) { if (d[i].V is { } x) last = x; v[i] = last!.Value; }
        return (new DateTimeOffset(from.UtcDateTime.Date, TimeSpan.Zero), v);
    }

    private static double Kernel(string kind, double dt, double par) => kind == Seepage ? (dt <= 0 ? 0 : Erfc(Math.Sqrt(par / dt))) : SettlementForecast.U(Math.Max(0, dt) / par);

    /// <summary>Đáp ứng chồng nghiệm R(t) = x0·K∞ + Σ Δxᵢ·K(t − tᵢ) (K∞ = 1 với thấm – mức ban đầu cân bằng; = 0 với cố kết – tải ban đầu đã cố kết).</summary>
    private static double Response(string kind, double[] x, DateTimeOffset d0, DateTimeOffset t, double par, Func<int, double>? future = null)
    {
        var day = (t - d0).TotalDays; var r = kind == Seepage ? x[0] : 0; double prev = x[0];
        for (var i = 1; ; i++)
        {
            if (i > day) break;
            var xi = i < x.Length ? x[i] : future is not null ? future(i) : x[^1];
            var dx = xi - prev; prev = xi;
            if (dx != 0) r += dx * Kernel(kind, day - i, par);
        }
        return r;
    }

    public static ModelFitter Fitter(string kind, string driver, double? lengthM = null) => (data, origin) => FitDiffusion(kind, data, origin, driver, lengthM);

    public static IFittedModel FitDiffusion(string kind, SeriesSet data, DateTimeOffset origin, string driver, double? lengthM)
    {
        var y = Align.Clean(data.Y.Where(p => p.T <= origin));
        if (y.Count < 8) throw new ForecastException("INSUFFICIENT_DATA", Lx.T("Mô hình vật lý cần ≥ 8 lần đo.", "The physics model needs ≥ 8 readings."));
        if (!data.Drivers.TryGetValue(driver, out var xs)) throw new ForecastException("MISSING_DRIVER", Lx.T($"Thiếu chuỗi {driver} (mực nước / tải).", $"Missing series {driver} (water level / load)."));
        var from = Align.Clean(xs)[0].T < y[0].T ? Align.Clean(xs)[0].T : y[0].T;
        var (d0, x) = DailyFilled(xs, from, origin);
        (double Sse, double A, double B) At(double par)
        {
            var a = new double[y.Count, 2]; var l = y.Select(p => p.V!.Value).ToArray();
            for (var i = 0; i < y.Count; i++) { a[i, 0] = 1; a[i, 1] = Response(kind, x, d0, y[i].T, par); }
            try { var ls = LinAlg.LeastSquares(a, l); return (ls.Omega, ls.X[0], ls.X[1]); } catch (ToolException) { return (double.MaxValue, 0, 0); }
        }
        var grid = Enumerable.Range(0, 81).Select(i => Math.Pow(10, -1 + 5.0 * i / 80)).ToList(); // 0,1 … 10⁴ ngày
        var best = grid.Select((g, i) => (g, i, r: At(g))).MinBy(z => z.r.Sse);
        double lo = grid[Math.Max(0, best.i - 1)], hi = grid[Math.Min(grid.Count - 1, best.i + 1)];
        for (var k = 0; k < 50; k++) { double m1 = lo + (hi - lo) * 0.382, m2 = lo + (hi - lo) * 0.618; if (At(m1).Sse < At(m2).Sse) hi = m2; else lo = m1; }
        var par = (lo + hi) / 2; var fit = At(par);
        var notes = new List<string>();
        var names = new List<(string, double)> { ("a", fit.A), (kind == Seepage ? "b (hệ số truyền áp)" : "m (lún / đơn vị tải)", fit.B) };
        if (kind == Seepage)
        {
            names.Add(("τ = L²/4D (ngày)", par));
            if (lengthM is { } L && L > 0) names.Add(("D (m²/ngày)", L * L / (4 * par)));
            notes.Add(Lx.T("Thấm khuếch tán 1D nửa vô hạn (lời giải erfc), chồng nghiệm theo biến đổi mực nước; mực nước trước lần đo đầu coi là cân bằng.",
                "1D semi-infinite diffusion (erfc solution) superposed over water level changes; the level before the first reading is assumed in equilibrium."));
        }
        else
        {
            names.Add(("T = H_dr²/c_v (ngày)", par));
            if (lengthM is { } L && L > 0) names.Add(("c_v (m²/năm)", L * L / par * 365.25));
            notes.Add(Lx.T("Cố kết 1D Terzaghi chồng nghiệm theo từng bước tải (tuyến tính, đồng nhất).", "1D Terzaghi consolidation superposed over each load step (linear, homogeneous)."));
        }
        if (best.i == 0 || best.i == grid.Count - 1) notes.Add(Lx.T("Tham số thời gian ra biên miền dò – mô hình vật lý không phù hợp tốt với số liệu.", "The time parameter hits the search boundary – the physics model fits poorly."));
        var pred = y.Select(p => fit.A + fit.B * Response(kind, x, d0, p.T, par)).ToArray();
        var sigma = Math.Sqrt(fit.Sse / Math.Max(1, y.Count - 3));
        double[] F(IReadOnlyList<DateTimeOffset> times, Scenario sc) => [.. times.Select(t => fit.A + fit.B * Response(kind, x, d0, t, par, i =>
            sc(driver, d0.AddDays(i + 0.5)) ?? throw new ForecastException("MISSING_DRIVER", Lx.T($"Kịch bản thiếu {driver}.", $"The scenario lacks {driver}."))))];
        return new Fitted(kind, y[^1].T, y[^1].V!.Value, names, sigma, LinAlg.R2(y.Select(p => p.V!.Value).ToList(), pred), y.Count, notes, [driver], F);
    }

    /// <summary>Độ võng tại cao độ z của công-xôn cao Hd chịu áp lực nước tam giác sâu h (EI = 1, γ = 1): M(x) = (h − x)³/6 với x &lt; h.</summary>
    public static double CantileverShape(double h, double z, double hd)
    {
        // nghiệm giải tích: θ(x) = [h⁴ − (h − x)⁴]/24 (x ≤ h); δ(z) = h⁴z/24 − [h⁵ − (h − z)⁵]/120 (z ≤ h); z > h: δ(h) + h⁴(z − h)/24, δ(h) = h⁵/30
        h = Math.Clamp(h, 0, hd); z = Math.Clamp(z, 0, hd);
        if (z <= h) return Math.Pow(h, 4) * z / 24 - (Math.Pow(h, 5) - Math.Pow(h - z, 5)) / 120;
        return Math.Pow(h, 5) / 30 + Math.Pow(h, 4) * (z - h) / 24;
    }

    public static ModelFitter CantileverFitter(double damHeight, double baseElevation, double sensorHeight) => (data, origin) => FitCantilever(data, origin, damHeight, baseElevation, sensorHeight);

    public static IFittedModel FitCantilever(SeriesSet data, DateTimeOffset origin, double hd, double baseEl, double z)
    {
        if (!(hd > 0) || !(z > 0)) throw new ForecastException("MISSING_GEOMETRY", Lx.T("Cần chiều cao đập Hd và cao độ điểm đo z trên đáy (m).", "Dam height Hd and sensor height z above the base (m) are required."));
        if (!data.Drivers.TryGetValue(Hydrostatic.H, out var hs0)) throw new ForecastException("MISSING_DRIVER", Lx.T("Thiếu mực nước hồ.", "Missing the Reservoir Water Level."));
        var hs = Align.Clean(hs0); var rows = new List<(DateTimeOffset T, double Y, double F)>();
        var t0 = data.Y.Count > 0 ? Align.Clean(data.Y)[0].T : origin;
        foreach (var p in Align.Clean(data.Y.Where(q => q.T <= origin)))
            if (Align.Nearest(hs, p.T, data.ToleranceDays) is { } h) rows.Add((p.T, p.V!.Value, CantileverShape(h - baseEl, z, hd)));
        if (rows.Count < 10) throw new ForecastException("INSUFFICIENT_DATA", Lx.T("Cần ≥ 10 lần đo có mực nước đồng thời.", "≥ 10 readings with a simultaneous water level are needed."));
        double[] X(DateTimeOffset t, double f) { var s = 2 * Math.PI * t.UtcDateTime.DayOfYear / 365.25; return [1, f, Math.Sin(s), Math.Cos(s), ((t - t0).TotalDays + 1) / 100.0]; }
        var a = new double[rows.Count, 5]; var l = rows.Select(r => r.Y).ToArray();
        for (var i = 0; i < rows.Count; i++) { var x = X(rows[i].T, rows[i].F); for (var j = 0; j < 5; j++) a[i, j] = x[j]; }
        var ls = LinAlg.LeastSquares(a, l);
        var pred = rows.Select(r => X(r.T, r.F).Zip(ls.X).Sum(q => q.First * q.Second)).ToArray();
        var notes = new List<string> { Lx.T($"Công-xôn đàn hồi cao {hd:0.##} m, điểm đo ở {z:0.##} m trên đáy (cao trình đáy {baseEl:0.##} m); áp lực thủy tĩnh tam giác; c = γ/EI hiệu chỉnh theo số liệu; + mùa, + thời gian.",
            $"Elastic cantilever of height {hd:0.##} m, sensor {z:0.##} m above the base (base elevation {baseEl:0.##} m); triangular hydrostatic load; c = γ/EI fitted; + seasonal, + time.") };
        if (ls.X[1] <= 0) notes.Add(Lx.T("Hệ số c ≤ 0 – chiều chuyển vị ngược với tải thủy tĩnh: kiểm tra quy ước dấu (+ về hạ lưu).", "c ≤ 0 – displacement opposes the hydrostatic load: check the sign convention (+ downstream)."));
        double[] F(IReadOnlyList<DateTimeOffset> times, Scenario sc) => [.. times.Select(t => X(t, CantileverShape((sc(Hydrostatic.H, t) ?? throw new ForecastException("MISSING_DRIVER", Lx.T("Kịch bản thiếu mực nước.", "The scenario lacks a water level."))) - baseEl, z, hd)).Zip(ls.X).Sum(q => q.First * q.Second))];
        return new Fitted(Cantilever, rows[^1].T, rows[^1].Y, [("a", ls.X[0]), ("c = γ/EI", ls.X[1]), ("b1·sinS", ls.X[2]), ("c1·cosS", ls.X[3]), ("c2·θ", ls.X[4])],
            Math.Sqrt(ls.Omega / Math.Max(1, ls.Dof)), LinAlg.R2(l, pred), rows.Count, notes, [Hydrostatic.H], F);
    }

    /// <summary>Lai: mô hình vật lý + GPR học PHẦN DƯ (không rò rỉ: GPR chỉ thấy phần dư ≤ gốc). Kiểm tra ràng buộc: phần dư không được chiếm ưu thế.</summary>
    public static ModelFitter HybridFitter(ModelFitter physics, IReadOnlyList<string> drivers) => (data, origin) =>
    {
        var ph = physics(data, origin);
        var y = Align.Clean(data.Y.Where(p => p.T <= origin));
        var drv = data.Drivers.ToDictionary(kv => kv.Key, kv => Align.Clean(kv.Value));
        var phPast = ph.Forecast([.. y.Select(p => p.T)], (d, t) => drv.TryGetValue(d, out var s) ? Align.Nearest(s, t, 3) : null);
        var res = y.Select((p, i) => new ObsPoint(p.T, p.V!.Value - phPast[i])).ToList();
        var g = new Gpr().Fit(data with { Y = res }, origin, drivers);
        var notes = ph.Notes.Concat(g.Notes).Append(Lx.T($"Lai = {ph.Code} + GPR(phần dư). σ vật lý {ph.Sigma:0.###} → σ lai {g.Sigma:0.###}.", $"Hybrid = {ph.Code} + GPR(residual). Physics σ {ph.Sigma:0.###} → hybrid σ {g.Sigma:0.###}.")).ToList();
        if (g.R2 is > 0.9) notes.Add(Lx.T("Phần dư được học gần hết – cảnh báo nguy cơ che dấu bất thường (SP M08).", "The residual is almost fully learnt – risk of masking anomalies (SP M08)."));
        return new Fitted(Hybrid, ph.Origin, ph.OriginValue, [.. ph.Coefficients, .. g.Coefficients], g.Sigma, null, ph.N, notes, ph.Drivers,
            (times, sc) => { var a = ph.Forecast(times, sc); var b = g.Forecast(times, sc); return [.. a.Zip(b).Select(z => z.First + z.Second)]; });
    };
}

/// <summary>
/// Đường lún kinh nghiệm quanh hố đào (EX04) – tỉ số δv/δvm theo x = d/He. HỆ SỐ MẶC ĐỊNH lấy theo dạng phổ biến trong tài liệu thứ cấp và PHẢI được kỹ sư đối chiếu
/// bản gốc Peck (1969), Clough &amp; O'Rourke (1990), Hsieh &amp; Ou (1998) trước khi dùng; miền áp dụng theo loại đất. Chỉ so sánh hình dạng với số đo (khớp δvm).
/// </summary>
public static class ExcavationProfiles
{
    public static readonly string[] Methods = ["CLOUGH_SAND", "CLOUGH_STIFF_CLAY", "CLOUGH_SOFT_CLAY", "HSIEH_OU_CONCAVE", "HSIEH_OU_SPANDREL", "PECK_I", "PECK_II", "PECK_III"];

    public static double Ratio(string m, double x) => m switch
    {
        "CLOUGH_SAND" => x <= 2 ? 1 - x / 2 : 0,
        "CLOUGH_STIFF_CLAY" => x <= 3 ? 1 - x / 3 : 0,
        "CLOUGH_SOFT_CLAY" => x <= 0.75 ? 1 : x <= 2 ? (2 - x) / 1.25 : 0,
        "HSIEH_OU_CONCAVE" => x <= 0.5 ? 1.6 * x + 0.2 : x <= 2 ? -0.6 * x + 1.3 : x <= 4 ? -0.05 * x + 0.2 : 0,
        "HSIEH_OU_SPANDREL" => x <= 2 ? Math.Max(0, -0.636 * Math.Log10(x + 0.1) + 0.364) : 0,
        "PECK_I" => x <= 2 ? 1 - x / 2 : 0,
        "PECK_II" => x <= 3 ? 1 - x / 3 : 0,
        "PECK_III" => x <= 4 ? 1 - x / 4 : 0,
        _ => throw new ForecastException("NOT_SUPPORTED", m),
    };

    /// <summary>Giới hạn tham khảo δvm/He (%) của Peck (vùng I/II/III) và Clough &amp; O'Rourke – chỉ hiển thị, không dùng làm ngưỡng.</summary>
    public static double? EnvelopePct(string m) => m switch { "PECK_I" => 1, "PECK_II" => 2, "PECK_III" => 3, "CLOUGH_SAND" or "CLOUGH_STIFF_CLAY" => 0.3, _ => null };

    public sealed record ProfileFit(string Method, double DeltaVm, double Rmse, IReadOnlyList<(double D, double S)> Curve, double? EnvelopeMm);

    /// <summary>Khớp δvm (bình phương tối thiểu, ≥ 0) cho từng phương pháp với các điểm (d m, lún mm), He m; trả RMSE để so sánh hình dạng.</summary>
    public static IReadOnlyList<ProfileFit> Fit(IReadOnlyList<(double D, double S)> pts, double he, double? deltaVm = null)
    {
        if (!(he > 0)) throw new ForecastException("MISSING_GEOMETRY", Lx.T("Cần chiều sâu đào He (m).", "The excavation depth He (m) is required."));
        if (pts.Count == 0) throw new ForecastException("INSUFFICIENT_DATA", Lx.T("Cần điểm đo có khoảng cách tới mép hố đào.", "Points with a distance to the excavation edge are needed."));
        var outp = new List<ProfileFit>();
        foreach (var m in Methods)
        {
            var r = pts.Select(p => Ratio(m, p.D / he)).ToArray();
            double vm = deltaVm ?? Math.Max(0, pts.Select((p, i) => p.S * r[i]).Sum() / Math.Max(1e-12, r.Sum(v => v * v)));
            var rmse = Math.Sqrt(pts.Select((p, i) => Math.Pow(p.S - vm * r[i], 2)).Average());
            var maxD = Math.Max(4 * he, pts.Max(p => p.D));
            var curve = Enumerable.Range(0, 81).Select(i => { var d = maxD * i / 80; return (d, vm * Ratio(m, d / he)); }).ToList();
            outp.Add(new ProfileFit(m, vm, rmse, curve, EnvelopePct(m) is { } pct ? pct / 100 * he * 1000 : null));
        }
        return [.. outp.OrderBy(o => o.Rmse)];
    }
}
