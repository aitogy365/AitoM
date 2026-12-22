using AitoGSM.Domain.Forecast;
using AitoGSM.Domain.Tools;

namespace AitoGSM.UnitTests.Tools;

/// <summary>
/// TL-06 (rà soát 22/12/2026): mặc định Asaoka làm hỏng ước lượng – Δt gợi ý theo số cặp nhiều nhất (bước nhỏ nhất, gia số ≈ nhiễu) và OLS
/// có sai số ở biến độc lập kéo β1 về 0: Cv = 10 m²/năm, nhiễu 2 mm chỉ 31/200 nhận dạng, S∞ ≈ 470 (đúng 500); đo lệch ngày 5–10 ngày → 0 cặp.
/// Tiêu chí: lõi chính = bình phương nhỏ nhất phi tuyến của hàm mũ liên tục trên thời điểm đo thật (khoảng tin cậy hồ sơ), Δt của đồ thị
/// Asaoka cổ điển chọn theo tín hiệu/nhiễu.
/// </summary>
public sealed class SettlementTL06Tests
{
    private static List<(SettleMethod A, SettleResult R)> Run(int seeds, double cv, double noise, Func<Random, int>? gap = null) =>
        [.. Enumerable.Range(0, seeds).Select(s =>
        {
            var r = SettlementForecast.Forecast(SettleSynth.Terzaghi(100 + s, cv, noise, gap: gap), new SettleOptions(DrainageM: 5));
            return (r.Methods.Single(m => m.Code == "ASAOKA"), r);
        })];

    [Fact]
    public void Cv10_Nhieu2mm_NhanDangHauHet_KhongChech()
    {
        var x = Run(40, 10, 2);
        var ok = x.Where(z => z.A.Ok).Select(z => z.A.Ultimate!.Value).ToList();
        Assert.True(ok.Count >= 38, $"chỉ {ok.Count}/40 nhận dạng");
        Assert.InRange(SettleSynth.Median(ok), 492, 508);
    }

    [Fact]
    public void DoLechNgay_5Den10Ngay_VanNhanDang()
    {
        var x = Run(30, 10, 2, r => 5 + r.Next(6));
        var ok = x.Where(z => z.A.Ok).Select(z => z.A.Ultimate!.Value).ToList();
        Assert.True(ok.Count >= 27, $"chỉ {ok.Count}/30 nhận dạng");
        Assert.InRange(SettleSynth.Median(ok), 490, 510);
    }

    [Fact]
    public void KhoangTinCayHoSo_PhuGiaTriThat()
    {
        var x = Run(40, 10, 2).Where(z => z.A.Ok).ToList();
        Assert.All(x, z => { Assert.NotNull(z.R.AsaokaSInfLo); Assert.NotNull(z.R.AsaokaSInfHi); Assert.True(z.R.AsaokaSInfLo < z.A.Ultimate && z.A.Ultimate < z.R.AsaokaSInfHi); });
        var cover = x.Count(z => z.R.AsaokaSInfLo <= 500 && 500 <= z.R.AsaokaSInfHi) / (double)x.Count;
        Assert.True(cover >= 0.8, $"độ phủ {cover:P0}");
    }

    [Fact]
    public void GoiY_Dt_TheoTinHieuNhieu_KhongChonBuocNhoNhat()
    {
        var r = SettlementForecast.Forecast(SettleSynth.Terzaghi(101, 10, 2), new SettleOptions(DrainageM: 5));
        Assert.True(r.AsaokaStep >= 28, $"Δt = {r.AsaokaStep}");
        // số liệu không nhiễu: bước nhỏ nhất vẫn được ưu tiên
        var exact = SettlementForecast.Forecast(SettleSynth.Terzaghi(101, 10, 0), new SettleOptions(DrainageM: 5));
        Assert.Equal(7, exact.AsaokaStep);
    }

    [Fact]
    public void Loi_HamMu_SoLieuChinhXac_ThoiDiemKhongDeu()
    {
        // S(t) = 240 − 120·e^(−0,02 t), ngày đo lệch nhau 5–10 ngày: không cần lưới đều
        var rnd = new Random(3); var pts = new List<(double, double)>();
        for (double d = 0; d <= 300; d += 5 + rnd.Next(6)) pts.Add((d, 240 - 120 * Math.Exp(-0.02 * d)));
        var f = AsaokaExp.Fit(pts);
        Assert.True(f.Identified, f.Reason);
        Assert.Equal(240, f.SInf, 1e-6);
        Assert.Equal(0.02, f.Lambda, 1e-9);
        Assert.Equal(Math.Exp(-0.2), f.Beta1(10), 1e-9); // β1 Asaoka tương đương với Δt = 10 ngày
    }

    [Fact]
    public void Loi_HamMu_LunTuyenTinh_KhongNhanDang()
    {
        var pts = Enumerable.Range(0, 30).Select(i => (10.0 * i, 5.0 * i + 1 + 0.3 * Math.Sin(i))).ToList();
        var f = AsaokaExp.Fit(pts);
        Assert.False(f.Identified);
    }
}
