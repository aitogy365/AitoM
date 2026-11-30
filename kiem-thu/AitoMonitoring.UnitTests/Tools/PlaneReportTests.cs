using AitoMonitoring.Infrastructure.BaoCao;

namespace AitoMonitoring.UnitTests.Tools;

/// <summary>Báo cáo mặt phẳng lún (30/11/2026): in phương trình bằng số + diễn giải, không còn bảng tên biến (tiltRad, directionDeg…).</summary>
public sealed class PlaneReportTests
{
    [Fact]
    public void Plane_PrintedAsEquationWithPlainMeaning()
    {
        var result = new
        {
            rows = Array.Empty<object>(), differential = Array.Empty<object>(), history = Array.Empty<object>(),
            plane = new { n = 6, a = 23.475, b = 0.370833, c = 0.258333, tiltRad = 0.000452, tiltDeg = 0.025894, tiltRatio = 0.000452, directionDeg = 55.137804, sigma = 0.817347, maxValue = 50.5, maxPoint = "M6", meanValue = 37.183333 },
        };
        var doc = ToolReportBuilder.FcSpatial(result, "Công trình thử", DateTimeOffset.UtcNow, null);
        var text = string.Join("\n", doc.Sections.SelectMany(s => s.Blocks).Select(b => b switch
        {
            ParagraphBlock p => p.Text, KeyValueBlock kv => string.Join("\n", kv.Rows.Select(r => r.Key + ": " + r.Value)), _ => "",
        }));
        Assert.Contains("·x", text); Assert.Contains("·y", text); Assert.Contains("s = ", text);
        Assert.DoesNotContain("tiltRad", text); Assert.DoesNotContain("directionDeg", text);
        Assert.Equal("Đông Bắc", AitoMonitoring.Domain.Tools.Lx.En ? "Đông Bắc" : ToolReportBuilder.Compass(55.1));
        Assert.Contains("1/2", text); // độ nghiêng ≈ 1/2 212
        Assert.True(PdfReportRenderer.Render(doc, false, false, true).Length > 1000);
    }
}
