using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Api.DuBao;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.IntegrationTests.Forecast;

/// <summary>F3 nhập định kỳ + F4 kỳ đo (G1-DOT1/02 F3-1…F3-6, F4-1). Dữ liệu HƯ CẤU.</summary>
public sealed class ManualEntryApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private async Task<HttpClient> User(Account a)
    {
        var c = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(a.Email, SeedData.Password)))).StatusCode);
        return c;
    }
    private static HttpRequestMessage W(HttpMethod m, string url, object? body = null)
    {
        var r = new HttpRequestMessage(m, url) { Content = body is null ? null : JsonContent.Create(body) };
        r.Headers.Add(UserAuth.CsrfHeader, "1");
        return r;
    }
    private static async Task<JsonElement> Ok(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }
    private static string U() => Guid.NewGuid().ToString("N")[..5];

    [PostgresFact]
    public async Task NhapExcelMau_XemTruoc_Ghi_Idempotent_Sua()
    {
        var a = await User(fx.Seed.Admin); var v = await User(fx.Seed.Viewer);
        var p = fx.Seed.Project;
        var code = "BL-" + U();
        var pt = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/manual-points",
            new ManualPointRequest(code, "Bàn đo lún", "SETTLEMENT_PLATE", [new("MARK_ELEVATION"), new("SETTLEMENT"), new("EMBANKMENT_HEIGHT")], "Km12"))));
        Assert.Equal(3, pt.GetProperty("measurements").GetArrayLength());
        Assert.Equal(HttpStatusCode.Conflict, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/manual-points", new ManualPointRequest(code, null, "SETTLEMENT_PLATE", [new("SETTLEMENT")])))).StatusCode);

        var rows = new List<ManualRowIn>
        {
            new(code, "01/03/2026", "12,5000", "0", "1,0", "Đắp", null),
            new(code, "11/03/2026", "12,4880", "12", "2,5", "Đắp", null),
            new(code, "21/03/2026 08:00", "12,4810", "19", "2,5", "Giữ tải", null),
        };
        // F3-2: số mơ hồ khi khai báo dấu phẩy
        var bad = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/manual-entry/preview",
            new ManualEntryRequest("DMY", ",", [.. rows, new(code, "31/03/2026", "12.475", null, null, null, null), new("KHONG-CO", "01/04/2026", null, "5", null, null, null)]))));
        var errs = bad.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("message").GetString()!).ToList();
        Assert.Contains(errs, e => e.Contains("mơ hồ"));
        Assert.Contains(errs, e => e.Contains("KHONG-CO"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/manual-entry/commit",
            new ManualEntryRequest("DMY", ",", [.. rows, new(code, "31/03/2026", "12.475", null, null, null, null)])))).StatusCode);

        var pv = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/manual-entry/preview", new ManualEntryRequest("DMY", ",", rows))));
        Assert.Equal(0, pv.GetProperty("errors").GetArrayLength());
        Assert.Equal(9, pv.GetProperty("readings").GetArrayLength());
        Assert.Equal(new[] { "Đắp", "Giữ tải" }, pv.GetProperty("stages").EnumerateArray().Select(x => x.GetString()!).ToArray());
        // F3-6: viewer không nhập được
        Assert.Equal(HttpStatusCode.Forbidden, (await v.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/manual-entry/commit", new ManualEntryRequest("DMY", ",", rows)))).StatusCode);

        var c1 = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/manual-entry/commit", new ManualEntryRequest("DMY", ",", rows, "so-do-lun.xlsx", "abc"))));
        Assert.Equal(9, c1.GetProperty("accepted").GetInt32());
        // F3-4: nhập lại cùng tệp → cùng lô, không nhân đôi
        var c2 = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/manual-entry/commit", new ManualEntryRequest("DMY", ",", rows, "so-do-lun.xlsx", "abc"))));
        Assert.Equal(c1.GetProperty("batchId").GetGuid(), c2.GetProperty("batchId").GetGuid());
        Assert.Equal("AlreadyAccepted", c2.GetProperty("kind").GetString());
        var pv2 = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/manual-entry/preview", new ManualEntryRequest("DMY", ",", rows))));
        Assert.Equal(9, pv2.GetProperty("existing").GetInt32());

        await using var db = fx.CreateDb();
        var elev = pv.GetProperty("readings").EnumerateArray().First(r => r.GetProperty("role").GetString() == "MARK_ELEVATION");
        var mid = elev.GetProperty("measurementId").GetGuid();
        Assert.Equal(3, await db.IngestSamples.CountAsync(s => s.MeasurementId == mid && s.Status == "ACCEPTED"));
        Assert.All(await db.IngestSamples.Where(s => s.MeasurementId == mid).Select(s => s.SourceSampleId).ToListAsync(), id => Assert.StartsWith("M|", id));

        // F3-5: sửa có lý do → mẫu #rev2 + bản ghi sửa; không lý do → 422
        var t = elev.GetProperty("measuredAt").GetDateTimeOffset();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/manual-entry/correct", new ManualCorrectRequest(mid, t, 12.5010, "m", " ")))).StatusCode);
        var cor = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/manual-entry/correct", new ManualCorrectRequest(mid, t, 1250.10, "cm", "Đọc sai mia"))));
        Assert.Equal(1, cor.GetProperty("accepted").GetInt32());
        var fix = await db.ManualCorrections.SingleAsync(x => x.MeasurementId == mid);
        Assert.EndsWith("#rev2", fix.NewSourceSampleId);
        Assert.Equal("Đọc sai mia", fix.Reason);
        Assert.Equal(4, await db.IngestSamples.CountAsync(s => s.MeasurementId == mid && s.Status == "ACCEPTED")); // giá trị cũ vẫn còn
        // sửa thời điểm chưa có → từ chối
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/manual-entry/correct", new ManualCorrectRequest(mid, t.AddDays(100), 1, "m", "x")))).StatusCode);
        // đơn vị khác thứ nguyên → từ chối
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/manual-entry/correct", new ManualCorrectRequest(mid, t, 1, "kPa", "x")))).StatusCode);
    }

    [PostgresFact]
    public async Task KyDoTracDia_GhiCaoDo_LuuSiGma()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var c1 = "ML-" + U(); var c2 = "ML-" + U();
        foreach (var c in new[] { c1, c2 })
            await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/manual-points", new ManualPointRequest(c, null, "SURVEY_MARK", [new("MARK_ELEVATION")]))));
        var at = new DateTimeOffset(2026, 5, 10, 1, 0, 0, TimeSpan.Zero);
        var ep = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/survey-epochs", new SurveyEpochRequest(at, "LEVELING", "EXTERNAL", "HHMaps 2019", null,
            JsonDocument.Parse("""{"mo":0.42,"dof":7}""").RootElement, [new(c1, 10.1234, 0.6, null, null, null, true), new(c2, 9.8765, 0.7, null, null, null, true)], "Kỳ 1"))));
        Assert.Equal(2, ep.GetProperty("values").GetInt32());
        Assert.NotEqual(JsonValueKind.Null, ep.GetProperty("batchId").ValueKind);
        var list = await Ok(await a.GetAsync($"/api/v1/projects/{p}/survey-epochs"));
        var e = list.EnumerateArray().Single(x => x.GetProperty("epochId").GetGuid() == ep.GetProperty("epochId").GetGuid());
        Assert.Equal(0.42, e.GetProperty("stats").GetProperty("mo").GetDouble());
        Assert.Equal(0.6, e.GetProperty("points")[0].GetProperty("sigmaHMm").GetDouble());
        // điểm chưa có phép đo cao độ → 422, không ghi gì
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/survey-epochs",
            new SurveyEpochRequest(at, "LEVELING", "EXTERNAL", null, null, null, [new("KHONG-CO", 1, null, null, null, null, null)], null)))).StatusCode);
    }
}
