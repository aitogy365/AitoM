using AitoGSM.Infrastructure.BaoCao;

namespace AitoGSM.UnitTests.Tools;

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
        Assert.Equal("Đông Bắc", AitoGSM.Domain.Tools.Lx.En ? "Đông Bắc" : ToolReportBuilder.Compass(55.1));
        Assert.Contains("1/2", text); // độ nghiêng ≈ 1/2 212
        Assert.True(PdfReportRenderer.Render(doc, false, false, true).Length > 1000);
    }

    /// <summary>TL-21: báo cáo ghi hệ trục (X Bắc – VN-2000), σ độ nghiêng/hướng và kỳ đo chung dùng cho mặt phẳng.</summary>
    [Fact]
    public void TL21_Plane_HeTrucXBac_SaiSo_KyChung()
    {
        var result = new
        {
            rows = Array.Empty<object>(), differential = Array.Empty<object>(), history = Array.Empty<object>(),
            planeEpoch = new DateTimeOffset(2026, 3, 11, 0, 0, 0, TimeSpan.FromHours(7)), planeExcluded = new[] { "M5" },
            plane = new { n = 6, a = 23.475, b = 0.370833, c = 0.258333, tiltRad = 0.000452, tiltDeg = 0.025894, tiltRatio = 0.000452, directionDeg = 34.862196, sigma = 0.817347,
                maxValue = 50.5, maxPoint = "M6", meanValue = 37.183333, sigmaTiltRatio = 0.0000431, sigmaDirectionDeg = 5.43, xNorth = true },
        };
        var doc = ToolReportBuilder.FcSpatial(result, "Công trình thử", DateTimeOffset.UtcNow, null);
        var text = string.Join("\n", doc.Sections.SelectMany(s => s.Blocks).Select(b => b switch
        {
            ParagraphBlock p => p.Text, KeyValueBlock kv => string.Join("\n", kv.Rows.Select(r => r.Key + ": " + r.Value)), _ => "",
        }));
        Assert.Contains("Theo trục X (Bắc)", text);
        Assert.Contains("± 5,4°", text);
        Assert.Contains("11/03/2026", text);
        Assert.Contains("M5", text);
    }

    /// <summary>TL-22: bảng lún lệch có cột biến dạng góc β = Δs/L − ω bên cạnh độ dốc dây cung.</summary>
    [Fact]
    public void TL22_BangLunLech_CoBienDangGoc()
    {
        var result = new
        {
            rows = Array.Empty<object>(), history = Array.Empty<object>(),
            differential = new[] { new { a = "M1", b = "M2", l = 20.0, delta = 12.0, slope = 0.0006, rigidTilt = 0.0002, angularDistortion = 0.0004 } },
        };
        var doc = ToolReportBuilder.FcSpatial(result, "Công trình thử", DateTimeOffset.UtcNow, null);
        var t = doc.Sections.SelectMany(s => s.Blocks).OfType<TableBlock>().Single(b => b.Columns.Contains("M1") || b.Rows.Any(r => Equals(r[0], "M1")));
        Assert.Contains(t.Columns, c => c.Contains("β"));
        Assert.Contains(t.Rows[0], v => v is string s && s.StartsWith("1/2") && s.EndsWith("500"));   // β = 0,0004 ≈ 1/2 500
    }
}
