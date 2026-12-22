using AitoGSM.Domain.Tools;

namespace AitoGSM.UnitTests.Tools;

/// <summary>
/// TL-09 (rà soát 22/12/2026): cảnh báo "U &lt; 60 %" vòng tròn (dùng U của chính mô hình); giá trị tổng hợp là trung bình cộng.
/// Tiêu chí: mỗi phương pháp có sai số chuẩn của S∞; giá trị tổng hợp = trung bình có trọng số nghịch đảo phương sai (1/σ²) kèm σ;
/// thay cảnh báo vòng tròn bằng kiểm định độ phù hợp giữa các phương pháp (χ² theo sai số của chính chúng).
/// </summary>
public sealed class SettlementTL09Tests
{
    [Fact]
    public void TrungBinhTrongSo_NghichDaoPhuongSai()
    {
        var r = SettlementForecast.Forecast(SettleSynth.Terzaghi(401, 10, 2), new SettleOptions(DrainageM: 5));
        var ok = r.Methods.Where(m => m.Ok).ToList();
        Assert.True(ok.Count >= 2);
        Assert.All(ok, m => Assert.True(m.UltimateSigma > 0, m.Code));
        var w = ok.Select(m => 1 / (m.UltimateSigma!.Value * m.UltimateSigma.Value)).ToList();
        var expect = ok.Select((m, i) => w[i] * m.Ultimate!.Value).Sum() / w.Sum();
        Assert.Equal(expect, r.UltimateMean!.Value, 9);
        Assert.Equal(1 / Math.Sqrt(w.Sum()), r.UltimateSigma!.Value, 9);
        Assert.NotEqual(ok.Average(m => m.Ultimate!.Value), r.UltimateMean!.Value, 6);
    }

    [Fact]
    public void TrungBinhTrongSo_GanGiaTriThatHonTrungBinhCong()
    {
        // nhiễu 8 mm: phương pháp kém chính xác (σ lớn) bị giảm trọng số
        var errW = new List<double>(); var errA = new List<double>();
        for (var s = 0; s < 20; s++)
        {
            var r = SettlementForecast.Forecast(SettleSynth.Terzaghi(410 + s, 10, 8), new SettleOptions(DrainageM: 5));
            var ok = r.Methods.Where(m => m.Ok).ToList();
            if (ok.Count < 2) continue;
            errW.Add(Math.Abs(r.UltimateMean!.Value - 500)); errA.Add(Math.Abs(ok.Average(m => m.Ultimate!.Value) - 500));
        }
        Assert.True(errW.Count >= 10);
        Assert.True(SettleSynth.Median(errW) <= SettleSynth.Median(errA) + 1e-9, $"trọng số {SettleSynth.Median(errW):0.0} > cộng {SettleSynth.Median(errA):0.0}");
    }

    [Fact]
    public void KhongCanhBaoVongTron_TheoUCuaChinhMoHinh()
    {
        // lún mũ chính xác, mới đạt ≈ 45 % S∞ theo mô hình Asaoka: trước khi sửa có ghi chú "thường cần U ≥ 60 %" dựa trên U của chính mô hình
        var rows = Enumerable.Range(0, 31).Select(i => new SettleRow(SettleSynth.D0.AddDays(10 * i), 200 - 200 * Math.Exp(-0.002 * 10 * i))).ToList();
        var r = SettlementForecast.Forecast(rows, new SettleOptions(AsaokaFrom: SettleSynth.D0));
        Assert.True(r.Methods.Single(m => m.Code == "ASAOKA").Ok);
        Assert.DoesNotContain(r.Notes, n => n.Contains("U ≥ 60 %"));
    }

    [Fact]
    public void TerzaghiChuaNhanDang_CanhBaoCacPhuongPhapCon()
    {
        // giai đoạn đầu (Tv cuối 0,16): Terzaghi không đóng được khoảng tin cậy ⇒ dấu hiệu ĐỘC LẬP (không dựa U của chính mô hình)
        // rằng S∞ của Asaoka/Hyperbol còn được chấp nhận có thể thấp hơn nhiều thực tế
        var hits = 0;
        for (var s = 0; s < 60; s++)
        {
            var r = SettlementForecast.Forecast(SettleSynth.Terzaghi(430 + s, 2, 2), new SettleOptions(DrainageM: 5));
            if (!r.Methods.Any(m => m.Ok)) continue;
            hits++;
            Assert.False(r.Methods.Single(m => m.Code == "TERZAGHI").Ok);
            Assert.Contains(r.Notes, n => n.Contains("giai đoạn đầu cố kết") && n.Contains("thấp hơn"));
        }
        Assert.True(hits > 0, "cần ít nhất một bộ có phương pháp khác được chấp nhận");
    }

    [Fact]
    public void PhuongPhapLechNhauVuotSaiSo_CoGhiChu()
    {
        // lún cố kết Terzaghi + lún từ biến tuyến tính 0,05 mm/ngày: các phương pháp cho S∞ khác nhau vượt xa sai số của chúng
        var rows = SettleSynth.Terzaghi(420, 10, 1).Select(x => x with { S = x.S + 0.05 * (x.Date.DayNumber - SettleSynth.D0.DayNumber) }).ToList();
        var r = SettlementForecast.Forecast(rows, new SettleOptions(DrainageM: 5));
        Assert.True(r.Methods.Count(m => m.Ok) >= 2, string.Join(" | ", r.Methods.Select(m => m.Detail)));
        Assert.NotNull(r.Heterogeneity);
        Assert.Contains(r.Notes, n => n.Contains("vượt quá sai số"));
    }
}
