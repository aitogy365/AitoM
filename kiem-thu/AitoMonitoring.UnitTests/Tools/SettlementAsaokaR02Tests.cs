using AitoMonitoring.Domain.Forecast;
using AitoMonitoring.Domain.Tools;

namespace AitoMonitoring.UnitTests.Tools;

/// <summary>Tools "Dự báo lún cố kết" dùng chung lõi Asaoka R02 (QĐ Q-04, 28/11/2026) – TC04-e trong G1-DOT1/02.</summary>
public sealed class SettlementAsaokaR02Tests
{
    private static readonly DateOnly D0 = new(2026, 1, 1);
    private static List<SettleRow> Tc01(int n = 30) => [.. Enumerable.Range(0, n + 1).Select(i => new SettleRow(D0.AddDays(10 * i), 240 - 120 * Math.Pow(0.8, i)))];

    [Fact]
    public void TC04e_Tools_TrungKetQua_LoiChung()
    {
        var r = SettlementForecast.Forecast(Tc01(), new SettleOptions(AsaokaStepDays: 10, AsaokaFrom: D0));
        var a = r.Methods.Single(m => m.Code == "ASAOKA");
        Assert.True(a.Ok, a.Detail);
        Assert.Equal(240, a.Ultimate!.Value, 1e-9);
        Assert.Equal(48, r.AsaokaB0!.Value, 1e-9);
        Assert.Equal(0.8, r.AsaokaB1!.Value, 1e-12);
        Assert.Equal(30, r.AsaokaPairs.Count);
        Assert.Equal(0, r.AsaokaResampled);
        // tỷ lệ theo mô hình = S_n/S∞ (không phải (S−S0)/(S∞−S0))
        Assert.Equal((240 - 120 * Math.Pow(0.8, 30)) / 240, a.DegreeNow!.Value, 1e-12);
        // dự báo neo tại lần đo cuối: điểm đầu đường cong = S_n
        Assert.Equal(240 - 120 * Math.Pow(0.8, 30), a.Curve[0].S, 1e-9);
        Assert.Equal(D0.AddDays(300), a.Curve[0].Date);
        Assert.Contains("tham khảo", a.Detail + " "); // Cv tham khảo (QĐ-G1-05) – chưa nhập H nên chỉ nhắc
    }

    [Fact]
    public void ThieuKy_KhongNoiSuyAmTham()
    {
        var rows = Tc01().Where((_, i) => i % 3 != 1).ToList();
        var r = SettlementForecast.Forecast(rows, new SettleOptions(AsaokaStepDays: 10, AsaokaFrom: D0));
        Assert.Equal(0, r.AsaokaResampled);
        Assert.Equal(10, r.AsaokaPairs.Count);
        Assert.Contains("IRREGULAR_INTERVAL", r.AsaokaCodes);
        var rs = SettlementForecast.Forecast(rows, new SettleOptions(AsaokaStepDays: 10, AsaokaFrom: D0, AsaokaResample: true));
        Assert.Equal(10, rs.AsaokaResampled);
        Assert.Contains("NỘI SUY", rs.Methods.Single(m => m.Code == "ASAOKA").Detail);
    }

    [Fact]
    public void CuaSo_MacDinh_GiuaChuoi_VaGhiRo()
    {
        var r = SettlementForecast.Forecast(Tc01(), new SettleOptions());
        Assert.Equal(D0.AddDays(150), r.AsaokaFrom);
        Assert.Equal(10, r.AsaokaStep); // gợi ý Δt theo số cặp đo thật nhiều nhất
        Assert.Contains("cửa sổ từ 31/05/2026", r.Methods.Single(m => m.Code == "ASAOKA").Detail);
    }

    [Fact]
    public void Beta1BangMot_KhongApDung()
    {
        var rows = Enumerable.Range(0, 31).Select(i => new SettleRow(D0.AddDays(10 * i), 5.0 * i + 1)).ToList();
        var a = SettlementForecast.Forecast(rows, new SettleOptions(AsaokaStepDays: 10)).Methods.Single(m => m.Code == "ASAOKA");
        Assert.False(a.Ok);
        Assert.Contains("β1", a.Detail);
    }
}
