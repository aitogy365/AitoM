using AitoGSM.Domain.Tools;
using Xunit.Abstractions;

namespace AitoGSM.UnitTests.Tools;

/// <summary>
/// TL-14 (rà soát 22/12/2026): (M2) đo tìm sai số thô Baarda chỉ kết luận MỘT trị đo (|w| lớn nhất) mỗi lần – các trị đo khác vượt 3,29 là «có thể do ảnh hưởng lan»;
/// (M3) sai số khép tuyến dùng trung bình trọng số mọi lần đo của một đoạn (trước đây chỉ lấy lần đo đầu); (thấp) cảnh báo trọng số gần 0, nêu giả thiết σ0 tiên nghiệm.
/// </summary>
public sealed class LevelNetSnoopTests(ITestOutputHelper log)
{
    /// <summary>Lưới ô vuông 5×5 phụ thuộc (gốc 2 góc), nhiễu ±0,1 mm/trạm; trị đo số <paramref name="bad"/> (0-based) cộng sai số thô.</summary>
    private static (List<LnObs> Obs, List<LnBenchmark> Bench) Grid(int bad, double blunderMm)
    {
        var rnd = new Random(11); var obs = new List<LnObs>();
        string N(int i, int j) => $"P{i}{j}";
        double H(int i, int j) => 10 + 0.11 * i + 0.07 * j;
        for (var i = 0; i < 5; i++) for (var j = 0; j < 5; j++)
        {
            if (i + 1 < 5) obs.Add(new(N(i, j), N(i + 1, j), H(i + 1, j) - H(i, j) + (rnd.NextDouble() - 0.5) * 0.0002, 1));
            if (j + 1 < 5) obs.Add(new(N(i, j), N(i, j + 1), H(i, j + 1) - H(i, j) + (rnd.NextDouble() - 0.5) * 0.0002, 1));
        }
        obs[bad] = obs[bad] with { DhM = obs[bad].DhM + blunderMm / 1000 };
        return (obs, [new("P00", H(0, 0)), new("P44", H(4, 4))]);
    }

    [Fact] // M2: một sai số thô 2,5 mm → nhiều trị đo vượt 3,29 nhưng chỉ trị đo |w| lớn nhất bị kết luận «nghi sai số thô»
    public void DoTimSaiSoTho_ChiKetLuanTriDoWLonNhat()
    {
        var (obs, bench) = Grid(bad: 17, blunderMm: 2.5);
        var r = LevelNet.Adjust(obs, bench, null, new LnOptions(false, true, 0.4, AutoRoutes: false));
        var over = r.Tests!.Where(t => Math.Abs(t.W) > PlanNet.BaardaW).OrderByDescending(t => Math.Abs(t.W)).ToList();
        foreach (var t in over) log.WriteLine($"{t.Label}: w = {t.W:0.00} r = {t.R:0.00} outlier {t.Outlier} spill {t.Spill}");
        Assert.True(over.Count >= 2, "dữ liệu kiểm thử phải có ≥ 2 trị đo vượt 3,29");
        var o = Assert.Single(r.Tests!, t => t.Outlier);
        Assert.Equal(17, o.Index);                                         // đúng trị đo có sai số thô
        Assert.All(over.Skip(1), t => { Assert.False(t.Outlier); Assert.True(t.Spill); });
        Assert.Single(r.Warnings, w => w.StartsWith("Nghi sai số thô"));
        Assert.Contains(r.Warnings, w => w.Contains("ảnh hưởng lan") && w.Contains($"{over.Count - 1} trị đo"));
    }

    [Fact] // M2: báo cáo – trị đo vượt 3,29 nhưng không lớn nhất ghi «có thể do ảnh hưởng lan», chỉ đếm 1 trị đo nghi sai số thô
    public void BaoCao_AnhHuongLan()
    {
        var (obs, bench) = Grid(bad: 17, blunderMm: 2.5);
        var text = LevelNetFreeTests.ReportText(LevelNet.Adjust(obs, bench, null, new LnOptions(false, true, 0.4, AutoRoutes: false)));
        Assert.Contains("Số trị đo nghi sai số thô: 1", text);
        Assert.Contains("CÓ THỂ DO ẢNH HƯỞNG LAN", text);
    }

    [Fact] // M3: đoạn đo nhiều lần – sai số khép dùng trung bình trọng số mọi lần đo (cùng chiều tuyến)
    public void KhepTuyen_DoanDoNhieuLan_TrungBinhTrongSo()
    {
        LnObs[] obs = [new("A", "B", 1.000, 1), new("A", "B", 1.004, 3), new("B", "C", 0.500, 2), new("C", "A", -1.5, 2)];
        var r = LevelNet.Adjust(obs, [new("A", 10)], [new LnRoute(["A", "B", "C", "A"])], new LnOptions(false, true, 2, AutoRoutes: false));
        var x = Assert.Single(r.Routes);
        // trung bình trọng số p = 1/n: (1,000·1 + 1,004·1/3)/(1 + 1/3) = 1,001 m; trọng số tương đương 1/(1 + 1/3) = 0,75 trạm
        Assert.Equal(1.0, x.WhMm!.Value, 6);
        Assert.Equal(0.75 + 2 + 2, x.SumWeight, 9);
        Assert.Equal(2 * Math.Sqrt(4.75), x.LimitMm, 9);
    }

    [Fact] // M3: chỉ có trị đo ngược chiều tuyến (đo 2 lần) – trung bình trọng số, đổi dấu
    public void KhepTuyen_ChiCoTriDoNguoc_TrungBinhTrongSo()
    {
        LnObs[] obs = [new("B", "A", -1.000, 2), new("B", "A", -1.002, 2), new("B", "C", 0.500, 2), new("C", "A", -1.5, 2)];
        var r = LevelNet.Adjust(obs, [new("A", 10)], [new LnRoute(["A", "B", "C", "A"])], new LnOptions(false, true, 2, AutoRoutes: false));
        Assert.Equal(1.0, r.Routes[0].WhMm!.Value, 6);                   // A→B = 1,001
        Assert.Equal(1 + 2 + 2, r.Routes[0].SumWeight, 9);
    }

    [Fact] // M3: không ưu tiên trị đo thuận – trung bình trọng số cả hai chiều
    public void KhepTuyen_KhongUuTienThuan_TrungBinhHaiChieu()
    {
        LnObs[] obs = [new("A", "B", 1.000, 1), new("B", "A", -1.003, 1), new("A", "B", 1.002, 2), new("B", "C", 0.500, 2), new("C", "A", -1.5, 2)];
        var r = LevelNet.Adjust(obs, [new("A", 10)], [new LnRoute(["A", "B", "C", "A"])], new LnOptions(false, true, 2, AutoRoutes: false, PreferForward: false));
        // (1,000·1 + 1,003·1 + 1,002·0,5)/2,5 = 1,0016
        Assert.Equal(1.6, r.Routes[0].WhMm!.Value, 6);
        Assert.Equal(1 / 2.5 + 4, r.Routes[0].SumWeight, 9);
    }

    [Fact] // thấp: trọng số (số trạm / chiều dài) gần 0 → trị đo gần như không được kiểm tra, MDB = ∞
    public void TrongSoGanKhong_CanhBao()
    {
        LnObs[] obs = [new("A", "B", 1.000, 1), new("B", "C", 0.500, 1e-6), new("C", "A", -1.5003, 1), new("A", "C", 1.5001, 1)];
        var r = LevelNet.Adjust(obs, [new("A", 10)], null, new LnOptions(false, true, 2, AutoRoutes: false));
        Assert.Contains(r.Warnings, w => w.Contains("rất nhỏ") && w.Contains("B→C"));
    }

    [Fact] // thấp: nêu rõ giả thiết σ0 tiên nghiệm = hệ số sai số khép / 2
    public void GiaThietSigma0_CoTrongCacBuoc()
    {
        LnObs[] obs = [new("A", "B", 1.000, 1), new("B", "C", 0.500, 1), new("C", "A", -1.5003, 1)];
        var r = LevelNet.Adjust(obs, [new("A", 10)], null, new LnOptions(false, true, 3, AutoRoutes: false));
        Assert.Equal(1.5, r.SigmaPrioriMm, 12);
        Assert.Contains(r.Steps, s => s.StartsWith("Giả thiết") && s.Contains("hệ số sai số khép / 2"));
    }
}
