using AitoMonitoring.Domain.Tools;
using Xunit.Abstractions;

namespace AitoMonitoring.UnitTests.Tools;

/// <summary>
/// Nhóm Tools "Hố đào – tầng hầm" (03/12/2026): đối chiếu với số liệu và kết quả in trong luận án TS Trần Ngọc Đông (2014) – tài liệu "tl1".
/// Luận án in kết quả làm tròn (mm tới 0,01–0,1; hệ số tới 10⁻⁷ m) nên so trong phạm vi làm tròn.
/// </summary>
public sealed class ExcavationThesisTests(ITestOutputHelper log)
{
    private static readonly DateTimeOffset D1 = new(2012, 5, 1, 0, 0, 0, TimeSpan.Zero), D2 = new(2012, 5, 8, 0, 0, 0, TimeSpan.Zero);

    [Fact] // (2.1)–(2.7), (2.8)–(2.10), (3.3)–(3.4), Bảng 4.2
    public void Design_formulas()
    {
        var z = ExDesign.Zone(20, 30, 10, 30, 0.5, null);
        var t = Math.Tan(30 * Math.PI / 180);
        Assert.Equal(20 * t, z.Bo, 9);
        Assert.Equal(30 * (5 + 40) / 300.0, z.Sw2!.Value, 9);
        Assert.Equal((0.5 + 4.5) * t / 10, z.Smax!.Value, 9);
        Assert.Equal(10 / (Math.Sqrt(2 * Math.PI) * t), z.Di, 9);
        Assert.Equal(0.17, ExDesign.RequiredAccuracy(1, 3), 2);
        var lv = ExDesign.Leveling(2, 2);
        Assert.Equal(2 / Math.Sqrt(10), lv.MBase, 9); Assert.Equal(4 / Math.Sqrt(10), lv.MObs, 9);
        var hz = ExDesign.Horizontal(5, 2);
        Assert.Equal(5 / Math.Sqrt(5), hz.MBase, 9);
        Assert.Equal("WARN", ExDesign.ControlLevel(3.5, 3, 5)); Assert.Equal("STOP", ExDesign.ControlLevel(5, 3, 5)); Assert.Equal("NORMAL", ExDesign.ControlLevel(2.9, 3, 5));
    }

    [Fact] // Bảng 2.1–2.5: đáy ống ổn định, hiệu chỉnh sai số khép đỉnh ống (+3 mm) → −14.7 / −20.5 / −32.0
    public void Magnet_bottom_stable_matches_table_2_5()
    {
        ExMagRead R(DateTimeOffset t, string p, double l) => new(t, p, l);
        var reads = new[] { R(D1, "REF", 20.126), R(D2, "REF", 20.126),
            R(D1, "BAN-3", 7.012), R(D2, "BAN-3", 7.042), R(D1, "BAN-2", 10.121), R(D2, "BAN-2", 10.140) };
        var lev = new Dictionary<DateTimeOffset, double> { [D1] = 20.126, [D2] = 20.123 };
        var r = ExMagnet.Compute(reads, lev, "STABLE", 0);
        var b3 = r.Rows.Single(x => x.Point == "BAN-3" && x.T == D2);
        Assert.Equal(-30, b3.SRaw, 6); Assert.Equal(-32.0, b3.S, 1); Assert.Equal(-1.95, b3.Correction!.Value, 2);
        var b2 = r.Rows.Single(x => x.Point == "BAN-2" && x.T == D2);
        Assert.Equal(-19, b2.SRaw, 6); Assert.Equal(-20.5, b2.S, 1);
    }

    [Fact] // Bảng 2.6–2.8: đáy không ổn định, đỉnh ống làm chuẩn → −22 / −29 / −39
    public void Magnet_bottom_unstable_matches_tables_2_6_to_2_8()
    {
        DateTimeOffset a = new(2012, 9, 15, 0, 0, 0, TimeSpan.Zero), b = new(2012, 10, 15, 0, 0, 0, TimeSpan.Zero);
        var reads = new ExMagRead[] { new(a, "B1", 9.152), new(b, "B1", 9.158), new(a, "B2", 5.006), new(b, "B2", 5.019), new(a, "B3", 1.568), new(b, "B3", 1.591) };
        var r = ExMagnet.Compute(reads, new Dictionary<DateTimeOffset, double> { [a] = 10.528, [b] = 10.512 }, "UNSTABLE", 0);
        Assert.Equal(-22, r.Rows.Single(x => x.Point == "B1" && x.T == b).S, 6);
        Assert.Equal(-29, r.Rows.Single(x => x.Point == "B2" && x.T == b).S, 6);
        Assert.Equal(-39, r.Rows.Single(x => x.Point == "B3" && x.T == b).S, 6);
    }

    [Fact] // Bảng 5.1–5.3: ICL5, α = 90°, đáy ổn định (sâu 27 m): 0.5 m → 14.20 / 4.60; 1.0 m → 13.74 / 4.52; 4.0 m → 14.51 / 4.01
    public void Inclinometer_geodetic_correction_matches_table_5_3()
    {
        var t = D2;
        var rows = new List<ExIclRead> { new(t, 0.5, 7.85, 0.11), new(t, 1.0, 7.51, 0.11), new(t, 1.5, 7.23, 0.10), new(t, 4.0, 9.00, 0.11) };
        for (var d = 4.5; d <= 27.0001; d += 0.5) rows.Add(new(t, Math.Round(d, 1), 0, 0));
        var r = ExIncl.Compute(rows, [new ExIclGeo(t, -4.6, 14.2)], 90, bottomStable: true, displacementGiven: true);
        var top = r.Top.Single();
        Assert.Equal(14.2, top.GeoA!.Value, 6); Assert.Equal(4.6, top.GeoB!.Value, 6);
        Assert.Equal(-6.35, top.OmegaA!.Value, 6); Assert.Equal(-4.49, top.OmegaB!.Value, 6);
        ExIclRow At(double d) => r.Rows.Single(x => Math.Abs(x.Depth - d) < 1e-9);
        Assert.Equal(14.20, At(0.5).FinalA, 2); Assert.Equal(4.60, At(0.5).FinalB, 2);
        Assert.Equal(13.74, At(1.0).FinalA, 2); Assert.Equal(4.52, At(1.0).FinalB, 2);
        Assert.Equal(14.51, At(4.0).FinalA, 2); Assert.Equal(4.01, At(4.0).FinalB, 2);
        // ICL1, α = 270° (Bảng 5.2): (−4.3; 4.0) → (−4.0; −4.3)
        var r1 = ExIncl.Compute([new(t, 0.5, 3.78, 0.04), new(t, 27, 0, 0)], [new ExIclGeo(t, -4.3, 4.0)], 270, true, true);
        Assert.Equal(-4.0, r1.Top[0].GeoA!.Value, 9); Assert.Equal(-4.3, r1.Top[0].GeoB!.Value, 9);
        Assert.Equal(7.78, r1.Top[0].OmegaA!.Value, 9);
    }

    [Fact] // Số đọc thô hai chiều → độ lệch đoạn, tích lũy từ đáy
    public void Inclinometer_raw_cumulative_from_bottom()
    {
        Assert.Equal(0.5 * 1000 * (200 - (-200)) / (2 * 25000.0), ExIncl.Segment(200, -200, 0.5, 25000), 12);
        var rows = new[] { new ExIclRead(D1, 1, 0, 0), new ExIclRead(D1, 2, 0, 0), new ExIclRead(D2, 1, 1, 0), new ExIclRead(D2, 2, 2, 0) };
        var r = ExIncl.Compute(rows, [], 0, true, false);
        Assert.Equal(3, r.Rows.Single(x => x.T == D2 && x.Depth == 1).FinalA, 9);
        Assert.Equal(2, r.Rows.Single(x => x.T == D2 && x.Depth == 2).FinalA, 9);
    }

    private static readonly (string, double, double, double, double, double, double)[] Golden =
    [
        ("QT1", 39.752, 51.483, -2.7, 2.4, 3.5, 1.6), ("QT2", 64.716, 7.950, -2.1, 2.1, 3.7, 1.9), ("QT4", 85.778, -15.849, -0.4, 1.5, 2.9, 1.9),
        ("QT6", 45.192, -51.068, 1.2, 2.0, 3.1, 0.8), ("QT7", 3.210, -50.952, 0.7, 0.6, 1.7, 0.7), ("QT8", -51.441, -50.956, -1.7, 1.4, -0.9, 0.9),
        ("QT9", -71.572, -30.997, -0.2, 1.4, -5.2, 0.7), ("QT11", -71.445, 20.863, -2.7, 1.7, -2.1, 2.0), ("QT13", -37.928, 59.749, 1.0, 2.6, 2.4, 1.5),
        ("QT14", -6.261, 59.776, -2.9, 2.9, 3.1, 1.4),
    ];

    [Fact] // Bảng 5.11 – Golden Palace: a_X = −1.0, a_Y = 1.2 mm, α ≈ 7″, m ≈ 1.000010, m_MH = 2.49, m₀ = 1.72, F = 2.096 < F(16, 20) = 2.20
    public void Wall_horizontal_plane_model_matches_golden_palace()
    {
        var pts = Golden.Select(g => new ExWallPt(g.Item1, g.Item2, g.Item3, g.Item4, g.Item6, g.Item5, g.Item7, null, true)).ToList();
        var h = ExWall.Helmert(pts);
        log.WriteLine($"aX={h.Ax} aY={h.Ay} alpha={h.AlphaRad * 206264.8}\" m={1 + h.DeltaM} mMH={h.Fit.MMh} m0={h.Test!.M0} F={h.Test.F} Fgh={h.Test.FCrit}");
        Assert.Equal(-0.98, h.Ax, 2); Assert.Equal(1.22, h.Ay, 2);
        Assert.Equal(0.0000318, h.AlphaRad, 6); Assert.Equal(0.0000095, h.DeltaM, 6);
        // Phần dư giống hệt luận án: [v²] = 49.5 ⇒ luận án in m_MH = 2.49 = √([v²]/8), trong khi công thức (4.21) của chính luận án là √([v²]/(2n − k)) = √(49.5/16) = 1.76.
        // Lõi giữ đúng công thức (4.21); F = 1.76²/1.72² = 1.05 < 2.20 – cùng kết luận "tường không biến dạng".
        Assert.Equal(49.5, h.Fit.V.Sum(v => v * v), 0); Assert.Equal(1.76, h.Fit.MMh, 2); Assert.Equal(1.72, h.Test.M0, 2);
        Assert.Equal(2.20, h.Test.FCrit, 1); Assert.True(h.Test.Pass);
        Assert.Equal((16, 20), (h.Test.Df1, h.Test.Df2));
    }

    [Fact] // Bảng 5.13 – cạnh AB: q = 0.0417·x + 1.30 (mm, x m), m_MH = 0.28
    public void Wall_edge_line_matches_table_5_13()
    {
        var m = ExModel.Space([new("QT6", 46.205, 0, 3.1, 0.8, true), new("QT7", 4.223, 0, 1.7, 0.7, true), new("QT8", -50.428, 0, -0.9, 0.9, true)], "LINE");
        Assert.Equal(0.0417, m.Fit.Coef[0], 4); Assert.Equal(1.30, m.Fit.Coef[1], 2); Assert.Equal(0.28, m.Fit.MMh, 2);
    }

    [Fact] // Bảng 5.14 – mặt phẳng đứng: q = −0.0444·X − 0.3826·H − 0.24 (mm), m_MH = 2.95, m₀ = 1.29, F = 5.229 < F(2, 5) = 5.786
    public void Wall_vertical_plane_matches_table_5_14()
    {
        var m = ExModel.Space([new("DT13", -61.764, 2.340, 0.2, 0.9, true), new("DT14", -27.986, 2.340, 1.1, 0.7, true), new("DT16", 40.027, 2.340, -2.5, 1.4, true),
            new("DT15GM", 10.765, -3.510, 3.3, 1.6, true), new("DT16GM", 38.957, -3.510, -3.3, 1.6, true)], "VPLANE");
        log.WriteLine($"a={m.Fit.Coef[0]} b={m.Fit.Coef[1]} c={m.Fit.Coef[2]} mMH={m.Fit.MMh} F={m.Test!.F}");
        Assert.Equal(-0.0444, m.Fit.Coef[0], 4); Assert.Equal(-0.3826, m.Fit.Coef[1], 3); Assert.Equal(-0.24, m.Fit.Coef[2], 2);
        Assert.Equal(2.95, m.Fit.MMh, 2); Assert.Equal(1.29, m.Test.M0, 2); Assert.Equal(5.229, m.Test.F, 1); Assert.Equal(5.786, m.Test.FCrit, 2);
        Assert.Equal(-1.4, m.Fit.At(ExModel.Row("VPLANE", 6.014, 2.340)).Value, 1); // Bảng 5.15 – DT15
        Assert.Equal(2.3, m.Fit.At(ExModel.Row("VPLANE", -27.968, -3.510)).Value, 1);
    }

    [Fact] // Bảng 5.5 – móng bè: S = −0.0001·x + 0.0056·y − 7.92 (mm), m_MH = 0.13, m₀ = 0.44, F = 0.09 < F(8, 11) = 2.948
    public void Settlement_plane_matches_table_5_5()
    {
        var p = new (string, double, double, double, double)[] { ("M1", -3.995, -10.505, -8.05, 0.46), ("M2", -0.710, -10.601, -7.71, 0.45), ("M3", 4.075, -10.609, -8.03, 0.45),
            ("M4", 3.990, -3.591, -8.10, 0.45), ("M6", -3.989, -3.720, -8.02, 0.46), ("M7", -3.981, 3.494, -7.96, 0.46), ("M8", -0.871, 3.524, -7.92, 0.45),
            ("M11", -3.951, 8.351, -7.77, 0.44), ("M12", 0.074, 8.630, -7.96, 0.41), ("M13", 4.662, 6.615, -7.78, 0.42), ("M14", 4.701, 8.408, -7.85, 0.42) };
        var m = ExModel.Space([.. p.Select(x => new ExSpPt(x.Item1, x.Item2, x.Item3, x.Item4, x.Item5, true))], "PLANE");
        log.WriteLine($"a={m.Fit.Coef[0]} b={m.Fit.Coef[1]} c={m.Fit.Coef[2]} mMH={m.Fit.MMh} F={m.Test!.F} Fgh={m.Test.FCrit}");
        Assert.Equal(-0.0001, m.Fit.Coef[0], 3); Assert.Equal(0.0056, m.Fit.Coef[1], 3); Assert.Equal(-7.92, m.Fit.Coef[2], 2);
        Assert.Equal(0.13, m.Fit.MMh, 2); Assert.Equal(0.44, m.Test.M0, 2); Assert.Equal(0.09, m.Test.F, 2); Assert.Equal(2.948, m.Test.FCrit, 2);
    }

    [Fact] // Bảng 5.7 – trục A: S = 0.0155·x − 7.95 (mm), m_MH = 0.06
    public void Settlement_axis_line_matches_table_5_7()
    {
        var m = ExModel.Space([new("M1", -8.547, 0, -8.05, 0.46, true), new("M6", -1.762, 0, -8.02, 0.46, true), new("M11", 10.309, 0, -7.77, 0.44, true)], "LINE");
        Assert.Equal(0.0155, m.Fit.Coef[0], 4); Assert.Equal(-7.95, m.Fit.Coef[1], 2); Assert.Equal(0.06, m.Fit.MMh, 2);
    }

    [Fact] // Bảng 5.9 – parabol: S = −27.73 + 0.1905x + 1.2355y − 0.0134x² + 0.0004xy + 0.0492y² (mm), m_MH = 0.76
    public void Settlement_parabola_matches_table_5_9()
    {
        var p = new (string, double, double, double)[] { ("N1", 17.040, 1.484, -26.72), ("N2", 12.515, 3.673, -22.09), ("N4", -0.634, -5.864, -34.16), ("N5", -0.395, 2.582, -23.84),
            ("N6", 12.243, -7.032, -33.31), ("N7", -13.473, -5.164, -37.44), ("N8", -5.721, 4.350, -23.11), ("N10", -21.574, 5.970, -29.09) };
        var m = ExModel.Space([.. p.Select(x => new ExSpPt(x.Item1, x.Item2, x.Item3, x.Item4, null, true))], "PARABOLA");
        log.WriteLine(string.Join(" ", m.Fit.Coef.Select(c => c.ToString("G6"))) + $" mMH={m.Fit.MMh}");
        Assert.Equal(-27.73, m.Fit.Coef[0], 1); Assert.Equal(0.1905, m.Fit.Coef[1], 0.0005); Assert.Equal(1.2355, m.Fit.Coef[2], 0.0005);
        Assert.Equal(-0.0134, m.Fit.Coef[3], 0.0005); Assert.Equal(0.0004, m.Fit.Coef[4], 0.0005); Assert.Equal(0.0492, m.Fit.Coef[5], 0.0005); Assert.Equal(0.76, m.Fit.MMh, 2);
    }

    [Fact] // Bảng 5.17–5.20 – mốc NT11: hệ số, m_MH, F các bậc; dự báo bậc 2 chu kỳ 8–11 = −31.35 / −34.31 / −37.49 / −40.61
    public void Polynomial_forecast_matches_tables_5_18_to_5_20()
    {
        double[] t = [1.06, 2.06, 3.13, 4.16, 5.23, 6.23, 7.23], s = [-4.59, -9.00, -13.13, -16.40, -20.16, -23.41, -27.52], ms = [0.30, 0.26, 0.24, 0.25, 0.29, 0.28, 0.24];
        var rows = ExModel.Polynomials(t, s, ms, 5);
        foreach (var r in rows) log.WriteLine($"deg {r.Degree}: {string.Join(" ", r.Fit.Coef.Select(c => c.ToString("F3")))} mMH={r.Fit.MMh:F3} F={r.Test!.F:F3} Fgh={r.Test.FCrit:F3}");
        Assert.Equal(8.081, rows[0].Fit.MMh, 2); Assert.Equal(0.401, rows[1].Fit.MMh, 2); Assert.Equal(0.392, rows[2].Fit.MMh, 2); Assert.Equal(0.130, rows[3].Fit.MMh, 2);
        Assert.Equal(-1.291, rows[1].Fit.Coef[0], 2); Assert.Equal(-3.614, rows[1].Fit.Coef[1], 2);
        Assert.Equal(-0.711, rows[2].Fit.Coef[0], 2); Assert.Equal(-3.987, rows[2].Fit.Coef[1], 2); Assert.Equal(0.045, rows[2].Fit.Coef[2], 0.0005);
        Assert.Equal(0.27, rows[0].Test!.M0, 2);
        // luận án làm tròn m₀ = 0.27 (đúng 0.2667) nên F in ra nhỏ hơn ~2,5 %: 2.206 ↔ 2.261
        Assert.Equal(2.206, rows[1].Test!.F, 0.1); Assert.Equal(3.972, rows[1].Test!.FCrit, 2); Assert.Equal(3.866, rows[0].Test!.FCrit, 2);
        Assert.Equal(1, ExModel.ChooseDegree(rows));
        double[] tf = [8.50, 9.43, 10.46, 11.50], sf = [-31.35, -34.31, -37.49, -40.61], sig = [0.69, 1.04, 1.52, 2.10];
        for (var i = 0; i < 4; i++)
        {
            var (v, sg) = rows[2].Fit.At(ExModel.PolyRow(tf[i], 2));
            log.WriteLine($"t={tf[i]} S={v:F2} m={sg:F2}");
            Assert.Equal(sf[i], v, 0.02); Assert.Equal(sig[i], sg, 0.02);
        }
    }

    [Fact] // Bảng 5.16 – mực nước ngầm H (m) và lún S (mm): |r| = 0.68, σ_Z = 0.17, S = −0.03546·H − 0.34475 (m)
    public void Correlation_groundwater_matches_table_5_16()
    {
        double[] h = [-9.03, -8.99, -9.04, -9.05, -9.16, -9.12, -9.10, -9.13, -9.19, -9.21, -9.21, -9.22, -9.23, -9.19, -9.14, -9.15, -9.10, -8.99, -8.93,
            -8.88, -8.73, -8.71, -8.63, -8.62, -8.53, -8.49, -8.48, -8.53, -8.51, -8.53, -8.49, -8.53, -8.51, -8.51, -8.53, -8.49, -8.53];
        double[] s = [-0.05, -0.32, -0.16, -0.41, -0.55, -6.42, -17.06, -20.20, -22.14, -22.89, -22.93, -25.13, -24.93, -30.62, -37.21, -37.94, -38.30, -38.95, -39.08,
            -39.60, -39.25, -39.84, -39.83, -39.99, -40.63, -41.41, -41.23, -41.81, -42.23, -43.18, -43.46, -44.26, -44.68, -44.80, -44.73, -44.27, -44.59];
        var c = ExModel.Correlation(h, s);
        log.WriteLine($"r={c.R} z={c.Z} sz={c.SigmaZ} a={c.A} b={c.B}");
        Assert.Equal(0.68, Math.Abs(c.R), 2); Assert.Equal(0.17, c.SigmaZ!.Value, 2); Assert.True(c.Established);
        Assert.Equal(-35.46, c.A, 1); Assert.Equal(-344.75, c.B, 0);
    }

    [Fact] // Hình 4.5 – nhịp 1: S = 3.64·10⁻³, ε_lat(T) = 2.65·10⁻³, ε_lat(F) = 0.67·10⁻³; phân cấp Boone
    public void Adjacent_building_damage_matches_section_4_5()
    {
        var r = ExDamage.Assess(new ExSpan("1", 6.1, 5.1, 38.77, 16.54, 8.92, 4.83, 30.90, 14.73, null));
        Assert.Equal(3.64e-3, r.Slope, 5); Assert.Equal(2.65e-3, r.EpsTop!.Value, 5); Assert.Equal(0.67e-3, r.EpsFoot!.Value, 5);
        Assert.Equal(((30.90 - 8.92) + (14.73 - 4.83)) / 2 / 5100, r.Tilt!.Value, 9);
        Assert.Equal(0, ExDamage.ClassBeta(1.0 / 400)); Assert.Equal(3, ExDamage.ClassBeta(1.0 / 150)); Assert.Equal(5, ExDamage.ClassBeta(1.0 / 50));
        Assert.Equal(3, ExDamage.ClassDelta(6)); Assert.Equal(4, ExDamage.ClassCrack(20));
    }

    [Fact] // (3.14)–(3.22): hai trạm cùng độ chính xác, hai hướng vuông góc → mỗi trục lấy trạm có sai số nhỏ hơn theo trục đó
    public void Multi_station_fusion_weights_by_polar_error()
    {
        var obs = new[] { new ExStationObs("P", "A", 0, 0, 100.002, 0, 1, 1), new ExStationObs("P", "B", 100, 100, 100, 0.003, 1, 1) };
        var f = ExWall.Fuse(obs).Single();
        // trạm A: theo X (dọc cạnh) σ = 1 mm; trạm B: theo Y (dọc cạnh) σ = 1 mm, vuông góc σ = 1″·100 m = 0.485 mm
        Assert.True(Math.Abs(f.X - 100.0) < 0.002 && f.X < 100.001);
        Assert.True(f.Mx < 1 && f.My < 1);
        Assert.NotNull(f.Mu);
    }
}
