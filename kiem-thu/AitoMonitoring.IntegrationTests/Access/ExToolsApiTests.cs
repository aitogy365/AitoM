using System.Net.Http.Json;
using System.Text.Json;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AitoMonitoring.IntegrationTests.Access;

/// <summary>
/// Tools – nhóm "Hố đào – tầng hầm" (03/12/2026, tài liệu "tl1"): 6 thẻ chạy qua API công khai (không đăng nhập, không lưu), khuôn đầu ra chung
/// và báo cáo PDF. Số liệu lấy từ các ví dụ / thực nghiệm in trong luận án (đáp án đã kiểm ở UnitTests/Tools/ExcavationThesisTests).
/// </summary>
public sealed class ExToolsApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private HttpClient Client()
    {
        var c = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        c.DefaultRequestHeaders.Add("X-Aito-Csrf", "1");
        return c;
    }
    private static async Task<JsonElement> Ok(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }
    private static void Shape(JsonElement j)
    {
        foreach (var k in new[] { "tool", "title", "status", "statusLabel", "inputs", "kpis", "defs", "summary", "tables", "charts", "notes" }) Assert.True(j.TryGetProperty(k, out _), k);
        Assert.True(j.GetProperty("summary").GetArrayLength() >= 1);
    }
    private static readonly DateTimeOffset A = new(2012, 5, 1, 0, 0, 0, TimeSpan.FromHours(7)), B = new(2012, 5, 8, 0, 0, 0, TimeSpan.FromHours(7));

    [PostgresFact]
    public async Task Sau_the_ho_dao_va_bao_cao()
    {
        var c = Client();
        var design = new { name = "Hố đào (giả định)", wallDepth = 20.0, phi = 30.0, excDepth = 10.0, width = 30.0, sw1 = 0.5, predSettle = 6.0, predDisp = 15.0, eps = 3.0, k = 2.0, grade = 1, measTop = 35.0, measBody = 20.0, measGround = 10.0 };
        var jd = await Ok(await c.PostAsJsonAsync("/api/v1/tools/ex/design", design)); Shape(jd);
        Assert.Contains(jd.GetProperty("summary").EnumerateArray(), s => s.GetString()!.Contains("gấp đôi"));

        var mag = new
        {
            name = "Ống đĩa từ (luận án Bảng 2.1–2.5)", mode = "STABLE", h0 = 0.0, refCode = "REF",
            reads = new[] { new { t = A, point = "REF", dist = 20.126 }, new { t = B, point = "REF", dist = 20.126 }, new { t = A, point = "BAN-3", dist = 7.012 }, new { t = B, point = "BAN-3", dist = 7.042 } },
            top = new[] { new { t = A, h = 20.126 }, new { t = B, h = 20.123 } },
        };
        var jm = await Ok(await c.PostAsJsonAsync("/api/v1/tools/ex/magnet", mag)); Shape(jm);
        var row = jm.GetProperty("tables")[0].GetProperty("rows").EnumerateArray().Last();
        Assert.Equal(-32.0, row[6].GetDouble(), 1);

        var incl = new
        {
            name = "ICL5", input = "DISP", interval = 0.5, ic = 0.0, alpha = 90.0, bottomStable = true,
            reads = new[] { new { t = B, depth = 0.5, a = (double?)7.85, b = (double?)0.11 }, new { t = B, depth = 1.0, a = (double?)7.51, b = (double?)0.11 }, new { t = B, depth = 27.0, a = (double?)0.0, b = (double?)0.0 } },
            geo = new[] { new { t = B, qx = -4.6, qy = 14.2 } },
        };
        var ji = await Ok(await c.PostAsJsonAsync("/api/v1/tools/ex/incl", incl)); Shape(ji);
        Assert.Equal("VALID", ji.GetProperty("status").GetString());

        var wall = new
        {
            name = "Golden Palace (luận án Bảng 5.11)",
            points = new[] { ("QT1", 39.752, 51.483, -2.7, 2.4, 3.5, 1.6), ("QT2", 64.716, 7.950, -2.1, 2.1, 3.7, 1.9), ("QT6", 45.192, -51.068, 1.2, 2.0, 3.1, 0.8), ("QT8", -51.441, -50.956, -1.7, 1.4, -0.9, 0.9), ("QT13", -37.928, 59.749, 1.0, 2.6, 2.4, 1.5) }
                .Select(p => new { code = p.Item1, x = p.Item2, y = p.Item3, qx = p.Item4, qy = p.Item6, mqx = (double?)p.Item5, mqy = (double?)p.Item7, normal = (double?)90.0, inModel = true }),
            edge = new[] { new { code = "QT6", x = 46.205, q = 3.1, mq = (double?)0.8, inModel = true }, new { code = "QT7", x = 4.223, q = 1.7, mq = (double?)0.7, inModel = true }, new { code = "QT8", x = -50.428, q = -0.9, mq = (double?)0.9, inModel = true } },
            stations = new[] { new { point = "P", station = "A", xs = 0.0, ys = 0.0, x = 100.002, y = 0.0, ms = 1.0, mb = 1.0 }, new { point = "P", station = "B", xs = 100.0, ys = 100.0, x = 100.0, y = 0.003, ms = 1.0, mb = 1.0 } },
        };
        var jw = await Ok(await c.PostAsJsonAsync("/api/v1/tools/ex/wall", wall)); Shape(jw);
        Assert.Contains("q_X", jw.GetProperty("equation").GetString());

        var space = new { mode = "SPACE", kind = "LINE", points = new[] { new { code = "M1", x = -8.547, y = 0.0, s = -8.05, ms = (double?)0.46, inModel = true }, new { code = "M6", x = -1.762, y = 0.0, s = -8.02, ms = (double?)0.46, inModel = true }, new { code = "M11", x = 10.309, y = 0.0, s = -7.77, ms = (double?)0.44, inModel = true }, new { code = "M7", x = 5.452, y = 0.0, s = -7.96, ms = (double?)0.46, inModel = false } } };
        Shape(await Ok(await c.PostAsJsonAsync("/api/v1/tools/ex/model", space)));
        double[] t = [1.06, 2.06, 3.13, 4.16, 5.23, 6.23, 7.23], s = [-4.59, -9.00, -13.13, -16.40, -20.16, -23.41, -27.52], ms = [0.30, 0.26, 0.24, 0.25, 0.29, 0.28, 0.24];
        var time = new { mode = "TIME", timeUnit = "tháng", degree = (int?)2, forecast = new[] { 8.5, 9.43, 10.46, 11.5 }, series = t.Select((x, i) => new { t = (double?)x, s = s[i], ms = (double?)ms[i] }) };
        var jt = await Ok(await c.PostAsJsonAsync("/api/v1/tools/ex/model", time)); Shape(jt);
        var corr = new { mode = "CORR", xName = "H", yName = "S", pairs = Enumerable.Range(0, 20).Select(i => new { x = (double)i, y = 2.0 * i + Math.Sin(i) }) };
        Shape(await Ok(await c.PostAsJsonAsync("/api/v1/tools/ex/model", corr)));

        var dmg = new { name = "Nhà lân cận", spans = new[] { new { name = "1", l = 6.1, h = (double?)5.1, av = 38.77, bv = 16.54, al = (double?)8.92, bl = (double?)4.83, cl = (double?)30.90, dl = (double?)14.73, crack = (double?)2.0 } } };
        Shape(await Ok(await c.PostAsJsonAsync("/api/v1/tools/ex/damage", dmg)));

        foreach (var (tool, body) in new (string, object)[] { ("design", design), ("magnet", mag), ("incl", incl), ("wall", wall), ("model", time), ("damage", dmg) })
        {
            var rp = await c.PostAsJsonAsync($"/api/v1/tools/ex/{tool}/report?format=pdf", body);
            Assert.True(rp.IsSuccessStatusCode, $"{tool}: {(int)rp.StatusCode} {await rp.Content.ReadAsStringAsync()}");
            Assert.Equal("application/pdf", rp.Content.Headers.ContentType?.MediaType);
        }
    }
}
