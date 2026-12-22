using AitoGSM.Domain.Tools;
using AitoGSM.Infrastructure.BaoCao;
using Xunit.Abstractions;

namespace AitoGSM.UnitTests.Tools;

/// <summary>
/// Lưới độ cao tự do – rà soát TL (22/12/2026). Lưới mẫu: 4 mốc chuẩn M1–M4 (vòng khép M1→M2→M3→M4→M1) + 2 điểm P1, P2;
/// độ cao chu kỳ trước M1 10,000 · M2 10,500 · M3 10,800 · M4 10,700 m; chu kỳ này M4 trồi thật 3 mm, M1–M2 đo lệch 1,2 mm (sai số đo, cả hai ổn định).
/// </summary>
public sealed class LevelNetFreeTests(ITestOutputHelper log)
{
    internal static readonly LnObs[] Obs =
    [
        new("M1", "M2", 0.5012, 2), new("M2", "M3", 0.2995, 2), new("M3", "M4", -0.0970, 2), new("M4", "M1", -0.7028, 2),
        new("M1", "P1", 1.0000, 1), new("P1", "M3", -0.2003, 1), new("M2", "P2", 0.3000, 1), new("P2", "M4", -0.0961, 1),
    ];
    internal static readonly LnBenchmark[] Bench = [new("M1", 10.0), new("M2", 10.5), new("M3", 10.8), new("M4", 10.7)];

    private static bool BenchToBench(LnRouteCheck r) => r.Points[0] != r.Points[^1] && Bench.Any(b => b.Point == r.Points[0]) && Bench.Any(b => b.Point == r.Points[^1]);

    [Fact] // TL-12: lưới tự do – tuyến nối hai mốc chuẩn chỉ là so sánh chu kỳ, không kết luận đạt / không đạt
    public void TuDo_TuyenNoiHaiMocChuan_LaSoSanhChuKy_KhongDanhGiaDat()
    {
        var r = LevelNet.Adjust(Obs, Bench, null, new LnOptions(Free: true, ByStation: true, ClosureCoef: 1.0, StabilityMm: 1));
        foreach (var x in r.Routes) log.WriteLine($"{string.Join("→", x.Points)} W = {x.WhMm:0.000} / {x.LimitMm:0.000} {x.Kind} {x.Ok}");
        var cmp = r.Routes.Where(BenchToBench).ToList();
        Assert.NotEmpty(cmp);
        Assert.All(cmp, x =>
        {
            Assert.Equal("COMPARE", x.Kind);
            Assert.True(x.Ok);                    // không bị tính là «vượt hạn»
            Assert.Empty(x.Suspects);
            Assert.NotNull(x.WhMm);               // vẫn in chênh lệch so với chu kỳ trước để tham khảo
        });
        // tuyến M3–M4 (tự tạo): W = 3 mm > 1,41 mm chính là M4 trồi – trước đây báo «không đạt»
        Assert.Contains(cmp, x => x.Points[0] == "M3" && x.Points[^1] == "M4" && Math.Abs(x.WhMm!.Value - 3.0) < 1e-6);
        // vòng khép vẫn được kiểm tra hạn sai
        var loops = r.Routes.Where(x => x.Points[0] == x.Points[^1]).ToList();
        Assert.NotEmpty(loops);
        Assert.All(loops, x => Assert.Equal("LOOP", x.Kind));
        Assert.All(loops, x => Assert.True(x.Ok));
    }

    [Fact] // TL-12: tuyến khai tay M1→M2 (cả hai ổn định, W = 1,2 mm) – lưới tự do không được báo «không đạt»
    public void TuDo_TuyenKhaiTayGiuaHaiMoc_KhongBaoVuotHan()
    {
        var r = LevelNet.Adjust(Obs, Bench, [new LnRoute(["M1", "M2"]), new LnRoute(["M1", "M2", "M3", "M4", "M1"])], new LnOptions(Free: true, ClosureCoef: 0.6));
        Assert.Equal("COMPARE", r.Routes[0].Kind);
        Assert.True(r.Routes[0].Ok);
        Assert.Equal(1.2, r.Routes[0].WhMm!.Value, 6);
        Assert.Equal("LOOP", r.Routes[1].Kind);
    }

    [Fact] // TL-12: lưới phụ thuộc – tuyến nối hai điểm gốc cố định vẫn kiểm tra hạn sai như cũ
    public void PhuThuoc_TuyenNoiHaiDiemGoc_VanKiemTraHanSai()
    {
        var r = LevelNet.Adjust(Obs, Bench, [new LnRoute(["M3", "M4"])], new LnOptions(Free: false, ClosureCoef: 0.6));
        var x = Assert.Single(r.Routes);
        Assert.Equal("FIXED", x.Kind);
        Assert.False(x.Ok);   // 3 mm > 0,6·√2 = 0,85 mm
    }

    // ------------------------------------------------------------------ TL-13: kiểm định đồng dạng thống kê (F) bên cạnh tiêu chuẩn S
    [Fact] // lưới mẫu nhỏ (f = 3): phép thử chung 4 mốc chưa đủ mạnh (T = 7,69 < F(3,3) = 9,28) nhưng phép thử từng mốc phát hiện M4
    public void TuDo_KiemDinhTungMoc_PhatHienM4()
    {
        var r = LevelNet.Adjust(Obs, Bench, null, new LnOptions(Free: true, ClosureCoef: 1.0, StabilityMm: 1));
        var c = Assert.IsType<LnCongruence>(r.Congruence);
        foreach (var s in c.Steps) log.WriteLine(s);
        foreach (var s in r.Stability) log.WriteLine($"{s.Point} δ {s.DevMm:0.00} σδ {s.SigmaDevMm:0.00} T {s.T:0.00} F {s.FCrit:0.00} {s.Code} {s.Moved}");
        Assert.Equal(4, c.K0);
        var st = r.Stability.ToDictionary(x => x.Point);
        Assert.True(st["M4"].Moved);
        Assert.All(new[] { "M1", "M2", "M3" }, p => Assert.False(st[p].Moved));
        var f1 = Dist.FUpper(0.05, 1, r.Dof);
        Assert.All(r.Stability, s => { Assert.NotNull(s.T); Assert.Equal(f1, s.FCrit!.Value, 9); });
        Assert.DoesNotContain(r.Warnings, w => w.Contains("kết luận khác nhau"));   // S và F thống nhất: M4 trồi
    }

    /// <summary>Lưới ô vuông 5×5 (25 điểm, 40 chênh cao, f = 16), 4 mốc chuẩn ở 4 góc; nhiễu ±0,15 mm/trạm; M4 trồi thật 3 mm so với chu kỳ trước.</summary>
    private static (List<LnObs> Obs, List<LnBenchmark> Bench) Grid(double upliftMm)
    {
        var rnd = new Random(5); var obs = new List<LnObs>();
        string N(int i, int j) => (i, j) switch { (0, 0) => "M1", (0, 4) => "M2", (4, 0) => "M3", (4, 4) => "M4", _ => $"P{i}{j}" };
        double H(int i, int j) => 10 + 0.11 * i + 0.07 * j + (N(i, j) == "M4" ? upliftMm / 1000 : 0);
        for (var i = 0; i < 5; i++) for (var j = 0; j < 5; j++)
        {
            if (i + 1 < 5) obs.Add(new(N(i, j), N(i + 1, j), H(i + 1, j) - H(i, j) + (rnd.NextDouble() - 0.5) * 0.0003, 1));
            if (j + 1 < 5) obs.Add(new(N(i, j), N(i, j + 1), H(i, j + 1) - H(i, j) + (rnd.NextDouble() - 0.5) * 0.0003, 1));
        }
        return (obs, [new("M1", 10), new("M2", 10.28), new("M3", 10.44), new("M4", 10.72)]);
    }

    [Fact] // TL-13: phép thử đồng dạng bác bỏ → loại dần đúng mốc M4, 3 mốc còn lại đồng dạng
    public void TuDo_KiemDinhDongDang_LoaiDanDungMocDichChuyen()
    {
        var (obs, bench) = Grid(3);
        var r = LevelNet.Adjust(obs, bench, null, new LnOptions(Free: true, ClosureCoef: 0.6, StabilityMm: 1));
        var c = Assert.IsType<LnCongruence>(r.Congruence);
        foreach (var s in c.Steps) log.WriteLine(s);
        foreach (var s in r.Stability) log.WriteLine($"{s.Point} δ {s.DevMm:0.00} σδ {s.SigmaDevMm:0.00} T {s.T:0.00} F {s.FCrit:0.00} {s.Code} {s.Moved}");
        Assert.True(c.T0 > c.Crit0);
        Assert.Equal(["M4"], c.Excluded);
        Assert.True(c.Ok);
        Assert.False(c.Unresolved);
        Assert.Equal(["M1", "M2", "M3"], c.Datum.OrderBy(x => x));
        Assert.True(r.Stability.Single(x => x.Point == "M4").Moved);
        // không dịch chuyển → đạt ngay lần đầu, không loại mốc nào
        var (o2, b2) = Grid(0);
        var r2 = LevelNet.Adjust(o2, b2, null, new LnOptions(Free: true, ClosureCoef: 0.6, StabilityMm: 1));
        Assert.True(r2.Congruence!.T0 <= r2.Congruence.Crit0);
        Assert.Empty(r2.Congruence.Excluded);
        Assert.All(r2.Stability, s => Assert.False(s.Moved));
    }

    [Fact] // TL-13: thống kê T khớp phép tính đặc độc lập (Q đầy đủ, S-chuyển đổi, Q_DD + 11ᵀ/k)
    public void TuDo_KiemDinhDongDang_KhopTinhDac()
    {
        var r = LevelNet.Adjust(Obs, Bench, null, new LnOptions(Free: true, ClosureCoef: 1.0, StabilityMm: 1));
        // tham chiếu đặc: ẩn = mọi điểm trừ M1 (neo), p = 1/n
        var pts = new[] { "M1", "M2", "M3", "M4", "P1", "P2" };
        var unk = pts.Skip(1).ToList();
        var a = new double[Obs.Length, unk.Count]; var l = new double[Obs.Length]; var p = new double[Obs.Length];
        for (var i = 0; i < Obs.Length; i++)
        {
            var o = Obs[i]; l[i] = o.DhM * 1000 + (o.From == "M1" ? 10000 : 0) - (o.To == "M1" ? 10000 : 0); p[i] = 1 / o.Weight;
            if (o.To != "M1") a[i, unk.IndexOf(o.To)] = 1;
            if (o.From != "M1") a[i, unk.IndexOf(o.From)] = -1;
        }
        var ls = LinAlg.LeastSquares(a, l, p);
        var mo2 = ls.Omega / ls.Dof;
        Assert.Equal(Math.Sqrt(mo2), r.Mo, 9);
        var h = new double[4]; var q = new double[4, 4];
        h[0] = 10000;
        for (var i = 1; i < 4; i++) { h[i] = ls.X[i - 1]; for (var k = 1; k < 4; k++) q[i, k] = 2 * mo2 * ls.Qxx[i - 1, k - 1]; } // chu kỳ trước cùng độ chính xác
        var d = Enumerable.Range(0, 4).Select(i => h[i] - Bench[i].HM * 1000).ToArray();
        var mean = d.Average(); d = [.. d.Select(x => x - mean)];
        var qs = LevelingNetwork.STransform(q, [0, 1, 2, 3]);
        for (var i = 0; i < 4; i++) for (var k = 0; k < 4; k++) qs[i, k] += 0.25;
        var t = LinAlg.Quad(d, LinAlg.InverseSpd(qs)) / 3;
        log.WriteLine($"T đặc {t:0.0000} · T máy chủ {r.Congruence!.T0:0.0000}");
        Assert.Equal(t, r.Congruence.T0, 6);
        Assert.Equal(Dist.FUpper(0.05, 3, r.Dof), r.Congruence.Crit0, 9);
    }

    [Fact] // TL-13: sai số độ cao chu kỳ trước – mặc định cùng độ chính xác chu kỳ này (σδ = √2·σ khi coi chu kỳ trước không sai số)
    public void TuDo_SaiSoChuKyTruoc_TangSigmaDelta()
    {
        var same = LevelNet.Adjust(Obs, Bench, null, new LnOptions(Free: true, ClosureCoef: 1.0, StabilityMm: 1));
        var exact = LevelNet.Adjust(Obs, Bench, null, new LnOptions(Free: true, ClosureCoef: 1.0, StabilityMm: 1, PrevSigmaMm: 0));
        var given = LevelNet.Adjust(Obs, Bench, null, new LnOptions(Free: true, ClosureCoef: 1.0, StabilityMm: 1, PrevSigmaMm: 2));
        foreach (var pt in new[] { "M4" })
        {
            double s1 = same.Stability.Single(x => x.Point == pt).SigmaDevMm!.Value, s0 = exact.Stability.Single(x => x.Point == pt).SigmaDevMm!.Value,
                s2 = given.Stability.Single(x => x.Point == pt).SigmaDevMm!.Value;
            log.WriteLine($"{pt}: σδ cùng độ chính xác {s1:0.000} · chu kỳ trước không sai số {s0:0.000} · σ chu kỳ trước 2 mm {s2:0.000}");
            Assert.Equal(Math.Sqrt(2) * s0, s1, 9);
            Assert.True(s2 > s0);
        }
        Assert.Null(same.Congruence!.PrevSigmaMm);
        Assert.Equal(2, given.Congruence!.PrevSigmaMm);
        // σ chu kỳ trước lớn (2 mm) → 3 mm trồi của M4 không còn đủ căn cứ thống kê
        Assert.Empty(given.Congruence.Excluded);
    }

    [Theory] // TL-13: còn 2 mốc lệch ±x > S – không phân định được mốc nào dịch chuyển (trước đây loại theo thứ tự tên)
    [InlineData(false)]
    [InlineData(true)]
    public void TuDo_HaiMocLechDoiXung_KhongPhanDinhDuoc(bool reversed)
    {
        LnObs[] obs = [new("A", "P1", 0.5, 1), new("P1", "B", 0.504, 1), new("B", "P2", -0.3, 1), new("P2", "A", -0.7041, 1)];
        LnBenchmark[] bench = [new("A", 10.0), new("B", 11.0)];
        if (reversed) bench = [.. bench.Reverse()];
        var r = LevelNet.Adjust(obs, bench, null, new LnOptions(Free: true, ClosureCoef: 2, StabilityMm: 1));
        foreach (var s in r.Stability) log.WriteLine($"{s.Point} δ {s.DevMm:0.00} {s.Code} {s.InDatum}");
        Assert.All(r.Stability, s => { Assert.Equal("UNRESOLVED", s.Code); Assert.True(s.InDatum); Assert.InRange(Math.Abs(s.DevMm), 1.9, 2.1); });
        Assert.Contains(r.Warnings, w => w.Contains("không phân định được"));
        Assert.True(r.Congruence!.Unresolved);
        Assert.Equal((0, 2), (r.Stable, r.Unstable));
    }

    internal static string ReportText(LnResult r)
    {
        var doc = ToolReportBuilder.LevelNet(r, new LevelNetFormat(false, 4, false, 4, 2), "Lưới thử", null, DateTimeOffset.UtcNow, null);
        return string.Join("\n", doc.Sections.SelectMany(s => s.Blocks).Select(b => b switch
        {
            ParagraphBlock p => p.Text, KeyValueBlock kv => string.Join("\n", kv.Rows.Select(x => x.Key + ": " + x.Value)),
            TableBlock t => (t.Title ?? "") + "\n" + (t.Note ?? "") + "\n" + string.Join("\n", t.Rows.Select(x => string.Join(" | ", x))), _ => "",
        }));
    }

    [Fact] // TL-13: báo cáo – bảng ổn định có cột T, F tới hạn, kiểm định F và các bước kiểm định đồng dạng
    public void BaoCao_OnDinhMoc_CoCotKiemDinhF()
    {
        var (obs, bench) = Grid(3);
        var text = ReportText(LevelNet.Adjust(obs, bench, null, new LnOptions(Free: true, ClosureCoef: 0.6, StabilityMm: 1)));
        Assert.Contains("F tới hạn", text);
        Assert.Contains("Dịch chuyển có ý nghĩa", text);
        Assert.Contains("Kiểm định đồng dạng F", text);
        Assert.Contains("Loại M4", text);
    }

    [Fact] // TL-12: báo cáo – tuyến so sánh chu kỳ không in «VƯỢT HẠN»
    public void BaoCao_TuyenSoSanhChuKy_KhongInVuotHan()
    {
        var r = LevelNet.Adjust(Obs, Bench, [new LnRoute(["M3", "M4"])], new LnOptions(Free: true, ClosureCoef: 0.6));
        var text = ReportText(r);
        Assert.Contains("So sánh chu kỳ", text);
        Assert.DoesNotContain("VƯỢT HẠN", text);
    }
}
