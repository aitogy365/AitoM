using AitoGSM.Domain.Tools;

namespace AitoGSM.UnitTests.Tools;

/// <summary>
/// TL-08 (rà soát 22/12/2026): Terzaghi tự kiểm khả năng nhận dạng bằng chính Cv vừa khớp (Tv cuối ≥ 0,2): số liệu thật Tv = 0,16 vẫn qua 45–86 %
/// với S∞ ≈ 400 (đúng 500). Tiêu chí: khoảng tin cậy hồ sơ (profile likelihood) của Cv và S∞; khoảng không đóng hoặc quá rộng ⇒ không công bố.
/// </summary>
public sealed class SettlementTL08Tests
{
    private static List<(SettleMethod M, SettleResult R)> Run(int seeds, double cv, double noise, int days = 730) =>
        [.. Enumerable.Range(0, seeds).Select(s =>
        {
            var r = SettlementForecast.Forecast(SettleSynth.Terzaghi(300 + s, cv, noise, days: days), new SettleOptions(DrainageM: 5));
            return (r.Methods.Single(m => m.Code == "TERZAGHI"), r);
        })];

    [Fact]
    public void GiaiDoanDau_Tv016_KhongCongBoSInfSai()
    {
        // trước khi sửa: ~50 % được chấp nhận với S∞ trung vị ≈ 409 mm (đúng 500)
        var x = Run(40, 2, 2);
        var ok = x.Where(z => z.M.Ok).ToList();
        Assert.True(ok.Count <= 2, $"{ok.Count}/40 được chấp nhận");
        Assert.All(ok, z => Assert.True(z.R.TerzSInfLo <= 500 && 500 <= z.R.TerzSInfHi, $"S∞ = {z.M.Ultimate:0.0} [{z.R.TerzSInfLo:0.0}; {z.R.TerzSInfHi:0.0}]"));
        Assert.All(x.Where(z => !z.M.Ok), z => Assert.Contains("khoảng tin cậy", z.M.Detail, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Cv10_NhanDang_KhoangTinCayPhuGiaTriThat()
    {
        var x = Run(40, 10, 2);
        Assert.All(x, z => Assert.True(z.M.Ok, z.M.Detail));
        Assert.InRange(SettleSynth.Median(x.Select(z => z.M.Ultimate!.Value)), 495, 505);
        var cov = x.Count(z => z.R.TerzSInfLo <= 500 && 500 <= z.R.TerzSInfHi && z.R.TerzCvLo <= 10 && 10 <= z.R.TerzCvHi) / 40.0;
        Assert.True(cov >= 0.85, $"độ phủ {cov:P0}");
        Assert.Contains("[", x[0].M.Detail); // mô tả ghi khoảng tin cậy
    }
}
