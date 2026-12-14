using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AitoMonitoring.IntegrationTests.Access;

/// <summary>5 module phân tích – dự báo trong Tools (28/11/2026): không đăng nhập, không lưu; mô hình + kiểm định + kịch bản; không gian; trễ; gradient; báo cáo PDF.</summary>
public sealed class FcToolsApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private HttpClient Client()
    {
        var c = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        c.DefaultRequestHeaders.Add("X-Aito-Csrf", "1");
        return c;
    }
    private static readonly DateTimeOffset T0 = new(2023, 1, 1, 0, 0, 0, TimeSpan.FromHours(7));
    private static double H(int d) => 150 + 12 * Math.Sin(2 * Math.PI * (d - 60) / 365.0);

    private static object Dam(string algo, bool compare = false) => new
    {
        module = "DAM_DISPLACEMENT", algorithm = algo, target = "Y", compare, horizonDays = 60, validationHorizonDays = 30, damHeight = 60.0, baseElevation = 100.0, sensorHeight = 50.0,
        drivers = new Dictionary<string, string> { ["H"] = "H" },
        scenario = new Dictionary<string, object> { ["H"] = new { kind = "LINEAR", value = 155.0 } },
        series = new object[]
        {
            new { name = "Y", points = Enumerable.Range(0, 300).Select(i => new { t = T0.AddDays(3 * i), v = 2 + 0.0008 * Math.Pow(H(3 * i) - 135, 2.2) + 0.002 * 3 * i + 0.05 * Math.Sin(i * 1.7) }) },
            new { name = "H", points = Enumerable.Range(0, 900).Select(d => new { t = T0.AddDays(d), v = H(d) }) },
        },
    };

    [PostgresFact]
    public async Task DanhMuc_MoHinh_KiemDinh_KichBan_BaoCao()
    {
        var c = Client();
        var cat = await (await c.GetAsync("/api/v1/tools/fc/catalog")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(4, cat.GetArrayLength());                         // 04/12/2026: bỏ "Lún quanh hố đào" khỏi Tools
        Assert.DoesNotContain(cat.EnumerateArray(), m => m.GetProperty("code").GetString() == "SETTLEMENT_EXCAVATION");
        var dam = cat.EnumerateArray().Single(m => m.GetProperty("code").GetString() == "DAM_DISPLACEMENT");
        foreach (var code in new[] { "HST", "HTT", "ARX", "KALMAN", "GPR", "XGBOOST", "LSTM", "GRU", "TRANSFORMER", "PHYSICS_CANTILEVER", "HYBRID" })
            Assert.Contains(dam.GetProperty("algorithms").EnumerateArray(), a => a.GetProperty("code").GetString() == code);

        var r = await c.PostAsJsonAsync("/api/v1/tools/fc/model", Dam("HST", compare: true));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var j = await r.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("HST", j.GetProperty("algorithm").GetString());
        Assert.True(j.GetProperty("forecast").GetArrayLength() > 10);
        Assert.True(j.GetProperty("validation").GetProperty("samples").GetInt32() > 0);
        Assert.True(j.GetProperty("compare").GetArrayLength() >= 4);
        Assert.Contains(j.GetProperty("assumptions").EnumerateArray(), a => a.GetString()!.Contains("155"));
        // kết quả tường minh (30/11/2026): phương trình bằng số + câu kết luận (hiện tại, các mốc, độ tin cậy, thời hạn kiểm định)
        Assert.StartsWith("y = ", j.GetProperty("equation").GetString());
        Assert.Contains("z^1", j.GetProperty("equation").GetString());
        Assert.True(j.GetProperty("equationDefs").GetArrayLength() >= 1);
        var sm = j.GetProperty("summary").EnumerateArray().Select(x => x.GetString()!).ToList();
        Assert.True(sm.Count >= 4, string.Join(" | ", sm));
        Assert.StartsWith("Giá trị hiện tại", sm[0]);

        foreach (var algo in new[] { "GPR", "PHYSICS_CANTILEVER" })
        {
            var m = await c.PostAsJsonAsync("/api/v1/tools/fc/model", Dam(algo));
            Assert.True(m.StatusCode == HttpStatusCode.OK, algo + ": " + await m.Content.ReadAsStringAsync());
        }
        // thiếu chuỗi điều khiển bắt buộc → 422
        var bad = await c.PostAsJsonAsync("/api/v1/tools/fc/model", new { module = "DAM_DISPLACEMENT", algorithm = "HST", target = "Y", series = new[] { new { name = "Y", points = new[] { new { t = T0, v = 1.0 } } } } });
        Assert.Equal((HttpStatusCode)422, bad.StatusCode);

        var pdf = await c.PostAsJsonAsync("/api/v1/tools/fc/model/report?format=pdf", Dam("HST"));
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.True((await pdf.Content.ReadAsByteArrayAsync()).Length > 5_000);
        var docx = await c.PostAsJsonAsync("/api/v1/tools/fc/model/report?format=docx", Dam("HST"));
        Assert.Equal(HttpStatusCode.Forbidden, docx.StatusCode); // Word dành cho bậc có email
    }

    [PostgresFact]
    public async Task KhongGian_CongTrinh_Va_TreGradient()
    {
        var c = Client();
        // công trình: cao độ → lún, mặt phẳng nghiêng
        var st = await c.PostAsJsonAsync("/api/v1/tools/fc/spatial", new
        {
            kind = "ELEVATION",
            marks = new[] { new { code = "M1", x = 0.0, y = 0.0 }, new { code = "M2", x = 30.0, y = 0.0 }, new { code = "M3", x = 0.0, y = 20.0 }, new { code = "M4", x = 30.0, y = 20.0 } },
            readings = new[] { ("M1", 0.0), ("M2", 30.0), ("M3", 0.0), ("M4", 30.0) }.SelectMany(m => new[] { new { code = m.Item1, t = T0, v = 10.0 }, new { code = m.Item1, t = T0.AddDays(90), v = 10.0 - (0.010 + 0.0005 * m.Item2) } }),
        });
        Assert.Equal(HttpStatusCode.OK, st.StatusCode);
        var sj = await st.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(25, sj.GetProperty("summary").GetProperty("max").GetProperty("value").GetDouble(), 6);
        Assert.Equal(JsonValueKind.Object, sj.GetProperty("plane").ValueKind);
        Assert.False(sj.TryGetProperty("empirical", out _));            // 04/12/2026: đã bỏ đường lún kinh nghiệm hố đào

        var ys = Enumerable.Range(0, 200).Select(d => new { t = T0.AddDays(d), v = 0.5 * H(d - 5) });
        var lag = await c.PostAsJsonAsync("/api/v1/tools/fc/lag", new { y = new { name = "Y", points = ys }, x = new { name = "H", points = Enumerable.Range(0, 200).Select(d => new { t = T0.AddDays(d), v = H(d) }) }, maxLagDays = 15 });
        Assert.Equal(HttpStatusCode.OK, lag.StatusCode);
        Assert.Equal(5, (await lag.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("best").GetProperty("lagDays").GetInt32());

        var gr = await c.PostAsJsonAsync("/api/v1/tools/fc/gradient", new { a = new { name = "A", points = new[] { new { t = T0, v = 12.0 } } }, b = new { name = "B", points = new[] { new { t = T0, v = 10.0 } } }, l = 4.0 });
        Assert.Equal(HttpStatusCode.OK, gr.StatusCode);
        Assert.Equal(0.5, (await gr.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("series")[0].GetProperty("i").GetDouble(), 9);
    }
}
