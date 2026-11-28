using System.Globalization;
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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoMonitoring.IntegrationTests.Forecast;

/// <summary>
/// Đầu cuối Đợt 1 (G1-DOT1/02 §1–2): nhập tay chuỗi TC01 → tiếp nhận → ClickHouse → Asaoka dự án (kiểm tra, mô hình, duyệt, dự báo) + phân quyền Q-08.
/// Dữ liệu HƯ CẤU.
/// </summary>
public sealed class ForecastApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private ClickHouseOptions _opts = null!;
    private AitoApiFactory? _api;

    public async Task InitializeAsync()
    {
        var url = Environment.GetEnvironmentVariable("AITO_TEST_CH");
        if (string.IsNullOrWhiteSpace(url)) return;
        _opts = new ClickHouseOptions
        {
            Url = url, Database = $"aito_it_{Guid.NewGuid():N}"[..24],
            User = Environment.GetEnvironmentVariable("AITO_TEST_CH_USER") ?? "default", Password = Environment.GetEnvironmentVariable("AITO_TEST_CH_PASSWORD"),
        };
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

    [ClickHouseFact]
    public async Task DauCuoi_Asaoka_DuAn_TC01()
    {
        var a = await User(fx.Seed.Admin); var v = await User(fx.Seed.Viewer);
        var p = fx.Seed.Project;
        var code = "BL-TC01";
        var pt = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/manual-points", new ManualPointRequest(code, "Bàn đo lún TC01", "SETTLEMENT_PLATE", [new("SETTLEMENT")]))));
        var mid = pt.GetProperty("measurements")[0].GetProperty("measurementId").GetGuid();
        var d0 = new DateTime(2026, 1, 1);
        // TC01: S_n = 240 − 120·0,8ⁿ mm, Δt = 10 ngày, n = 0..30 (ngày theo múi giờ dự án)
        var rows = Enumerable.Range(0, 31).Select(n => new ManualRowIn(code, d0.AddDays(10 * n).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), null,
            (240 - 120 * Math.Pow(0.8, n)).ToString("0.000000000", CultureInfo.InvariantCulture).Replace('.', ','), null, null, null)).ToList();
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/manual-entry/commit", new ManualEntryRequest("DMY", ",", rows))));
        // nhật ký tải: giữ tải suốt chuỗi
        var tz = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
        var tStart = new DateTimeOffset(d0, tz.GetUtcOffset(d0)).ToUniversalTime();
        var hold = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/load-events", new LoadEventRequest("HOLD", tStart.AddHours(-1), tStart.AddDays(301), null, null, null, null, "Giữ tải", null))));
        var holdId = hold.GetProperty("eventId").GetGuid();
        // chờ ghi ClickHouse
        using (var scope = _api!.Services.CreateScope())
        {
            var an = scope.ServiceProvider.GetRequiredService<AnalyticsService>();
            for (var i = 0; i < 80; i++)
            {
                var (pts, _, _, _, _) = await an.SeriesAsync(p, mid, tStart.AddDays(-1), tStart.AddDays(302), DateTimeOffset.UtcNow, new AnalysisParams(), default);
                if (pts.Count == 31) break;
                await Task.Delay(500);
            }
        }

        var chk = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/forecast/asaoka/check", new AsaokaRequest(mid, holdId, null, null, 10))));
        Assert.Equal(31, chk.GetProperty("points").GetInt32());
        Assert.Equal(10, chk.GetProperty("steps")[0].GetProperty("stepDays").GetDouble());
        Assert.Equal(ForecastStatus.ModelUnvalidated, chk.GetProperty("status").GetString());

        // không có tiêu chí → chưa kiểm định; duyệt bị từ chối
        var m1 = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/forecast/asaoka/models", new AsaokaRequest(mid, holdId, null, null, 10))));
        var fit = m1.GetProperty("result").GetProperty("fit");
        Assert.Equal(0.8, fit.GetProperty("beta1").GetDouble(), 1e-9);
        Assert.Equal(240, fit.GetProperty("sInf").GetDouble(), 1e-6);
        Assert.Equal(ForecastStatus.ModelUnvalidated, m1.GetProperty("validStatus").GetString());
        var m1Id = m1.GetProperty("modelId").GetGuid();
        var ap1 = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/forecast/models/{m1Id}/approve", new DecisionBody(null)));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, ap1.StatusCode);
        Assert.Contains(ForecastCodes.ModelNotValidated, await ap1.Content.ReadAsStringAsync());
        var expRun = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/forecast/models/{m1Id}/runs", new RunBody(50))));
        Assert.Equal(ForecastStatus.ExperimentalForecast, expRun.GetProperty("status").GetString());

        // có tiêu chí kỹ sư → đạt kiểm định → duyệt → dự báo vận hành
        var m2 = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/forecast/asaoka/models",
            new AsaokaRequest(mid, holdId, null, null, 10, Acceptance: new AcceptanceCriteria(MaxRmseMm: 1, MinSamples: 10)))));
        Assert.Equal(ForecastStatus.ModelValid, m2.GetProperty("validStatus").GetString());
        var m2Id = m2.GetProperty("modelId").GetGuid();
        Assert.Equal(HttpStatusCode.Forbidden, (await v.SendAsync(W(HttpMethod.Post, $"/api/v1/forecast/models/{m2Id}/approve", new DecisionBody(null)))).StatusCode);
        Assert.Equal("APPROVED", (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/forecast/models/{m2Id}/approve", new DecisionBody("Đạt"))))).GetProperty("approvalStatus").GetString());
        var run = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/forecast/models/{m2Id}/runs", new RunBody(100))));
        Assert.Equal(ForecastStatus.ValidatedForecast, run.GetProperty("status").GetString());
        var series = run.GetProperty("series").EnumerateArray().ToList();
        Assert.Equal(10, series.Count);
        for (var k = 1; k <= 10; k++) Assert.Equal(240 - 120 * Math.Pow(0.8, 30 + k), series[k - 1].GetProperty("value").GetDouble(), 1e-6);
        Assert.True(series[5].GetProperty("outOfScope").GetBoolean()); // bước 6 > H = 5 đã kiểm định
        var outs = run.GetProperty("outputs");
        Assert.Equal(series[^1].GetProperty("value").GetDouble() - outs.GetProperty("originSettlementMm").GetDouble(), outs.GetProperty("predictedChangeMm").GetDouble(), 1e-9);
        var codes = run.GetProperty("warnings").EnumerateArray().Select(w => w.GetProperty("code").GetString()).ToList();
        Assert.Contains(ForecastCodes.IntervalNotCalibrated, codes);
        Assert.Contains(ForecastCodes.ForecastOutOfScope, codes);

        // báo cáo lần dự báo (PDF/DOCX/XLSX); khách tải được bản vận hành, không tải được bản thử nghiệm
        var pdf = await v.GetAsync($"/api/v1/forecast/runs/{run.GetProperty("runId").GetGuid()}/report?format=pdf");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString((await pdf.Content.ReadAsByteArrayAsync())[..4]));
        Assert.Equal(HttpStatusCode.OK, (await a.GetAsync($"/api/v1/forecast/runs/{run.GetProperty("runId").GetGuid()}/report?format=docx&lang=en")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.GetAsync($"/api/v1/forecast/runs/{expRun.GetProperty("runId").GetGuid()}/report?format=xlsx")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await v.GetAsync($"/api/v1/forecast/runs/{expRun.GetProperty("runId").GetGuid()}/report?format=pdf")).StatusCode);

        // Q-08: khách chỉ thấy dự báo vận hành của mô hình đã duyệt
        var vr = await Ok(await v.GetAsync($"/api/v1/projects/{p}/forecast/runs"));
        Assert.Equal(run.GetProperty("runId").GetGuid(), Assert.Single(vr.EnumerateArray()).GetProperty("runId").GetGuid());
        Assert.Equal(HttpStatusCode.NotFound, (await v.GetAsync($"/api/v1/forecast/runs/{expRun.GetProperty("runId").GetGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await v.GetAsync($"/api/v1/projects/{p}/forecast/models")).StatusCode);

        // đắp thêm trong cửa sổ → dữ liệu không hợp lệ cho Asaoka; lần dự báo cũ KHÔNG đổi
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/load-events", new LoadEventRequest("FILL", tStart.AddDays(150), tStart.AddDays(155), 0.5, "m", null, null, "Đắp bù", null))));
        var m3 = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/forecast/asaoka/models", new AsaokaRequest(mid, holdId, null, null, 10))));
        Assert.Equal(ForecastStatus.DataInvalid, m3.GetProperty("validStatus").GetString());
        var again = await Ok(await a.GetAsync($"/api/v1/forecast/runs/{run.GetProperty("runId").GetGuid()}"));
        // jsonb sắp lại thứ tự khóa khi lưu → so sánh theo NỘI DUNG
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(run.GetProperty("series").GetRawText()),
            System.Text.Json.Nodes.JsonNode.Parse(again.GetProperty("series").GetRawText())), "lần dự báo đã phát hành bị thay đổi");

        // chuỗi cao độ chưa có mốc đã duyệt → từ chối, không tự lấy lần đo đầu
        var pt2 = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/manual-points", new ManualPointRequest("ML-NOREF", null, "SURVEY_MARK", [new("MARK_ELEVATION")]))));
        var mid2 = pt2.GetProperty("measurements")[0].GetProperty("measurementId").GetGuid();
        var noRef = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/forecast/asaoka/check", new AsaokaRequest(mid2, holdId, null, null, 10)));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noRef.StatusCode);
        Assert.Contains(ForecastCodes.InvalidReference, await noRef.Content.ReadAsStringAsync());
    }
}
