using AitoGSM.Domain.DamSafe;

namespace AitoGSM.UnitTests.DamSafe;

/// <summary>
/// TT3 (R04, 16/12/2026): khoảng dự báo HST phải tính đến tự tương quan của phần dư.
/// Tiêu chí: chuỗi AR(1) giả lập – độ phủ của khoảng 90 % nằm trong 85–95 %; DW &lt; 1,0 → không phê duyệt tự động.
/// </summary>
public sealed class ResidualBandTests
{
    private static double Gauss(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());

    [Fact]
    public void Ar1_DoPhuKhoang90_Trong85Den95()
    {
        // y = 5 + 0,3·x + e, e ~ AR(1) ρ = 0,8, phương sai biên 1. Khớp OLS trên 150 mẫu đầu, kiểm độ phủ trên 50 mẫu sau; 300 lần lặp.
        var rnd = new Random(2026); const double rho = 0.8; var sdInnov = Math.Sqrt(1 - rho * rho);
        int hit = 0, total = 0;
        for (var rep = 0; rep < 300; rep++)
        {
            var e = new double[200]; e[0] = Gauss(rnd);
            for (var i = 1; i < 200; i++) e[i] = rho * e[i - 1] + sdInnov * Gauss(rnd);
            var x = Enumerable.Range(0, 200).Select(i => Math.Sin(i / 9.0) * 10).ToArray();
            var y = Enumerable.Range(0, 200).Select(i => 5 + 0.3 * x[i] + e[i]).ToArray();
            double mx = x.Take(150).Average(), my = y.Take(150).Average(), sxx = 0, sxy = 0;
            for (var i = 0; i < 150; i++) { sxx += (x[i] - mx) * (x[i] - mx); sxy += (x[i] - mx) * (y[i] - my); }
            var b = sxy / sxx; var a = my - b * mx;
            var res = Enumerable.Range(0, 150).Select(i => y[i] - (a + b * x[i])).ToList();
            var band = ResidualBand.Of(res, 2);
            for (var i = 150; i < 200; i++) { total++; if (Math.Abs(y[i] - (a + b * x[i])) <= band.Q) hit++; }
        }
        var coverage = (double)hit / total;
        Assert.InRange(coverage, 0.85, 0.95);
    }

    [Fact]
    public void PhanDuDocLap_KhongPhongDaiKhoang_VaHeSoTuTuongQuanGanKhong()
    {
        var rnd = new Random(5);
        var res = Enumerable.Range(0, 500).Select(_ => Gauss(rnd)).ToList();
        var band = ResidualBand.Of(res, 2);
        Assert.InRange(band.Rho, -0.1, 0.1);
        Assert.InRange(band.Q, 1.55, 1.80); // ≈ 1,645·σ khi không tự tương quan
        Assert.False(ResidualBand.RejectsAutomaticApproval(band.DurbinWatson));
    }

    [Fact]
    public void DurbinWatsonDuoi1_TuChoiPheDuyetTuDong()
    {
        Assert.True(ResidualBand.RejectsAutomaticApproval(0.4));
        Assert.True(ResidualBand.RejectsAutomaticApproval(0.99));
        Assert.False(ResidualBand.RejectsAutomaticApproval(1.0));
        Assert.False(ResidualBand.RejectsAutomaticApproval(null));
        var rnd = new Random(9); var e = new double[300]; e[0] = 0;
        for (var i = 1; i < 300; i++) e[i] = 0.9 * e[i - 1] + 0.3 * Gauss(rnd);
        Assert.True(ResidualBand.Of([.. e], 2).DurbinWatson < 1.0);
    }
}
