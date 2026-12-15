using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Api.DuBao;
using AitoGSM.Domain.Access;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using AitoGSM.IntegrationTests.Infrastructure;
using AitoGSM.IntegrationTests.TimeSeries;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.IntegrationTests.Ingestion;

/// <summary>Nhập tay đợt đo (15/12/2026): tạo điểm đo tay → bảng → kiểm tra (dryRun) → lưu → lưu lại không trùng; sửa số cũ bắt buộc lý do; phân quyền. Dữ liệu HƯ CẤU.</summary>
public sealed class ManualSheetApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private ClickHouseOptions? _opts;
    private AitoApiFactory? _api;

    public async Task InitializeAsync()
    {
        var url = Environment.GetEnvironmentVariable("AITO_TEST_CH");
        if (string.IsNullOrWhiteSpace(url)) return;
        _opts = new ClickHouseOptions { Url = url, Database = $"aito_it_{Guid.NewGuid():N}"[..24], User = Environment.GetEnvironmentVariable("AITO_TEST_CH_USER") ?? "default", Password = Environment.GetEnvironmentVariable("AITO_TEST_CH_PASSWORD") };
        await new ClickHouseSchema(new ClickHouseClient(new HttpClient(), _opts)).EnsureAsync(CancellationToken.None);
        _api = new AitoApiFactory(fx.ConnectionString, new Dictionary<string, string>
        {
            ["ClickHouse:Url"] = _opts.Url!, ["ClickHouse:Database"] = _opts.Database, ["ClickHouse:User"] = _opts.User, ["ClickHouse:Password"] = _opts.Password ?? "",
            ["Engineering:WorkerEnabled"] = "false", ["Alarms:WorkerEnabled"] = "false",
        });
    }

    public async Task DisposeAsync()
    {
        if (_api is not null) await _api.DisposeAsync();
        if (_opts is not null) await new ClickHouseClient(new HttpClient(), _opts).ExecuteServerAsync($"DROP DATABASE IF EXISTS {_opts.Database}", CancellationToken.None);
    }

    private async Task<HttpClient> LoginAs(WebApplicationFactory<Program> f, Account a)
    {
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true, AllowAutoRedirect = false });
        c.DefaultRequestHeaders.Add(UserAuth.CsrfHeader, "1");
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(a.Email, SeedData.Password))).StatusCode);
        return c;
    }
    private static async Task<JsonElement> Ok(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task<Guid> Point(HttpClient c, string code) =>
        (await Ok(await c.PostAsJsonAsync($"/api/v1/projects/{fx.Seed.Project}/manual-points", new ManualPointRequest(code, null, "SURVEY_MARK", [new ManualPointRole("MARK_ELEVATION")]))))
        .GetProperty("measurements")[0].GetProperty("measurementId").GetGuid();

    [PostgresFact]
    public async Task Bang_KiemTra_Luu_LuuLaiKhongTrung_PhanQuyen()
    {
        var c = await LoginAs(fx.Factory, fx.Seed.Admin);
        var code = $"MS{Guid.NewGuid():N}"[..10];
        var m = await Point(c, code);
        var sheet = await Ok(await c.GetAsync($"/api/v1/projects/{fx.Seed.Project}/manual-sheet"));
        var item = sheet.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("measurementId").GetGuid() == m);
        Assert.Equal("MARK_ELEVATION", item.GetProperty("role").GetString());
        Assert.Equal("m", item.GetProperty("unit").GetString());

        var body = new { local = "2026-12-01T08:00", values = new[] { new { measurementId = m, value = 12.3456 } } };
        var dry = await Ok(await c.PostAsJsonAsync($"/api/v1/projects/{fx.Seed.Project}/manual-sheet", new { body.local, body.values, dryRun = true }));
        Assert.Equal(1, dry.GetProperty("added").GetInt32());
        Assert.Equal("NEW", dry.GetProperty("rows")[0].GetProperty("status").GetString());

        var saved = await Ok(await c.PostAsJsonAsync($"/api/v1/projects/{fx.Seed.Project}/manual-sheet", body));
        Assert.Equal(1, saved.GetProperty("added").GetInt32());
        long Count() { using var db = fx.CreateDb(); return db.IngestSamples.AsNoTracking().LongCount(s => s.MeasurementId == m && s.SourceSampleId.StartsWith("M|")); }
        Assert.Equal(1, Count());
        var again = await Ok(await c.PostAsJsonAsync($"/api/v1/projects/{fx.Seed.Project}/manual-sheet", new { body.local, body.values, dryRun = true }));
        Assert.Equal(0, again.GetProperty("added").GetInt32()); // đợt đã có: không còn là giá trị mới
        await Ok(await c.PostAsJsonAsync($"/api/v1/projects/{fx.Seed.Project}/manual-sheet", body));
        Assert.Equal(1, Count()); // lưu lại cùng số: không nhân đôi

        // tương lai, không thuộc điểm đo tay → 422
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await c.PostAsJsonAsync($"/api/v1/projects/{fx.Seed.Project}/manual-sheet",
            new { local = DateTime.UtcNow.AddDays(3).ToString("yyyy-MM-dd'T'HH:mm"), body.values })).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await c.PostAsJsonAsync($"/api/v1/projects/{fx.Seed.Project}/manual-sheet",
            new { body.local, values = new[] { new { measurementId = fx.Seed.Measurement, value = 1.0 } } })).StatusCode);

        var v = await LoginAs(fx.Factory, fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await v.GetAsync($"/api/v1/projects/{fx.Seed.Project}/manual-sheet")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await v.PostAsJsonAsync($"/api/v1/projects/{fx.Seed.Project}/manual-sheet", body)).StatusCode);
    }

    [ClickHouseFact]
    public async Task SuaSoCu_BatBuocLyDo_GiuBanCu()
    {
        var c = await LoginAs(_api!, fx.Seed.Admin);
        var m = await Point(c, $"MC{Guid.NewGuid():N}"[..10]);
        const string at = "2026-11-20T09:30";
        await Ok(await c.PostAsJsonAsync($"/api/v1/projects/{fx.Seed.Project}/manual-sheet", new { local = at, values = new[] { new { measurementId = m, value = 5.0 } } }));
        // chờ số vào kho chuỗi thời gian (outbox → ClickHouse)
        JsonElement a = default;
        for (var k = 0; k < 120; k++)
        {
            a = await Ok(await c.GetAsync($"/api/v1/projects/{fx.Seed.Project}/manual-sheet/at?local={at}"));
            if (a.GetProperty("values").GetArrayLength() > 0) break;
            await Task.Delay(500);
        }
        Assert.Equal(5.0, a.GetProperty("values")[0].GetProperty("value").GetDouble());

        var change = new { local = at, values = new[] { new { measurementId = m, value = 5.5 } } };
        var dry = await Ok(await c.PostAsJsonAsync($"/api/v1/projects/{fx.Seed.Project}/manual-sheet", new { change.local, change.values, dryRun = true }));
        Assert.Equal(1, dry.GetProperty("changed").GetInt32());
        Assert.Equal(5.0, dry.GetProperty("rows")[0].GetProperty("old").GetDouble());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await c.PostAsJsonAsync($"/api/v1/projects/{fx.Seed.Project}/manual-sheet", change)).StatusCode);
        var ok = await Ok(await c.PostAsJsonAsync($"/api/v1/projects/{fx.Seed.Project}/manual-sheet", new { change.local, change.values, reason = "Đọc nhầm mia" }));
        Assert.Equal(1, ok.GetProperty("changed").GetInt32());
        using var db = fx.CreateDb();
        Assert.True(await db.ManualCorrections.AnyAsync(x => x.MeasurementId == m && x.Reason == "Đọc nhầm mia"));
    }
}
