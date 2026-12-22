using AitoGSM.Domain.Tools;

namespace AitoGSM.UnitTests.Tools;

/// <summary>Lõi toán menu Tools (chủ dự án 27/11/2026) – đối chiếu giá trị tra bảng và số liệu tổng hợp có đáp án biết trước.</summary>
public sealed class ToolsMathTests
{
    /// <summary>Nhiễu tất định (LCG + Box–Muller) để kiểm thử lặp lại được.</summary>
    private sealed class Noise(uint seed)
    {
        private uint _s = seed;
        private double Uni() { _s = 1664525 * _s + 1013904223; return (_s + 0.5) / 4294967296.0; }
        public double Gauss(double sd) => sd * Math.Sqrt(-2 * Math.Log(Uni())) * Math.Cos(2 * Math.PI * Uni());
    }

    [Theory]
    [InlineData("t", 0.975, 10, 0, 2.228139)]
    [InlineData("t", 0.95, 30, 0, 1.697261)]
    [InlineData("F", 0.95, 3, 10, 3.708265)]
    [InlineData("F", 0.95, 1, 20, 4.351244)]
    [InlineData("chi2", 0.95, 5, 0, 11.070498)]
    [InlineData("chi2", 0.025, 10, 0, 3.246973)]
    [InlineData("z", 0.975, 0, 0, 1.959964)]
    public void PhanVi_DungBangTraCuu(string kind, double p, double a, double b, double expected)
    {
        var v = kind switch
        {
            "t" => Dist.StudentTQuantile(p, a), "F" => Dist.FQuantile(p, a, b), "chi2" => Dist.ChiSquareQuantile(p, a), _ => Dist.NormalQuantile(p),
        };
        Assert.Equal(expected, v, 4);
    }

    [Fact]
    public void BinhPhuongToiThieu_DaThucChinhXac()
    {
        var xs = Enumerable.Range(0, 12).Select(i => i * 0.5).ToArray();
        var a = new double[xs.Length, 3]; var l = new double[xs.Length];
        for (var i = 0; i < xs.Length; i++) { a[i, 0] = 1; a[i, 1] = xs[i]; a[i, 2] = xs[i] * xs[i]; l[i] = 2 + 3 * xs[i] - 0.5 * xs[i] * xs[i]; }
        var r = LinAlg.LeastSquares(a, l);
        Assert.Equal(2, r.X[0], 9); Assert.Equal(3, r.X[1], 9); Assert.Equal(-0.5, r.X[2], 9);
        Assert.True(r.Omega < 1e-15);
    }

    [Fact]
    public void Hst_TimLaiHeSo_PhatHienBatThuong()
    {
        var nz = new Noise(7);
        var t0 = new DateOnly(2021, 1, 1);
        var rows = new List<HstRow>();
        for (var d = 0; d < 4 * 365; d += 5)
        {
            var date = t0.AddDays(d);
            var h = 300 + 12 * Math.Sin(2 * Math.PI * d / 365.25 - 1) + 3 * Math.Sin(d / 40.0);   // mực nước dao động 285–315 m
            rows.Add(new HstRow(date, h, 0));
        }
        double hmin = rows.Min(r => r.H), hmax = rows.Max(r => r.H);
        // y thật = 5 + 8z − 3z² + 1,5·sin S + 0,8·cos S + 0,6·θ + 0,4·ln(1 + θ) + nhiễu 0,05 (HST-2: S lịch liên tục, θ = τ/100)
        rows = rows.Select(r =>
        {
            var z = (hmax - r.H) / (hmax - hmin); var s = AitoGSM.Domain.Forecast.HstCore.SeasonPhase(new DateTimeOffset(r.Date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)); var th = (r.Date.DayNumber - t0.DayNumber) / 100.0;
            return r with { Y = 5 + 8 * z - 3 * z * z + 1.5 * Math.Sin(s) + 0.8 * Math.Cos(s) + 0.6 * th + 0.4 * Math.Log(1 + th) + nz.Gauss(0.05) };
        }).ToList();
        var k = rows.Count / 2;
        rows[k] = rows[k] with { Y = rows[k].Y + 1.0 }; // một lần đo bất thường (+20σ)
        var res = HstModel.Fit(rows, new HstOptions(HDegree: 2, Harmonics: 1));
        Assert.True(res.R2 > 0.99, $"R² = {res.R2}");
        double C(string name) => res.Terms.Single(t => t.Name.StartsWith(name, StringComparison.Ordinal)).Value;
        Assert.Equal(8, C("a1"), 0); Assert.Equal(-3, C("a2"), 0);
        Assert.Equal(1.5, C("b1"), 1); Assert.Equal(0.8, C("c1 · cos"), 1);
        Assert.Equal(0.6, C("c1 · θ"), 1);
        var flagged = res.Points.Where(p => p.Flag.StartsWith("Bất thường", StringComparison.Ordinal)).ToList();
        Assert.Contains(flagged, p => p.Date == rows[k].Date);
        Assert.True(flagged.Count <= 2);
        Assert.InRange(res.TimeTrendPerYear, 2.0, 2.6); // 0,6·3,652425 + 0,4·3,652425/(1 + θ_cuối)
    }

    [Fact]
    public void Hst_SoLieuNganHon1Nam_BaoLoiRo()
    {
        var rows = Enumerable.Range(0, 60).Select(i => new HstRow(new DateOnly(2025, 1, 1).AddDays(i * 3), 300 + i % 7, i)).ToList();
        var ex = Assert.Throws<ToolException>(() => HstModel.Fit(rows, new HstOptions()));
        Assert.Contains("ít nhất 1 năm", ex.Message);
    }

    [Fact]
    public void ThuyChuan_VongKhep_PhanPhoiSaiSoKhepTheoChieuDai()
    {
        // A cố định 10,000; vòng A→B→C→A khép +6 mm, mỗi tuyến 1 km → mỗi trị đo số hiệu chỉnh −2 mm
        var obs = new List<LevelObs> { new("A", "B", 0.502, 1), new("B", "C", 0.702, 1), new("C", "A", -1.198, 1) };
        var r = LevelingNetwork.Adjust(obs, [new("A", 10.000)], new LevelOptions(SigmaKmMm: 2));
        Assert.All(r.Residuals, v => Assert.Equal(-2, v.VMm, 6));
        Assert.Equal(10.500, r.Points.Single(p => p.Point == "B").Height, 6);
        Assert.Equal(11.200, r.Points.Single(p => p.Point == "C").Height, 6);
        Assert.Equal(1, r.Dof);
        Assert.Equal(6.0 * 6 / 3 / 4, r.Chi2, 6); // Ω = Σv²·p = 3·4/(4·1) = 3
    }

    private static readonly Dictionary<string, double> Truth = new() { ["R1"] = 10.000, ["R2"] = 12.345, ["R3"] = 9.876, ["R4"] = 11.111, ["P1"] = 10.500, ["P2"] = 11.800, ["P3"] = 10.950 };
    private static readonly (string F, string T, double L)[] Lines =
    [
        ("R1", "R2", 0.8), ("R2", "R3", 1.1), ("R3", "R4", 0.9), ("R4", "R1", 1.0), ("R1", "P1", 0.5), ("P1", "P2", 0.6), ("P2", "R2", 0.7),
        ("P2", "P3", 0.4), ("P3", "R3", 0.6), ("P3", "R4", 0.8), ("P1", "R4", 0.9), ("R1", "R3", 1.3),
    ];
    private static List<LevelObs> Observe(Dictionary<string, double> h, Noise nz, double sdKm = 0.7) =>
        Lines.Select(x => new LevelObs(x.F, x.T, h[x.T] - h[x.F] + nz.Gauss(sdKm * Math.Sqrt(x.L)) / 1000, x.L)).ToList();

    [Fact]
    public void ThuyChuan_SaiSoTho_PhepThuW_ChiDungTriDo()
    {
        var obs = Observe(Truth, new Noise(11));
        obs[5] = obs[5] with { Dh = obs[5].Dh + 0.015 }; // sai số thô 15 mm ở P1→P2
        var r = LevelingNetwork.Adjust(obs, [new("R1", 10.000)], new LevelOptions(SigmaKmMm: 1));
        Assert.False(r.GlobalTestPassed);
        var worst = r.Residuals.OrderByDescending(x => Math.Abs(x.W)).First();
        Assert.Equal(6, worst.Index);
        Assert.True(worst.Suspect);
        Assert.Single(r.Residuals, x => x.Suspect); // Baarda: mỗi lần chỉ kết luận MỘT trị đo
        // bỏ trị đo sai → đạt
        var clean = obs.Where((_, i) => i != 5).ToList();
        var r2 = LevelingNetwork.Adjust(clean, [new("R1", 10.000)], new LevelOptions(SigmaKmMm: 1));
        Assert.True(r2.GlobalTestPassed, $"χ² = {r2.Chi2} ∉ [{r2.Chi2Lo}; {r2.Chi2Hi}]");
        Assert.DoesNotContain(r2.Residuals, x => x.Suspect);
        foreach (var p in r2.Points) Assert.InRange(p.Height - Truth[p.Point], -0.002, 0.002); // ±2 mm (nhiễu 0,7 mm/√km)
    }

    [Fact]
    public void ThuyChuan_LuoiTuDo_TrongTamBangDoCaoGanDung()
    {
        var r = LevelingNetwork.Adjust(Observe(Truth, new Noise(3)), [], new LevelOptions(SigmaKmMm: 1, ApproxHeight: 100));
        Assert.True(r.FreeNetwork);
        Assert.Equal(100, r.Points.Average(p => p.Height), 9);
        // chênh cao giữa các điểm giữ đúng
        Assert.InRange(r.Points.Single(p => p.Point == "R2").Height - r.Points.Single(p => p.Point == "R1").Height - (Truth["R2"] - Truth["R1"]), -0.002, 0.002);
    }

    [Fact]
    public void OnDinhMoc_TimDungMocGocDichChuyen_VaDiemLun()
    {
        var e1 = Observe(Truth, new Noise(21));
        var moved = new Dictionary<string, double>(Truth) { ["R3"] = Truth["R3"] - 0.012, ["P2"] = Truth["P2"] - 0.008 }; // R3 lún 12 mm, P2 lún 8 mm
        var e2 = Observe(moved, new Noise(99));
        var r = LevelingNetwork.Stability(e1, e2, ["R1", "R2", "R3", "R4"], new LevelOptions(SigmaKmMm: 1));
        Assert.Equal(["R3"], r.Unstable);
        Assert.True(r.CongruentAfter);
        var p2 = r.Points.Single(p => p.Point == "P2");
        Assert.StartsWith("Dịch chuyển có ý nghĩa", p2.Status);
        Assert.InRange(p2.DisplacementMm, -10, -6);
        Assert.StartsWith("Mốc gốc KHÔNG ổn định", r.Points.Single(p => p.Point == "R3").Status);
        Assert.StartsWith("Chưa đủ căn cứ", r.Points.Single(p => p.Point == "P1").Status);
    }

    [Fact]
    public void Lun_Terzaghi_TimLaiCv_VaDoLunCuoi()
    {
        double h = 5, cv = 10.0, sult = 300; var nz = new Noise(5); // 600 ngày → Tv ≈ 0,66, U ≈ 80 %
        var t0 = new DateOnly(2025, 1, 1);
        var rows = Enumerable.Range(0, 61).Select(i => new SettleRow(t0.AddDays(i * 10), sult * SettlementForecast.U(cv / 365.25 * i * 10 / (h * h)) + nz.Gauss(0.5))).ToList();
        var r = SettlementForecast.Forecast(rows, new SettleOptions(DrainageM: h));
        var tz = r.Methods.Single(m => m.Method.StartsWith("Terzaghi", StringComparison.Ordinal));
        Assert.True(tz.Ok, tz.Detail);
        Assert.InRange(tz.CvM2PerYear!.Value, 9.5, 10.5);
        Assert.InRange(tz.Ultimate!.Value, 294, 306);
        var asa = r.Methods.Single(m => m.Method == "Asaoka");
        Assert.True(asa.Ok, asa.Detail);
        Assert.InRange(asa.Ultimate!.Value, 285, 315);
        Assert.InRange(asa.CvM2PerYear!.Value, 7, 13);
    }

    [Fact]
    public void Lun_Terzaghi_GiaiDoanDau_KhongTachDuocCv_BaoRo()
    {
        double h = 5, cv = 2.0, sult = 300; // 400 ngày → Tv ≈ 0,09: chỉ xác định được S_cuối·√Cv
        var t0 = new DateOnly(2025, 1, 1);
        var rows = Enumerable.Range(0, 41).Select(i => new SettleRow(t0.AddDays(i * 10), sult * SettlementForecast.U(cv / 365.25 * i * 10 / (h * h)))).ToList();
        var tz = SettlementForecast.Forecast(rows, new SettleOptions(DrainageM: h)).Methods.Single(m => m.Method.StartsWith("Terzaghi", StringComparison.Ordinal));
        Assert.False(tz.Ok);
        Assert.Contains("không tách riêng được", tz.Detail);
    }

    [Fact]
    public void Lun_Hyperbol_SoLieuChinhXac()
    {
        // ΔS = t/(10 + 0,004·t) → S_cuối = 250 mm, t90 = 9·10/0,004 = 22 500 ngày
        var t0 = new DateOnly(2025, 3, 1);
        var rows = Enumerable.Range(0, 30).Select(i => new SettleRow(t0.AddDays(i * 15), 20 + (i == 0 ? 0 : i * 15 / (10 + 0.004 * i * 15)))).ToList();
        // TL-07: số liệu chỉ tới ΔS/ΔS∞ ≈ 18 % – tự dò không có đoạn thẳng U 60–90 % ⇒ không áp dụng
        var auto = SettlementForecast.Forecast(rows, new SettleOptions()).Methods.Single(m => m.Method == "Hyperbol");
        Assert.False(auto.Ok);
        // chọn tay cả chuỗi làm đoạn thẳng: β = 0,004 đúng; ΔS∞ = 0,82/β = 205 mm (hệ số Tan & Chew)
        var r = SettlementForecast.Forecast(rows, new SettleOptions(HyperFrom: t0, HyperTo: t0.AddDays(435)));
        var hy = r.Methods.Single(m => m.Method == "Hyperbol");
        Assert.Equal(0.004, r.HyperBeta!.Value, 12);
        Assert.Equal(270, r.HyperRawUltimate!.Value, 6);
        Assert.Equal(20 + 0.82 / 0.004, hy.Ultimate!.Value, 6);
        Assert.Equal(1, hy.R2!.Value, 9);
        // sau lần đo cuối: hyperbol tiệm cận đã hiệu chỉnh, nối liên tục tại t = 435 ngày
        double tl = 435, dsl = tl / (10 + 0.004 * tl), bf = 0.004 / 0.82, af = tl / dsl - bf * tl, ds90 = 0.9 * 0.82 / 0.004;
        Assert.Equal(t0.AddDays((int)Math.Round(af * ds90 / (1 - bf * ds90))), hy.T90);
        Assert.Contains(r.Methods, m => m.Method.StartsWith("Terzaghi", StringComparison.Ordinal) && !m.Ok && m.Detail.Contains("chiều dài đường thấm"));
    }
}
