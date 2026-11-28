using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Api.DuBao;
using AitoMonitoring.Domain.Forecast;
using AitoMonitoring.Infrastructure.Analytics;
using AitoMonitoring.Infrastructure.Forecast;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.Infrastructure.TimeSeries;
using AitoMonitoring.IntegrationTests.Infrastructure;
using AitoMonitoring.IntegrationTests.TimeSeries;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AitoMonitoring.IntegrationTests.Forecast;

/// <summary>Đầu cuối Đợt 2–4: đập HST theo kịch bản mực nước; lún công trình – ảnh chụp không gian (ST01–03, EX05); thấm – gradient, tương quan trễ. Dữ liệu HƯ CẤU.</summary>
public sealed class ProblemApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private ClickHouseOptions _opts = null!;
    private AitoApiFactory? _api;
    private static readonly DateTimeOffset T0 = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);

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

    private async Task<HttpClient> User(Account a)
    {
        var c = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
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

    private async Task<Guid> Point(HttpClient a, string code, string type, params string[] roles)
    {
        var pt = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/manual-points", new ManualPointRequest(code, null, type, [.. roles.Select(r => new ManualPointRole(r))]))));
        return pt.GetProperty("measurements")[0].GetProperty("measurementId").GetGuid();
    }

    private async Task Write(IEnumerable<ManualReading> rows, Guid m, int expected)
    {
        using var scope = _api!.Services.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<ManualEntryService>();
        var list = rows.ToList();
        for (var i = 0; i < list.Count; i += 2000) Assert.Equal(Math.Min(2000, list.Count - i), (await svc.CommitAsync(fx.Seed.Project, list.Skip(i).Take(2000).ToList(), "kt", default)).Accepted);
        var an = scope.ServiceProvider.GetRequiredService<AnalyticsService>();
        for (var k = 0; k < 120; k++)
        {
            var (pts, _, _, _, _) = await an.SeriesAsync(fx.Seed.Project, m, T0.AddYears(-1), T0.AddYears(5), DateTimeOffset.UtcNow, new AnalysisParams(), default);
            if (pts.Count >= expected) return;
            await Task.Delay(500);
        }
        Assert.Fail("ClickHouse chưa nhận đủ số liệu");
    }

    [ClickHouseFact]
    public async Task Dap_HST_KichBanMucNuoc_NgoaiMien_BaoCao()
    {
        var a = await User(fx.Seed.Admin);
        var h = await Point(a, "TL-HO", "WATER_GAUGE", "RESERVOIR_UP");
        var u = await Point(a, "QD-01", "PLUMB", "DISP_X");
        double H(int d) => 100 + 8 * Math.Sin(2 * Math.PI * d / 365.25 + 1) + 3 * Math.Sin(2 * Math.PI * d / 97);
        var days = 900;
        await Write(Enumerable.Range(0, days).Select(d => new ManualReading(h, T0.AddDays(d), H(d), "m")), h, days);
        double hmin = double.MaxValue, hmax = double.MinValue;
        for (var d = 0; d < days; d += 3) { hmin = Math.Min(hmin, H(d)); hmax = Math.Max(hmax, H(d)); }
        double U(int d) { var z = (hmax - H(d)) / (hmax - hmin); var s = 2 * Math.PI * T0.AddDays(d).UtcDateTime.DayOfYear / 365.25; return 2 + 5 * z + 3 * z * z + 1.2 * Math.Sin(s) - 0.7 * Math.Cos(s) + 0.5 * (d + 1) / 100.0; }
        await Write(Enumerable.Range(0, days / 3).Select(i => new ManualReading(u, T0.AddDays(3 * i), U(3 * i), "mm")), u, days / 3);

        var cat = await Ok(await a.GetAsync("/api/v1/forecast/catalog"));
        Assert.Equal(5, cat.GetArrayLength());
        var dam = cat.EnumerateArray().Single(p => p.GetProperty("code").GetString() == "DAM_DISPLACEMENT");
        Assert.Contains(dam.GetProperty("algorithms").EnumerateArray(), x => x.GetProperty("code").GetString() == "LSTM" && !x.GetProperty("enabled").GetBoolean());

        var m = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/forecast/models",
            new ModelRequest("DAM_DISPLACEMENT", "HST", u, null, null, null, 30, 2, 1, true, new AcceptanceCriteria(MaxRmseMm: 0.5, MinSamples: 10, MinCoverage90: 0.5)))));
        Assert.Equal(ForecastStatus.ModelValid, m.GetProperty("validStatus").GetString());
        var mid = m.GetProperty("modelId").GetGuid();
        var full = await Ok(await a.GetAsync($"/api/v1/forecast/models/{mid}"));
        Assert.True(full.GetProperty("result").GetProperty("fit").GetProperty("r2").GetDouble() > 0.999999);
        // kịch bản giữ mực nước 104 m trong miền
        var run = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/forecast/models/{mid}/runs",
            new RunRequest(30, 10, new Dictionary<string, DriverScenario> { ["H"] = new("HOLD") }))));
        Assert.Equal(3, run.GetProperty("series").GetArrayLength());
        Assert.Equal(ForecastStatus.ExperimentalForecast, run.GetProperty("status").GetString()); // chưa duyệt
        // kịch bản ngoài miền → NGOẠI SUY
        var ext = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/forecast/models/{mid}/runs",
            new RunRequest(30, 10, new Dictionary<string, DriverScenario> { ["H"] = new("LINEAR", 130) }))));
        Assert.Equal(ForecastStatus.OutOfDomain, ext.GetProperty("status").GetString());
        Assert.True(ext.GetProperty("series")[2].GetProperty("outOfDomain").GetBoolean());
        // thuật toán chưa kích hoạt → 422 có lý do
        var dis = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/forecast/models", new ModelRequest("DAM_DISPLACEMENT", "LSTM", u, null, null, null)));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, dis.StatusCode);
        Assert.Contains("ALGORITHM_DISABLED", await dis.Content.ReadAsStringAsync());
        // HTT thiếu nhiệt độ → MISSING_DRIVER
        Assert.Contains("MISSING_DRIVER", await (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/forecast/models", new ModelRequest("DAM_DISPLACEMENT", "HTT", u, null, null, null)))).Content.ReadAsStringAsync());
        // ARX + Kalman chạy được trên cùng dữ liệu
        foreach (var algo in new[] { "ARX", "KALMAN", "HST_DYNAMIC" })
            await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/forecast/models", new ModelRequest("DAM_DISPLACEMENT", algo, u, null, null, null, 15, 2, 1))));
        // báo cáo
        var pdf = await a.GetAsync($"/api/v1/forecast/runs/{run.GetProperty("runId").GetGuid()}/report?format=pdf");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        // tương quan trễ chuyển vị – mực nước
        var lag = await Ok(await a.GetAsync($"/api/v1/projects/{fx.Seed.Project}/analysis/lag?target={u}&driver={h}&from={Uri.EscapeDataString(T0.ToString("O"))}&to={Uri.EscapeDataString(T0.AddDays(days).ToString("O"))}&maxLagDays=10"));
        Assert.Equal(11, lag.GetProperty("lags").GetArrayLength());
    }

    [ClickHouseFact]
    public async Task LunCongTrinh_AnhChupKhongGian_Va_GradientTham()
    {
        var a = await User(fx.Seed.Admin);
        // 4 mốc lún quanh bồn, mặt phẳng s = 10 + 2x − 1y (mm) tại thời điểm cuối
        var pts = new[] { ("BB-1", 0.0, 0.0), ("BB-2", 30, 0), ("BB-3", 0, 40), ("BB-4", 30, 40) };
        var attrs = await Ok(await a.GetAsync($"/api/v1/projects/{fx.Seed.Project}/point-attrs"));
        foreach (var (code, x, y) in pts)
        {
            var m = await Point(a, code, "SURVEY_MARK", "SETTLEMENT");
            await Write([new ManualReading(m, T0.AddDays(100), 0.5 * (10 + 2 * x - y), "mm"), new ManualReading(m, T0.AddDays(130), 10 + 2 * x - y, "mm")], m, 2);
            var pid = (await Ok(await a.GetAsync($"/api/v1/projects/{fx.Seed.Project}/point-attrs"))).EnumerateArray().Single(p => p.GetProperty("code").GetString() == code).GetProperty("pointId").GetGuid();
            await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/point-attrs", new PointAttrRequest(pid, x, y, null, "LOCAL", "MC-1", x, null, null, null))));
        }
        var snap = await Ok(await a.GetAsync($"/api/v1/projects/{fx.Seed.Project}/analysis/snapshot?at={Uri.EscapeDataString(T0.AddDays(131).ToString("O"))}&rateDays=30"));
        var plane = snap.GetProperty("plane");
        Assert.Equal(2, plane.GetProperty("b").GetDouble(), 6); Assert.Equal(-1, plane.GetProperty("c").GetDouble(), 6);
        Assert.Equal(6, snap.GetProperty("differential").GetArrayLength());
        var bb2 = snap.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("point").GetString() == "BB-2");
        Assert.Equal(70, bb2.GetProperty("value").GetDouble(), 9);
        Assert.Equal(35.0 / 30, bb2.GetProperty("ratePerDay").GetDouble(), 9);
        Assert.Equal(4, snap.GetProperty("profile").GetArrayLength());

        // thấm: hai piezometer (cột nước HEAD, m), L = 20 m → i = (105 − 100)/20
        var pa = await Point(a, "PZ-A", "OTHER", "HEAD"); var pb = await Point(a, "PZ-B", "OTHER", "HEAD");
        await Write(Enumerable.Range(0, 5).Select(d => new ManualReading(pa, T0.AddDays(d), 105, "m")), pa, 5);
        await Write(Enumerable.Range(0, 5).Select(d => new ManualReading(pb, T0.AddDays(d), 100, "m")), pb, 5);
        var all = await Ok(await a.GetAsync($"/api/v1/projects/{fx.Seed.Project}/point-attrs"));
        Guid Pid(string c) => all.EnumerateArray().Single(p => p.GetProperty("code").GetString() == c).GetProperty("pointId").GetGuid();
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/point-attrs", new PointAttrRequest(Pid("PZ-A"), 0, 0, 50, null, null, null, null, "Thân", null))));
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/point-attrs", new PointAttrRequest(Pid("PZ-B"), 20, 0, 50, null, null, null, null, "Thân", null))));
        var gr = await Ok(await a.GetAsync($"/api/v1/projects/{fx.Seed.Project}/analysis/gradient?a={pa}&b={pb}&from={Uri.EscapeDataString(T0.ToString("O"))}&to={Uri.EscapeDataString(T0.AddDays(5).ToString("O"))}"));
        Assert.Equal(20, gr.GetProperty("l").GetDouble(), 9);
        Assert.Equal(0.25, gr.GetProperty("series")[0].GetProperty("i").GetDouble(), 9);
        // viewer không sửa thuộc tính điểm
        var v = await User(fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await v.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/point-attrs", new PointAttrRequest(Pid("PZ-A"), 1, 1, null, null, null, null, null, null, null)))).StatusCode);
    }
}
