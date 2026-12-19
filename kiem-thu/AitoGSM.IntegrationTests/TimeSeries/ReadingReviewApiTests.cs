using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using AitoGSM.Api.Access;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.TimeSeries;

/// <summary>
/// GD-5 (hồ sơ giao diện v3 – 3.2): «Xem xét từng số» – Loại / Chấp nhận / Ghi chú; số bị loại không vào thống kê, không xuất (mặc định),
/// số gốc trong ClickHouse giữ nguyên (C1); khách hàng chỉ xem. PostgreSQL + ClickHouse THẬT.
/// </summary>
public sealed class ReadingReviewApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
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
        var r = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new LoginRequest(a.Email, SeedData.Password)) };
        r.Headers.Add(UserAuth.CsrfHeader, "1");
        Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(r)).StatusCode);
        return c;
    }

    private async Task Ingest(DateTimeOffset at, double hz)
    {
        var c = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fx.Seed.Token);
        var body = $$"""
        {"schemaVersion":"1.0.0","batchId":"{{Guid.NewGuid()}}","sourceIdentityId":"{{fx.Seed.Identity}}","projectId":"{{fx.Seed.Project}}","sentAt":"{{DateTimeOffset.UtcNow:yyyy-MM-ddTHH:mm:ss.fffZ}}","readings":[
          {"sourceSampleId":"rv-{{Guid.NewGuid():N}}","signalSourceId":"{{fx.Seed.Source}}","measurementId":"{{fx.Seed.Measurement}}","measuredAt":"{{at:yyyy-MM-ddTHH:mm:ss.fffZ}}","rawValue":{"kind":"number","number":{{hz.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}}},"sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK"}]}
        """;
        Assert.Equal(HttpStatusCode.Accepted, (await c.PostAsync("/api/v1/ingestion/batches", new StringContent(body, Encoding.UTF8, "application/json"))).StatusCode);
    }

    private static StringContent J(string s) => new(s, Encoding.UTF8, "application/json");
    private static async Task<HttpResponseMessage> Send(HttpClient c, HttpMethod m, string url, string? body = null)
    {
        var r = new HttpRequestMessage(m, url) { Content = body is null ? null : J(body) };
        r.Headers.Add(UserAuth.CsrfHeader, "1");
        return await c.SendAsync(r);
    }

    [ClickHouseFact]
    public async Task LoaiChapNhanGhiChu_ApLenChuoiThongKeXuat_SoGocGiuNguyen()
    {
        var a = await User(fx.Seed.Admin);
        var now = DateTimeOffset.UtcNow; // mốc tròn giây – khớp độ chính xác mili giây của kho
        var t0 = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, TimeSpan.Zero).AddMinutes(-30);
        DateTimeOffset[] at = [t0, t0.AddMinutes(5), t0.AddMinutes(10)];
        await Ingest(at[0], 10); await Ingest(at[1], 999); await Ingest(at[2], 12);
        var range = $"from={Uri.EscapeDataString(t0.AddMinutes(-1).ToString("O"))}&to={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddMinutes(1).ToString("O"))}";
        var p = fx.Seed.Project; var m = fx.Seed.Measurement;
        var series = $"/api/v1/projects/{p}/data/series?ids={m}&{range}&res=RAW&all=true";
        for (var i = 0; i < 40; i++)
        {
            var s0 = await a.GetFromJsonAsync<System.Text.Json.JsonElement>(series);
            if (s0.GetProperty("rows").GetArrayLength() >= 3) break;
            await Task.Delay(500);
        }

        // Loại số 999 (bắt buộc lý do) – thiếu lý do → 422
        var body = (string d, string? note) => $$"""{"measurementId":"{{m}}","measuredAt":"{{at[1]:O}}","decision":"{{d}}","note":{{(note is null ? "null" : $"\"{note}\"")}}}""";
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Send(a, HttpMethod.Put, $"/api/v1/projects/{p}/data/reviews", body("REJECTED", null))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(a, HttpMethod.Put, $"/api/v1/projects/{p}/data/reviews", body("REJECTED", "Va chạm khi thi công"))).StatusCode);

        // chuỗi: dòng 999 mang chất lượng REJECTED + quyết định + ghi chú
        var s = await a.GetFromJsonAsync<System.Text.Json.JsonElement>(series);
        var cell = s.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("cells")[0]).Single(c => c.GetProperty("avg").GetDouble() == 999);
        Assert.Equal("REJECTED", cell.GetProperty("quality").GetString());
        Assert.Equal("REJECTED", cell.GetProperty("review").GetString());
        Assert.Equal("Va chạm khi thi công", cell.GetProperty("reviewNote").GetString());

        // thống kê: TB chỉ của 10 và 12; số bị loại đếm là số hỏng
        var sum = (await a.GetFromJsonAsync<System.Text.Json.JsonElement>($"/api/v1/projects/{p}/data/summary?ids={m}&{range}&all=true"))[0];
        Assert.Equal(11, sum.GetProperty("avg").GetDouble(), 6);
        Assert.Equal(12, sum.GetProperty("max").GetDouble(), 6);
        Assert.Equal(1, sum.GetProperty("bad").GetInt32());

        // xuất CSV mặc định không có số bị loại; chọn «gồm số bị loại» thì có
        var exp = $"/api/v1/projects/{p}/data/export?ids={m}&{range}&format=csv";
        Assert.DoesNotContain("999", await (await a.GetAsync(exp)).Content.ReadAsStringAsync());
        Assert.Contains("999", await (await a.GetAsync(exp + "&rejected=true")).Content.ReadAsStringAsync());

        // số gốc trong ClickHouse vẫn còn nguyên (C1)
        var ch = new ClickHouseClient(new HttpClient(), _opts);
        var n = await ch.QueryAsync($"SELECT count() FROM {_opts.Database}.raw_reading WHERE measurement_id = '{m}' AND raw_number = 999 FORMAT TSV", new Dictionary<string, string>(), CancellationToken.None);
        Assert.Equal("1", n.Trim());

        // khách hàng xem được quyết định nhưng không được ghi
        var v = await User(fx.Seed.Viewer);
        var list = await v.GetFromJsonAsync<System.Text.Json.JsonElement>($"/api/v1/projects/{p}/data/reviews?ids={m}&{range}");
        Assert.Equal(1, list.GetArrayLength());
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(v, HttpMethod.Put, $"/api/v1/projects/{p}/data/reviews", body("ACCEPTED", null))).StatusCode);

        // bỏ quyết định → trở lại như cũ; mọi thay đổi có nhật ký
        Assert.Equal(HttpStatusCode.NoContent, (await Send(a, HttpMethod.Delete, $"/api/v1/projects/{p}/data/reviews?measurementId={m}&measuredAt={Uri.EscapeDataString(at[1].ToString("O"))}")).StatusCode);
        var sum2 = (await a.GetFromJsonAsync<System.Text.Json.JsonElement>($"/api/v1/projects/{p}/data/summary?ids={m}&{range}&all=true"))[0];
        Assert.Equal(999, sum2.GetProperty("max").GetDouble(), 6);
        using var scope = _api!.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        Assert.Equal(1, await db.AuditEvents.CountAsync(l => l.Action == "data.review" && l.ProjectId == p));
        Assert.Equal(1, await db.AuditEvents.CountAsync(l => l.Action == "data.review_clear" && l.ProjectId == p));
    }
}
