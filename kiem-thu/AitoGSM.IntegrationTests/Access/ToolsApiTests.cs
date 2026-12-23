using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.Access;

/// <summary>
/// Menu Tools công khai (chủ dự án 27/11/2026): không đăng nhập vẫn tính được; TR-02 (23/12/2026): không trần số liệu, PDF / Word / Excel cho mọi bậc, chỉ giới hạn lượt/giờ;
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
        name = "Lưới thử", byStation = false, benchmarks = new[] { new { point = "A", h = 10.0 } },
        observations = new[] { new { from = "A", to = "B", dh = 0.502, weight = 1.0 }, new { from = "B", to = "C", dh = 0.702, weight = 1.0 }, new { from = "C", to = "A", dh = -1.198, weight = 1.0 } },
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
        var badEn = await c.PostAsJsonAsync("/api/v1/tools/level-fixed?lang=en", new { observations = new[] { new { from = "A", to = "A", dh = 1.0, weight = 1.0 } } });
        Assert.Contains("from and", await badEn.Content.ReadAsStringAsync());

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

        // API 653 (2 thẻ, 04/12/2026): lún quanh bồn (nghiêng phẳng thuần, cao độ mm) + tọa độ 6 vòng × 12 điểm (nghiêng 1/400 về 120°)
        object Tank() => new
        {
            name = "T-01", diameterM = 30.0, heightM = 12.0, elevUnit = "mm",
            points = Enumerable.Range(0, 20).Select(i => new { point = $"S{i + 1}", angleDeg = 18.0 * i, elevM = 1000 + 10 * Math.Cos(18.0 * i * Math.PI / 180), initialM = (double?)1000 }).ToArray(),
            coords = Enumerable.Range(0, 6).SelectMany(j => Enumerable.Range(0, 12).Select(i =>
            {
                double h = 0.5 + 2 * j, e = h / 400, a = 30.0 * i * Math.PI / 180, cx = 2_345_678 + e * Math.Cos(120 * Math.PI / 180), cy = 567_890 + e * Math.Sin(120 * Math.PI / 180);
                return new { ring = $"V{j + 1}", point = $"P{i + 1}", x = cx + 15 * Math.Cos(a), y = cy + 15 * Math.Sin(a), z = 10 + h };
            })).ToArray(),
        };   // 20 + 72 = 92 dòng > 80 trị đo cũ: khách vãng lai vẫn tính được (giới hạn theo DÒNG, 500)
        var tk = await c.PostAsJsonAsync("/api/v1/tools/tank-653", Tank());
        Assert.Equal(HttpStatusCode.OK, tk.StatusCode);
        var tkr = await tk.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PASS", tkr.GetProperty("settle").GetProperty("verdict").GetString());
        Assert.True(tkr.GetProperty("settle").GetProperty("cosine").GetProperty("r2").GetDouble() > 0.999);
        var tl = tkr.GetProperty("tilt");
        Assert.Equal(6, tl.GetProperty("rings").GetArrayLength());
        Assert.Equal(12.0 / 400 * 1000, tl.GetProperty("axis").GetProperty("topOffsetMm").GetDouble(), 3);
        Assert.Equal(120, tl.GetProperty("axis").GetProperty("dirDeg").GetDouble(), 3);
        var tkpdf = await c.PostAsJsonAsync("/api/v1/tools/tank-653/report?format=pdf", Tank());
        Assert.Equal(HttpStatusCode.OK, tkpdf.StatusCode);
        Assert.True((await tkpdf.Content.ReadAsByteArrayAsync()).Length > 10_000);

        var lv = await c.PostAsJsonAsync("/api/v1/tools/level-fixed", Level());
        Assert.Equal(HttpStatusCode.OK, lv.StatusCode);

        var st = await c.PostAsJsonAsync("/api/v1/tools/settlement", Settle(40));
        Assert.Equal(HttpStatusCode.OK, st.StatusCode);
        var sr = await st.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(sr.GetProperty("methods").EnumerateArray().First(m => m.GetProperty("method").GetString() == "Asaoka").GetProperty("curve").GetArrayLength() > 10);
        // TL-23: giá trị tổng hợp có trọng số trả kèm σ, khoảng 95 %, trọng số từng phương pháp (tổng = 1) và kết quả kiểm định
        var cb = sr.GetProperty("combined");
        Assert.Equal(sr.GetProperty("ultimateMean").GetDouble(), cb.GetProperty("ultimate").GetDouble(), 6);
        Assert.True(cb.GetProperty("sigma").GetDouble() > 0);
        Assert.True(cb.GetProperty("lo").GetDouble() < cb.GetProperty("ultimate").GetDouble() && cb.GetProperty("ultimate").GetDouble() < cb.GetProperty("hi").GetDouble());
        Assert.Equal(1, cb.GetProperty("methods").EnumerateArray().Sum(m => m.GetProperty("weight").GetDouble()), 6);
        Assert.True(cb.TryGetProperty("consistent", out _));

        // số liệu sai → 422 tiếng Việt
        var bad = await c.PostAsJsonAsync("/api/v1/tools/level-fixed", new { observations = new[] { new { from = "A", to = "A", dh = 1.0, weight = 1.0 } } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        Assert.Contains("trùng nhau", await bad.Content.ReadAsStringAsync());

        // TR-02 (23/12/2026): bỏ trần số liệu theo bậc – khách vãng lai tính được chuỗi dài hơn trần cũ của bậc vãng lai (300) và bậc email (3 000)
        var big = await c.PostAsJsonAsync("/api/v1/tools/settlement", Settle(301));
        Assert.Equal(HttpStatusCode.OK, big.StatusCode);
        var huge = await c.PostAsJsonAsync("/api/v1/tools/settlement", Settle(3_001));
        Assert.Equal(HttpStatusCode.OK, huge.StatusCode);
        Assert.DoesNotContain("TOOL_LIMIT", await huge.Content.ReadAsStringAsync());

        var pdf = await c.PostAsJsonAsync("/api/v1/tools/level-fixed/report?format=pdf", Level());
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        // TR-02: Word / Excel mở cho mọi bậc (không còn khóa sau email)
        var docxGuest = await c.PostAsJsonAsync("/api/v1/tools/level-fixed/report?format=docx", Level());
        Assert.Equal(HttpStatusCode.OK, docxGuest.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/v1/tools/settlement/report?format=xlsx", Settle(301))).StatusCode);
        var catGuest = (await (await c.GetAsync("/api/v1/tools/catalog")).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("tier");
        Assert.True(catGuest.GetProperty("office").GetBoolean());
        Assert.Equal(0, catGuest.GetProperty("hstRows").GetInt32());   // 0 = không giới hạn
        Assert.Equal(0, catGuest.GetProperty("levelObs").GetInt32());
        Assert.Equal(120, catGuest.GetProperty("maxSeconds").GetInt32());   // TR-07: khách chưa đăng nhập tối đa 2 phút mỗi lần tính

        // để lại email → mã → Word/Excel + cỡ lớn hơn
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await c.PostAsJsonAsync("/api/v1/tools/register", new { email = "khach@thu.vn", consent = false })).StatusCode);
        var reg = await (await c.PostAsJsonAsync("/api/v1/tools/register", new { email = "Khach@Thu.vn", name = "Khách thử", organization = "Cty thử", consent = true, tool = "level-fixed" }))
            .Content.ReadFromJsonAsync<JsonElement>();
        var key = reg.GetProperty("key").GetString()!;
        var k = Client(key);
        Assert.Equal("EMAIL", (await (await k.GetAsync("/api/v1/tools/catalog")).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("tier").GetProperty("tier").GetString());
        var docx = await k.PostAsJsonAsync("/api/v1/tools/settlement/report?format=docx", Settle(301));
        Assert.Equal(HttpStatusCode.OK, docx.StatusCode);
        Assert.True((await docx.Content.ReadAsByteArrayAsync()).Length > 10_000);
        Assert.Equal(HttpStatusCode.OK, (await k.PostAsJsonAsync("/api/v1/tools/level-fixed/report?format=xlsx", Level())).StatusCode);

        using var scope = fx.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var lead = await db.ToolLeads.SingleAsync(x => x.Email == "khach@thu.vn");
        Assert.NotEqual(key, lead.KeyHash); // chỉ lưu băm
        Assert.True(lead.Uses >= 2);
        Assert.True(await db.ToolUsage.Where(u => u.Tool == "level-fixed" && u.Tier == "VANG_LAI").SumAsync(u => u.Count) >= 1);
    }

    [PostgresFact]
    public async Task ThieuHeaderCsrf_BiChan()
    {
        var r = await Client(csrf: false).PostAsJsonAsync("/api/v1/tools/level-fixed", Level());
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }
}
