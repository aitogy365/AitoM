using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Api.BanDo;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.Infrastructure.TimeSeries;
using AitoMonitoring.IntegrationTests.Infrastructure;
using AitoMonitoring.IntegrationTests.TimeSeries;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AitoMonitoring.IntegrationTests.BanDo;

/// <summary>
/// GIS-W3 – phân tích không gian (GIS-R04). Tọa độ, số đo HƯ CẤU. Khoảng cách kỳ vọng tính tay:
/// 0,001° kinh độ tại vĩ độ 21° ≈ 111 320 × cos(21°) × 0,001 ≈ 103,9 m (geography trên ellipsoid chênh &lt; 1 m).
/// </summary>
public sealed class GisAnalysisTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private ClickHouseOptions? _ch;
    private AitoApiFactory? _chApi;

    public async Task InitializeAsync()
    {
        var url = Environment.GetEnvironmentVariable("AITO_TEST_CH");
        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(fx.ConnectionString)) return;
        _ch = new ClickHouseOptions
        {
            Url = url, Database = $"aito_gis_{Guid.NewGuid():N}"[..24],
            User = Environment.GetEnvironmentVariable("AITO_TEST_CH_USER") ?? "default", Password = Environment.GetEnvironmentVariable("AITO_TEST_CH_PASSWORD"),
        };
        await new ClickHouseSchema(new ClickHouseClient(new HttpClient(), _ch)).EnsureAsync(CancellationToken.None);
        _chApi = new AitoApiFactory(fx.ConnectionString, new Dictionary<string, string>
        {
            ["ClickHouse:Url"] = _ch.Url!, ["ClickHouse:Database"] = _ch.Database, ["ClickHouse:User"] = _ch.User, ["ClickHouse:Password"] = _ch.Password ?? "",
        });
    }

    public async Task DisposeAsync()
    {
        if (_chApi is not null) await _chApi.DisposeAsync();
        if (_ch is not null) await new ClickHouseClient(new HttpClient(), _ch).ExecuteServerAsync($"DROP DATABASE IF EXISTS {_ch.Database}", CancellationToken.None);
    }

    private static async Task<HttpClient> User(WebApplicationFactory<Program> f, Account a)
    {
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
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
        return r.StatusCode == HttpStatusCode.NoContent ? default : await r.Content.ReadFromJsonAsync<JsonElement>();
    }
    private static async Task<string> Code(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString()!;

    private static readonly DateTimeOffset From = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private async Task<Guid> LocatedPoint(HttpClient a, Guid project, string code, double? lon, double lat = 21.0)
    {
        var id = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{project}/points", new CreatePointRequest(code, "Điểm " + code, "PIEZOMETER", null)))))
            .GetProperty("pointId").GetGuid();
        if (lon is { } x)
        {
            var g = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{project}/geometries",
                new CreateGeometryRequest("POINT", id, "DESIGN", "EPSG:4326", x, lat, null, null, null, 0.05, "GNSS_RTK", "HỒ SƠ HƯ CẤU GIS-W3", null, From, null)))))
                .GetProperty("geometryId").GetGuid();
            await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/geometries/{g}/approve")));
        }
        return id;
    }

    [PostgresFact] // GISR04-SRS-022/026/027/029/030/047, A06/A10/A11/A20, ICD-016/013/014/018
    public async Task LanCan_ThongKeVung_SoSanh_GoiY_TheoQuyenVaMet()
    {
        var a = await User(fx.Factory, fx.Seed.Admin);
        var p = fx.Seed.Project;
        var u = Guid.NewGuid().ToString("N")[..4];
        var ptA = await LocatedPoint(a, p, "A" + u, 105.800);
        var ptB = await LocatedPoint(a, p, "B" + u, 105.801);   // ~103,9 m về phía Đông
        var ptC = await LocatedPoint(a, p, "C" + u, 105.810);   // ~1039 m
        var ptD = await LocatedPoint(a, p, "D" + u, null);      // chưa định vị
        var baseUrl = $"/api/v1/projects/{p}/map/analysis";

        // Lân cận theo mét (geography), sắp theo khoảng cách, không tính chính nó
        var n200 = await Ok(await a.GetAsync($"{baseUrl}/nearby?pointId={ptA}&radiusMeters=200"));
        var it = n200.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(ptB, Assert.Single(it).GetProperty("pointId").GetGuid());
        Assert.InRange(it[0].GetProperty("distanceMeters").GetDouble(), 103.0, 105.0);
        var n2k = (await Ok(await a.GetAsync($"{baseUrl}/nearby?pointId={ptA}&radiusMeters=2000"))).GetProperty("items").EnumerateArray().Select(x => x.GetProperty("pointId").GetGuid()).ToList();
        Assert.Equal([ptB, ptC], n2k);
        Assert.Equal("GISR04_E_CRS", await Code(await a.GetAsync($"{baseUrl}/nearby?pointId={ptD}&radiusMeters=500")));     // chưa định vị → không tính khoảng cách
        Assert.Equal("GISR04_E_LIMIT", await Code(await a.GetAsync($"{baseUrl}/nearby?pointId={ptA}&radiusMeters=999999")));

        // Thống kê vùng: hình chữ nhật bao A, B (không C); đếm theo điểm; diện tích m²
        double[][] box = [[105.7995, 20.9995], [105.8015, 20.9995], [105.8015, 21.0005], [105.7995, 21.0005], [105.7995, 20.9995]];
        var area = await Ok(await a.SendAsync(W(HttpMethod.Post, $"{baseUrl}/areas/summary", new AreaRequest(box, null, null, null))));
        Assert.Equal(2, area.GetProperty("distinctPoints").GetInt32());
        Assert.True(area.GetProperty("unlocatedInProject").GetInt32() >= 1);
        Assert.InRange(area.GetProperty("areaSquareMeters").GetDouble(), 200 * 100 * 0.9, 210 * 112 * 1.1);
        Assert.Equal(0, (await Ok(await a.SendAsync(W(HttpMethod.Post, $"{baseUrl}/areas/summary", new AreaRequest(box, null, null, "AS_BUILT"))))).GetProperty("distinctPoints").GetInt32());
        double[][] bowtie = [[105.79, 20.99], [105.81, 21.01], [105.81, 20.99], [105.79, 21.01], [105.79, 20.99]];
        Assert.Equal("GISR04_E_CRS", await Code(await a.SendAsync(W(HttpMethod.Post, $"{baseUrl}/areas/summary", new AreaRequest(bowtie, null, null, null)))));
        double[][] outside = [[0, 0], [1, 0], [1, 1], [0, 0]];
        Assert.Equal("GISR04_E_CRS", await Code(await a.SendAsync(W(HttpMethod.Post, $"{baseUrl}/areas/summary", new AreaRequest(outside, null, null, null)))));

        // So sánh 2 điểm chưa có phép đo → không so sánh được, có lý do; vẫn có khoảng cách
        var cmp = await Ok(await a.SendAsync(W(HttpMethod.Post, $"{baseUrl}/compare", new CompareRequest(ptA, ptB, null, null, null, null, null))));
        Assert.False(cmp.GetProperty("comparable").GetBoolean());
        var reasons = cmp.GetProperty("reasons").EnumerateArray().Select(x => x.GetString()).ToList();
        Assert.Contains("A_NO_MEASUREMENT", reasons);
        Assert.Equal(JsonValueKind.Null, cmp.GetProperty("delta").ValueKind);
        Assert.InRange(cmp.GetProperty("distanceMeters").GetDouble(), 103.0, 105.0);

        // Gợi ý: điểm chưa định vị có trong danh sách; viewer không thấy gợi ý quản trị
        var rec = (await Ok(await a.GetAsync($"{baseUrl}/recommendations"))).GetProperty("items").EnumerateArray().ToList();
        Assert.Contains(rec, x => x.GetProperty("reasonCode").GetString() == "NOT_LOCATED" && x.GetProperty("objectId").GetGuid() == ptD);
        Assert.Contains(rec, x => x.GetProperty("reasonCode").GetString() == "NO_SENSOR_INSTALLED" && x.GetProperty("objectId").GetGuid() == ptA);
        var v = await User(fx.Factory, fx.Seed.Viewer);
        var recV = (await Ok(await v.GetAsync($"{baseUrl}/recommendations"))).GetProperty("items").EnumerateArray().ToList();
        Assert.Contains(recV, x => x.GetProperty("reasonCode").GetString() == "NOT_LOCATED");
        Assert.DoesNotContain(recV, x => x.GetProperty("reasonCode").GetString() is "NO_SENSOR_INSTALLED" or "NO_MEASUREMENT" or "GEOMETRY_PENDING_APPROVAL");

        // Quyền: khách hàng khác → 404 đồng nhất trên mọi API phân tích; không cache dùng chung
        var o = await User(fx.Factory, fx.Seed.Outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await o.GetAsync($"{baseUrl}/nearby?pointId={ptA}&radiusMeters=200")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await o.SendAsync(W(HttpMethod.Post, $"{baseUrl}/areas/summary", new AreaRequest(box, null, null, null)))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await o.GetAsync($"{baseUrl}/recommendations")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await o.SendAsync(W(HttpMethod.Post, $"{baseUrl}/compare", new CompareRequest(ptA, ptB, null, null, null, null, null)))).StatusCode);
        var nv = await v.GetAsync($"{baseUrl}/nearby?pointId={ptA}&radiusMeters=200");
        Assert.Equal(HttpStatusCode.OK, nv.StatusCode);
        Assert.Contains("no-store", nv.Headers.CacheControl!.ToString());
    }

    [ClickHouseFact] // GISR04-SRS-009/010/013/021, ICD-023/024, A03/A05: số đo thật gần nhất TRƯỚC asOf theo measuredAt; không 0 giả
    public async Task AnhChup_TheoAsOf_KhongSoTuongLai_KhongSo0()
    {
        var api = _chApi!;
        var a = await User(api, fx.Seed.Admin);
        var p = fx.Seed.Project;
        var pt = await LocatedPoint(a, p, "SNAP-" + Guid.NewGuid().ToString("N")[..4], 105.820);
        await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/measurements/{fx.Seed.Measurement}/point", new { pointId = pt, reason = "kiểm thử GIS-W3" })));

        // 25/11: danh sách chọn đại lượng trên bản đồ hiện TÊN ĐIỂM ĐO, không chỉ mã đại lượng
        var qty = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/map/analysis/quantities"))).EnumerateArray().Single(x => x.GetProperty("code").GetString() == "frequency_hu_cau");
        Assert.Contains(qty.GetProperty("pointCodes").EnumerateArray(), c => c.GetString()!.StartsWith("SNAP-", StringComparison.Ordinal));

        var ing = api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        ing.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fx.Seed.Token);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var body = $$"""
        {"schemaVersion":"1.0.0","batchId":"{{Guid.NewGuid()}}","sourceIdentityId":"{{fx.Seed.Identity}}","projectId":"{{p}}","sentAt":"2026-11-23T07:00:00Z","readings":[
          {"sourceSampleId":"{{tag}}-1","signalSourceId":"{{fx.Seed.Source}}","measurementId":"{{fx.Seed.Measurement}}","measuredAt":"2026-11-23T05:00:00Z","rawValue":{"kind":"number","number":1700.5},"sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK"},
          {"sourceSampleId":"{{tag}}-2","signalSourceId":"{{fx.Seed.Source}}","measurementId":"{{fx.Seed.Measurement}}","measuredAt":"2026-11-23T06:00:00Z","rawValue":{"kind":"number","number":1701.25},"sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK","qualitySource":"SOURCE_SUSPECT"},
          {"sourceSampleId":"{{tag}}-3","signalSourceId":"{{fx.Seed.Source}}","measurementId":"{{fx.Seed.Measurement}}","measuredAt":"2026-11-23T06:30:00Z","rawValue":{"kind":"text","text":"M"},"sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK","qualitySource":"SOURCE_ACQUISITION_FAILED"}]}
        """;
        Assert.Equal(HttpStatusCode.Accepted, (await ing.PostAsync("/api/v1/ingestion/batches", new StringContent(body, Encoding.UTF8, "application/json"))).StatusCode);
        var q = $"/api/v1/projects/{p}/data/readings?measurementId={fx.Seed.Measurement}&from=2026-11-23T00:00:00Z&to=2026-11-24T00:00:00Z";
        for (var i = 0; i < 60; i++)
        {
            var rows = (await Ok(await a.GetAsync(q))).GetProperty("rows").EnumerateArray().Count(r => r.GetProperty("sourceSampleId").GetString()!.StartsWith(tag, StringComparison.Ordinal));
            if (rows == 3) break;
            await Task.Delay(500);
        }

        async Task<JsonElement> Snap(string asOf, string policy = "VALID_ONLY")
        {
            var s = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/map/analysis/snapshot",
                new SnapshotRequest(DateTimeOffset.Parse(asOf, System.Globalization.CultureInfo.InvariantCulture), "frequency_hu_cau", null, policy, null))));
            Assert.False(s.GetProperty("provenance").GetProperty("estimated").GetBoolean());
            return s.GetProperty("points").EnumerateArray().Single(x => x.GetProperty("pointId").GetGuid() == pt);
        }

        var s1 = await Snap("2026-11-23T05:30:00Z");                       // gần nhất trước asOf = 05:00
        Assert.True(s1.GetProperty("valueStatus").GetString() == "OK", s1.ToString());
        Assert.Equal(("OK", 1700.5), (s1.GetProperty("valueStatus").GetString(), s1.GetProperty("value").GetDouble()));
        Assert.Equal(new DateTimeOffset(2026, 11, 23, 5, 0, 0, TimeSpan.Zero), s1.GetProperty("measuredAtUtc").GetDateTimeOffset());
        Assert.Equal("MEASURED", s1.GetProperty("readings")[0].GetProperty("source").GetString());
        Assert.Equal("STALE", s1.GetProperty("freshness").GetString()); // 30 phút > 3 chu kỳ đọc mặc định (15 phút) – QĐ đơn giản hóa 24/11
        Assert.Equal(1800, s1.GetProperty("ageSeconds").GetInt64());

        var s2 = await Snap("2026-11-23T06:10:00Z");                       // 06:00 bị nguồn gắn cờ → không dùng làm giá trị
        Assert.Equal(JsonValueKind.Null, s2.GetProperty("value").ValueKind);
        Assert.Equal("EXCLUDED", s2.GetProperty("valueStatus").GetString());
        Assert.Equal("FLAGGED_SOURCE", s2.GetProperty("readings")[0].GetProperty("status").GetString());
        var s2f = await Snap("2026-11-23T06:10:00Z", "SHOW_WITH_FLAGS");   // hiện kèm cờ, vẫn không thành giá trị điểm
        Assert.Equal(1701.25, s2f.GetProperty("readings")[0].GetProperty("value").GetDouble());
        Assert.Equal(JsonValueKind.Null, s2f.GetProperty("value").ValueKind);

        var s3 = await Snap("2026-11-23T07:00:00Z");                       // "M" (lỗi đo) không thành 0
        Assert.Equal("NOT_NUMERIC", s3.GetProperty("readings")[0].GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, s3.GetProperty("value").ValueKind);

        var s0 = await Snap("2026-11-23T04:00:00Z");                       // trước số đo đầu tiên → NO_DATA, không 0
        Assert.Equal(("NO_DATA", "NO_DATA"), (s0.GetProperty("valueStatus").GetString(), s0.GetProperty("freshness").GetString()));
        Assert.Equal(JsonValueKind.Null, s0.GetProperty("value").ValueKind);

        var future = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/map/analysis/snapshot",
            new SnapshotRequest(DateTimeOffset.UtcNow.AddDays(1), "frequency_hu_cau", null, null, null)));
        Assert.Equal("GISR04_E_TIME", await Code(future));
        var o = await User(api, fx.Seed.Outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await o.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/map/analysis/snapshot",
            new SnapshotRequest(null, "frequency_hu_cau", null, null, null)))).StatusCode);
    }
}
