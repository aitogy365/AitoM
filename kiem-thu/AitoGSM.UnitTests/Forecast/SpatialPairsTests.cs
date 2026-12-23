using AitoGSM.Domain.Forecast;

namespace AitoGSM.UnitTests.Forecast;

/// <summary>
/// TR-03 (rà soát trần dữ liệu 23/12/2026): lún lệch từng chỉ trả 100 cặp (Tools) / 200 cặp (nền tảng) đầu tiên – không báo. Nay trả TẤT CẢ cặp khi số mốc
/// ≤ <see cref="Spatial.AllPairsMaxPoints"/>; nhiều mốc hơn (số cặp tăng theo N² – hàng triệu cặp) thì xét các cặp LÂN CẬN (k mốc gần nhất mỗi mốc) và ghi chú rõ.
/// </summary>
public sealed class SpatialPairsTests
{
    private static List<PointValue> Grid(int n)
    {
        var side = (int)Math.Ceiling(Math.Sqrt(n));
        return [.. Enumerable.Range(0, n).Select(i => new PointValue($"M{i}", i % side * 10.0, i / side * 10.0, i * 0.1))];
    }

    [Fact]
    public void ItMoc_TraTatCaCap()
    {
        var pts = Grid(30);
        var (pairs, neighbour) = Spatial.AutoPairs(pts);
        Assert.False(neighbour);
        Assert.Equal(30 * 29 / 2, pairs.Count);
    }

    [Fact]
    public void NhieuMoc_CapLanCan_DuK_KhongTrung()
    {
        var pts = Grid(5000);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var (pairs, neighbour) = Spatial.AutoPairs(pts, k: 8);
        sw.Stop();
        Assert.True(neighbour);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"{sw.Elapsed}");
        // mỗi mốc có ít nhất k cặp; không trùng (A,B)/(B,A)
        var deg = new Dictionary<string, int>();
        foreach (var (a, b) in pairs) { deg[a] = deg.GetValueOrDefault(a) + 1; deg[b] = deg.GetValueOrDefault(b) + 1; }
        Assert.All(pts, p => Assert.True(deg.GetValueOrDefault(p.Point) >= 8, p.Point));
        Assert.Equal(pairs.Count, pairs.Select(x => string.CompareOrdinal(x.A, x.B) < 0 ? (x.A, x.B) : (x.B, x.A)).Distinct().Count());
        Assert.True(pairs.Count <= 5000 * 8);
        // cặp lân cận thật: mốc góc M0 (0,0) phải ghép với M1 (10,0)
        Assert.Contains(pairs, x => (x.A, x.B) is ("M0", "M1") or ("M1", "M0"));
        // lún lệch tính được trên các cặp này
        Assert.Equal(pairs.Count, Spatial.Differential(pts, pairs).Count);
    }
}
