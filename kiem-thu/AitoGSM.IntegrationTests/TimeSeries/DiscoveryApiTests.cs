using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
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
/// QĐ 24/11 điểm 4 (tự dò) + QĐ 25/11 (bỏ "mã kết nối", quản lý theo serial): collector tự sinh khóa máy, tự đăng ký (chưa gán – cấu hình rỗng),
/// báo thiết bị dò thấy trong heartbeat → website liệt kê → "Gán vào"/"Thêm" → máy nhận danh tính dự án và cấu hình có thiết bị.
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
    /// <summary>Máy thu thập như bản thật: khóa tự sinh 32 byte base64url + tên máy.</summary>
    private HttpClient NewMachine(string hostname)
    {
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var c = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
        c.DefaultRequestHeaders.Add("X-Aito-Machine", hostname);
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
    private static async Task<JsonElement> Cfg(HttpClient m) => await Ok(await m.GetAsync("/api/v1/edge/configuration"));
    private static async Task<List<JsonElement>> Disc(HttpClient a, Guid p, string host) =>
        (await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup/discoveries"))).EnumerateArray().Where(x => x.GetProperty("collectorName").GetString() == host).ToList();

    [ClickHouseFact]
    public async Task MayTuDangKy_PhatHien_GanVaoDatalogger_ThemMoi_MatCong_ChuyenDuAn()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;

        // 0. Datalogger đã khai TRƯỚC, chưa có cổng (như Z-8AI 12356 thật) – không cấp mã nào
        var dl = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/dataloggers",
            new AddDataloggerRequest("SENECA_Z8AI_R02", "Z8-DISC-1", "Trạm dò", null, new ConnectionInput("COLLECTOR")))));
        var dlId = dl.GetProperty("dataloggerId").GetGuid();
        Assert.False(dl.TryGetProperty("collectorToken", out _));

        // 1. Máy mới tự đăng ký: chưa gán → cấu hình rỗng
        var m1 = NewMachine("PC-TRAM-THU");
        var c0 = await Cfg(m1);
        Assert.Equal((Guid.Empty, 0), (c0.GetProperty("projectId").GetGuid(), c0.GetProperty("devices").GetArrayLength()));
        await Beat(m1, new Dictionary<string, object?> { ["discovery.found"] = new[] { Found("COM5", 1, 0x0E02, "SENECA_Z8AI_R02"), Found("COM5", 2, 0x2201, null) } });

        // 2. Website: hai thiết bị, máy chưa gán; Z-8AI gợi ý gán vào datalogger chưa có cổng
        var list = await Disc(a, p, "PC-TRAM-THU");
        Assert.Equal(2, list.Count);
        Assert.Equal(JsonValueKind.Null, list[0].GetProperty("projectCode").ValueKind);
        var hint = Assert.Single(list[0].GetProperty("lost").EnumerateArray());
        Assert.Equal((dlId, "NO_PORT"), (hint.GetProperty("dataloggerId").GetGuid(), hint.GetProperty("code").GetString()));
        Assert.Empty(list[1].GetProperty("lost").EnumerateArray()); // thiết bị lạ: không gợi ý
        var machineId = list[0].GetProperty("machineId").GetGuid();
        var v = await User(fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await v.GetAsync($"/api/v1/projects/{p}/setup/discoveries")).StatusCode);

        // 3. "Gán vào Z8-DISC-1" → máy thuộc dự án, cấu hình có thiết bị với đúng thông số RS485
        await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/setup/dataloggers/{dlId}",
            new UpdateDataloggerRequest(null, null, null, new ConnectionInput("COLLECTOR", null, "com5", 1, 38400, "NONE", 1, MachineId: machineId)))));
        var c1 = await Cfg(m1);
        Assert.Equal(p, c1.GetProperty("projectId").GetGuid());
        var cc = Assert.Single(c1.GetProperty("devices").EnumerateArray(), d => d.GetProperty("dataloggerId").GetGuid() == dlId).GetProperty("connectionConfig");
        Assert.Equal(("COM5", 38400, "None", 1, 1), (cc.GetProperty("port").GetString(), cc.GetProperty("baudRate").GetInt32(), cc.GetProperty("parity").GetString(),
            cc.GetProperty("stopBits").GetInt32(), cc.GetProperty("unitId").GetInt32()));
        list = await Disc(a, p, "PC-TRAM-THU");
        var left = Assert.Single(list);
        Assert.Equal((2, "DA-01"), (left.GetProperty("unitId").GetInt32(), left.GetProperty("projectCode").GetString()));

        // Trùng cổng + slave trên cùng máy → từ chối
        var dup = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/dataloggers",
            new AddDataloggerRequest("SENECA_Z8AI_R02", "Z8-DISC-9", "Trạm dò", null, new ConnectionInput("COLLECTOR", null, "COM5", 1, 38400, "NONE", 1, MachineId: machineId))));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, dup.StatusCode);

        // 4. Máy thứ hai: "Thêm" datalogger mới ngay từ thiết bị dò thấy; máy 1 không nhận thiết bị của máy 2
        var m2 = NewMachine("PC-TRAM-HAI");
        await Beat(m2, new Dictionary<string, object?> { ["discovery.found"] = new[] { Found("COM3", 1, 0x0E02, "SENECA_Z8AI_R02") } });
        var m2Id = Assert.Single(await Disc(a, p, "PC-TRAM-HAI")).GetProperty("machineId").GetGuid();
        var dl2 = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/dataloggers",
            new AddDataloggerRequest("SENECA_Z8AI_R02", "Z8-DISC-2", "Trạm hai", null, new ConnectionInput("COLLECTOR", null, "COM3", 1, 38400, "NONE", 1, MachineId: m2Id)))))).GetProperty("dataloggerId").GetGuid();
        Assert.Contains((await Cfg(m2)).GetProperty("devices").EnumerateArray(), d => d.GetProperty("dataloggerId").GetGuid() == dl2);
        Assert.DoesNotContain((await Cfg(m1)).GetProperty("devices").EnumerateArray(), d => d.GetProperty("dataloggerId").GetGuid() == dl2);

        // 5. Rút cắm USB: COM5 mất, Z-8AI hiện ở COM6 → gợi ý gán lại đúng datalogger → cấu hình đổi cổng
        await Beat(m1, new Dictionary<string, object?>
        {
            ["discovery.found"] = new[] { Found("COM6", 1, 0x0E02, "SENECA_Z8AI_R02") },
            ["seneca-z8ai.Z8-DISC-1.comm"] = new { code = "PORT_NOT_FOUND", error = "Không có cổng COM5" },
        });
        var moved = Assert.Single(await Disc(a, p, "PC-TRAM-THU"));
        var lost = Assert.Single(moved.GetProperty("lost").EnumerateArray(), l => l.GetProperty("dataloggerId").GetGuid() == dlId);
        Assert.Equal(("COM5", "PORT_NOT_FOUND"), (lost.GetProperty("port").GetString(), lost.GetProperty("code").GetString()));
        await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/setup/dataloggers/{dlId}",
            new UpdateDataloggerRequest(null, null, null, new ConnectionInput("COLLECTOR", null, "COM6", 1, 38400, "NONE", 1, MachineId: machineId)))));
        Assert.Equal("COM6", (await Cfg(m1)).GetProperty("devices").EnumerateArray().Single(d => d.GetProperty("dataloggerId").GetGuid() == dlId)
            .GetProperty("connectionConfig").GetProperty("port").GetString());
        // Sửa datalogger không gửi cổng → giữ nguyên thông số RS485
        await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/setup/dataloggers/{dlId}",
            new UpdateDataloggerRequest(null, "Trạm dò mới", null, new ConnectionInput("COLLECTOR")))));
        var view = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup"))).EnumerateArray().Single(x => x.GetProperty("dataloggerId").GetGuid() == dlId);
        Assert.Equal("COM6", view.GetProperty("connection").GetProperty("port").GetString());

        // 6. Máy 2 phục vụ THÊM dự án khác (một máy – nhiều dự án, chủ dự án 28/11/2026): Thêm datalogger ở DA-02 bằng máy 2 → máy 2 đọc cả
        //    thiết bị DA-02 lẫn DA-01 (trước 28/11: máy chuyển hẳn sang DA-02, DA-01 mất số liệu)
        var other = fx.Seed.OtherProject;
        var dl3 = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{other}/setup/dataloggers",
            new AddDataloggerRequest("SENECA_Z8AI_R02", "Z8-DISC-3", "Trạm khác", null, new ConnectionInput("COLLECTOR", null, "COM3", 2, 38400, "NONE", 1, MachineId: m2Id)))))).GetProperty("dataloggerId").GetGuid();
        var c2 = await Cfg(m2);
        Assert.Equal(p, c2.GetProperty("projectId").GetGuid());                                              // dự án chính giữ nguyên
        Assert.Equal(new[] { p, other }.Order(), c2.GetProperty("projects").EnumerateArray().Select(x => x.GetProperty("projectId").GetGuid()).Order());
        Assert.Contains(c2.GetProperty("devices").EnumerateArray(), d => d.GetProperty("dataloggerId").GetGuid() == dl2);
        Assert.Contains(c2.GetProperty("devices").EnumerateArray(), d => d.GetProperty("dataloggerId").GetGuid() == dl3);
    }
}
