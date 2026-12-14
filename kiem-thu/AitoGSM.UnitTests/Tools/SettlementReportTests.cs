using AitoMonitoring.Domain.Tools;
using AitoMonitoring.Infrastructure.BaoCao;

namespace AitoMonitoring.UnitTests.Tools;

/// <summary>Báo cáo khoa học "Dự báo lún cố kết" (30/11/2026): đủ mục, bảng, 4 đồ thị; hệ số khớp lời giải đúng; mốc dự báo và thời điểm đạt U nhất quán.</summary>
public sealed class SettlementReportTests
{
    private static readonly DateOnly D0 = new(2025, 1, 1);

    /// <summary>Lún cố kết Terzaghi thuần: ΔS∞ = 300 mm, Cv = 10 m²/năm, H = 5 m, đo 10 ngày/lần trong 600 ngày.</summary>
    private static List<SettleRow> Terz() =>
        [.. Enumerable.Range(0, 61).Select(i => new SettleRow(D0.AddDays(10 * i), 300 * SettlementForecast.U(10 / 365.25 * 10 * i / 25)))];

    [Fact]
    public void Outputs_CoefficientsTablesMilestones()
    {
        var r = SettlementForecast.Forecast(Terz(), new SettleOptions(DrainageM: 5));
        Assert.NotNull(r.HyperAlpha); Assert.NotNull(r.HyperBeta); Assert.InRange(r.HyperR2Lin!.Value, 0.9, 1);
        Assert.Equal(61, r.Table.Count);
        Assert.InRange(r.TerzCv!.Value, 9.9, 10.1); Assert.InRange(r.TerzAmplitude!.Value, 299, 301); // khớp đúng lời giải gốc
        var last = r.Table[^1];
        Assert.InRange(last.UTerz!.Value, last.DS / 300 - 0.005, last.DS / 300 + 0.005);
        Assert.Equal(7, r.Milestones.Count); Assert.Equal(r.Last, r.Milestones[0].Date);
        Assert.True(r.Milestones.Zip(r.Milestones.Skip(1)).All(p => p.Second.SHyp >= p.First.SHyp - 1e-9)); // dự báo không giảm
        Assert.Equal(5, r.TimeToU.Count);
        // Hyperbol: t_U = α·U/[β(1−U)] → ΔS(t_U) = U·ΔS∞
        var a = r.HyperAlpha!.Value; var b = r.HyperBeta!.Value; var t90 = a * 0.9 / (b * 0.1);
        Assert.Equal(0.9 / b, t90 / (a + b * t90), 6);
        Assert.InRange(SettlementForecast.U(SettlementForecast.TvOf(0.9)), 0.8999, 0.9001);
        Assert.InRange(SettlementForecast.TvOf(0.9), 0.847, 0.849); // Tv(90 %) = 0,848
    }

    [Fact]
    public void Report_HasAllSectionsTablesAndFourCharts()
    {
        var rows = Terz();
        var o = new SettleOptions(DrainageM: 5);
        var doc = ToolReportBuilder.Settlement(SettlementForecast.Forecast(rows, o), o, rows, "Mốc lún ML-01", DateTimeOffset.UtcNow, null);
        Assert.Equal(["THONG_TIN", "CO_SO", "SO_LIEU", "HYPERBOL", "ASAOKA", "TERZAGHI", "KET_QUA", "DANH_GIA"], doc.Sections.Select(s => s.Id).ToArray());
        var charts = doc.Sections.SelectMany(s => s.Blocks).OfType<ChartBlock>().ToList();
        Assert.Equal(4, charts.Count);
        var input = doc.Sections.Single(s => s.Id == "SO_LIEU").Blocks.OfType<TableBlock>().Single();
        Assert.Equal(61, input.Rows.Count); Assert.Equal(10, input.Columns.Count);
        Assert.True(PdfReportRenderer.Render(doc, false, false, true).Length > 10000);
        Assert.True(OfficeReportRenderer.Docx(doc, false, false).Length > 5000);
        Assert.True(OfficeReportRenderer.Xlsx(doc).Length > 5000);
        var dir = Environment.GetEnvironmentVariable("AITO_REPORT_OUT");
        if (!string.IsNullOrEmpty(dir)) File.WriteAllBytes(Path.Combine(dir, "du-bao-lun.pdf"), PdfReportRenderer.Render(doc, false, false, true));
    }
}
