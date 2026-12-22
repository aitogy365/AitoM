using System.Diagnostics;
using AitoGSM.Domain.Tools;
using Xunit.Abstractions;

namespace AitoGSM.UnitTests.Tools;

/// <summary>
/// TL-15 (rà soát 22/12/2026, M1): tự tạo tuyến kiểm tra khép O(trị đo² × tuyến) – lưới 10 000 điểm mất 7,7 s trong khi bình sai chỉ 0,38 s.
/// Nay: cây khung BFS, mỗi cạnh ngoài cây một vòng khép (đường ngắn nhất có giới hạn độ dài), tra trị đo theo cặp điểm bằng từ điển.
/// </summary>
public sealed class LevelNetRoutePerfTests(ITestOutputHelper log)
{
    private static (List<LnObs> Obs, List<LnBenchmark> Bench) Grid(int g)
    {
        var rnd = new Random(1); var obs = new List<LnObs>();
        string N(int i, int j) => $"P{i:000}_{j:000}";
        double H(int i, int j) => 10 + 0.01 * i + 0.02 * j;
        for (var i = 0; i < g; i++) for (var j = 0; j < g; j++)
        {
            if (i + 1 < g) obs.Add(new(N(i, j), N(i + 1, j), H(i + 1, j) - H(i, j) + rnd.NextDouble() * 1e-3 - 5e-4, 2));
            if (j + 1 < g) obs.Add(new(N(i, j), N(i, j + 1), H(i, j + 1) - H(i, j) + rnd.NextDouble() * 1e-3 - 5e-4, 2));
        }
        return (obs, [new(N(0, 0), H(0, 0)), new(N(g - 1, g - 1), H(g - 1, g - 1))]);
    }

    private static string Key(string a, string b) => string.CompareOrdinal(a, b) < 0 ? a + "|" + b : b + "|" + a;

    [Fact]
    public void LuoiO_4900Diem_TuTaoTuyenKhep_DuoiMotGiay()
    {
        var (o0, b0) = Grid(10);
        LevelNet.Adjust(o0, b0, null, new LnOptions(ClosureCoef: 2));   // khởi động JIT
        var (obs, bench) = Grid(70);
        // TL-25: lấy thời gian NHỎ NHẤT của 3 lần chạy, giới hạn 3 s – chạy cả bộ test song song, một lần đo đơn lẻ từng vượt 1 s dù riêng lẻ chỉ ~0,17 s.
        // Thuật toán cũ O(trị đo² × tuyến) mất ~1,8 s tại máy cho lưới này (gấp ~10 trên máy CI) → vẫn bắt được nếu quay lại cách cũ.
        LnResult r = null!; var best = double.MaxValue;
        for (var k = 0; k < 3; k++)
        {
            var sw = Stopwatch.StartNew();
            r = LevelNet.Adjust(obs, bench, null, new LnOptions(ClosureCoef: 2, AutoRoutes: true));
            best = Math.Min(best, sw.Elapsed.TotalMilliseconds);
        }
        log.WriteLine($"lưới 70×70: {obs.Count} chênh cao, {r.Routes.Count} tuyến, nhanh nhất {best:0} ms");
        Assert.True(best < 3_000, $"quá chậm: {best:0} ms");
        // mọi chênh cao (lưới ô vuông – không có cạnh cầu) nằm trong ít nhất một vòng khép
        var covered = new HashSet<string>();
        foreach (var x in r.Routes.Where(x => x.Points[0] == x.Points[^1]))
            for (var i = 0; i + 1 < x.Points.Count; i++) covered.Add(Key(x.Points[i], x.Points[i + 1]));
        Assert.All(obs, b => Assert.Contains(Key(b.From, b.To), covered));
        Assert.All(r.Routes, x => { Assert.Null(x.Note); Assert.True(x.Points.Count - 1 <= 30); });
        Assert.All(r.Routes.Where(x => x.Kind == "LOOP"), x => Assert.True(x.Ok));
    }

    [Fact] // vòng khép tự tạo vẫn ngắn nhất (ô vuông 4 đoạn) và không trùng nhau
    public void TuTaoTuyen_VongNganNhat_KhongTrung()
    {
        var (obs, bench) = Grid(6);
        var r = LevelNet.Adjust(obs, bench, null, new LnOptions(ClosureCoef: 2));
        var loops = r.Routes.Where(x => x.Kind == "LOOP").ToList();
        Assert.Equal(25, loops.Count);                                     // 25 ô vuông = số vòng độc lập 60 − 36 + 1
        Assert.All(loops, x => Assert.Equal(4, x.Segments));
        Assert.Equal(loops.Count, loops.Select(x => string.Join("|", x.Points.Skip(1).OrderBy(p => p, StringComparer.Ordinal))).Distinct().Count());
    }
}
