using AitoGSM.Domain.Tools;
using AitoGSM.Infrastructure.BaoCao;

namespace AitoGSM.UnitTests.Tools;

/// <summary>
/// TL-23 (chủ dự án duyệt 22/12/2026, thay quyết định E1 của R04 16/12/2026): hiện giá trị tổng hợp S∞ có trọng số nghịch đảo phương sai
/// (1/σ²) trên giao diện Tools và trong báo cáo PDF/Word/Excel: S∞ ± σ, khoảng 95 %, phương pháp tham gia + trọng số, kiểm định χ² độ phù hợp
/// giữa các phương pháp; khi không phù hợp – cảnh báo rõ các phương pháp mâu thuẫn, không nên dựa vào giá trị tổng hợp. Mỗi phương pháp vẫn in riêng.
/// </summary>
public sealed class SettlementTL23Tests
{
    private static SettleMethod M(string code, bool ok, double? s, double? sigma) =>
        new(code, ok, s, null, null, null, null, null, "", []) { Code = code, UltimateSigma = sigma };

    [Fact]
    public void TongHop_TrongSoNghichDaoPhuongSai_KhoangTinCay_ChiBinhPhuong()
    {
        // A = 100 ± 2, B = 110 ± 4 → w = 0,25 và 0,0625; S̄ = 102; σ = 1/√0,3125; χ² = 0,25·4 + 0,0625·64 = 5 > χ²₀,₉₅(1) = 3,84
        var c = SettlementForecast.Combine([M("HYPERBOLIC", true, 100, 2), M("ASAOKA", true, 110, 4), M("TERZAGHI", false, null, null)])!;
        Assert.Equal(102, c.Ultimate, 9);
        Assert.Equal(1 / Math.Sqrt(0.3125), c.Sigma, 9);
        Assert.Equal(102 - 1.959964 * c.Sigma, c.Lo, 4);
        Assert.Equal(102 + 1.959964 * c.Sigma, c.Hi, 4);
        Assert.Equal(["HYPERBOLIC", "ASAOKA"], c.Methods.Select(m => m.Code).ToArray()); // phương pháp không áp dụng không tham gia
        Assert.Equal(0.8, c.Methods[0].Weight, 9);
        Assert.Equal(0.2, c.Methods[1].Weight, 9);
        Assert.Equal(5, c.Chi2!.Value, 9);
        Assert.Equal(1, c.Dof);
        Assert.InRange(c.Chi2Crit!.Value, 3.84, 3.85);
        Assert.False(c.Consistent);
    }

    [Fact]
    public void TongHop_PhuHop_KhiChenhTrongSaiSo()
    {
        var c = SettlementForecast.Combine([M("HYPERBOLIC", true, 100, 2), M("ASAOKA", true, 102, 4)])!;
        Assert.Equal(100.4, c.Ultimate, 9);
        Assert.Equal(0.2, c.Chi2!.Value, 9);
        Assert.True(c.Consistent);
    }

    [Fact]
    public void TongHop_MotPhuongPhap_KhongKiemDinh_KhongSaiSo_KhongTongHop()
    {
        var one = SettlementForecast.Combine([M("ASAOKA", true, 120, 3)])!;
        Assert.Equal(120, one.Ultimate, 9); Assert.Equal(3, one.Sigma, 9);
        Assert.Null(one.Chi2); Assert.Equal(0, one.Dof); Assert.True(one.Consistent);
        Assert.Null(SettlementForecast.Combine([M("ASAOKA", true, 120, 3), M("HYPERBOLIC", true, 118, null)])); // không có σ ⇒ không cân được trọng số
        Assert.Null(SettlementForecast.Combine([M("ASAOKA", false, null, null)]));
    }

    [Fact]
    public void DuBao_TraGiaTriTongHop_KhopTruongCu()
    {
        var r = SettlementForecast.Forecast(SettleSynth.Terzaghi(401, 10, 2), new SettleOptions(DrainageM: 5));
        var c = r.Combined!;
        Assert.True(c.Methods.Count >= 2);
        Assert.Equal(r.UltimateMean!.Value, c.Ultimate, 9);
        Assert.Equal(r.UltimateSigma!.Value, c.Sigma, 9);
        Assert.Equal(r.Heterogeneity, c.Chi2);
        Assert.Equal(1, c.Methods.Sum(m => m.Weight), 9);
    }

    [Fact]
    public void DuBao_SoLieuKhongNhieu_VanCoGiaTriTongHop()
    {
        // cùng bộ số liệu của kiểm thử tích hợp ToolsApiTests (lún mũ không nhiễu, H = 5 m)
        var rows = Enumerable.Range(0, 40).Select(i => new SettleRow(new DateOnly(2025, 1, 1).AddDays(i * 10), 300 * (1 - Math.Exp(-i / 12.0)))).ToList();
        var r = SettlementForecast.Forecast(rows, new SettleOptions(DrainageM: 5));
        Assert.NotNull(r.Combined);
        Assert.True(r.Combined!.Sigma > 0);
        Assert.Equal(1, r.Combined.Methods.Sum(m => m.Weight), 9);
    }

    private static string Text(ReportDocument doc) => string.Join("\n", doc.Sections.SelectMany(s => s.Blocks).Select(b => b switch
    {
        ParagraphBlock p => p.Text, KeyValueBlock kv => string.Join("\n", kv.Rows.Select(x => x.Key + ": " + x.Value)),
        TableBlock t => (t.Title ?? "") + "\n" + (t.Note ?? "") + "\n" + string.Join("\n", t.Rows.Select(x => string.Join(" | ", x))), _ => "",
    }));

    [Fact]
    public void BaoCao_InGiaTriTongHop_TrongSo_KiemDinh_VaVanInTungPhuongPhap()
    {
        var rows = SettleSynth.Terzaghi(401, 10, 2);
        var o = new SettleOptions(DrainageM: 5);
        var r = SettlementForecast.Forecast(rows, o);
        var c = r.Combined!;
        var doc = ToolReportBuilder.Settlement(r, o, rows, "Mốc thử", DateTimeOffset.UtcNow, null);
        var text = Text(doc);
        Assert.Contains("S∞ tổng hợp có trọng số", text);
        Assert.Contains(c.Ultimate.ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")), text);
        Assert.Contains("Khoảng tin cậy 95 %", text);
        Assert.Contains("Kiểm định χ²", text);
        foreach (var m in c.Methods) Assert.Contains(m.Method, text);
        Assert.Contains("Trọng số", text);
        // mỗi phương pháp vẫn có dòng riêng ở bảng so sánh
        var cmp = doc.Sections.Single(s => s.Id == "KET_QUA").Blocks.OfType<TableBlock>().First();
        Assert.Equal(r.Methods.Count, cmp.Rows.Count);
        Assert.True(PdfReportRenderer.Render(doc, false, false, true).Length > 10000);
        Assert.True(OfficeReportRenderer.Docx(doc, false, false).Length > 5000);
        Assert.True(OfficeReportRenderer.Xlsx(doc).Length > 5000);
    }

    [Fact]
    public void BaoCao_PhuongPhapMauThuan_CanhBaoKhongDungGiaTriTongHop()
    {
        // cố kết + lún từ biến 0,05 mm/ngày: các phương pháp lệch nhau vượt sai số của chính chúng (như TL-09)
        var rows = SettleSynth.Terzaghi(420, 10, 1).Select(x => x with { S = x.S + 0.05 * (x.Date.DayNumber - SettleSynth.D0.DayNumber) }).ToList();
        var o = new SettleOptions(DrainageM: 5);
        var r = SettlementForecast.Forecast(rows, o);
        Assert.False(r.Combined!.Consistent);
        var text = Text(ToolReportBuilder.Settlement(r, o, rows, "Mốc thử", DateTimeOffset.UtcNow, null));
        Assert.Contains("KHÔNG phù hợp", text);
        Assert.Contains("không nên dựa vào giá trị tổng hợp", text);
    }
}
