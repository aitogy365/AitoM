using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoMonitoring.IntegrationTests.Access;

/// <summary>
/// Menu Tools công khai (chủ dự án 27/11/2026): không đăng nhập vẫn tính được; giới hạn bậc vãng lai; PDF cho mọi bậc, Word/Excel sau khi để lại email;
/// không lưu số liệu (chỉ đếm lượt + email tự nguyện); chống CSRF.
/// </summary>
public sealed class ToolsApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private HttpClient Client(string? key = null, bool csrf = true)
    {
        var c = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        if (csrf) c.DefaultRequestHeaders.Add("X-Aito-Csrf", "1");
        if (key is not null) c.DefaultRequestHeaders.Add("X-Tools-Key", key);
        return c;
    }

    private static object Settle(int n) => new
    {
        name = "Mốc lún ML-01", drainageM = 5.0,
        rows = Enumerable.Range(0, n).Select(i => new { date = new DateOnly(2025, 1, 1).AddDays(i * 10).ToString("yyyy-MM-dd"), s = 300 * (1 - Math.Exp(-i / 12.0)) }),
    };

    private static object Level() => new
    {
        name = "Lưới thử", sigmaKmMm = 2.0, @fixed = new[] { new { point = "A", height = 10.0 } },
        observations = new[] { new { from = "A", to = "B", dh = 0.502, lengthKm = 1.0 }, new { from = "B", to = "C", dh = 0.702, lengthKm = 1.0 }, new { from = "C", to = "A", dh = -1.198, lengthKm = 1.0 } },
    };

    [PostgresFact]
    public async Task KhongDangNhap_TinhDuoc_BaoCaoPdf_KhongCoWord_DeLaiEmail_MoKhoa()
    {
        var c = Client();
        var cat = await (await c.GetAsync("/api/v1/tools/catalog")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("VANG_LAI", cat.GetProperty("tier").GetProperty("tier").GetString());
        Assert.Equal(7, cat.GetProperty("tools").GetArrayLength());

        // song ngữ (28/11/2026): Accept-Language en → danh mục, lỗi, nhận xét tiếng Anh; số theo văn hóa en
        var en = new HttpRequestMessage(HttpMethod.Get, "/api/v1/tools/catalog");
        en.Headers.AcceptLanguage.ParseAdd("en");
        var catEn = await (await c.SendAsync(en)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(catEn.GetProperty("tools").EnumerateArray(), x => x.GetProperty("name").GetString() == "Horizontal network – dependent adjustment");
        var badEn = await c.PostAsJsonAsync("/api/v1/tools/leveling?lang=en", new { observations = new[] { new { from = "A", to = "A", dh = 1.0, lengthKm = 1.0 } } });
        Assert.Contains("start and end point are the same", await badEn.Content.ReadAsStringAsync());

        // lưới mặt bằng 2D: tam giác đo đủ hướng + cạnh, 2 điểm gốc, điểm P tự tính tọa độ gần đúng
        var hz = await c.PostAsJsonAsync("/api/v1/tools/horizontal", new
        {
            points = new object[] { new { name = "A", e = 0.0, n = 0.0, @fixed = true }, new { name = "B", e = 100.0, n = 0.0, @fixed = true }, new { name = "P", e = (double?)null, n = (double?)null } },
            observations = new object[]
            {
                new { kind = "DIR", at = "A", to = "B", value = 0.0 }, new { kind = "DIR", at = "A", to = "P", value = 315.0 + 1.0 / 3600 },
                new { kind = "DIR", at = "B", to = "P", value = 0.0 }, new { kind = "DIR", at = "B", to = "A", value = 270.0 },
                new { kind = "DIST", at = "A", to = "P", value = 141.4216 }, new { kind = "DIST", at = "B", to = "P", value = 100.0005 },
            },
            sigmaDirSec = 2.0, sigmaDistMm = 2.0, sigmaDistPpm = 0.0,
        });
        Assert.Equal(HttpStatusCode.OK, hz.StatusCode);
        var hr = await hz.Content.ReadFromJsonAsync<JsonElement>();
        var p = hr.GetProperty("points").EnumerateArray().Single(x => x.GetProperty("point").GetString() == "P");
        Assert.InRange(p.GetProperty("e").GetDouble(), 99.99, 100.01);
        Assert.InRange(p.GetProperty("n").GetDouble(), 99.99, 100.01);
        Assert.True(p.GetProperty("provisional").GetBoolean());

        // lưới mặt bằng kiểu HHMaps (28/11/2026): gốc A + phương vị A→B, tứ giác đo góc + cạnh → tọa độ, báo cáo PDF
        object Plan() => new
        {
            name = "Tứ giác thử",
            points = new[] { new { point = "A", x = 1000.0, y = 1000.0 } },
            angles = new[]
            {
                new { left = "B", mid = "A", right = "D", valueDeg = 90.0 }, new { left = "C", mid = "B", right = "A", valueDeg = 90.0 + 1.0 / 3600 },
                new { left = "D", mid = "C", right = "B", valueDeg = 90.0 }, new { left = "A", mid = "D", right = "C", valueDeg = 90.0 - 1.0 / 3600 },
            },
            distances = new[] { new { from = "A", to = "B", valueM = 100.0 }, new { from = "B", to = "C", valueM = 100.001 }, new { from = "C", to = "D", valueM = 100.0 }, new { from = "D", to = "A", valueM = 99.999 } },
            azimuths = new[] { new { from = "A", to = "B", valueDeg = 0.0 } },
            sigmaAngleSec = 2.0, distAMm = 2.0, distBPpm = 2.0, sigmaAzSec = 0.5,
        };
        var pn = await c.PostAsJsonAsync("/api/v1/tools/plan-fixed", Plan());
        Assert.Equal(HttpStatusCode.OK, pn.StatusCode);
        var pr = await pn.Content.ReadFromJsonAsync<JsonElement>();
        var pc = pr.GetProperty("points").EnumerateArray().Single(x => x.GetProperty("point").GetString() == "C");
        Assert.InRange(pc.GetProperty("x").GetDouble(), 1099.99, 1100.01);
        Assert.InRange(pc.GetProperty("y").GetDouble(), 1099.99, 1100.01);
        Assert.Equal(3, pr.GetProperty("dof").GetInt32()); // 4 góc + 4 cạnh + 1 phương vị − 2·3 tọa độ điểm mới
        Assert.True(pr.GetProperty("mo").GetDouble() > 0);
        var ppdf = await c.PostAsJsonAsync("/api/v1/tools/plan-fixed/report?format=pdf", Plan());
        Assert.Equal(HttpStatusCode.OK, ppdf.StatusCode);
        Assert.True((await ppdf.Content.ReadAsByteArrayAsync()).Length > 5_000);

        // cạnh nghiêng (28/11/2026): cùng tứ giác, cạnh đo nghiêng kèm Δh hoặc Z → kết quả như cạnh ngang; PDF có cột "Cải chính nghiêng"
        object PlanSlope() => new
        {
            name = "Tứ giác cạnh nghiêng",
            points = new[] { new { point = "A", x = 1000.0, y = 1000.0 } },
            angles = new[]
            {
                new { left = "B", mid = "A", right = "D", valueDeg = 90.0 }, new { left = "C", mid = "B", right = "A", valueDeg = 90.0 + 1.0 / 3600 },
                new { left = "D", mid = "C", right = "B", valueDeg = 90.0 }, new { left = "A", mid = "D", right = "C", valueDeg = 90.0 - 1.0 / 3600 },
            },
            distances = new object[]
            {
                new { from = "A", to = "B", valueM = Math.Sqrt(100.0 * 100.0 + 4.0 * 4.0), dhM = 4.0 }, new { from = "B", to = "C", valueM = 100.001, zenithDeg = 90.0 },
                new { from = "C", to = "D", valueM = Math.Sqrt(100.0 * 100.0 + 2.5 * 2.5), dhM = -2.5 }, new { from = "D", to = "A", valueM = 99.999, zenithDeg = 90.0 },
            },
            azimuths = new[] { new { from = "A", to = "B", valueDeg = 0.0 } },
            sigmaAngleSec = 2.0, distAMm = 2.0, distBPpm = 2.0, sigmaAzSec = 0.5, slope = true,
        };
        var ps = await c.PostAsJsonAsync("/api/v1/tools/plan-fixed", PlanSlope());
        Assert.Equal(HttpStatusCode.OK, ps.StatusCode);
        var psr = await ps.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(psr.GetProperty("slope").GetBoolean());
        var psc = psr.GetProperty("points").EnumerateArray().Single(x => x.GetProperty("point").GetString() == "C");
        Assert.Equal(pc.GetProperty("x").GetDouble(), psc.GetProperty("x").GetDouble(), 6);
        Assert.Equal(pc.GetProperty("y").GetDouble(), psc.GetProperty("y").GetDouble(), 6);
        Assert.InRange(psr.GetProperty("distRes")[0].GetProperty("corrSlope").GetDouble(), -0.0801, -0.0799);
        var pspdf = await c.PostAsJsonAsync("/api/v1/tools/plan-fixed/report?format=pdf", PlanSlope());
        Assert.Equal(HttpStatusCode.OK, pspdf.StatusCode);

        // API 653: lún thành (nghiêng phẳng thuần), lún mép, lún đáy, thẳng đứng/độ tròn; cao độ nhập mm
        object Tank() => new
        {
            name = "T-01", diameterM = 30.0, heightM = 12.0, elevUnit = "mm",
            points = Enumerable.Range(0, 20).Select(i => new { point = $"S{i + 1}", angleDeg = 18.0 * i, elevM = 1000 + 10 * Math.Cos(18.0 * i * Math.PI / 180), initialM = (double?)1000 }).ToArray(),
            edges = new[] { new { area = "E1", rm = 1.0, bMm = 30.0, parallelWeld = true, allowMm = (double?)60 } },
            bulges = new[] { new { area = "D1", rm = 1.0, bMm = 50.0 } },
            shape = Enumerable.Range(0, 30).SelectMany(i => new[] { 0.3, 11.5 }.Select(h => new { station = $"T{i + 1}", angleDeg = 12.0 * i, levelM = h, distMm = h < 1 ? 500.0 : 520.0 })).ToArray(),
        };   // 20 + 1 + 1 + 60 = 82 dòng > 80 trị đo cũ: khách vãng lai vẫn tính được (giới hạn theo DÒNG, 500)
        var tk = await c.PostAsJsonAsync("/api/v1/tools/tank-653", Tank());
        Assert.Equal(HttpStatusCode.OK, tk.StatusCode);
        var tkr = await tk.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("FAIL", tkr.GetProperty("verdict").GetString());   // D1: 50 mm > 0,37·R
        Assert.True(tkr.GetProperty("cosine").GetProperty("r2").GetDouble() > 0.999);
        Assert.Equal(20.0, tkr.GetProperty("shape").GetProperty("maxPlumbMm").GetDouble(), 6);
        Assert.Equal(12, tkr.GetProperty("shape").GetProperty("minStations").GetInt32());
        var tkpdf = await c.PostAsJsonAsync("/api/v1/tools/tank-653/report?format=pdf", Tank());
        Assert.Equal(HttpStatusCode.OK, tkpdf.StatusCode);
        Assert.True((await tkpdf.Content.ReadAsByteArrayAsync()).Length > 10_000);

        var lv = await c.PostAsJsonAsync("/api/v1/tools/leveling", Level());
        Assert.Equal(HttpStatusCode.OK, lv.StatusCode);
        var lr = await lv.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(-2, lr.GetProperty("residuals")[0].GetProperty("vMm").GetDouble(), 6);

        var st = await c.PostAsJsonAsync("/api/v1/tools/settlement", Settle(40));
        Assert.Equal(HttpStatusCode.OK, st.StatusCode);
        var sr = await st.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(sr.GetProperty("methods").EnumerateArray().First(m => m.GetProperty("method").GetString() == "Asaoka").GetProperty("curve").GetArrayLength() > 10);

        // số liệu sai → 422 tiếng Việt
        var bad = await c.PostAsJsonAsync("/api/v1/tools/leveling", new { observations = new[] { new { from = "A", to = "A", dh = 1.0, lengthKm = 1.0 } } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        Assert.Contains("trùng nhau", await bad.Content.ReadAsStringAsync());

        // vượt cỡ bậc vãng lai → 403 + gợi ý để lại email
        var big = await c.PostAsJsonAsync("/api/v1/tools/settlement", Settle(301));
        Assert.Equal(HttpStatusCode.Forbidden, big.StatusCode);
        Assert.Contains("Để lại email", await big.Content.ReadAsStringAsync());

        var pdf = await c.PostAsJsonAsync("/api/v1/tools/leveling/report?format=pdf", Level());
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        var docxGuest = await c.PostAsJsonAsync("/api/v1/tools/leveling/report?format=docx", Level());
        Assert.Equal(HttpStatusCode.Forbidden, docxGuest.StatusCode);

        // để lại email → mã → Word/Excel + cỡ lớn hơn
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await c.PostAsJsonAsync("/api/v1/tools/register", new { email = "khach@thu.vn", consent = false })).StatusCode);
        var reg = await (await c.PostAsJsonAsync("/api/v1/tools/register", new { email = "Khach@Thu.vn", name = "Khách thử", organization = "Cty thử", consent = true, tool = "leveling" }))
            .Content.ReadFromJsonAsync<JsonElement>();
        var key = reg.GetProperty("key").GetString()!;
        var k = Client(key);
        Assert.Equal("EMAIL", (await (await k.GetAsync("/api/v1/tools/catalog")).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("tier").GetProperty("tier").GetString());
        var docx = await k.PostAsJsonAsync("/api/v1/tools/settlement/report?format=docx", Settle(301));
        Assert.Equal(HttpStatusCode.OK, docx.StatusCode);
        Assert.True((await docx.Content.ReadAsByteArrayAsync()).Length > 10_000);
        Assert.Equal(HttpStatusCode.OK, (await k.PostAsJsonAsync("/api/v1/tools/leveling/report?format=xlsx", Level())).StatusCode);

        using var scope = fx.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var lead = await db.ToolLeads.SingleAsync(x => x.Email == "khach@thu.vn");
        Assert.NotEqual(key, lead.KeyHash); // chỉ lưu băm
        Assert.True(lead.Uses >= 2);
        Assert.True(await db.ToolUsage.Where(u => u.Tool == "leveling" && u.Tier == "VANG_LAI").SumAsync(u => u.Count) >= 1);
    }

    [PostgresFact]
    public async Task ThieuHeaderCsrf_BiChan()
    {
        var r = await Client(csrf: false).PostAsJsonAsync("/api/v1/tools/leveling", Level());
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }
}
