namespace AitoMonitoring.Domain.Tools;

/// <summary>Một lần đo: ngày, mực nước hồ H (m), giá trị quan trắc y (chuyển vị, áp lực, thấm…).</summary>
public sealed record HstRow(DateOnly Date, double H, double Y);

/// <summary>Tùy chọn mô hình: bậc đa thức mực nước (1–4), số cặp điều hòa mùa (0–2), thành phần thời gian (θ, ln θ).</summary>
public sealed record HstOptions(int HDegree = 4, int Harmonics = 2, bool TimeLinear = true, bool TimeLog = true, double Alpha = 0.05);

/// <summary>GroupCode: C hằng số · H thủy tĩnh · S mùa · T thời gian; Group là tên hiển thị theo ngôn ngữ.</summary>
public sealed record HstTerm(string Name, string Group, double Value, double StdError, double T, double PValue, bool Significant, string GroupCode = "");
/// <summary>Level: 0 bình thường, 2 cần xem lại (&gt;2σ), 3 bất thường (&gt;3σ) – giao diện dựa vào Level, Flag chỉ để hiển thị.</summary>
public sealed record HstPoint(DateOnly Date, double H, double Y, double Fit, double Hydro, double Season, double Time, double Residual, double StdResidual, string Flag, int Level = 0);
public sealed record HstResult(int N, int P, int Dof, double R2, double AdjR2, double Sigma, double FStat, double FPValue, double DurbinWatson,
    double HMin, double HMax, DateOnly T0, IReadOnlyList<HstTerm> Terms, IReadOnlyList<HstPoint> Points,
    double ShareHydro, double ShareSeason, double ShareTime, double TimeTrendPerYear, IReadOnlyList<string> Notes);

/// <summary>
/// Mô hình thống kê HST (Hydrostatic – Seasonal – Time) cho số liệu quan trắc đập (Willm &amp; Beaujoint 1967, dùng rộng rãi ICOLD):
///   y = a0 + Σ aᵢ·zⁱ + Σ (bⱼ·sin jS + cⱼ·cos jS) + c1·θ + c2·ln θ
/// z = (Hmax − H)/(Hmax − Hmin) chiều sâu nước chuẩn hóa [0..1]; S = 2π·(ngày trong năm)/365,25; θ = (ngày kể từ lần đo đầu + 1)/100.
/// Giải bình phương tối thiểu (QR). Ra hệ số ± sai số, kiểm định t, R², F, Durbin–Watson, các thành phần tách riêng,
/// phần dư chuẩn hóa và cờ bất thường (|r| &gt; 2σ: cần xem lại, &gt; 3σ: bất thường).
/// </summary>
public static class HstModel
{
    public static HstResult Fit(IReadOnlyList<HstRow> input, HstOptions o)
    {
        if (o.HDegree is < 1 or > 4) throw new ToolException(Lx.T("Bậc đa thức mực nước phải từ 1 đến 4.", "The water level polynomial degree must be 1 to 4."));
        if (o.Harmonics is < 0 or > 2) throw new ToolException(Lx.T("Số cặp điều hòa mùa phải từ 0 đến 2.", "Seasonal harmonic pairs must be 0 to 2."));
        var rows = input.Where(r => double.IsFinite(r.H) && double.IsFinite(r.Y)).OrderBy(r => r.Date).ToList();
        var dup = rows.GroupBy(r => r.Date).FirstOrDefault(g => g.Count() > 1);
        if (dup is not null) throw new ToolException(Lx.T($"Ngày {dup.Key:dd/MM/yyyy} có nhiều hơn một lần đo – mỗi ngày một giá trị.", $"{dup.Key:yyyy-MM-dd} has more than one reading – one value per day."));
        double hmin = rows.Count > 0 ? rows.Min(r => r.H) : 0, hmax = rows.Count > 0 ? rows.Max(r => r.H) : 0;
        if (rows.Count > 0 && hmax - hmin < 1e-6) throw new ToolException(Lx.T("Mực nước không thay đổi – không tách được thành phần thủy tĩnh.", "The water level does not vary – the hydrostatic component cannot be separated."));
        var t0 = rows.Count > 0 ? rows[0].Date : default;
        var names = new List<(string Name, string Group)> { (Lx.T("a0 (hằng số)", "a0 (constant)"), "C") };
        for (var i = 1; i <= o.HDegree; i++) names.Add(($"a{i} · z^{i}", "H"));
        for (var j = 1; j <= o.Harmonics; j++) { names.Add(($"b{j} · sin({j}S)", "S")); names.Add(($"c{j} · cos({j}S)", "S")); }
        if (o.TimeLinear) names.Add(("c1 · θ", "T"));
        if (o.TimeLog) names.Add(("c2 · ln θ", "T"));
        static string GroupName(string code) => code switch
        {
            "H" => Lx.T("Thủy tĩnh", "Hydrostatic"), "S" => Lx.T("Mùa", "Seasonal"), "T" => Lx.T("Thời gian", "Time"), _ => Lx.T("Hằng số", "Constant"),
        };
        var p = names.Count;
        var spanYears = rows.Count > 0 ? (rows[^1].Date.DayNumber - t0.DayNumber) / 365.25 : 0;
        if (o.Harmonics > 0 && spanYears < 1) throw new ToolException(Lx.T($"Số liệu chỉ dài {spanYears * 12:0.#} tháng – cần ít nhất 1 năm để tách thành phần mùa (hoặc đặt số cặp điều hòa = 0).", $"The data covers only {spanYears * 12:0.#} months – at least 1 year is needed to separate the seasonal component (or set harmonic pairs = 0)."));
        if (rows.Count < p + 5) throw new ToolException(Lx.T($"Cần ít nhất {p + 5} lần đo cho {p} hệ số; hiện có {rows.Count}.", $"At least {p + 5} readings are needed for {p} coefficients; got {rows.Count}."));

        double[] Row(HstRow r)
        {
            var z = (hmax - r.H) / (hmax - hmin);
            var s = 2 * Math.PI * r.Date.DayOfYear / 365.25;
            var th = (r.Date.DayNumber - t0.DayNumber + 1) / 100.0;
            var x = new List<double> { 1 };
            for (var i = 1; i <= o.HDegree; i++) x.Add(Math.Pow(z, i));
            for (var j = 1; j <= o.Harmonics; j++) { x.Add(Math.Sin(j * s)); x.Add(Math.Cos(j * s)); }
            if (o.TimeLinear) x.Add(th);
            if (o.TimeLog) x.Add(Math.Log(th));
            return [.. x];
        }
        int n = rows.Count;
        var a = new double[n, p]; var y = new double[n];
        for (var i = 0; i < n; i++) { var x = Row(rows[i]); for (var j = 0; j < p; j++) a[i, j] = x[j]; y[i] = rows[i].Y; }
        var ls = LinAlg.LeastSquares(a, y);
        var dof = ls.Dof;
        var s2 = ls.Omega / dof; var sigma = Math.Sqrt(s2);
        var tcrit = Dist.StudentTQuantile(1 - o.Alpha / 2, dof);
        var terms = names.Select((nm, j) =>
        {
            var se = Math.Sqrt(s2 * ls.Qxx[j, j]);
            var t = se > 0 ? ls.X[j] / se : 0;
            var pv = 2 * (1 - Dist.StudentTCdf(Math.Abs(t), dof));
            return new HstTerm(nm.Name, GroupName(nm.Group), ls.X[j], se, t, pv, Math.Abs(t) > tcrit, nm.Group);
        }).ToList();

        var fit = new double[n];
        var pts = new List<HstPoint>();
        // phương sai phần dư từng điểm: σ²(1 − hᵢᵢ), hᵢᵢ = xᵢᵀ Qxx xᵢ (đòn bẩy)
        for (var i = 0; i < n; i++)
        {
            var x = Row(rows[i]);
            double hydro = 0, season = 0, time = 0, lev = 0;
            for (var j = 0; j < p; j++)
            {
                var c = ls.X[j] * x[j];
                switch (names[j].Group) { case "H": hydro += c; break; case "S": season += c; break; case "T": time += c; break; }
                for (var k = 0; k < p; k++) lev += x[j] * ls.Qxx[j, k] * x[k];
            }
            fit[i] = ls.X[0] + hydro + season + time;
            var res = rows[i].Y - fit[i];
            var sr = res / (sigma * Math.Sqrt(Math.Max(1e-12, 1 - lev)));
            pts.Add(new HstPoint(rows[i].Date, rows[i].H, rows[i].Y, fit[i], hydro, season, time, res, sr,
                Math.Abs(sr) > 3 ? Lx.T("Bất thường (>3σ)", "Outlier (>3σ)") : Math.Abs(sr) > 2 ? Lx.T("Cần xem lại (>2σ)", "Review (>2σ)") : "",
                Math.Abs(sr) > 3 ? 3 : Math.Abs(sr) > 2 ? 2 : 0));
        }
        var r2 = LinAlg.R2(y, fit);
        var adj = 1 - (1 - r2) * (n - 1) / dof;
        var fstat = p > 1 ? r2 / (p - 1) / ((1 - r2) / dof) : 0;
        var fp = p > 1 ? 1 - Dist.FCdf(fstat, p - 1, dof) : 1;
        double dwNum = 0, dwDen = 0;
        for (var i = 0; i < n; i++) { var e = y[i] - fit[i]; dwDen += e * e; if (i > 0) { var d = e - (y[i - 1] - fit[i - 1]); dwNum += d * d; } }
        var dw = dwDen > 0 ? dwNum / dwDen : 2;
        // tỷ trọng biến thiên của từng thành phần (biên độ max − min)
        static double Range(IEnumerable<double> v) { var l = v.ToList(); return l.Max() - l.Min(); }
        double rh = Range(pts.Select(q => q.Hydro)), rs = Range(pts.Select(q => q.Season)), rt = Range(pts.Select(q => q.Time));
        var tot = Math.Max(1e-12, rh + rs + rt);
        // xu thế thời gian hiện tại (đạo hàm theo năm tại lần đo cuối)
        var thEnd = (rows[^1].Date.DayNumber - t0.DayNumber + 1) / 100.0;
        double trend = 0; var idx = p;
        if (o.TimeLog) { idx--; trend += ls.X[idx] / thEnd; }
        if (o.TimeLinear) { idx--; trend += ls.X[idx]; }
        trend *= 3.6525; // dθ = 1 ↔ 100 ngày → theo năm

        var notes = new List<string>();
        if (r2 < 0.7) notes.Add(Lx.T($"R² = {r2:0.000} thấp: mô hình giải thích được ít biến thiên – có thể thiếu yếu tố (nhiệt độ bê tông, mưa…) hoặc số liệu nhiễu.", $"R² = {r2:0.000} is low: the model explains little of the variation – a factor may be missing (concrete temperature, rainfall…) or the data is noisy."));
        if (dw < 1.2) notes.Add(Lx.T($"Durbin–Watson = {dw:0.00} < 1,2: phần dư tự tương quan mạnh – sai số chuẩn có thể bị đánh giá thấp, nên xem lại thành phần còn thiếu.", $"Durbin–Watson = {dw:0.00} < 1.2: residuals are strongly autocorrelated – standard errors may be underestimated; check for missing components."));
        if (ls.ConditionEstimate > 1e6) notes.Add(Lx.T("Các biến giải thích gần cộng tuyến – nên giảm bậc đa thức mực nước.", "The explanatory variables are nearly collinear – reduce the water level polynomial degree."));
        var bad = pts.Count(q => q.Level == 3);
        if (bad > 0) notes.Add(Lx.T($"{bad} lần đo lệch quá 3σ so với mô hình – kiểm tra thiết bị / sự kiện thực tế tại các ngày này.", $"{bad} readings deviate more than 3σ from the model – check the instrument / actual events on these dates."));
        if (o.TimeLinear || o.TimeLog)
            notes.Add(Lx.T($"Xu thế thời gian (không hồi phục) hiện tại ≈ {trend:0.###} đơn vị/năm", $"Current (irreversible) time trend ≈ {trend:0.###} units/year")
                + (Math.Abs(trend) > 3 * sigma ? Lx.T(" – lớn so với độ phân tán, cần theo dõi.", " – large compared with the scatter; keep under watch.") : "."));
        return new HstResult(n, p, dof, r2, adj, sigma, fstat, fp, dw, hmin, hmax, t0, terms, pts, rh / tot, rs / tot, rt / tot, trend, notes);
    }
}
