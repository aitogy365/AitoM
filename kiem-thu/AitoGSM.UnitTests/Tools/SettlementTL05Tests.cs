using AitoGSM.Domain.Tools;

namespace AitoGSM.UnitTests.Tools;

/// <summary>
/// TL-05 (rà soát 22/12/2026): Asaoka cho S∞ NHỎ HƠN độ lún đã đo (Cv = 2 m²/năm, nhiễu 8 mm → S∞ ≈ 200 mm, "U" ≈ 1,1) vẫn Ok = true
/// và bị cộng vào độ lún cuối trung bình. Tiêu chí: S∞ thấp hơn mức lún đo gần nhất (trung bình 3 lần đo cuối) quá dung sai thống kê
/// ⇒ Ok = false, thông báo rõ, không tham gia giá trị tổng hợp.
/// </summary>
public sealed class SettlementTL05Tests
{
    private static double Level(IReadOnlyList<SettleRow> rows) => rows.TakeLast(3).Average(r => r.S);

    [Fact]
    public void ViDuRaSoat_SInfDuoiLunDaDo_KhongChapNhan()
    {
        var rows = SettleSynth.Terzaghi(380, 2, 8);
        var r = SettlementForecast.Forecast(rows, new SettleOptions(DrainageM: 5));
        var a = r.Methods.Single(m => m.Code == "ASAOKA");
        Assert.False(a.Ok, $"S∞ = {a.Ultimate} < lún đã đo {Level(rows):0.0}");
        Assert.Null(a.Ultimate);
        // TL-06 (lõi hàm mũ + khoảng tin cậy hồ sơ) loại bộ số liệu giai đoạn đầu này sớm hơn vì khoảng tin cậy quá rộng
        Assert.True(a.Detail.Contains("nhỏ hơn độ lún đã đo") || a.Detail.Contains("khoảng tin cậy", StringComparison.OrdinalIgnoreCase), a.Detail);
        // giá trị tổng hợp không dùng Asaoka
        var ok = r.Methods.Where(m => m.Ok && m.Ultimate is not null).ToList();
        Assert.DoesNotContain(ok, m => m.Code == "ASAOKA");
    }

    [Fact]
    public void NhieuBoSoLieu_KhongPhuongPhapNaoChapNhanSInfDuoiLunDaDo()
    {
        for (var seed = 0; seed < 40; seed++)
        {
            var rows = SettleSynth.Terzaghi(seed, 2, 8);
            var r = SettlementForecast.Forecast(rows, new SettleOptions(DrainageM: 5));
            var a = r.Methods.Single(m => m.Code == "ASAOKA");
            if (a.Ok) Assert.True(a.Ultimate!.Value >= Level(rows) - 3 * 8, $"seed {seed}: S∞ = {a.Ultimate:0.0} < {Level(rows):0.0}");
            Assert.True(a.Ok || a.DegreeNow is null);
        }
    }

    [Fact]
    public void LunTangDotNgotCuoiChuoi_SInfDuoiMucDaDo_BaoRo()
    {
        // lún tắt dần về 200 mm, 3 lần đo cuối nhảy lên 260 mm (gia tải thêm / sự cố): tiệm cận khớp được nằm dưới mức đã đo
        var rows = Enumerable.Range(0, 41).Select(i => new SettleRow(SettleSynth.D0.AddDays(10 * i), i >= 38 ? 260 : 200 - 100 * Math.Exp(-0.02 * 10 * i))).ToList();
        var r = SettlementForecast.Forecast(rows, new SettleOptions(AsaokaFrom: SettleSynth.D0));
        var a = r.Methods.Single(m => m.Code == "ASAOKA");
        Assert.False(a.Ok);
        Assert.Contains("nhỏ hơn độ lún đã đo", a.Detail);
    }

    [Fact]
    public void GanHetCoKet_SnXapXiSInf_VanChapNhan()
    {
        // Tv cuối = 10/365,25·1460/25 ≈ 1,6 (U ≈ 98 %): lần đo cuối dao động quanh S∞ – lệch âm trong dung sai nhiễu không phải lỗi mô hình
        var rows = SettleSynth.Terzaghi(7, 10, 0.5, days: 1460);
        var r = SettlementForecast.Forecast(rows, new SettleOptions(DrainageM: 5, AsaokaStepDays: 28));
        var a = r.Methods.Single(m => m.Code == "ASAOKA");
        Assert.True(a.Ok, a.Detail);
        Assert.InRange(a.Ultimate!.Value, 490, 510);
    }
}
