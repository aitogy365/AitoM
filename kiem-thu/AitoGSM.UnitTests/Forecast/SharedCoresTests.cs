using AitoGSM.Domain.Forecast;
using AitoGSM.Domain.Tools;

namespace AitoGSM.UnitTests.Forecast;

/// <summary>Hợp nhất mã trùng (28/11/2026): Tools và mô hình dự báo dùng CÙNG lõi → cùng số liệu cho cùng hệ số.</summary>
public sealed class SharedCoresTests
{
    private static readonly DateOnly D0 = new(2023, 1, 1);
    private static DateTimeOffset U(DateOnly d) => new(d.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    [Fact]
    public void Hst_Tools_Va_DuBao_CungHeSo()
    {
        var r = new Random(3);
        var rows = Enumerable.Range(0, 200).Select(i =>
        {
            var d = D0.AddDays(4 * i); var h = 150 + 12 * Math.Sin(i / 15.0);
            return new HstRow(d, h, 5 + 0.3 * (160 - h) + 1.2 * Math.Sin(2 * Math.PI * d.DayOfYear / 365.25) + 0.01 * i + 0.05 * (r.NextDouble() - 0.5));
        }).ToList();
        var tools = HstModel.Fit(rows, new HstOptions(HDegree: 2, Harmonics: 1, TimeLinear: true, TimeLog: true));
        var data = new SeriesSet([.. rows.Select(x => new ObsPoint(U(x.Date), x.Y))], new Dictionary<string, IReadOnlyList<ObsPoint>> { [Hydrostatic.H] = [.. rows.Select(x => new ObsPoint(U(x.Date), x.H))] });
        var fc = Hydrostatic.Fit(Hydrostatic.Hst, data, U(D0.AddYears(10)), new Hydrostatic.Options(2, 1, true, true));
        Assert.Equal(tools.Terms.Count, fc.Coefficients.Count - 2); // + Hmin, Hmax
        foreach (var t in tools.Terms) Assert.Equal(t.Value, fc.Coefficients.Single(c => c.Name == t.Name).Value, 9);
        Assert.Equal(tools.Sigma, fc.Sigma, 9);
        Assert.Equal(tools.R2, fc.R2!.Value, 9);
    }

    [Fact]
    public void Hyperbol_Tools_Va_DuBao_CungTiemCan()
    {
        var rows = Enumerable.Range(0, 30).Select(i => new SettleRow(D0.AddDays(10 * i), 20 + 10.0 * i / (2 + 0.01 * 10 * i))).ToList();
        // TL-07: Tools dùng cùng lõi HyperbolicCurve trên ĐOẠN THẲNG (ở đây chọn tay cả chuỗi) rồi hiệu chỉnh ΔS∞ = 0,82/β (Tan & Chew 1996);
        // mô hình dự báo HYPERBOLIC vẫn là đường cong tổng quát không hiệu chỉnh.
        var r = SettlementForecast.Forecast(rows, new SettleOptions(HyperFrom: D0, HyperTo: D0.AddDays(290)));
        var tools = r.Methods.Single(m => m.Code == "HYPERBOLIC");
        var fc = Asymptotic.Fit(Asymptotic.Hyperbolic, new SeriesSet([.. rows.Select(x => new ObsPoint(U(x.Date), x.S))], new Dictionary<string, IReadOnlyList<ObsPoint>>()), U(D0.AddYears(5)));
        Assert.Equal(r.HyperRawUltimate!.Value, fc.Coefficients.Single(c => c.Name == "y∞").Value, 9);
        Assert.Equal(120, r.HyperRawUltimate!.Value, 6);
        Assert.Equal(20 + 0.82 * 100, tools.Ultimate!.Value, 6);
    }
}
