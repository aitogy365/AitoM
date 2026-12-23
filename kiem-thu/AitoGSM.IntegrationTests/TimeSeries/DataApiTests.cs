using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using AitoGSM.Api.Access;
using AitoGSM.Api.Data;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AitoGSM.IntegrationTests.TimeSeries;

/// <summary>Menu 07 – Dữ liệu (SRS Ch.08): đọc RAW từ ClickHouse thật, quyền theo dự án, CSV, đối soát PG↔CH, ClickHouse lỗi → 503.</summary>
public sealed class DataApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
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
            User = Environment.GetEnvironmentVariable("AITO_TEST_CH_USER") ?? "default",
            Password = Environment.GetEnvironmentVariable("AITO_TEST_CH_PASSWORD"),
        };
        await new ClickHouseSchema(new ClickHouseClient(new HttpClient(), _opts)).EnsureAsync(CancellationToken.None);
        _api = new AitoApiFactory(fx.ConnectionString, new Dictionary<string, string>
        {
            ["ClickHouse:Url"] = _opts.Url!, ["ClickHouse:Database"] = _opts.Database, ["ClickHouse:User"] = _opts.User, ["ClickHouse:Password"] = _opts.Password ?? "",
        });
    }

    public async Task DisposeAsync()
    {
        if (_api is not null) await _api.DisposeAsync();
        if (_opts is not null) await new ClickHouseClient(new HttpClient(), _opts).ExecuteServerAsync($"DROP DATABASE IF EXISTS {_opts.Database}", CancellationToken.None);
    }

    private async Task<HttpClient> User(WebApplicationFactory<Program> f, Account a)
    {
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        var r = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new LoginRequest(a.Email, SeedData.Password)) };
        r.Headers.Add(UserAuth.CsrfHeader, "1");
        Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(r)).StatusCode);
        return c;
    }

    [ClickHouseFact]
    public async Task QuanTrac_DocRaw_QuyenDuAn_Csv_DoiSoat()
    {
        // Gửi 3 giá trị (một là "M" – lỗi đo, giữ dạng chữ) qua API tiếp nhận thật; worker chuyển sang ClickHouse.
        var ing = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        ing.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fx.Seed.Token);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var body = $$"""
        {"schemaVersion":"1.0.0","batchId":"{{Guid.NewGuid()}}","sourceIdentityId":"{{fx.Seed.Identity}}","projectId":"{{fx.Seed.Project}}","sentAt":"2026-11-23T07:00:00Z","readings":[
          {"sourceSampleId":"{{tag}}-1","signalSourceId":"{{fx.Seed.Source}}","measurementId":"{{fx.Seed.Measurement}}","measuredAt":"2026-11-23T05:00:00Z","rawValue":{"kind":"number","number":1700.5},"sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK"},
          {"sourceSampleId":"{{tag}}-2","signalSourceId":"{{fx.Seed.Source}}","measurementId":"{{fx.Seed.Measurement}}","measuredAt":"2026-11-23T06:00:00Z","rawValue":{"kind":"number","number":1701.25},"sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK","qualitySource":"=CMD()"},
          {"sourceSampleId":"{{tag}}-3","signalSourceId":"{{fx.Seed.Source}}","measurementId":"{{fx.Seed.Measurement}}","measuredAt":"2026-11-23T06:30:00Z","rawValue":{"kind":"text","text":"M"},"sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK","qualitySource":"SOURCE_ACQUISITION_FAILED"}]}
        """;
        Assert.Equal(HttpStatusCode.Accepted, (await ing.PostAsync("/api/v1/ingestion/batches", new StringContent(body, Encoding.UTF8, "application/json"))).StatusCode);

        var admin = await User(_api, fx.Seed.Admin);
        var p = fx.Seed.Project; var m = fx.Seed.Measurement;
        var q = $"/api/v1/projects/{p}/data/readings?measurementId={m}&from=2026-11-23T00:00:00Z&to=2026-11-24T00:00:00Z";
        ReadingsDto? res = null;
        for (var i = 0; i < 60; i++)
        {
            var resp = await admin.GetAsync(q);
            Assert.True(resp.IsSuccessStatusCode, $"{(int)resp.StatusCode}: {await resp.Content.ReadAsStringAsync()}");
            res = await resp.Content.ReadFromJsonAsync<ReadingsDto>();
            if (res!.Rows.Count(r => r.SourceSampleId.StartsWith(tag, StringComparison.Ordinal)) == 3) break;
            await Task.Delay(500);
        }
        var mine = res!.Rows.Where(r => r.SourceSampleId.StartsWith(tag, StringComparison.Ordinal)).ToList();
        Assert.Equal(3, mine.Count);
        Assert.Equal(["M", null, null], mine.Select(r => r.Text));                       // mới nhất trước; "M" không thành 0
        Assert.Equal([null, 1701.25, 1700.5], mine.Select(r => r.Number));
        Assert.Equal("Asia/Ho_Chi_Minh", res.Timezone);
        Assert.Equal("RAW", res.Resolution);

        // Danh sách phép đo có số đếm
        var ms = (await admin.GetFromJsonAsync<List<DataMeasurementDto>>($"/api/v1/projects/{p}/data/measurements"))!;
        Assert.True(ms.Single(x => x.MeasurementId == m).AcceptedSamples >= 3);

        // CSV: múi giờ, giờ địa phương, chống chèn công thức
        var csv = await admin.GetStringAsync(q.Replace("/readings?", "/readings.csv?"));
        Assert.Contains("mui gio hien thi: Asia/Ho_Chi_Minh", csv);
        Assert.Contains("2026-11-23T05:00:00.000Z,2026-11-23T12:00:00.000+07:00,1700.5,", csv);
        Assert.Contains("'=CMD()", csv);
        // TR-05: CSV đủ mọi dòng (ghi theo luồng, không «BI CAT»); khoảng > 400 ngày không còn bị chặn
        Assert.DoesNotContain("BI CAT", csv);
        var csvLong = await admin.GetAsync($"/api/v1/projects/{p}/data/readings.csv?measurementId={m}&from=2023-01-01T00:00:00Z&to=2026-11-24T00:00:00Z");
        Assert.Equal(HttpStatusCode.OK, csvLong.StatusCode);
        Assert.Contains("2026-11-23T05:00:00.000Z", await csvLong.Content.ReadAsStringAsync());

        // Viewer được cấp dự án: đọc + tải được; khách hàng khác: 404 đồng nhất; viewer không xem nhật ký
        var viewer = await User(_api, fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync(q)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync(q.Replace("/readings?", "/readings.csv?"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync($"/api/v1/projects/{p}/data/log")).StatusCode);
        var outsider = await User(_api, fx.Seed.Outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(q)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(q.Replace("/readings?", "/readings.csv?"))).StatusCode);
        // Phép đo không thuộc dự án → 404
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/projects/{fx.Seed.OtherProject}/data/readings?measurementId={m}")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.GetAsync(q.Replace("from=2026-11-23", "from=2026-11-25"))).StatusCode);

        // Đối soát PG ↔ ClickHouse
        // Lô được ghi nhận theo đồng hồ thật (acceptedAt = lúc chạy) → khoảng nhật ký phải phủ tới hiện tại, không cố định ngày.
        var logTo = DateTimeOffset.UtcNow.AddHours(1).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture);
        var log = (await admin.GetFromJsonAsync<DataLogDto>($"/api/v1/projects/{p}/data/log?from=2026-11-23T00:00:00Z&to={logTo}"))!;
        Assert.Null(log.ClickHouseError);
        Assert.Equal(log.PostgresAccepted, log.ClickHouseRows);
        Assert.NotEmpty(log.Batches);
    }

    [PostgresFact] // REQ-DAT-013: ClickHouse không sẵn sàng → 503 rõ ràng, không trả danh sách rỗng giả; nhật ký nêu lỗi đối soát
    public async Task ClickHouseLoi_503()
    {
        await using var api = new AitoApiFactory(fx.ConnectionString, new Dictionary<string, string>
        {
            ["ClickHouse:Url"] = "http://127.0.0.1:1", ["ClickHouse:Database"] = "khong_co", ["ClickHouse:User"] = "x", ["ClickHouse:Password"] = "x",
        });
        var admin = await User(api, fx.Seed.Admin);
        var r = await admin.GetAsync($"/api/v1/projects/{fx.Seed.Project}/data/readings?measurementId={fx.Seed.Measurement}");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
        Assert.Contains("TIMESERIES_UNAVAILABLE", await r.Content.ReadAsStringAsync());
        var log = (await admin.GetFromJsonAsync<DataLogDto>($"/api/v1/projects/{fx.Seed.Project}/data/log"))!;
        Assert.Null(log.ClickHouseRows);
        Assert.NotNull(log.ClickHouseError);
    }
}
