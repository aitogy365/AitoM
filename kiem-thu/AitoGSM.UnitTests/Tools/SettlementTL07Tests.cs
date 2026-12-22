using AitoGSM.Domain.Forecast;
using AitoGSM.Domain.Tools;

namespace AitoGSM.UnitTests.Tools;

/// <summary>
/// TL-07 (rà soát 22/12/2026): Hyperbol khớp trên cả chuỗi từ t₀, không tách đoạn thẳng, không hệ số hiệu chỉnh → sai số +9 %…−43 %.
/// Tiêu chí: chỉ khớp đoạn thẳng của t/ΔS – t (tự dò theo U 60–90 %, cho phép chọn tay), áp hệ số hiệu chỉnh Tan &amp; Chew (1996) ≈ 0,82
/// cho ΔS∞ = 0,82/β, nêu rõ trong mô tả; không dùng "U" của chính hyperbol cho cảnh báo độ tin cậy.
/// </summary>
public sealed class SettlementTL07Tests
{
    private static List<double> Hyp(int seeds, double cv, double noise) =>
        [.. Enumerable.Range(0, seeds).Select(s => SettlementForecast.Forecast(SettleSynth.Terzaghi(200 + s, cv, noise), new SettleOptions(DrainageM: 5)).Methods.Single(m => m.Code == "HYPERBOLIC"))
            .Where(m => m.Ok).Select(m => m.Ultimate!.Value)];

    [Fact]
    public void Terzaghi_Cv10_DoanThang_HieuChinh_SaiSoNho()
    {
        var u = Hyp(20, 10, 2);
        Assert.True(u.Count >= 19, $"{u.Count}/20");
        Assert.InRange(SettleSynth.Median(u), 475, 525); // trước khi sửa ≈ 546 (+9 %)
    }

    [Fact]
    public void Terzaghi_Cv5_ChapNhanThiSaiSoNho_KhongThiBaoRo()
    {
        // U cuối ≈ 70 %: đoạn thẳng ngắn (60–70 %) – được chấp nhận thì sai số nhỏ (trước khi sửa: luôn Ok, ≈ 440 mm, −12 %); không thì nói rõ lý do
        var ms = Enumerable.Range(0, 20).Select(s => SettlementForecast.Forecast(SettleSynth.Terzaghi(200 + s, 5, 2), new SettleOptions(DrainageM: 5)).Methods.Single(m => m.Code == "HYPERBOLIC")).ToList();
        Assert.All(ms.Where(m => m.Ok), m => Assert.InRange(m.Ultimate!.Value, 460, 540));
        Assert.All(ms.Where(m => !m.Ok), m => Assert.Contains("đoạn thẳng", m.Detail));
    }

    [Fact]
    public void GiaiDoanDau_ChuaCoDoanThang_KhongApDung()
    {
        // Tv cuối ≈ 0,16 (U ≈ 45 %): chưa có đoạn thẳng U 60–90 % – trước khi sửa Ok với S∞ ≈ 284 (−43 %)
        var r = SettlementForecast.Forecast(SettleSynth.Terzaghi(201, 2, 2), new SettleOptions(DrainageM: 5));
        var h = r.Methods.Single(m => m.Code == "HYPERBOLIC");
        Assert.False(h.Ok, h.Detail);
        Assert.Contains("đoạn thẳng", h.Detail);
    }

    [Fact]
    public void ChonTayDoanThang_VaGhiRoHeSoHieuChinh()
    {
        var rows = SettleSynth.Terzaghi(202, 10, 0);
        var from = SettleSynth.D0.AddDays(280); var to = SettleSynth.D0.AddDays(560);
        var r = SettlementForecast.Forecast(rows, new SettleOptions(DrainageM: 5, HyperFrom: from, HyperTo: to));
        var h = r.Methods.Single(m => m.Code == "HYPERBOLIC");
        Assert.True(h.Ok, h.Detail);
        Assert.False(r.HyperSegmentAuto);
        Assert.Equal(from, r.HyperSegmentFrom); Assert.Equal(to, r.HyperSegmentTo);
        // đường thẳng chỉ qua các điểm trong đoạn chọn; ΔS∞ = 0,82/β
        var seg = rows.Where(x => x.Date >= from && x.Date <= to).Select(x => ((double)(x.Date.DayNumber - SettleSynth.D0.DayNumber), x.S)).ToList();
        var raw = HyperbolicCurve.Solve(seg, 0);
        Assert.Equal(raw.B, r.HyperBeta!.Value, 12);
        Assert.Equal(HyperbolicSettlement.CorrectionFactor / raw.B, h.Ultimate!.Value, 9);
        Assert.Equal(0.82, HyperbolicSettlement.CorrectionFactor, 2);
        Assert.Contains("0,82", h.Detail);
        Assert.Contains("Tan", h.Detail);
    }

    [Fact]
    public void DuongDuBao_LienTucTaiLanDoCuoi_VaTiemCanDaHieuChinh()
    {
        var r = SettlementForecast.Forecast(SettleSynth.Terzaghi(203, 10, 0), new SettleOptions(DrainageM: 5));
        var h = r.Methods.Single(m => m.Code == "HYPERBOLIC");
        Assert.True(h.Ok, h.Detail);
        var lastFit = r.Table[^1].SHyp!.Value;
        Assert.InRange(lastFit, r.SLast - 5, r.SLast + 5);
        // dự báo xa tiến tới S∞ đã hiệu chỉnh (không phải 1/β)
        Assert.InRange(h.Curve[^1].S, lastFit, h.Ultimate!.Value + 1e-6);
        Assert.True(r.Milestones.Zip(r.Milestones.Skip(1)).All(p => p.Second.SHyp >= p.First.SHyp - 1e-9));
        Assert.True(r.Milestones[^1].SHyp <= h.Ultimate + 1e-6);
    }
}
