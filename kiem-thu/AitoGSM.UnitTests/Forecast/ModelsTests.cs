using AitoGSM.Domain.Forecast;

namespace AitoGSM.UnitTests.Forecast;

/// <summary>Nghiệm tham chiếu cho họ mô hình dùng chung Đợt 2–4 (ST01–03, EX05, SP04, M01, A03–A06, ARX, Kalman, kiểm định).</summary>
public sealed class ModelsTests
{
    private static readonly DateTimeOffset T0 = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static Scenario Hold(double h) => (_, _) => h;

    // ---------------------------------------------------------------- không gian
    [Fact]
    public void LunLech_DoDocDayCung()
    {
        var r = Spatial.Differential([new("M1", 0, 0, 30), new("M2", 20, 0, 18)]);
        var d = Assert.Single(r);
        Assert.Equal(12, d.Delta, 12); Assert.Equal(20, d.L, 12); Assert.Equal(12 / 1000.0 / 20, d.Slope, 15);
        Assert.Equal(-12, Spatial.Differential([new("M1", 0, 0, 18), new("M2", 20, 0, 30)])[0].Delta, 12); // KT04 đổi dấu giữ dấu
    }

    [Fact]
    public void MatPhang_KhoiPhuc_GocNghieng_Huong()
    {
        // s = 10 + 2x − 1y (mm, x,y m) → độ dốc √5 mm/m, hướng lún tăng: phương vị atan2(2, −1)
        var pts = new[] { (0.0, 0.0), (30, 0), (0, 40), (30, 40), (15, 20) }.Select((p, i) => new PointValue($"M{i}", p.Item1, p.Item2, 10 + 2 * p.Item1 - p.Item2)).ToList();
        var f = Spatial.Plane(pts);
        Assert.Equal(2, f.B, 9); Assert.Equal(-1, f.C, 9); Assert.Equal(10, f.A, 9);
        Assert.Equal(Math.Atan(Math.Sqrt(5) / 1000) * 180 / Math.PI, f.TiltDeg, 9);
        Assert.Equal((Math.Atan2(2, -1) * 180 / Math.PI + 360) % 360, f.DirectionDeg, 9);
        Assert.Equal(0, f.Sigma!.Value, 6);
    }

    /// <summary>TL-21: dán tọa độ VN-2000 (X Bắc, Y Đông) với xNorth = true → hướng lún giống hệt khi nhập (Đông, Bắc); trước đây bị lật thành 90° − az.</summary>
    [Fact]
    public void TL21_MatPhang_XBac_HuongKhongLat()
    {
        var en = new[] { (0.0, 0.0), (30, 0), (0, 40), (30, 40), (15, 20) }.Select((p, i) => new PointValue($"M{i}", p.Item1, p.Item2, 10 + 2 * p.Item1 - p.Item2)).ToList();
        var az = Spatial.Plane(en).DirectionDeg;                                              // x Đông, y Bắc
        var vn = en.Select(p => p with { X = p.Y + 2_345_000, Y = p.X + 567_000 }).ToList(); // X Bắc, Y Đông (cỡ VN-2000)
        var f = Spatial.Plane(vn, xNorth: true);
        Assert.Equal(az, f.DirectionDeg, 6);
        Assert.True(f.XNorth);
        Assert.Equal(Math.Atan(Math.Sqrt(5) / 1000) * 180 / Math.PI, f.TiltDeg, 9);
    }

    /// <summary>TL-21: σ độ nghiêng và σ hướng lan truyền từ Qxx: lưới đối xứng 5 mốc (Q_bb = Q_cc = 1/100, Q_bc = 0) → σ_g = σ/10, σ_hướng = σ/(10·g) rad.</summary>
    [Fact]
    public void TL21_MatPhang_SaiSoDoNghiengVaHuong()
    {
        var f = Spatial.Plane([new("A", 0, 0, 10), new("B", 10, 0, 15), new("C", 0, 10, 7), new("D", 10, 10, 12), new("E", 5, 5, 11)]);
        Assert.Equal(0.5, f.B, 9); Assert.Equal(-0.3, f.C, 9);
        var s = f.Sigma!.Value; var g = Math.Sqrt(0.5 * 0.5 + 0.3 * 0.3);
        Assert.Equal(s / 10 / 1000, f.SigmaTiltRatio!.Value, 12);
        Assert.Equal(s / 10 / g * 180 / Math.PI, f.SigmaDirectionDeg!.Value, 9);
        Assert.NotNull(f.TiltSignificant);
        var three = Spatial.Plane([new("A", 0, 0, 10), new("B", 10, 0, 15), new("C", 0, 10, 7)]);
        Assert.Null(three.SigmaTiltRatio); Assert.Null(three.SigmaDirectionDeg);       // không có độ dư
    }

    private static readonly DateTimeOffset E1 = new(2026, 1, 10, 0, 0, 0, TimeSpan.FromHours(7)), E2 = E1.AddDays(30), E3 = E1.AddDays(60);
    private static Dictionary<string, IReadOnlyList<(DateTimeOffset T, double S)>> Sr(params (string Code, (DateTimeOffset T, double S)[] Pts)[] m) =>
        m.ToDictionary(x => x.Code, x => (IReadOnlyList<(DateTimeOffset T, double S)>)x.Pts);

    /// <summary>TL-21: mặt phẳng / lún lệch dùng MỘT kỳ chung, không trộn lần đo cuối của từng mốc ở các kỳ khác nhau.</summary>
    [Fact]
    public void TL21_KyChung_KhongTronKy()
    {
        // M5 mất ở kỳ 3 → kỳ 3 còn 4/5 mốc (≥ 80 %) → dùng kỳ 3, M5 bị loại (không lấy số kỳ 2 của M5)
        var s = Sr(("M1", [(E1, 1), (E2, 2), (E3, 3)]), ("M2", [(E1, 1), (E2, 2), (E3, 3)]), ("M3", [(E1, 1), (E2, 2), (E3, 3)]),
                   ("M4", [(E1, 1), (E2, 2), (E3, 3)]), ("M5", [(E1, 1), (E2, 20)]));
        var p = Spatial.CommonEpoch(s)!;
        Assert.Equal(E3, p.At);
        Assert.Equal(["M1", "M2", "M3", "M4"], p.Values.Select(v => v.Code).Order());
        Assert.All(p.Values, v => Assert.Equal(3, v.Value));
        Assert.Equal(["M5"], p.Missing);
        Assert.True(p.Mixed);
        // kỳ 3 chỉ có 2/5 mốc → lùi về kỳ 2 (đủ 5 mốc)
        var s2 = Sr(("M1", [(E1, 1), (E2, 2), (E3, 3)]), ("M2", [(E1, 1), (E2, 2), (E3, 3)]), ("M3", [(E1, 1), (E2, 2)]), ("M4", [(E1, 1), (E2, 2)]), ("M5", [(E1, 1), (E2, 2)]));
        var q = Spatial.CommonEpoch(s2)!;
        Assert.Equal(E2, q.At); Assert.Equal(5, q.Values.Count); Assert.Empty(q.Missing);
        // người dùng chọn kỳ 1
        var u = Spatial.CommonEpoch(s2, E1)!;
        Assert.Equal(E1, u.At); Assert.All(u.Values, v => Assert.Equal(1, v.Value));
        // mọi mốc đo cùng kỳ → không trộn kỳ
        Assert.False(Spatial.CommonEpoch(Sr(("A", [(E1, 1), (E2, 2)]), ("B", [(E1, 1), (E2, 2)]), ("C", [(E1, 1), (E2, 2)])))!.Mixed);
    }

    /// <summary>TL-22: biến dạng góc β = Δs/L − ω, ω – nghiêng cứng của mặt phẳng lún dọc cặp mốc. Lún nghiêng phẳng thuần → β = 0 mọi cặp;
    /// mốc lún cục bộ thêm → β khác 0 ở các cặp chứa mốc đó; không có mặt phẳng → β = null.</summary>
    [Fact]
    public void TL22_BienDangGoc_TruNghiengCung()
    {
        var xy = new[] { (0.0, 0.0), (30, 0), (0, 40), (30, 40), (15, 20) };
        var rigid = xy.Select((p, i) => new PointValue($"M{i}", p.Item1, p.Item2, 10 + 2 * p.Item1 - p.Item2)).ToList();
        var pr = Spatial.Plane(rigid);
        var d = Spatial.Differential(rigid, plane: pr);
        Assert.All(d, x => { Assert.NotEqual(0, x.Slope); Assert.Equal(0, x.AngularDistortion!.Value, 12); });
        var bump = rigid.Select(p => p.Point == "M4" ? p with { Value = p.Value + 6 } : p).ToList();
        var pb = Spatial.Plane(bump);
        var db = Spatial.Differential(bump, plane: pb);
        foreach (var x in db)
        {
            var pa = bump.Single(p => p.Point == x.A); var pc = bump.Single(p => p.Point == x.B);
            var omega = (pb.B * (pa.X - pc.X) + pb.C * (pa.Y - pc.Y)) / 1000 / x.L;
            Assert.Equal(x.Slope - omega, x.AngularDistortion!.Value, 12);
        }
        Assert.True(db.Where(x => x.A == "M4" || x.B == "M4").All(x => Math.Abs(x.AngularDistortion!.Value) > 1e-6));
        Assert.Null(Spatial.Differential(bump)[0].AngularDistortion);
    }

    [Fact]
    public void MatPhang_ThangHang_LunDeu()
    {
        Assert.Equal("COLLINEAR", Assert.Throws<ForecastException>(() => Spatial.Plane([new("A", 0, 0, 1), new("B", 10, 0, 2), new("C", 20, 0, 3)])).Code); // KT05
        var u = Spatial.Plane([new("A", 0, 0, 25), new("B", 10, 0, 25), new("C", 0, 10, 25), new("D", 10, 10, 25)]); // KT06
        Assert.Equal(0, u.TiltDeg, 12); Assert.True(double.IsNaN(u.DirectionDeg));
        Assert.Equal(0.25, Spatial.Gradient(105, 100, 20), 12);
    }

    // ---------------------------------------------------------------- tiệm cận
    private static SeriesSet Curve(Func<double, double> f, int n = 60, double step = 5) =>
        new([.. Enumerable.Range(0, n).Select(i => new ObsPoint(T0.AddDays(step * i), f(step * i)))], new Dictionary<string, IReadOnlyList<ObsPoint>>());

    [Fact]
    public void TiemCan_Mu_Hyperbol_Gompertz()
    {
        var e = Asymptotic.Fit(Asymptotic.Exponential, Curve(t => 200 - 150 * Math.Exp(-t / 50)), T0.AddYears(5));
        Assert.Equal(200, e.Coefficients[0].Value, 4); Assert.Equal(50, e.Coefficients[2].Value, 2);
        var h = Asymptotic.Fit(Asymptotic.Hyperbolic, Curve(t => 20 + t / (2 + 0.01 * t)), T0.AddYears(5));
        Assert.Equal(120, h.Coefficients[3].Value, 6);
        var g = Asymptotic.Fit(Asymptotic.Gompertz, Curve(t => 300 * Math.Exp(-2 * Math.Exp(-0.02 * t))), T0.AddYears(5));
        Assert.Equal(300, g.Coefficients[0].Value, 3); Assert.Equal(0.02, g.Coefficients[2].Value, 6);
        // dự báo đúng đường cong
        Assert.Equal(200 - 150 * Math.Exp(-400.0 / 50), e.Forecast([T0.AddDays(400)], Hold(0))[0], 3);
        // KT07: tuyến tính không tiệm cận → không ép
        Assert.Throws<ForecastException>(() => Asymptotic.Fit(Asymptotic.Exponential, Curve(t => 2 * t + 1), T0.AddYears(5)));
        Assert.Throws<ForecastException>(() => Asymptotic.Fit(Asymptotic.Hyperbolic, Curve(t => 50 - 0.1 * t), T0.AddYears(5)));
    }

    // ---------------------------------------------------------------- HST / HTT / HST động
    private static (SeriesSet Data, Func<DateTimeOffset, double> H) Dam(Func<DateTimeOffset, double, double, double> u, int days = 1100, double? tau = null)
    {
        double H(DateTimeOffset t) { var d = (t - T0).TotalDays; return 100 + 8 * Math.Sin(2 * Math.PI * d / 365.25 + 1) + 3 * Math.Sin(2 * Math.PI * d / 97); }
        var hs = Enumerable.Range(0, days).Select(i => new ObsPoint(T0.AddDays(i), H(T0.AddDays(i)))).ToList();
        var hf = new List<double>(); double prev = H(T0);
        foreach (var p in hs) { if (tau is { } tt) { var a = Math.Exp(-1 / tt); prev = a * prev + (1 - a) * p.V!.Value; } else prev = p.V!.Value; hf.Add(prev); }
        var ys = Enumerable.Range(0, days / 3).Select(i => new ObsPoint(T0.AddDays(3 * i), u(T0.AddDays(3 * i), hf[3 * i], 0))).ToList();
        return (new SeriesSet(ys, new Dictionary<string, IReadOnlyList<ObsPoint>> { [Hydrostatic.H] = hs }), H);
    }

    [Fact]
    public void HST_KhoiPhucHeSo_VaDuBaoTheoKichBan()
    {
        // u = 2 + 5z + 3z² + 1,2 sinS − 0,7 cosS + 0,5θ, z theo miền H của chính tập huấn luyện → so dự báo với nghiệm đúng
        var (data, _) = Dam((t, h, _) => 0);
        var hh = data.Drivers[Hydrostatic.H]; double hmin = double.MaxValue, hmax = double.MinValue;
        foreach (var p in data.Y) { var hv = Align.Nearest(hh, p.T, 1)!.Value; hmin = Math.Min(hmin, hv); hmax = Math.Max(hmax, hv); }
        double U(DateTimeOffset t, double h) { var z = (hmax - h) / (hmax - hmin); var s = HstCore.SeasonPhase(t); var th = (t - data.Y[0].T).TotalDays / 100.0; return 2 + 5 * z + 3 * z * z + 1.2 * Math.Sin(s) - 0.7 * Math.Cos(s) + 0.5 * th; }
        var ys = data.Y.Select(p => new ObsPoint(p.T, U(p.T, Align.Nearest(hh, p.T, 1)!.Value))).ToList();
        var d2 = data with { Y = ys };
        var m = Hydrostatic.Fit(Hydrostatic.Hst, d2, T0.AddYears(10), new Hydrostatic.Options(2, 1, true, false));
        Assert.Equal(1, m.R2!.Value, 9);
        Assert.Equal(5, m.Coefficients.Single(c => c.Name == "a1 · z^1").Value, 6);
        var tf = ys[^1].T.AddDays(30);
        Assert.Equal(U(tf, 104), m.Forecast([tf], Hold(104))[0], 6);
        Assert.Throws<ForecastException>(() => m.Forecast([tf], (_, _) => null)); // thiếu kịch bản → lỗi, không 0
    }

    [Fact]
    public void HST_DongChonTau_HTT_CanNhietDo()
    {
        var (data, _) = Dam((t, hf, _) => 10 + 0.8 * hf + 0.002 * (t - T0).TotalDays, tau: 30);
        var m = Hydrostatic.Fit(Hydrostatic.HstDynamic, data, T0.AddYears(10), new Hydrostatic.Options(1, 0, true, false));
        Assert.Equal(30, m.Coefficients.Single(c => c.Name == "τ").Value);
        Assert.Equal("MISSING_DRIVER", Assert.Throws<ForecastException>(() => Hydrostatic.Fit(Hydrostatic.Htt, data, T0.AddYears(10), new())).Code);
    }

    // ---------------------------------------------------------------- ARX / Kalman
    [Fact]
    public void ARX_KhoiPhuc_DuBaoDeQuy()
    {
        double X(int d) => 50 + 10 * Math.Sin(d / 9.0) + 4 * Math.Sin(d / 2.3);
        var y = new double[300]; y[0] = 100;
        for (var d = 1; d < 300; d++) y[d] = 3 + 0.6 * y[d - 1] + 0.5 * X(d) + 0.2 * X(d - 1);
        var data = new SeriesSet([.. Enumerable.Range(0, 260).Select(d => new ObsPoint(T0.AddDays(d + 0.5), y[d]))],
            new Dictionary<string, IReadOnlyList<ObsPoint>> { ["H"] = [.. Enumerable.Range(-12, 320).Select(d => new ObsPoint(T0.AddDays(d + 0.5), X(d)))] });
        var m = Arx.Fit(data, T0.AddYears(5), ["H"]);
        Assert.Equal(0.6, m.Coefficients.Single(c => c.Name == "φ1").Value, 6);
        var times = Enumerable.Range(260, 20).Select(d => T0.AddDays(d + 0.5)).ToList();
        var f = m.Forecast(times, (_, t) => X((int)Math.Floor((t - T0).TotalDays)));
        for (var i = 0; i < 20; i++) Assert.Equal(y[260 + i], f[i], 5);
    }

    [Fact]
    public void Kalman_HoiQuyDong_HeSo()
    {
        var rnd = new Random(1);
        double X(int d) => 20 + 5 * Math.Sin(d / 7.0);
        var data = new SeriesSet([.. Enumerable.Range(0, 200).Select(d => new ObsPoint(T0.AddDays(d + 0.5), 3 + 2 * X(d) + (rnd.NextDouble() - 0.5) * 0.1))],
            new Dictionary<string, IReadOnlyList<ObsPoint>> { ["GW"] = [.. Enumerable.Range(0, 260).Select(d => new ObsPoint(T0.AddDays(d + 0.5), X(d)))] });
        var m = Kalman.Fit(data, T0.AddYears(5), ["GW"], false);
        Assert.InRange(m.Coefficients.Single(c => c.Name == "β[GW]").Value, 1.95, 2.05);
        Assert.InRange(m.Forecast([T0.AddDays(230.5)], (_, t) => X(230))[0], 3 + 2 * X(230) - 0.2, 3 + 2 * X(230) + 0.2);
        var tr = Kalman.Fit(new SeriesSet([.. Enumerable.Range(0, 100).Select(d => new ObsPoint(T0.AddDays(d + 0.5), 0.5 * d))], new Dictionary<string, IReadOnlyList<ObsPoint>>()), T0.AddYears(5), [], true);
        Assert.InRange(tr.Forecast([T0.AddDays(119.5)], Hold(0))[0], 59, 60.5);
    }

    // ---------------------------------------------------------------- kiểm định chung
    [Fact]
    public void KiemDinh_CuonChieu_TotHonDoiChung_CoDoPhu()
    {
        var rnd = new Random(3);
        var data = Curve(t => 200 - 150 * Math.Exp(-t / 80) + (rnd.NextDouble() - 0.5), 120, 3);
        var v = ModelValidation.Rolling(Asymptotic.Fitter(Asymptotic.Exponential), data, 30);
        Assert.True(v.Samples > 50);
        Assert.True(v.Rmse < v.BaselineRmse, $"{v.Rmse} vs {v.BaselineRmse}");
        Assert.NotNull(v.Coverage90);
        Assert.Equal(ForecastStatus.ModelUnvalidated, ModelValidation.Accept(v, null).Status);
        Assert.Equal(ForecastStatus.ModelValid, ModelValidation.Accept(v, new AcceptanceCriteria(MaxRmseMm: 2, MinSamples: 20)).Status);
    }
}
