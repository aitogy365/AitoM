using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Api.Gateway;
using AitoMonitoring.Api.ThietLap;
using AitoMonitoring.Infrastructure.Engineering;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.Infrastructure.Setup;
using AitoMonitoring.Infrastructure.TimeSeries;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoMonitoring.IntegrationTests.TimeSeries;

/// <summary>
/// WECON H-AG R03 đầu-cuối qua HTTPS (P3/P4) với PostgreSQL + ClickHouse THẬT. MQTT (P1/P2) dùng CHUNG GatewayService nên logic được kiểm ở đây;
/// kết nối Mosquitto/TLS phải nghiệm thu trên hạ tầng thật. Dữ liệu là THỬ (không phải số đo thật).
/// </summary>
public sealed class GatewayApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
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

    private static string Msg(string gw, string token, long seq, int n, string? project = "DA-01", string net = "ETHERNET") => $$$"""
    {"schemaVersion":"1.0","messageType":"telemetry","projectId":"{{{project}}}","stationId":"ST01","gatewayId":"{{{gw}}}","gatewayModel":"WECON-H-AG",
     "bootId":"B1","sequence":{{{seq}}},"messageId":"{{{gw}}}-B1-{{{seq}}}","timestamp":"{{{DateTimeOffset.UtcNow:yyyy-MM-ddTHH:mm:ss.fffZ}}}",
     "networkType":"{{{net}}}","transportProtocol":"HTTPS","gatewayToken":"{{{token}}}",
     "devices":[{"deviceId":"Z8-GW-1","deviceType":"SENECA_Z8AI","slaveId":1,"communication":{"status":"GOOD","errorCode":null},"status":0,"errors":0,
       "channels":[{"channel":1,"register":40003,"raw":{{{n}}},"quality":"GOOD","scale":{"ess":4000,"ees":20000,"nss":0,"nes":10000,"flags":129}},
                   {"channel":2,"register":40004,"raw":null,"quality":"TIMEOUT"}]}]}
    """;

    private async Task<HttpResponseMessage> Post(string path, string body)
    {
        var c = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        return await c.PostAsync(path, new StringContent(body, Encoding.UTF8, "application/json"));
    }

    [ClickHouseFact]
    public async Task Wecon_Https_DauCuoi_TuNoiKenh_ChongTrung_ThieuSoThuTu_LapCamBien_SucKhoe()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        // 1. Gateway + mã kết nối riêng; Z-8AI nối qua gateway (COM2, slave 1)
        var gw = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/gateways", new CreateGatewayRequest("VBOXT", "Gateway thử", "ST01"))));
        Assert.False(gw.TryGetProperty("token", out _)); // QĐ 25/11: không còn mã kết nối
        const string token = "truong-cu-bi-bo-qua"; // trường gatewayToken cũ (nếu script cũ còn gửi) bị bỏ qua và không lưu
        var gwId = gw.GetProperty("gatewayId").GetGuid();
        var dl = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/dataloggers",
            new AddDataloggerRequest("SENECA_Z8AI_R02", "Z8-GW-1", "Trạm gateway", null, new ConnectionInput("WECON", gwId, "COM2", 1, 9600, "NONE", 1)))));
        var dlId = dl.GetProperty("dataloggerId").GetGuid();

        // 2. Gateway tải cấu hình do website điều khiển
        var cfg = await Ok(await Post("/api/v1/gateway-ingestion/config", """{"gatewayId":"VBOXT"}"""));
        Assert.True(cfg.GetProperty("mqtt").GetProperty("password").GetString()!.Length >= 24); // mật khẩu MQTT tự sinh, chỉ trong bản HTTPS cho gateway
        Assert.DoesNotContain("mqttPassword", cfg.GetRawText());
        // QĐ 25/11 đồng bộ thời gian: gateway nhận giờ máy chủ + múi giờ dự án (để tự hiệu chỉnh và đo đúng mốc)
        Assert.True(Math.Abs(cfg.GetProperty("serverEpoch").GetInt64() - DateTimeOffset.UtcNow.ToUnixTimeSeconds()) < 5);
        Assert.Equal(7 * 3600, cfg.GetProperty("tzOffsetSeconds").GetInt32());
        Assert.DoesNotContain("password", await (await a.GetAsync($"/api/v1/projects/{p}/gateways/{gwId}/config")).Content.ReadAsStringAsync()); // bản xem trên website không kèm
        Assert.Equal(("VBOXT", "DA-01", 60), (cfg.GetProperty("gatewayId").GetString(), cfg.GetProperty("projectId").GetString(), cfg.GetProperty("pollSeconds").GetInt32()));
        var dev = cfg.GetProperty("devices")[0];
        Assert.Equal(("Z8-GW-1", 1, "COM2"), (dev.GetProperty("deviceId").GetString(), dev.GetProperty("slaveId").GetInt32(), dev.GetProperty("port").GetString()));
        Assert.Equal(13, dev.GetProperty("blocks")[2].GetProperty("offset").GetInt32()); // thang đo 40014 → PDU 13
        Assert.EndsWith("/DA-01/ST01/VBOXT/telemetry", cfg.GetProperty("mqtt").GetProperty("telemetryTopic").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("/api/v1/gateway-ingestion/config", """{"gatewayId":"KHONG-CO"}""")).StatusCode);

        // 3. Bản tin: kênh 1 GOOD (12 mA), kênh 2 TIMEOUT (không gửi số)
        var r1 = await Ok(await Post("/api/v1/gateway-ingestion/telemetry", Msg("VBOXT", token, 1, 5000)));
        Assert.Equal(("ACCEPTED", 1), (r1.GetProperty("status").GetString(), r1.GetProperty("readings").GetInt32()));
        var dup = await Ok(await Post("/api/v1/gateway-ingestion/telemetry", Msg("VBOXT", token, 1, 5000, net: "4G"))); // cùng messageId qua đường khác
        Assert.Equal("DUPLICATE", dup.GetProperty("status").GetString());
        var r3 = await Ok(await Post("/api/v1/gateway-ingestion/telemetry", Msg("VBOXT", token, 3, 5000)));
        Assert.Equal(2, r3.GetProperty("missing").GetProperty("from").GetInt64()); // T10: thiếu 2
        Assert.Equal(HttpStatusCode.Forbidden, (await Post("/api/v1/gateway-ingestion/telemetry", Msg("VBOXT", token, 4, 5000, project: "DA-02"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("/api/v1/gateway-ingestion/telemetry", Msg("KHONG-CO", token, 5, 5000))).StatusCode); // mã gateway không có
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("/api/v1/gateway-ingestion/telemetry", Msg("VBOXT", token, 6, 5000).Replace("\"sequence\":6", "\"sequence\":-6"))).StatusCode);
        var events = await Ok(await a.GetAsync($"/api/v1/projects/{p}/gateways/{gwId}/events"));
        Assert.Contains(events.EnumerateArray(), e => e.GetProperty("code").GetString() == "MISSING_SEQUENCE");
        Assert.Contains(events.EnumerateArray(), e => e.GetProperty("code").GetString() == "CHANNEL_AUTO_MAPPED");

        // bản tin gốc lưu KHÔNG kèm mã kết nối
        using (var scope = _api!.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            var arts = await db.RawArtifacts.AsNoTracking().Where(x => x.Adapter == "WECON_HAG_R03").ToListAsync();
            Assert.NotEmpty(arts);
            Assert.All(arts, x => Assert.DoesNotContain(token, Encoding.UTF8.GetString(x.Content)));
        }

        // 4. Kênh 1 tự nối, đọc ra 12 mA → lắp cảm biến 4–20 mA 0–700 kPa → 350 kPa
        JsonElement lg = default;
        for (var i = 0; i < 40; i++)
        {
            lg = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup"))).EnumerateArray().Single(x => x.GetProperty("dataloggerId").GetGuid() == dlId);
            var raw = lg.GetProperty("channels").EnumerateArray().Single(c => c.GetProperty("code").GetString() == "1").GetProperty("raw");
            if (raw.GetArrayLength() > 0 && raw[0].GetProperty("value").ValueKind == JsonValueKind.Number) break;
            await Task.Delay(500);
        }
        var ch1 = lg.GetProperty("channels").EnumerateArray().Single(c => c.GetProperty("code").GetString() == "1");
        Assert.Equal(12.0, ch1.GetProperty("raw")[0].GetProperty("value").GetDouble(), 6);
        Assert.Equal(0, lg.GetProperty("channels").EnumerateArray().Single(c => c.GetProperty("code").GetString() == "2").GetProperty("raw").GetArrayLength());
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/dataloggers/{dlId}/sensors", new
        {
            name = "GW-PZ1", sensorType = "MA_SENSOR", quantity = "PRESSURE", unit = "kPa", method = "ANALOG_CURRENT_4_20", serial = "SN-GW1", rangeMin = 0, rangeMax = 700,
            lat = 21.0285, lon = 105.8542, elevation = (double?)null,
            signals = new[] { new { code = "", channelId = ch1.GetProperty("channelId").GetGuid(), coefficients = new Dictionary<string, double>(), direction = ">", yellow = 400, orange = 500, red = 600 } },
        })));
        await Ok(await Post("/api/v1/gateway-ingestion/telemetry", Msg("VBOXT", token, 7, 5000)));
        await Task.Delay(EngineeringService.SettleDelay + TimeSpan.FromSeconds(3));
        using (var scope = _api.Services.CreateScope()) await scope.ServiceProvider.GetRequiredService<EngineeringService>().RunAutoAsync(default);
        lg = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup"))).EnumerateArray().Single(x => x.GetProperty("dataloggerId").GetGuid() == dlId);
        Assert.Equal(350, lg.GetProperty("sensors")[0].GetProperty("signals")[0].GetProperty("value").GetDouble(), 6);

        // 5. Heartbeat + sức khỏe: Tổng quan thấy Z-8AI đang đọc tốt qua gateway
        Assert.Equal(HttpStatusCode.OK, (await Post("/api/v1/gateway-ingestion/heartbeat",
            $$"""{"messageType":"heartbeat","gatewayId":"VBOXT","bootId":"B1","timestamp":"{{DateTimeOffset.UtcNow:O}}","gatewayToken":"{{token}}","queueLength":0}""")).StatusCode);
        var ov = await Ok(await a.GetAsync($"/api/v1/projects/{p}/overview"));
        Assert.Equal("OK", ov.GetProperty("devices").EnumerateArray().Single(d => d.GetProperty("serial").GetString() == "Z8-GW-1").GetProperty("status").GetString());

        // 6. Website điều khiển chu kỳ đo/gửi → phiên bản cấu hình tăng
        var v = (await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/gateways/{gwId}",
            new UpdateGatewayRequest(null, null, 30, 30, null, [new ProfileSetting("P2", false, 2)], null))))).GetProperty("configVersion").GetInt32();
        var cfg2 = await Ok(await Post("/api/v1/gateway-ingestion/config", """{"gatewayId":"VBOXT"}"""));
        Assert.Equal((v, 30), (cfg2.GetProperty("configVersion").GetInt32(), cfg2.GetProperty("pollSeconds").GetInt32()));
        Assert.False(cfg2.GetProperty("profiles")[1].GetProperty("enabled").GetBoolean());

        // 7. Xóa gateway → không nhận bản tin; khôi phục → nhận lại
        var t = await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/trash", new TrashRequest("GATEWAY", gwId))));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("/api/v1/gateway-ingestion/telemetry", Msg("VBOXT", token, 8, 5000))).StatusCode);
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/trash/{t.GetProperty("trashId").GetGuid()}/restore")));
        Assert.Equal(HttpStatusCode.Accepted, (await Post("/api/v1/gateway-ingestion/telemetry", Msg("VBOXT", token, 9, 5000))).StatusCode);
    }
}
