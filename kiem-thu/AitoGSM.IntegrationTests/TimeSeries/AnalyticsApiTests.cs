using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Api.PhanTich;
using AitoGSM.Domain.Analytics;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.TimeSeries;

/// <summary>ANA-R01 đầu-cuối với PostgreSQL + ClickHouse THẬT. Chuỗi GIẢ LẬP (không phải số liệu hiện trường).</summary>
public sealed class AnalyticsApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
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

    private async Task Ingest(IEnumerable<(DateTimeOffset At, double V, string Id)> rows)
    {
        var c = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fx.Seed.Token);
        var readings = string.Join(",", rows.Select(r =>
            $$"""{"sourceSampleId":"{{r.Id}}","signalSourceId":"{{fx.Seed.Source}}","measurementId":"{{fx.Seed.Measurement}}","measuredAt":"{{r.At:yyyy-MM-ddTHH:mm:ss.fffZ}}","rawValue":{"kind":"number","number":{{r.V.ToString("R", CultureInfo.InvariantCulture)}}},"sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK"}"""));
        var body = $$"""{"schemaVersion":"1.0.0","batchId":"{{Guid.NewGuid()}}","sourceIdentityId":"{{fx.Seed.Identity}}","projectId":"{{fx.Seed.Project}}","sentAt":"2026-08-02T00:00:00Z","readings":[{{readings}}]}""";
        var resp = await c.PostAsync("/api/v1/ingestion/batches", new StringContent(body, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Accepted, resp.StatusCode);
    }

    [ClickHouseFact]
    public async Task DauCuoi_QA_Hampel_KhoangThieu_BatBien_PhanQuyen()
    {
        var t0 = new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero);
        // 40 số đo mỗi 5 phút, tăng đều 0,1 Hz/lượt (+ dao động nhỏ), một điểm lệch ở lượt 20, bỏ lượt 30–32 (khoảng thiếu)
        var rows = Enumerable.Range(0, 40).Where(i => i is < 30 or > 32)
            .Select(i => (t0.AddMinutes(5 * i), i == 20 ? 500.0 : 100 + 0.1 * i + (i % 2) * 0.03, $"ana-{i}")).ToList();
        // Xung đột: cùng thời điểm lượt 10, khác giá trị, khác mã mẫu
        rows.Add((t0.AddMinutes(50), 777.0, "ana-10-xung-dot"));
        await Ingest(rows);
        using (var scope = _api!.Services.CreateScope())
        {
            var dq = scope.ServiceProvider.GetRequiredService<EngineeringQueries>();
            for (var i = 0; i < 60 && (await dq.InputsByTimeAsync(fx.Seed.Project, fx.Seed.Measurement, t0.AddMinutes(195), t0.AddMinutes(195), 10, default)).Count == 0; i++) await Task.Delay(500);
        }

        var a = await User(fx.Seed.Admin);
        var req = new RunRequest(fx.Seed.Measurement, t0, t0.AddHours(4), 7, 3, null, null, 300, null);
        var run = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/analytics/runs", req)));
        var res = run.GetProperty("result");
        Assert.Equal("RAW", res.GetProperty("source").GetString());
        Assert.Equal(38, res.GetProperty("pointCount").GetInt32());
        Assert.Equal(2, res.GetProperty("flagCounts").GetProperty("CONFLICT").GetInt32()); // giữ cả hai, không chọn âm thầm (ANA-SRS-014)
        var gap = Assert.Single(res.GetProperty("gaps").EnumerateArray());
        Assert.Equal(3, gap.GetProperty("missing").GetInt32());
        var cases = run.GetProperty("cases").EnumerateArray().ToList();
        var outlier = Assert.Single(cases, c => c.GetProperty("kind").GetString() == "OUTLIER");
        Assert.Equal(t0.AddMinutes(100), outlier.GetProperty("onsetAt").GetDateTimeOffset());
        Assert.All(cases, c => Assert.Equal(Classifications.CanXacMinh, c.GetProperty("classification").GetString())); // mặc định CẦN XÁC MINH
        var seg = Assert.Single(res.GetProperty("segments").EnumerateArray());
        var slope = seg.GetProperty("trend").GetProperty("slopePerDay").GetDouble(); // 0,1 Hz / 5 phút = 28,8 Hz/ngày
        Assert.InRange(slope, 27, 31);

        // Bất biến: cùng đầu vào + tham số → cùng phiên (ANA-SRS-061); đổi tham số → phiên mới
        var again = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/analytics/runs", req)));
        Assert.Equal(run.GetProperty("runId").GetGuid(), again.GetProperty("runId").GetGuid());
        var other = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/analytics/runs", req with { HampelK = 5 })));
        Assert.NotEqual(run.GetProperty("runId").GetGuid(), other.GetProperty("runId").GetGuid());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/analytics/runs", req with { HampelWindow = 4 }))).StatusCode);

        // Chuỗi vẽ biểu đồ có cờ + khoảng thiếu
        var series = await Ok(await a.GetAsync($"/api/v1/projects/{fx.Seed.Project}/analytics/series?measurementId={fx.Seed.Measurement}&from={Uri.EscapeDataString(t0.ToString("O"))}&to={Uri.EscapeDataString(t0.AddHours(4).ToString("O"))}"));
        Assert.Equal(38, series.GetProperty("points").GetArrayLength());

        // Phân quyền: người ngoài không thấy phiên (IDOR); khách hàng không kết luận nghi vấn
        var runId = run.GetProperty("runId").GetGuid();
        var o = await User(fx.Seed.Outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await o.GetAsync($"/api/v1/analytics/runs/{runId}")).StatusCode);
        var caseId = outlier.GetProperty("caseId").GetGuid();
        var v = await User(fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await v.SendAsync(W(HttpMethod.Post, $"/api/v1/analytics/cases/{caseId}/review", new ReviewRequest(new Evidence(true, true, true), "x")))).StatusCode);

        // Phân loại tính từ bằng chứng: thiếu đối chiếu độc lập → vẫn CAN_XAC_MINH; đủ → LOI_THIET_BI
        Assert.Equal(Classifications.CanXacMinh, (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/analytics/cases/{caseId}/review",
            new ReviewRequest(new Evidence(QaChecked: true, InstrumentFaultVerified: true), "Chưa đối chiếu cảm biến lân cận"))))).GetProperty("classification").GetString());
        Assert.Equal(Classifications.LoiThietBi, (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/analytics/cases/{caseId}/review",
            new ReviewRequest(new Evidence(true, true, InstrumentFaultVerified: true), "Nhiễu do chạm dây – biên bản hiện trường"))))).GetProperty("classification").GetString());
        var open = (await a.GetFromJsonAsync<List<JsonElement>>($"/api/v1/projects/{fx.Seed.Project}/analytics/cases?open=true"))!;
        Assert.DoesNotContain(open, c => c.GetProperty("caseId").GetGuid() == caseId);

        // GD-v3 3.3 (QĐ chủ dự án 20/12/2026): kỹ sư BẤM CHỌN TAY 1/4 loại kết luận của phiên – lưu người chọn + thời điểm; bản mới nhất là hiện hành
        Assert.Equal(JsonValueKind.Null, run.GetProperty("conclusion").ValueKind); // chưa chọn
        var concl = $"/api/v1/analytics/runs/{runId}/conclusion";
        Assert.Equal(HttpStatusCode.Forbidden, (await v.SendAsync(W(HttpMethod.Post, concl, new ConclusionRequest(ConclusionClasses.UngXuThat, null, null)))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await o.SendAsync(W(HttpMethod.Post, concl, new ConclusionRequest(ConclusionClasses.UngXuThat, null, null)))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, concl, new ConclusionRequest("UNG_XU_THAT_GIAI_THICH_DUOC", null, null)))).StatusCode);
        var c1 = await Ok(await a.SendAsync(W(HttpMethod.Post, concl, new ConclusionRequest(ConclusionClasses.CanXacMinh, "Kết luận đề xuất …", "đo đối chứng bằng máy đọc cầm tay"))));
        Assert.Equal(ConclusionClasses.CanXacMinh, c1.GetProperty("classification").GetString());
        Assert.Equal(fx.Seed.Admin.AccountId.ToString(), c1.GetProperty("chosenBy").GetString());
        await Ok(await a.SendAsync(W(HttpMethod.Post, concl, new ConclusionRequest(ConclusionClasses.UngXuThat, null, null)))); // «Ứng xử thật» chọn tay được
        var reread = await Ok(await a.GetAsync($"/api/v1/analytics/runs/{runId}"));
        Assert.Equal(ConclusionClasses.UngXuThat, reread.GetProperty("conclusion").GetProperty("classification").GetString());
        Assert.True(reread.GetProperty("conclusion").GetProperty("chosenAt").GetDateTimeOffset() > t0);
    }
}
