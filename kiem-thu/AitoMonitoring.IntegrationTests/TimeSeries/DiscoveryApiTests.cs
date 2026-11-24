using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Api.ThietLap;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.Infrastructure.Setup;
using AitoMonitoring.Infrastructure.TimeSeries;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AitoMonitoring.IntegrationTests.TimeSeries;

/// <summary>
/// Tự dò thiết bị (QĐ đơn giản hóa 24/11 điểm 4): collector báo "discovery.found" trong heartbeat → website liệt kê thiết bị chưa khai →
/// "Thêm" lưu thông số RS485 + máy thu thập → cấu hình collector có thiết bị đó; thiết bị mất cổng được gợi ý chuyển sang cổng mới.
/// Dữ liệu THỬ.
/// </summary>
public sealed class DiscoveryApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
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
            ["Engineering:WorkerEnabled"] = "false", ["Alarms:WorkerEnabled"] = "false", ["Trash:AutoPurge"] = "false",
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
        return r.StatusCode == HttpStatusCode.NoContent ? default : await r.Content.ReadFromJsonAsync<JsonElement>();
    }
    private HttpClient Collector(string token)
    {
        var c = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }
    private static async Task Beat(HttpClient col, object snapshot) =>
        Assert.Equal(HttpStatusCode.NoContent, (await col.PostAsJsonAsync("/api/v1/edge/heartbeats",
            new { reportedAt = DateTimeOffset.UtcNow, collectorVersion = "test", snapshot })).StatusCode);

    private static object Found(string port, int unit, int machineId, string? profile) => new
    {
        port, baudRate = 38400, parity = "None", stopBits = 1, unitId = unit, kind = profile is null ? "UNKNOWN_MODBUS" : "SENECA_Z8AI",
        profileCode = profile, machineId, firmware = profile is null ? (int?)null : 756, seenAt = DateTimeOffset.UtcNow,
    };

    [ClickHouseFact]
    public async Task PhatHien_Them_CauHinhCollector_TrungCong_MatCong_ChuyenCong()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var issued = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/source-identities", new IssueCredentialRequest("Máy trạm dò thử"))));
        var sid = issued.GetProperty("sourceIdentityId").GetGuid();
        var col = Collector(issued.GetProperty("token").GetString()!);

        // 1. Collector báo 2 thiết bị trên COM5: Z-8AI slave 1 và thiết bị Modbus lạ slave 2
        await Beat(col, new Dictionary<string, object?> { ["discovery.found"] = new[] { Found("COM5", 1, 0x0E02, "SENECA_Z8AI_R02"), Found("COM5", 2, 0x2201, null) } });
        var list = await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup/discoveries"));
        var mine = list.EnumerateArray().Where(x => x.GetProperty("sourceIdentityId").GetGuid() == sid).ToList();
        Assert.Equal(2, mine.Count);
        Assert.Equal(("COM5", 1, "SENECA_Z8AI_R02", "Máy trạm dò thử"), (mine[0].GetProperty("port").GetString(), mine[0].GetProperty("unitId").GetInt32(),
            mine[0].GetProperty("profileCode").GetString(), mine[0].GetProperty("collectorName").GetString()));

        // 2. Khách hàng không xem được
        var v = await User(fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await v.GetAsync($"/api/v1/projects/{p}/setup/discoveries")).StatusCode);

        // 3. "Thêm" – lưu thông số RS485 + máy thu thập (cổng chữ thường được chuẩn hóa)
        var bad = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/dataloggers",
            new AddDataloggerRequest("SENECA_Z8AI_R02", "Z8-DISC-X", "Trạm dò", null, new ConnectionInput("COLLECTOR", null, "cổng 5", 1, 38400, "NONE", 1, sid))));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        var dl = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/dataloggers",
            new AddDataloggerRequest("SENECA_Z8AI_R02", "Z8-DISC-1", "Trạm dò", null, new ConnectionInput("COLLECTOR", null, "com5", 1, 38400, "NONE", 1, sid)))));
        var dlId = dl.GetProperty("dataloggerId").GetGuid();
        Assert.Equal(JsonValueKind.Null, dl.GetProperty("collectorToken").ValueKind); // dự án đã có máy thu thập

        // Trùng cổng + slave trên cùng máy → từ chối
        var dup = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/dataloggers",
            new AddDataloggerRequest("SENECA_Z8AI_R02", "Z8-DISC-2", "Trạm dò", null, new ConnectionInput("COLLECTOR", null, "COM5", 1, 38400, "NONE", 1, sid))));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, dup.StatusCode);

        // 4. Đã khai → không còn trong danh sách phát hiện; thiết bị lạ vẫn còn
        list = await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup/discoveries"));
        var left = Assert.Single(list.EnumerateArray(), x => x.GetProperty("sourceIdentityId").GetGuid() == sid);
        Assert.Equal(2, left.GetProperty("unitId").GetInt32());

        // 5. Cấu hình collector có ngay thiết bị (chưa lắp cảm biến nào) với đúng khóa adapter Z-8AI đọc
        var cfg = await Ok(await col.GetAsync("/api/v1/edge/configuration"));
        var dev = Assert.Single(cfg.GetProperty("devices").EnumerateArray(), d => d.GetProperty("dataloggerId").GetGuid() == dlId);
        var cc = dev.GetProperty("connectionConfig");
        Assert.Equal(("RS485", "COM5", 38400, "None", 1, 1, 60), (dev.GetProperty("transport").GetString(), cc.GetProperty("port").GetString(),
            cc.GetProperty("baudRate").GetInt32(), cc.GetProperty("parity").GetString(), cc.GetProperty("stopBits").GetInt32(), cc.GetProperty("unitId").GetInt32(),
            cc.GetProperty("pollSeconds").GetInt32()));
        Assert.Equal(sid.ToString(), cc.GetProperty("sourceIdentityId").GetString());

        // Máy thu thập KHÁC của dự án không nhận thiết bị đã giao cho máy này
        var other = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/source-identities", new IssueCredentialRequest("Máy trạm khác"))));
        var cfg2 = await Ok(await Collector(other.GetProperty("token").GetString()!).GetAsync("/api/v1/edge/configuration"));
        Assert.DoesNotContain(cfg2.GetProperty("devices").EnumerateArray(), d => d.GetProperty("dataloggerId").GetGuid() == dlId);

        // 6. Rút cắm USB: COM5 mất, Z-8AI hiện ở COM6 → gợi ý chuyển cổng cho đúng datalogger
        await Beat(col, new Dictionary<string, object?>
        {
            ["discovery.found"] = new[] { Found("COM6", 1, 0x0E02, "SENECA_Z8AI_R02") },
            ["seneca-z8ai.Z8-DISC-1.comm"] = new { code = "PORT_NOT_FOUND", error = "Không có cổng COM5" },
        });
        list = await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup/discoveries"));
        var moved = Assert.Single(list.EnumerateArray(), x => x.GetProperty("sourceIdentityId").GetGuid() == sid);
        var lost = Assert.Single(moved.GetProperty("lost").EnumerateArray());
        Assert.Equal((dlId, "COM5", "PORT_NOT_FOUND"), (lost.GetProperty("dataloggerId").GetGuid(), lost.GetProperty("port").GetString(), lost.GetProperty("code").GetString()));

        await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/setup/dataloggers/{dlId}",
            new UpdateDataloggerRequest(null, null, null, new ConnectionInput("COLLECTOR", null, "COM6", 1, 38400, "NONE", 1, sid)))));
        list = await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup/discoveries"));
        Assert.DoesNotContain(list.EnumerateArray(), x => x.GetProperty("sourceIdentityId").GetGuid() == sid);
        cfg = await Ok(await col.GetAsync("/api/v1/edge/configuration"));
        Assert.Equal("COM6", cfg.GetProperty("devices").EnumerateArray().Single(d => d.GetProperty("dataloggerId").GetGuid() == dlId)
            .GetProperty("connectionConfig").GetProperty("port").GetString());

        // Sửa datalogger không gửi cổng (vd. chỉ đổi tên) → giữ nguyên thông số RS485
        await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/setup/dataloggers/{dlId}",
            new UpdateDataloggerRequest(null, "Trạm dò mới", null, new ConnectionInput("COLLECTOR")))));
        var view = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup"))).EnumerateArray().Single(x => x.GetProperty("dataloggerId").GetGuid() == dlId);
        Assert.Equal("COM6", view.GetProperty("connection").GetProperty("port").GetString());
    }
}
