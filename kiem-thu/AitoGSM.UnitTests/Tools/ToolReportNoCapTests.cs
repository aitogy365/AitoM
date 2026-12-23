using AitoGSM.Domain.Tools;
using AitoGSM.Infrastructure.BaoCao;

namespace AitoGSM.UnitTests.Tools;

/// <summary>
/// TR-03 (rà soát trần dữ liệu 23/12/2026): báo cáo Tools từng cắt không báo – HST chỉ in 3 000 dòng chi tiết, lún theo mốc chỉ in 30 cặp lún lệch và
/// 12 mốc trên đồ thị lịch sử. Nay: in đủ dòng, đủ cặp, mọi mốc (chia nhiều đồ thị, mỗi đồ thị ≤ 12 đường để đọc được).
/// </summary>
public sealed class ToolReportNoCapTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 8, 0, 0, TimeSpan.FromHours(7));

    [Fact]
    public void Hst_InDuMoiDongChiTiet()
    {
        var d0 = new DateOnly(2010, 1, 1);
        var rows = Enumerable.Range(0, 3500).Select(i =>
        {
            var h = 100 + 10 * Math.Sin(i / 50.0); var t = i / 365.25;
            return new HstRow(d0.AddDays(i * 2), h, 0.5 * h + 2 * Math.Cos(2 * Math.PI * t) + 0.3 * t + 0.01 * Math.Sin(i * 1.7));
        }).ToList();
        var o = new HstOptions();
        var doc = ToolReportBuilder.Hst(HstModel.Fit(rows, o), o, "Đập thử", "mm", Now, null);
        var tables = doc.Sections.SelectMany(s => s.Blocks).OfType<TableBlock>().ToList();
        Assert.Contains(tables, t => t.Rows.Count == 3500);
        Assert.DoesNotContain(tables, t => (t.Note ?? "").Contains("3 000"));
    }

    [Fact]
    public void LunTheoMoc_InDuCapVaMoiMoc()
    {
        var marks = Enumerable.Range(0, 20).Select(i => $"M{i:00}").ToList();
        var diffs = new List<object>();
        for (var i = 0; i < marks.Count; i++)
            for (var j = i + 1; j < marks.Count; j++)
                diffs.Add(new { a = marks[i], b = marks[j], l = 10.0 * (j - i), delta = 1.0 * (j - i), slope = 0.0001 * (j - i), angularDistortion = (double?)null });
        var result = new
        {
            rows = marks.Select((m, i) => new { code = m, x = i * 10.0, y = 0.0, value = i * 1.0, ratePerDay = 0.01 }).ToList(),
            differential = diffs,
            history = marks.Select(m => new { code = m, points = new[] { new { t = Now.AddDays(-10), v = 0.0 }, new { t = Now, v = 1.0 } } }).ToList(),
            notes = new List<string>(),
        };
        var doc = ToolReportBuilder.FcSpatial(result, "Công trình thử", Now, null);
        var blocks = doc.Sections.SelectMany(s => s.Blocks).ToList();
        Assert.Contains(blocks.OfType<TableBlock>(), t => t.Rows.Count == 190);                      // 20·19/2 cặp
        var charts = blocks.OfType<ChartBlock>().Where(c => c.Extra is { Count: > 0 }).ToList();
        Assert.Equal(20, charts.Sum(c => c.Extra!.Count));                                          // đủ 20 mốc
        Assert.All(charts, c => Assert.True(c.Extra!.Count <= 12));
    }
}
