using AitoGSM.Domain.Tools;
using AitoGSM.Infrastructure.BaoCao;

namespace AitoGSM.UnitTests.Tools;

/// <summary>
/// E1 (R04, 16/12/2026): báo cáo Dự báo lún KHÔNG được in "độ lún cuối trung bình" của các phương pháp (Hyperbol, Asaoka… khác giả thiết –
/// lấy trung bình không có nghĩa vật lý). Mỗi phương pháp in riêng, kèm điều kiện áp dụng.
/// Phần "không in giá trị tổng hợp" của E1 đã được THAY ngày 22/12/2026 theo quyết định chủ dự án (TL-23 – xem SettlementTL23Tests):
/// báo cáo in giá trị tổng hợp có trọng số 1/σ² + kiểm định χ²; vẫn KHÔNG in trung bình cộng, vẫn in điều kiện áp dụng từng phương pháp.
/// </summary>
public sealed class SettlementNoMeanTests
{
    private static readonly DateOnly D0 = new(2026, 1, 1);

    [Fact]
    public void BaoCaoDuBaoLun_KhongConGiaTriTrungBinh_CoDieuKienApDung()
    {
        var rows = Enumerable.Range(0, 31).Select(i => new SettleRow(D0.AddDays(10 * i), 240 - 120 * Math.Pow(0.8, i))).ToList();
        var r = SettlementForecast.Forecast(rows, new SettleOptions());
        var doc = ToolReportBuilder.Settlement(r, new SettleOptions(), rows, "Công trình thử", DateTimeOffset.UtcNow, null);
        var text = string.Join("\n", doc.Sections.SelectMany(s => s.Blocks).Select(b => b switch
        {
            ParagraphBlock p => p.Text, KeyValueBlock kv => string.Join("\n", kv.Rows.Select(x => x.Key + ": " + x.Value)),
            TableBlock t => (t.Title ?? "") + "\n" + (t.Note ?? "") + "\n" + string.Join("\n", t.Rows.Select(x => string.Join(" | ", x))), _ => "",
        }));
        Assert.DoesNotContain("S∞ trung bình", text);
        Assert.DoesNotContain("Mean S∞", text);
        Assert.Contains("Điều kiện áp dụng", text);
    }
}
