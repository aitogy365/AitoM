using AitoGSM.Domain.Tools;

namespace AitoGSM.UnitTests.Tools;

/// <summary>
/// Thẻ 2 API 653 – độ nghiêng và lồi lõm thân bồn/tháp từ tọa độ các vòng (chủ dự án 04/12/2026). Bồn giả định có đáp án:
/// tâm vòng tại chiều cao h lệch e = h·tilt về phương vị TiltAz (X Bắc, Y Đông), tọa độ cỡ VN-2000 (X ≈ 2,3·10⁶ m) để kiểm tra ổn định số.
/// </summary>
public sealed class TankTiltTests
{
    private const double X0 = 2_345_678.123, Y0 = 567_890.456, Z0 = 12.000, R = 18.29, Tilt = 1.0 / 400, TiltAz = 120;
    private static readonly double[] Hs = [0.5, 3.0, 5.5, 8.0, 10.5, 13.0];
    private static double Rad(double d) => d * Math.PI / 180;
    /// <summary>Nhiễu tất định (giả ngẫu nhiên) cỡ ±a.</summary>
    private static double Noise(int i, double a) => a * Math.Sin(i * 12.9898 + 78.233) * 1.4 % 1;

    private static List<TkCoord> Tank(int n = 16, double noise = 0, Func<int, int, double>? extra = null, bool names = true, double ovalA = 0, double ovalAx = 0)
    {
        var o = new List<TkCoord>(); var k = 0;
        for (var j = 0; j < Hs.Length; j++)
        {
            var e = Hs[j] * Tilt;
            double cx = X0 + e * Math.Cos(Rad(TiltAz)), cy = Y0 + e * Math.Sin(Rad(TiltAz));
            for (var i = 0; i < n; i++)
            {
                var th = 360.0 * i / n + 5;
                var r = R + ovalA * Math.Cos(2 * Rad(th - ovalAx)) + (extra?.Invoke(j, i) ?? 0) + (noise > 0 ? Noise(k++, noise) : 0);
                o.Add(new TkCoord(names ? $"V{j + 1}" : null, $"P{i + 1}", cx + r * Math.Cos(Rad(th)), cy + r * Math.Sin(Rad(th)), Z0 + Hs[j]));
            }
        }
        return o;
    }

    [Fact]
    public void VongTronChinhXac_MoiPhuongPhapKhopDung_DoNghiengDung()
    {
        var r = TankTilt.Evaluate(Tank(), new TkTiltOptions(HeightM: 14.63, DiameterM: 36.58));
        Assert.Equal(6, r.Rings.Count);
        foreach (var ring in r.Rings)
        {
            var e = (ring.ZM - Z0) * Tilt;
            foreach (var m in ring.Methods)
            {
                Assert.Equal(X0 + e * Math.Cos(Rad(TiltAz)), m.XcM, 6);
                Assert.Equal(Y0 + e * Math.Sin(Rad(TiltAz)), m.YcM, 6);
                Assert.Equal(R, m.RM, 6);
            }
            Assert.Equal(6, ring.Methods.Count);                          // Kåsa, Pratt, Taubin, Hyper, BPNN, bền vững
            Assert.True(Math.Abs(ring.MaxOutMm) < 1e-3 && Math.Abs(ring.MaxInMm) < 1e-3);
        }
        var ax = r.Axis!;
        Assert.Equal(Tilt, ax.Ratio, 8);
        Assert.Equal(TiltAz, ax.DirDeg, 4);
        Assert.Equal(14.63 / 400 * 1000, ax.TopOffsetMm, 3);
        Assert.Equal(127, r.LimitMm, 6);                                  // min(14 630/100, 5 in)
        Assert.True(ax.Ok);
        var j = r.AxisMethods.Single(a => a.Method == "JOINT");
        Assert.Equal(Tilt, j.Ratio, 7);
        Assert.Equal(TiltAz, j.DirDeg, 3);
        var tb = r.AxisMethods.Single(a => a.Method == "TOP_BOTTOM");
        Assert.Equal(Tilt, tb.Ratio, 8);
        Assert.Equal(12.5 / 400 * 1000, r.Rings[^1].OffMm, 4);           // tâm vòng đỉnh lệch so với vòng chân
        Assert.Equal("PASS", r.Verdict);
    }

    [Fact]
    public void NhieuDo_CacPhuongPhapGanNhau_CoSaiSo()
    {
        var r = TankTilt.Evaluate(Tank(noise: 0.002), new TkTiltOptions(HeightM: 14.63));
        foreach (var ring in r.Rings)
        {
            Assert.All(ring.Methods, m => Assert.True(m.DCenterMm < 1.0, $"{m.Method} {m.DCenterMm}"));
            Assert.NotNull(ring.SigmaXcMm);
            Assert.InRange(ring.MuMm!.Value, 0.05, 3);
        }
        Assert.InRange(r.Axis!.Ratio, Tilt * 0.8, Tilt * 1.2);
        Assert.NotNull(r.Axis.SigmaTopMm);
        Assert.True(r.Axis.Significant);
    }

    /// <summary>Các điểm chỉ phủ một cung 150° với nhiễu lớn (200 lần thử, hạt giống cố định): Kåsa chệch bán kính (nhỏ hơn thật) rõ rệt, Hyper gần như không chệch;
    /// BPNN luôn có trung phương khoảng cách hình học nhỏ nhất.</summary>
    [Fact]
    public void CungNgan_KasaChech_HyperVaBpnnTotHon()
    {
        var rnd = new Random(42);
        double Gauss() => Math.Sqrt(-2 * Math.Log(1 - rnd.NextDouble())) * Math.Cos(2 * Math.PI * rnd.NextDouble());
        double eK = 0, eH = 0, eL = 0;
        for (var trial = 0; trial < 200; trial++)
        {
            var pts = new[] { "A", "B" }.SelectMany((ring, j) => Enumerable.Range(0, 11).Select(i =>
            {
                var th = 15.0 * i; var r = 1 + 0.03 * Gauss();
                return new TkCoord(ring, $"P{i}", r * Math.Cos(Rad(th)), r * Math.Sin(Rad(th)), 5.0 * j);
            })).ToList();
            var m = TankTilt.Evaluate(pts, new TkTiltOptions()).Rings[0].Methods.ToDictionary(x => x.Method);
            eK += m["KASA"].RM - 1; eH += m["HYPER"].RM - 1; eL += m["LSQ"].RM - 1;
            Assert.True(m["LSQ"].RmsMm <= m.Values.Min(x => x.RmsMm) + 1e-6);
        }
        eK /= 200; eH /= 200; eL /= 200;                                    // sai số có dấu trung bình (m)
        Assert.True(eK < 0 && Math.Abs(eH) < Math.Abs(eK) && Math.Abs(eL) < Math.Abs(eK), $"Kåsa {eK} Hyper {eH} LSQ {eL}");
    }

    /// <summary>Một điểm lõm 40 mm: BPNN báo lõm và phần dư chuẩn hóa lớn; khớp bền vững loại điểm (trọng số 0), tâm sát đáp án hơn.</summary>
    [Fact]
    public void DiemLom_PhatHien_BenVungKhongKeoLechTam()
    {
        var pts = Tank(n: 24, noise: 0.0005, extra: (j, i) => j == 2 && i == 7 ? -0.040 : 0);
        var r = TankTilt.Evaluate(pts, new TkTiltOptions(HeightM: 14.63, DiameterM: 36.58, Method: "ROBUST"));
        var ring = r.Rings[2];
        var p = ring.Points.Single(x => x.Point == "P8");
        Assert.InRange(p.DevMm, -45, -35);
        Assert.True(p.Flag);
        Assert.Equal(0, p.Weight!.Value, 6);
        Assert.Equal(1, ring.Outliers);
        var e = 5.5 * Tilt;
        double tx = X0 + e * Math.Cos(Rad(TiltAz)), ty = Y0 + e * Math.Sin(Rad(TiltAz));
        var rob = ring.Methods.Single(x => x.Method == "ROBUST"); var lsq = ring.Methods.Single(x => x.Method == "LSQ");
        Assert.True(double.Hypot(rob.XcM - tx, rob.YcM - ty) < double.Hypot(lsq.XcM - tx, lsq.YcM - ty));
        Assert.True(ring.Ok);                                              // 40 mm < 3 × 19 mm ở cao độ 5,5 m
        Assert.Contains(r.Warnings, w => w.Contains("V3/P8"));
    }

    /// <summary>TL-20: trục RINGS lấy trọng số theo σ tâm của PHƯƠNG PHÁP CHÍNH – chọn ROBUST thì vòng có điểm lõm 40 mm (σ BPNN phồng to, nhưng khớp bền vững
    /// đã loại điểm đó) không bị hạ trọng số oan: trục và σ độ nghiêng gần như trùng bồn không có điểm lõm.</summary>
    [Fact]
    public void TL20_TrucRings_TrongSoTheoPhuongPhapChinh()
    {
        var o = new TkTiltOptions(HeightM: 14.63, DiameterM: 36.58, Method: "ROBUST");
        var dent = TankTilt.Evaluate(Tank(n: 24, noise: 0.0005, extra: (j, i) => j == 2 && i == 7 ? -0.040 : 0), o).AxisMethods.Single(x => x.Method == "RINGS");
        var clean = TankTilt.Evaluate(Tank(n: 24, noise: 0.0005), o).AxisMethods.Single(x => x.Method == "RINGS");
        Assert.InRange(dent.SigmaRatio!.Value / clean.SigmaRatio!.Value, 0.96, 1.04);
        Assert.True(Math.Abs(dent.Ratio - clean.Ratio) < 1e-6, $"{dent.Ratio} vs {clean.Ratio}");
    }

    [Fact]
    public void OVan_BienDoVaTrucLon()
    {
        var r = TankTilt.Evaluate(Tank(ovalA: 0.010, ovalAx: 30), new TkTiltOptions());
        foreach (var ring in r.Rings)
        {
            Assert.Equal(40, ring.OvalMm!.Value, 1);                       // D_max − D_min = 4·A
            Assert.Equal(30, ring.OvalAxisDeg!.Value, 1);
            Assert.True(ring.OvalSignificant);
            Assert.True(ring.MaxLocalMm!.Value < 0.5);
        }
        Assert.Equal(Tilt, r.Axis!.Ratio, 6);                              // ô-van đối xứng không làm lệch tâm
    }

    [Fact]
    public void TuGopVongTheoZ_VaHeTrucXDong()
    {
        var a = TankTilt.Evaluate(Tank(names: false), new TkTiltOptions());
        Assert.Equal(6, a.Rings.Count);
        Assert.Equal(["V1", "V2", "V3", "V4", "V5", "V6"], a.Rings.Select(x => x.Name));
        // cùng bồn nhưng nhập X = Đông, Y = Bắc → phương vị ngả giữ nguyên
        var swapped = Tank().Select(p => p with { X = p.Y, Y = p.X }).ToList();
        var b = TankTilt.Evaluate(swapped, new TkTiltOptions(XNorth: false));
        Assert.Equal(TiltAz, b.Axis!.DirDeg, 4);
    }

    [Fact]
    public void TieuChi_GioiHanVaKhongDat()
    {
        var pts = Tank();
        Assert.Equal(14.63 / 200 * 1000, TankTilt.Evaluate(pts, new TkTiltOptions(HeightM: 14.63, Criterion: "API650")).LimitMm, 6);
        var c = TankTilt.Evaluate(pts, new TkTiltOptions(HeightM: 14.63, Criterion: "CUSTOM", CustomN: 1000));
        Assert.Equal(14.63, c.LimitMm, 6);
        Assert.False(c.Axis!.Ok);                                          // 36,6 mm > H/1000 = 14,6 mm
        Assert.Equal("FAIL", c.Verdict);
    }

    [Fact]
    public void LoiNhapLieu()
    {
        Assert.Throws<ToolException>(() => TankTilt.Evaluate([], new TkTiltOptions()));
        var mixed = Tank(); mixed[0] = mixed[0] with { Ring = null };
        Assert.Throws<ToolException>(() => TankTilt.Evaluate(mixed, new TkTiltOptions()));
        var dup = Tank(); dup[1] = dup[1] with { Point = "P1" };
        Assert.Throws<ToolException>(() => TankTilt.Evaluate(dup, new TkTiltOptions()));
        Assert.Throws<ToolException>(() => TankTilt.Evaluate(Tank(), new TkTiltOptions(Criterion: "CUSTOM")));
        // một vòng → không tính được độ nghiêng, vẫn có tâm/bán kính
        var one = TankTilt.Evaluate(Tank().Where(p => p.Ring == "V1").ToList(), new TkTiltOptions());
        Assert.Null(one.Axis);
        Assert.Equal("REVIEW", one.Verdict);
    }
}
