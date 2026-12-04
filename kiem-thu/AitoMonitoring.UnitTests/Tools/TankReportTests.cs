using AitoMonitoring.Domain.Tools;
using AitoMonitoring.Infrastructure.BaoCao;

namespace AitoMonitoring.UnitTests.Tools;

/// <summary>Báo cáo API 653 (2 thẻ, 04/12/2026): dựng được PDF, Word, Excel cho từng thẻ và cả hai.</summary>
public sealed class TankReportTests
{
    private static TkResult Settle() => Tank653.Evaluate(
        [.. Enumerable.Range(0, 14).Select(i => new TkShellPoint($"S{i + 1}", i * 360.0 / 14, 12 - 0.025 - 0.018 * Math.Cos((i * 360.0 / 14 - 200) * Math.PI / 180) - (i == 8 ? 0.022 : 0), 12))],
        new TkOptions(36.58, 14.63));

    private static TkTiltResult Tilt()
    {
        var pts = new List<TkCoord>(); var k = 0;
        foreach (var (h, j) in new[] { 0.5, 3.0, 5.5, 8.0, 10.5, 13.0 }.Select((h, j) => (h, j)))
        {
            double e = h / 400, cx = 2_345_678.123 + e * Math.Cos(120 * Math.PI / 180), cy = 567_890.456 + e * Math.Sin(120 * Math.PI / 180);
            for (var i = 0; i < 16; i++)
            {
                var th = 22.5 * i + 4; var t = th * Math.PI / 180;
                var r = 18.29 + (j == 4 ? 0.006 * Math.Cos(2 * (th - 40) * Math.PI / 180) : 0) - (j == 2 && i == 6 ? 0.028 : 0) + 0.0015 * Math.Sin(k++ * 2.399);
                pts.Add(new TkCoord($"V{j + 1}", $"P{i + 1}", cx + r * Math.Cos(t), cy + r * Math.Sin(t), 12 + h));
            }
        }
        return TankTilt.Evaluate(pts, new TkTiltOptions(14.63, 36.58, 12));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void DungBaoCao_PdfWordExcel(bool settle, bool tilt)
    {
        var doc = ToolReportBuilder.Tank653(new TkOut(settle ? Settle() : null, tilt ? Tilt() : null), "BỒN T-101", DateTimeOffset.UtcNow, null);
        Assert.Contains(doc.Sections, s => s.Id == "DANH_GIA");
        if (tilt) Assert.Contains(doc.Sections, s => s.Id == "VONG_TRON");
        if (settle) Assert.Contains(doc.Sections, s => s.Id == "COSIN");
        var pdf = PdfReportRenderer.Render(doc, false, false, true);
        Assert.True(pdf.Length > 10_000);
        Assert.True(OfficeReportRenderer.Docx(doc, false, false).Length > 5_000);
        Assert.True(OfficeReportRenderer.Xlsx(doc).Length > 3_000);
        if (settle && tilt) File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "aito-tank653-mau.pdf"), pdf);
    }

    [Fact]
    public void SoLieuMau_GiaoDien_KetQuaHopLy()
    {
        var t = Tilt();
        Assert.Equal(6, t.Rings.Count);
        Assert.InRange(t.Axis!.TopOffsetMm, 30, 44);                       // 14,63 m / 400 ≈ 36,6 mm
        Assert.InRange(t.Axis.DirDeg, 110, 130);
        Assert.Contains(t.Rings[2].Points, p => p.Point == "P7" && p.DevMm < -20 && p.Flag);
        Assert.InRange(t.Rings[4].OvalMm!.Value, 18, 30);                 // 4 × 6 mm
        Assert.Equal("PASS", t.Verdict);
    }
}
