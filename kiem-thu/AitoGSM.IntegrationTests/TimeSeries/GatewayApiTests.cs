using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Api.Gateway;
using AitoGSM.Api.ThietLap;
using AitoGSM.Infrastructure.Engineering;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.Setup;
using AitoGSM.Infrastructure.TimeSeries;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.TimeSeries;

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

    /// <summary>RS-04: bản tin gateway gửi kèm token riêng của gateway (Authorization: Bearer).</summary>
    private async Task<HttpResponseMessage> Post(string path, string body, string? gatewayToken = null)
    {
        var c = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        if (gatewayToken is not null) c.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", gatewayToken);
        return await c.PostAsync(path, new StringContent(body, Encoding.UTF8, "application/json"));
    }

    /// <summary>RS-04: token gateway – quản trị xem trong cấu hình gateway (trang Kết nối) để cài vào thiết bị.</summary>
    private static async Task<string> GatewayToken(HttpClient admin, Guid project, Guid gatewayId)
    {
        var cfg = await Ok(await admin.GetAsync($"/api/v1/projects/{project}/gateways/{gatewayId}/config"));
        var t = cfg.GetProperty("ingestToken").GetString()!;
        Assert.True(t.Length >= 40);
        return t;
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
        var gt = await GatewayToken(a, p, gwId);

        // RS-04: chỉ biết mã gateway (không token / token sai) → 401, không lộ mật khẩu MQTT, không nhận số liệu / nhịp sống
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("/api/v1/gateway-ingestion/config", """{"gatewayId":"VBOXT"}""")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("/api/v1/gateway-ingestion/config", """{"gatewayId":"VBOXT"}""", gt + "x")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("/api/v1/gateway-ingestion/telemetry", Msg("VBOXT", token, 1, 5000))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("/api/v1/gateway-ingestion/heartbeat", """{"messageType":"heartbeat","gatewayId":"VBOXT"}""")).StatusCode);
        using (var anon = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") }))
        {
            var leak = await anon.GetAsync("/api/v1/gateway-ingestion/config?gatewayId=VBOXT");
            Assert.Equal(HttpStatusCode.Unauthorized, leak.StatusCode);
            Assert.DoesNotContain("password", await leak.Content.ReadAsStringAsync());
            // WECON Lua: GET đơn giản không đặt được header → token qua tham số
            Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync($"/api/v1/gateway-ingestion/config?gatewayId=VBOXT&token={Uri.EscapeDataString(gt)}")).StatusCode);
        }

        // 2. Gateway tải cấu hình do website điều khiển
        var cfg = await Ok(await Post("/api/v1/gateway-ingestion/config", """{"gatewayId":"VBOXT"}""", gt));
        Assert.True(cfg.GetProperty("mqtt").GetProperty("password").GetString()!.Length >= 24); // mật khẩu MQTT tự sinh, chỉ trong bản HTTPS cho gateway
        Assert.DoesNotContain("mqttPassword", cfg.GetRawText());
        // QĐ 25/11 đồng bộ thời gian: gateway nhận giờ máy chủ + múi giờ dự án (để tự hiệu chỉnh và đo đúng mốc)
        Assert.True(Math.Abs(cfg.GetProperty("serverEpoch").GetInt64() - DateTimeOffset.UtcNow.ToUnixTimeSeconds()) < 5);
        Assert.Equal(7 * 3600, cfg.GetProperty("tzOffsetSeconds").GetInt32());
        Assert.DoesNotContain("password", await (await a.GetAsync($"/api/v1/projects/{p}/gateways/{gwId}/config")).Content.ReadAsStringAsync()); // bản xem trên website không kèm mật khẩu MQTT
        Assert.Equal(("VBOXT", "DA-01", 60), (cfg.GetProperty("gatewayId").GetString(), cfg.GetProperty("projectId").GetString(), cfg.GetProperty("pollSeconds").GetInt32()));
        var dev = cfg.GetProperty("devices")[0];
        Assert.Equal(("Z8-GW-1", 1, "COM2"), (dev.GetProperty("deviceId").GetString(), dev.GetProperty("slaveId").GetInt32(), dev.GetProperty("port").GetString()));
        Assert.Equal(13, dev.GetProperty("blocks")[2].GetProperty("offset").GetInt32()); // thang đo 40014 → PDU 13
        Assert.EndsWith("/DA-01/ST01/VBOXT/telemetry", cfg.GetProperty("mqtt").GetProperty("telemetryTopic").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("/api/v1/gateway-ingestion/config", """{"gatewayId":"KHONG-CO"}""")).StatusCode);

        // 3. Bản tin: kênh 1 GOOD (12 mA), kênh 2 TIMEOUT (không gửi số)
        var r1 = await Ok(await Post("/api/v1/gateway-ingestion/telemetry", Msg("VBOXT", token, 1, 5000), gt));
        Assert.Equal(("ACCEPTED", 1), (r1.GetProperty("status").GetString(), r1.GetProperty("readings").GetInt32()));
        var dup = await Ok(await Post("/api/v1/gateway-ingestion/telemetry", Msg("VBOXT", token, 1, 5000, net: "4G"), gt)); // cùng messageId qua đường khác
        Assert.Equal("DUPLICATE", dup.GetProperty("status").GetString());
        var r3 = await Ok(await Post("/api/v1/gateway-ingestion/telemetry", Msg("VBOXT", token, 3, 5000), gt));
        Assert.Equal(2, r3.GetProperty("missing").GetProperty("from").GetInt64()); // T10: thiếu 2
        Assert.Equal(HttpStatusCode.Forbidden, (await Post("/api/v1/gateway-ingestion/telemetry", Msg("VBOXT", token, 4, 5000, project: "DA-02"), gt)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("/api/v1/gateway-ingestion/telemetry", Msg("KHONG-CO", token, 5, 5000))).StatusCode); // mã gateway không có
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("/api/v1/gateway-ingestion/telemetry", Msg("VBOXT", token, 6, 5000).Replace("\"sequence\":6", "\"sequence\":-6"), gt)).StatusCode);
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
        await Ok(await Post("/api/v1/gateway-ingestion/telemetry", Msg("VBOXT", token, 7, 5000), gt));
        await Task.Delay(EngineeringService.SettleDelay + TimeSpan.FromSeconds(3));
        using (var scope = _api.Services.CreateScope()) await scope.ServiceProvider.GetRequiredService<EngineeringService>().RunAutoAsync(default);
        lg = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup"))).EnumerateArray().Single(x => x.GetProperty("dataloggerId").GetGuid() == dlId);
        Assert.Equal(350, lg.GetProperty("sensors")[0].GetProperty("signals")[0].GetProperty("value").GetDouble(), 6);

        // 5. Heartbeat + sức khỏe: Tổng quan thấy Z-8AI đang đọc tốt qua gateway
        Assert.Equal(HttpStatusCode.OK, (await Post("/api/v1/gateway-ingestion/heartbeat",
            $$"""{"messageType":"heartbeat","gatewayId":"VBOXT","bootId":"B1","timestamp":"{{DateTimeOffset.UtcNow:O}}","gatewayToken":"{{token}}","queueLength":0}""", gt)).StatusCode);
        var ov = await Ok(await a.GetAsync($"/api/v1/projects/{p}/overview"));
        Assert.Equal("OK", ov.GetProperty("devices").EnumerateArray().Single(d => d.GetProperty("serial").GetString() == "Z8-GW-1").GetProperty("status").GetString());

        // 6. Website điều khiển chu kỳ đo/gửi → phiên bản cấu hình tăng
        var v = (await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/gateways/{gwId}",
            new UpdateGatewayRequest(null, null, 30, 30, null, [new ProfileSetting("P2", false, 2)], null))))).GetProperty("configVersion").GetInt32();
        var cfg2 = await Ok(await Post("/api/v1/gateway-ingestion/config", """{"gatewayId":"VBOXT"}""", gt));
        Assert.Equal((v, 30), (cfg2.GetProperty("configVersion").GetInt32(), cfg2.GetProperty("pollSeconds").GetInt32()));
        Assert.False(cfg2.GetProperty("profiles")[1].GetProperty("enabled").GetBoolean());

        // 7. Xóa gateway → không nhận bản tin; khôi phục → nhận lại
        var t = await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/trash", new TrashRequest("GATEWAY", gwId))));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("/api/v1/gateway-ingestion/telemetry", Msg("VBOXT", token, 8, 5000), gt)).StatusCode);
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/trash/{t.GetProperty("trashId").GetGuid()}/restore")));
        Assert.Equal(HttpStatusCode.Accepted, (await Post("/api/v1/gateway-ingestion/telemetry", Msg("VBOXT", token, 9, 5000), gt)).StatusCode);
    }

    /// <summary>
    /// ACE ADL-200A qua WECON (phương án B, duyệt 25/11): chu kỳ gateway ≥ 5 phút; ID logger 1–7, trùng ID khác cổng được; cấu hình gửi gateway có lệnh MEA +
    /// thời gian chờ chỉnh từ website; bản tin gửi NGUYÊN dòng MES → máy chủ đổi ra Hz / °C; tần số 0 và logger lỗi không ghi số; sức khỏe có thời gian đo.
    /// </summary>
    [ClickHouseFact]
    public async Task Ace_Adl200a_QuaWecon_DongMes_TanSoNhietDo_ThoiGianDo()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var gw = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/gateways", new CreateGatewayRequest("VBOXACE", "Gateway cụm ACE", "ST02"))));
        var gwId = gw.GetProperty("gatewayId").GetGuid();
        var url = $"/api/v1/projects/{p}/setup/dataloggers";
        // gateway mặc định chu kỳ 60 s → chưa được nối ACE
        var bad = await a.SendAsync(W(HttpMethod.Post, url, new AddDataloggerRequest("ACE_ADL200A_R01", "ADL-A1", "Cụm A", null, new ConnectionInput("WECON", gwId, "COM2", 1, 38400, "NONE", 1))));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        Assert.Contains("5 phút", await bad.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/gateways/{gwId}",
            new UpdateGatewayRequest(null, null, null, null, null, null, null, AceMeasureTimeoutMs: 1000)))).StatusCode);
        await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/gateways/{gwId}",
            new UpdateGatewayRequest(null, null, 300, null, null, null, null, AceMeasureTimeoutMs: 90_000, AceGapMs: 2_500))));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, url,
            new AddDataloggerRequest("ACE_ADL200A_R01", "ADL-A9", "Cụm A", null, new ConnectionInput("WECON", gwId, "COM2", 8, 38400, "NONE", 1))))).StatusCode); // ID 8
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, url,
            new AddDataloggerRequest("ACE_ADL200A_R01", "ADL-A8", "Cụm A", null, new ConnectionInput("COLLECTOR", null, "COM4", 8, 38400, "NONE", 1))))).StatusCode); // B1 26/11: được qua máy thu thập RS-485, nhưng ID vẫn 1–7
        await Ok(await a.SendAsync(W(HttpMethod.Post, url, new AddDataloggerRequest("ACE_ADL200A_R01", "ADL-A1", "Cụm A", null, new ConnectionInput("WECON", gwId, "COM2", 1, 38400, "NONE", 1)))));
        await Ok(await a.SendAsync(W(HttpMethod.Post, url, new AddDataloggerRequest("ACE_ADL200A_R01", "ADL-A2", "Cụm A", null, new ConnectionInput("WECON", gwId, "COM3", 1, 38400, "NONE", 1)))));
        // gateway đã có ACE → không cho hạ chu kỳ dưới 5 phút
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/gateways/{gwId}",
            new UpdateGatewayRequest(null, null, 60, null, null, null, null)))).StatusCode);

        var gt = await GatewayToken(a, p, gwId);
        var cfg = await Ok(await Post("/api/v1/gateway-ingestion/config", """{"gatewayId":"VBOXACE"}""", gt));
        Assert.Equal((300, 90_000, 2_500), (cfg.GetProperty("pollSeconds").GetInt32(), cfg.GetProperty("aceMeasureTimeoutMs").GetInt32(), cfg.GetProperty("aceGapMs").GetInt32()));
        var devs = cfg.GetProperty("devices").EnumerateArray().ToDictionary(d => d.GetProperty("deviceId").GetString()!);
        Assert.Equal(("ACE_ADL200A", "COM2", 1, 1, "MEA", 38400), (devs["ADL-A1"].GetProperty("deviceType").GetString(), devs["ADL-A1"].GetProperty("port").GetString(),
            devs["ADL-A1"].GetProperty("slaveId").GetInt32(), devs["ADL-A1"].GetProperty("controllerId").GetInt32(), devs["ADL-A1"].GetProperty("command").GetString(),
            devs["ADL-A1"].GetProperty("baudRate").GetInt32()));
        Assert.Equal("COM3", devs["ADL-A2"].GetProperty("port").GetString());

        // Bản tin: ADL-A1 kênh 1 có 2400,00 Hz + 3000 Ω; kênh 2 tần số 0 (không tín hiệu); ADL-A2 cùng ID 1 trên COM3 – hết thời gian chờ
        var ts = DateTimeOffset.UtcNow;
        var body = "{\"schemaVersion\":\"1.0\",\"messageType\":\"telemetry\",\"projectId\":\"DA-01\",\"stationId\":\"ST02\",\"gatewayId\":\"VBOXACE\",\"gatewayModel\":\"WECON-H-AG\","
            + "\"bootId\":\"B9\",\"sequence\":1,\"messageId\":\"VBOXACE-B9-1\",\"timestamp\":\"" + ts.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture)
            + "\",\"networkType\":\"4G\",\"transportProtocol\":\"HTTPS\",\"devices\":["
            + "{\"deviceId\":\"ADL-A1\",\"deviceType\":\"ACE_ADL200A\",\"port\":\"COM2\",\"slaveId\":1,\"communication\":{\"status\":\"GOOD\",\"errorCode\":null},\"measureMs\":28000,\"channels\":[],"
            + "\"lines\":[\"<<!01,01,MES:1,1,26/11/25,10:05:02,0000240000;\",\"<<!01,01,MES:1,5,26/11/25,10:05:02,0000003000;\",\"<<!01,01,MES:2,1,26/11/25,10:05:03,0000000000;\",\"<<!01,01,MES:3,2,26/11/25,10:05:04,0000012345;\"]},"
            + "{\"deviceId\":\"ADL-A2\",\"deviceType\":\"ACE_ADL200A\",\"port\":\"COM3\",\"slaveId\":1,\"communication\":{\"status\":\"ERROR\",\"errorCode\":\"TIMEOUT\"},\"measureMs\":90000,\"channels\":[],\"lines\":[]}]}";
        var r = await Ok(await Post("/api/v1/gateway-ingestion/telemetry", body, gt));
        Assert.Equal(("ACCEPTED", 2), (r.GetProperty("status").GetString(), r.GetProperty("readings").GetInt32())); // Hz + °C của kênh 1; kênh 2 và ADL-A2 không có số

        // số đọc thô của kênh 1 ADL-A1 (cùng cách kiểm như Z-8AI: trang Thiết lập, số mới nhất theo kênh)
        JsonElement chA = default;
        for (var i = 0; i < 40; i++)
        {
            var lg = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup"))).EnumerateArray().Single(x => x.GetProperty("serial").GetString() == "ADL-A1");
            chA = lg.GetProperty("channels").EnumerateArray().Single(c => c.GetProperty("code").GetString() == "1");
            if (chA.GetProperty("raw").EnumerateArray().Count(x => x.GetProperty("value").ValueKind == JsonValueKind.Number) == 2) break;
            await Task.Delay(500);
        }
        var raws = chA.GetProperty("raw").EnumerateArray().ToDictionary(x => x.GetProperty("dimension").GetString()!, x => x.GetProperty("value"));
        Assert.True(raws.ContainsKey("frequency") && raws["frequency"].ValueKind == JsonValueKind.Number, chA.GetRawText());
        Assert.Equal(2400.0, raws["frequency"].GetDouble(), 6);
        var ln = Math.Log(3000);
        Assert.Equal(1.0 / (1.4051e-3 + 2.369e-4 * ln + 1.019e-7 * ln * ln * ln) - 273.2, raws["temperature"].GetDouble(), 6); // ≈ 25 °C (thermistor 3 kΩ)

        using var scope = _api!.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var a1 = await db.Dataloggers.AsNoTracking().SingleAsync(d => d.SerialNumber == "ADL-A1");
        var gwRow = await db.Gateways.SingleAsync(x => x.GatewayId == gwId);
        var health = (await db.CollectorHealth.SingleAsync(h => h.SourceIdentityId == gwRow.SourceIdentityId)).Snapshot.RootElement;
        var c1 = health.GetProperty("gateway.ADL-A1.comm");
        Assert.Equal((28000, 4, 4, "COM2"), (c1.GetProperty("measureMs").GetInt32(), c1.GetProperty("lines").GetInt32(), c1.GetProperty("readings").GetInt32(), c1.GetProperty("port").GetString()));
        Assert.Equal("TIMEOUT", health.GetProperty("gateway.ADL-A2.comm").GetProperty("code").GetString());
        Assert.Contains(health.GetProperty("gateway.ADL-A1.channels").EnumerateArray(), x => x.GetProperty("state").GetString() == "NO_SIGNAL");
        // chủ dự án 25/11: datalogger dây rung mặc định chỉ lấy Hz + °C – điện áp kênh 3 không tạo chuỗi số liệu
        Assert.Contains(health.GetProperty("gateway.ADL-A1.channels").EnumerateArray(), x => x.GetProperty("state").GetString() == "NOT_SELECTED");
        Assert.Equal(["frequency", "temperature"], a1.ConnectionConfig!.RootElement.GetProperty("dimensions").EnumerateArray().Select(x => x.GetString()));
    }

    /// <summary>
    /// USR-M300 (QĐ 26/11/2026 – thay USR-M100, "cách 1"): Node-RED trên M300 tự đo, tự gửi qua đường gateway chung. Tạo M300 (mật khẩu MQTT lưu, luôn xem được),
    /// ADL-200A trên COM1 + Z-8AI trên COM2; một cổng một loại datalogger; M300 tải cấu hình HTTPS (thiết bị, cổng, ID, thang đo Z-8AI đọc theo 6 thanh ghi, MQTT kèm mật khẩu);
    /// một bản tin có cả ADL-200A (dòng MES) và Z-8AI (thanh ghi + thang đo) → Hz, °C, mA. Dữ liệu THỬ.
    /// </summary>
    [ClickHouseFact]
    public async Task UsrM300_NodeRed_Adl200aVaZ8Ai_HaiCong_CauHinhVaBanTin()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/gateways", new CreateGatewayRequest("M300X", "x", "ST05", "KHAC")))).StatusCode);
        var gw = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/gateways", new CreateGatewayRequest("M300A", "USR-M300 cụm A", "ST05", "USR-M300"))));
        var gwId = gw.GetProperty("gatewayId").GetGuid();
        Assert.Equal("USR-M300", gw.GetProperty("model").GetString());
        var pw = gw.GetProperty("mqttPassword").GetString()!;
        var row = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/gateways"))).EnumerateArray().Single(x => x.GetProperty("gatewayId").GetGuid() == gwId);
        Assert.False(row.GetProperty("config").TryGetProperty("mqttPassword", out _)); // C2: danh sách không chứa mật khẩu
        Assert.Equal(pw, (await Ok(await a.GetAsync($"/api/v1/projects/{p}/gateways/{gwId}/mqtt-password"))).GetProperty("mqttPassword").GetString()); // xem riêng, có nhật ký

        var url = $"/api/v1/projects/{p}/setup/dataloggers";
        await Ok(await a.SendAsync(W(HttpMethod.Post, url, new AddDataloggerRequest("ACE_ADL200A_R01", "M3-ADL1", "Cụm M3", null, new ConnectionInput("WECON", gwId, "COM1", 1, 38400, "NONE", 1)))));
        var z8 = await Ok(await a.SendAsync(W(HttpMethod.Post, url, new AddDataloggerRequest("SENECA_Z8AI_R02", "M3-Z8", "Cụm M3", null, new ConnectionInput("WECON", gwId, "COM2", 1, 38400, "NONE", 1)))));
        var bad = await a.SendAsync(W(HttpMethod.Post, url, new AddDataloggerRequest("SENECA_Z8AI_R02", "M3-Z9", "Cụm M3", null, new ConnectionInput("WECON", gwId, "COM1", 5, 38400, "NONE", 1))));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        Assert.Contains("mỗi cổng một loại", await bad.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, url,
            new AddDataloggerRequest("ACE_ADL200A_R01", "M3-ADL9", "Cụm M3", null, new ConnectionInput("WECON", gwId, "COM3", 2, 38400, "NONE", 1))))).StatusCode); // M300 chỉ COM1/COM2

        var gt = await GatewayToken(a, p, gwId);
        var cfg = await Ok(await Post("/api/v1/gateway-ingestion/config", """{"gatewayId":"M300A"}""", gt));
        Assert.Equal(("USR-M300", 300), (cfg.GetProperty("gatewayModel").GetString(), cfg.GetProperty("pollSeconds").GetInt32()));
        Assert.Equal(pw, cfg.GetProperty("mqtt").GetProperty("password").GetString());
        Assert.EndsWith("/ST05/M300A/telemetry", cfg.GetProperty("mqtt").GetProperty("telemetryTopic").GetString());
        Assert.False(cfg.TryGetProperty("profiles", out _)); // M300 tự chuyển Ethernet ↔ 4G
        var devs = cfg.GetProperty("devices").EnumerateArray().ToDictionary(d => d.GetProperty("deviceId").GetString()!);
        Assert.Equal(("ACE_ADL200A", "COM1", 1), (devs["M3-ADL1"].GetProperty("deviceType").GetString(), devs["M3-ADL1"].GetProperty("port").GetString(), devs["M3-ADL1"].GetProperty("slaveId").GetInt32()));
        Assert.Equal(("SENECA_Z8AI", "COM2", 6), (devs["M3-Z8"].GetProperty("deviceType").GetString(), devs["M3-Z8"].GetProperty("port").GetString(),
            devs["M3-Z8"].GetProperty("blocks").EnumerateArray().Single(b => b.GetProperty("name").GetString() == "scale").GetProperty("chunk").GetInt32()));

        var ts = DateTimeOffset.UtcNow;
        var body = "{\"schemaVersion\":\"1.0\",\"messageType\":\"telemetry\",\"projectId\":\"DA-01\",\"stationId\":\"ST05\",\"gatewayId\":\"M300A\",\"gatewayModel\":\"USR-M300\","
            + "\"bootId\":\"N1\",\"sequence\":1,\"messageId\":\"M300A-N1-1\",\"timestamp\":\"" + ts.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture)
            + "\",\"networkType\":\"ETHERNET\",\"transportProtocol\":\"HTTPS\",\"devices\":["
            + "{\"deviceId\":\"M3-ADL1\",\"deviceType\":\"ACE_ADL200A\",\"port\":\"COM1\",\"slaveId\":1,\"communication\":{\"status\":\"GOOD\",\"errorCode\":null},\"measureMs\":21000,\"channels\":[],"
            + "\"lines\":[\"<<!01,01,MES:1,1,26/11/26,10:00:02,0000240000;\",\"<<!01,01,MES:1,5,26/11/26,10:00:02,0000003000;\"]},"
            + "{\"deviceId\":\"M3-Z8\",\"deviceType\":\"SENECA_Z8AI\",\"slaveId\":1,\"communication\":{\"status\":\"GOOD\",\"errorCode\":null},\"status\":0,\"errors\":0,"
            + "\"channels\":[{\"channel\":1,\"register\":40003,\"raw\":5000,\"quality\":\"GOOD\",\"scale\":{\"ess\":4000,\"ees\":20000,\"nss\":0,\"nes\":10000,\"flags\":129}}]}]}";
        var r = await Ok(await Post("/api/v1/gateway-ingestion/telemetry", body, gt));
        Assert.Equal(("ACCEPTED", 3), (r.GetProperty("status").GetString(), r.GetProperty("readings").GetInt32())); // Hz + °C (ADL) + mA (Z-8AI)
        var events = await Ok(await a.GetAsync($"/api/v1/projects/{p}/gateways/{gwId}/events"));
        Assert.Contains(events.EnumerateArray(), e => e.GetProperty("code").GetString() == "CHANNEL_AUTO_MAPPED");
        var gw2 = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/gateways"))).EnumerateArray().Single(x => x.GetProperty("gatewayId").GetGuid() == gwId);
        Assert.Equal(("ETHERNET", "HTTPS"), (gw2.GetProperty("lastNetwork").GetString(), gw2.GetProperty("lastTransport").GetString()));

        // Chương trình Node-RED tải về: đã điền mã gateway + máy chủ, có lõi đo/gửi
        var flowRes = await a.GetAsync($"/api/v1/projects/{p}/gateways/{gwId}/node-red-flow");
        Assert.Equal(HttpStatusCode.OK, flowRes.StatusCode);
        var flow = JsonDocument.Parse(await flowRes.Content.ReadAsStringAsync()).RootElement;
        var tab = flow.EnumerateArray().Single(n => n.GetProperty("type").GetString() == "tab");
        Assert.Equal("M300A", tab.GetProperty("env")[0].GetProperty("value").GetString());
        Assert.StartsWith("https://", tab.GetProperty("env")[1].GetProperty("value").GetString());
        Assert.Equal(gt, tab.GetProperty("env")[2].GetProperty("value").GetString()); // RS-04: chương trình tải về có sẵn token gateway
        Assert.Contains("createEngine", flow.EnumerateArray().Single(n => n.GetProperty("type").GetString() == "function").GetProperty("initialize").GetString());
        var wecon = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/gateways", new CreateGatewayRequest("VBOXF", "x", "ST05"))));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.GetAsync($"/api/v1/projects/{p}/gateways/{wecon.GetProperty("gatewayId").GetGuid()}/node-red-flow")).StatusCode);
    }
    /// <summary>
    /// 27/11/2026: dự án "001" vào Thùng rác, gateway WECON của nó vẫn "active" → cầu nối MQTT tìm dự án bằng SingleAsync ném lỗi → ngắt / kết nối lại
    /// mỗi 15 giây, MỌI gateway mất đường MQTT. Danh sách gửi cấu hình phải bỏ gateway của dự án đã xóa, vẫn giữ gateway dự án khác.
    /// </summary>
    [ClickHouseFact]
    public async Task DuAnVaoThungRac_CauNoiMqttBoGatewayCuaNo_GatewayKhacVanCo()
    {
        var a = await User(fx.Seed.Admin);
        var keep = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/gateways", new CreateGatewayRequest("VBOXGIU", "Gateway giữ", "ST07"))))).GetProperty("gatewayId").GetGuid();
        var pr = await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/projects", new AitoGSM.Api.Access.CreateProjectRequest(fx.Seed.Customer, "XOA-GW", "Dự án sẽ xóa", "Asia/Ho_Chi_Minh"))));
        var pid = pr.GetProperty("projectId").GetGuid();
        var gone = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{pid}/gateways", new CreateGatewayRequest("VBOXXOA", "Gateway dự án xóa", "ST08"))))).GetProperty("gatewayId").GetGuid();
        await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/trash", new TrashRequest("PROJECT", pid))));
        using var scope = _api!.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var list = await AitoGSM.Infrastructure.Gateway.MqttGatewayBridge.ActiveGatewaysAsync(db, default);
        Assert.Contains(list, x => x.Gateway.GatewayId == keep);
        Assert.DoesNotContain(list, x => x.Gateway.GatewayId == gone);
        Assert.True(await db.Gateways.AnyAsync(x => x.GatewayId == gone && x.Status == "active")); // đúng tình huống: gateway vẫn "active" trong CSDL
    }

    // ===== USR-M100 (khôi phục 15/12/2026 – chủ dự án đã có M100 4G + ADL-200A)
    /// <summary>USR-M100 giả: nhận lệnh ở ".../comN/down", trả lời ở ".../comN/up" (cắt làm 2 mẩu như M100 gom gói) theo hàm <see cref="Reply"/>.</summary>
    private sealed class FakeM100 : AitoGSM.Infrastructure.Gateway.IGatewayMqtt
    {
        private Func<string, byte[], Task>? _h;
        public readonly List<string> Sent = [];
        public Func<string, string, string?> Reply = (_, _) => null;
        public bool Enabled => true;
        public bool Connected => true;
        public void OnRaw(Func<string, byte[], Task> handler) => _h = handler;
        public Task<string?> ProvisionAsync(string username, string password, string topicBase, CancellationToken ct) => Task.FromResult<string?>(null);
        public Task<string?> ProvisionAsync(string username, string password, System.Text.Json.Nodes.JsonArray acls, CancellationToken ct) => Task.FromResult<string?>(null);
        public Task PublishConfigAsync(string topicBase, System.Text.Json.Nodes.JsonObject config, CancellationToken ct) => Task.CompletedTask;
        public Task PublishRawAsync(string topic, byte[] payload, CancellationToken ct)
        {
            var cmd = Encoding.ASCII.GetString(payload).TrimEnd('\r');
            var port = topic.Split('/')[5];
            lock (Sent) Sent.Add($"{port} {cmd}");
            if (Reply(port, cmd) is { } r)
                _ = Task.Run(async () =>
                {
                    var b = Encoding.ASCII.GetBytes(r); var half = b.Length / 2;
                    var up = topic[..^"/down".Length] + "/up";
                    await Task.Delay(60); await _h!(up, b[..half]);
                    // RS-27: mẩu thứ hai cách 40 ms ĐỒNG BỘ trong cùng tác vụ – «await Task.Delay(40)» trên máy CI quá tải có lúc trễ > 1 s (= khoảng im lặng
                    // kết thúc phản hồi ADL) → phiên trao đổi chỉ nhận nửa dòng «<<!01,01,A», ACK chỉnh giờ bị coi là thiếu (CI PR #103, 22/12/2026)
                    Thread.Sleep(40); await _h!(up, b[half..]);
                });
            return Task.CompletedTask;
        }
        public int Count(string port, string cmd) { lock (Sent) return Sent.Count(x => x.StartsWith($"{port} ", StringComparison.Ordinal) && x.Contains($",{cmd}", StringComparison.Ordinal)); }
    }

    /// <summary>
    /// USR-M100 4G (QĐ 26/11/2026 – không có quyền Lua): máy chủ gửi lệnh ACE qua MQTT truyền trong suốt. Tạo gateway (mật khẩu MQTT trả MỘT LẦN, không lưu),
    /// chu kỳ ≥ 5 phút, chỉ ACE trên COM1/COM2; endpoint công khai từ chối M100; một chu kỳ: COM1 logger 1 lệch giờ → GDD/GTT → SDD/STT/SVE (ACK) → MEA → Hz + °C vào chuỗi;
    /// COM2 logger 1 trả NAK → hỏi lại 1 lần → lỗi NAK:04 ở trạng thái; chạy lại cùng mốc → không trùng, không chỉnh giờ lại.
    /// </summary>
    [ClickHouseFact]
    public async Task UsrM100_MayChuGuiLenh_DongBoGio_HoiLai_KhongTrung()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var gw = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/gateways", new CreateGatewayRequest("M100A", "USR-M100 cụm A", "ST05", "USR-M100"))));
        var gwId = gw.GetProperty("gatewayId").GetGuid();
        Assert.Equal("USR-M100", gw.GetProperty("model").GetString());
        Assert.True(gw.GetProperty("mqttPassword").GetString()!.Length >= 20);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/gateways", new CreateGatewayRequest("M100X", "x", "ST05", "KHAC")))).StatusCode);
        // chu kỳ < 5 phút bị từ chối; thời gian chờ ngắn nhất để kiểm thử nhanh
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/gateways/{gwId}",
            new UpdateGatewayRequest(null, null, 60, null, null, null, null)))).StatusCode);
        await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/gateways/{gwId}", new UpdateGatewayRequest(null, null, 300, null, null, null, null, AceMeasureTimeoutMs: 5_000, AceGapMs: 500))));

        var url = $"/api/v1/projects/{p}/setup/dataloggers";
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, url,
            new AddDataloggerRequest("ACE_ADL200A_R01", "M1-X", "Cụm M", null, new ConnectionInput("WECON", gwId, "COM3", 1, 38400, "NONE", 1))))).StatusCode); // M100 chỉ COM1/COM2
        var z8 = await a.SendAsync(W(HttpMethod.Post, url, new AddDataloggerRequest("SENECA_Z8AI_R02", "Z8-M1", "Cụm M", null, new ConnectionInput("WECON", gwId, "COM1", 1, 9600, "NONE", 1))));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, z8.StatusCode);
        Assert.Contains("chỉ dùng cho ACE", await z8.Content.ReadAsStringAsync()); // USR-M100 chỉ cho ACE ADL-200A
        await Ok(await a.SendAsync(W(HttpMethod.Post, url, new AddDataloggerRequest("ACE_ADL200A_R01", "M1-A", "Cụm M", null, new ConnectionInput("WECON", gwId, "COM1", 1, 38400, "NONE", 1)))));
        await Ok(await a.SendAsync(W(HttpMethod.Post, url, new AddDataloggerRequest("ACE_ADL200A_R01", "M1-B", "Cụm M", null, new ConnectionInput("WECON", gwId, "COM2", 1, 38400, "NONE", 1)))));

        // M100 không dùng endpoint công khai (không lộ / đổi mật khẩu qua mã gateway, không nhận bản tin giả)
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("/api/v1/gateway-ingestion/config", """{"gatewayId":"M100A"}""")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("/api/v1/gateway-ingestion/heartbeat", """{"gatewayId":"M100A"}""")).StatusCode);
        // thông số cài đặt hiện trên website: topic theo cổng, không có mật khẩu
        var set = JsonDocument.Parse(await (await a.GetAsync($"/api/v1/projects/{p}/gateways/{gwId}/config")).Content.ReadAsStringAsync()).RootElement;
        var ports = set.GetProperty("ports").EnumerateArray().ToDictionary(x => x.GetProperty("port").GetString()!);
        Assert.EndsWith("/ST05/M100A/com1/up", ports["COM1"].GetProperty("publishTopic").GetString());
        Assert.EndsWith("/ST05/M100A/com2/down", ports["COM2"].GetProperty("subscribeTopic").GetString());
        Assert.False(ports["COM1"].GetProperty("carryTopic").GetBoolean());
        Assert.Equal("M1-A", ports["COM1"].GetProperty("loggers")[0].GetProperty("serial").GetString());
        Assert.DoesNotContain(gw.GetProperty("mqttPassword").GetString()!, set.GetRawText()); // C2 (R04): phiếu cài đặt không bao giờ chứa mật khẩu
        using (var s0 = _api!.Services.CreateScope()) // C2 (R04, 19/12/2026): mật khẩu MQTT lưu MÃ HÓA (AES-GCM) – xem qua …/mqtt-password (có nhật ký)
        {
            var stored = (await s0.ServiceProvider.GetRequiredService<AitoDbContext>().Gateways.AsNoTracking()
                .SingleAsync(x => x.GatewayId == gwId)).Config.RootElement.GetProperty("mqttPassword").GetString()!;
            Assert.StartsWith(AitoGSM.Infrastructure.Gateway.MqttSecret.Prefix, stored);
            Assert.DoesNotContain(gw.GetProperty("mqttPassword").GetString()!, stored);
            Assert.Equal(gw.GetProperty("mqttPassword").GetString(), s0.ServiceProvider.GetRequiredService<AitoGSM.Infrastructure.Gateway.MqttSecret>().Unprotect(stored));
        }
        Assert.Equal(gw.GetProperty("mqttPassword").GetString(), (await Ok(await a.GetAsync($"/api/v1/projects/{p}/gateways/{gwId}/mqtt-password"))).GetProperty("mqttPassword").GetString());

        string tzName;
        using (var s1 = _api!.Services.CreateScope())
            tzName = (await s1.ServiceProvider.GetRequiredService<AitoDbContext>().Projects.AsNoTracking().SingleAsync(x => x.ProjectId == p)).Timezone;
        var zone = TimeZoneInfo.FindSystemTimeZoneById(tzName);
        string Local(string fmt) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone).ToString(fmt, System.Globalization.CultureInfo.InvariantCulture);
        var fake = new FakeM100
        {
            Reply = (port, cmd) => (port, cmd) switch
            {
                ("com1", ">>?1,1,GDD;") => "<<!01,01,GDD:20/01/01;\r\n",                               // logger COM1 lệch giờ nhiều năm
                ("com1", ">>?1,1,GTT;") => "<<!01,01,GTT:00:00:00;\r\n",
                ("com1", _) when cmd.Contains(",SDD:") || cmd.Contains(",STT:") || cmd.Contains(",SVE") => "<<!01,01,ACK;\r\n",
                ("com1", ">>?1,1,MEA;") => "<<!01,01,MES:01,1,26/11/26,10:05:02,0000240000;\r\n<<!01,01,MES:01,5,26/11/26,10:05:02,0000003000;\r\n",
                ("com2", ">>?1,1,GDD;") => $"<<!01,01,GDD:{Local("yy/MM/dd")};\r\n",                  // logger COM2 đúng giờ
                ("com2", ">>?1,1,GTT;") => $"<<!01,01,GTT:{Local("HH:mm:ss")};\r\n",
                ("com2", ">>?1,1,MEA;") => "<<!01,01,NAK:04;\r\n",
                _ => null,
            },
        };
        var poller = new AitoGSM.Infrastructure.Gateway.UsrM100Poller(_api!.Services.GetRequiredService<IServiceScopeFactory>(), fake, TimeProvider.System,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<AitoGSM.Infrastructure.Gateway.UsrM100Poller>.Instance);
        var mark = AitoGSM.Domain.Gateway.UsrM100.NextMark(DateTime.UtcNow, 300, zone).AddSeconds(-300);
        await poller.RunCycleAsync(gwId, mark, CancellationToken.None);

        Assert.Equal((1, 1, 1, 1, 1, 1), (fake.Count("com1", "GDD"), fake.Count("com1", "GTT"), fake.Count("com1", "SDD:"), fake.Count("com1", "STT:"), fake.Count("com1", "SVE"), fake.Count("com1", "MEA")));
        Assert.Equal((0, 2), (fake.Count("com2", "SDD:"), fake.Count("com2", "MEA"))); // đúng giờ → không chỉnh; NAK → hỏi lại 1 lần

        JsonElement chA = default;
        for (var i = 0; i < 40; i++)
        {
            var lg = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup"))).EnumerateArray().Single(x => x.GetProperty("serial").GetString() == "M1-A");
            chA = lg.GetProperty("channels").EnumerateArray().Single(c => c.GetProperty("code").GetString() == "1");
            if (chA.GetProperty("raw").EnumerateArray().Count(x => x.GetProperty("value").ValueKind == JsonValueKind.Number) == 2) break;
            await Task.Delay(500);
        }
        var raws = chA.GetProperty("raw").EnumerateArray().ToDictionary(x => x.GetProperty("dimension").GetString()!, x => x.GetProperty("value"));
        Assert.Equal(2400.0, raws["frequency"].GetDouble(), 6);
        Assert.InRange(raws["temperature"].GetDouble(), 24.5, 25.5);

        using (var scope = _api!.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            var gwRow = await db.Gateways.AsNoTracking().SingleAsync(x => x.GatewayId == gwId);
            Assert.NotNull(gwRow.LastSeenAt);
            var health = (await db.CollectorHealth.AsNoTracking().SingleAsync(h => h.SourceIdentityId == gwRow.SourceIdentityId)).Snapshot.RootElement;
            var cA = health.GetProperty("gateway.M1-A.comm");
            Assert.Equal(("COM1", 2), (cA.GetProperty("port").GetString(), cA.GetProperty("readings").GetInt32()));
            Assert.True(cA.GetProperty("measureMs").GetInt32() > 0);
            Assert.Equal("NAK:04", health.GetProperty("gateway.M1-B.comm").GetProperty("code").GetString());
            Assert.DoesNotContain(health.EnumerateObject(), x => x.Name.StartsWith("wecon.", StringComparison.Ordinal)); // N4: không còn khóa "wecon"
            Assert.True(Math.Abs(health.GetProperty("gateway.M1-B.clock").GetProperty("skewSeconds").GetDouble()) <= 2);
            var codes = await db.EdgeDiagnostics.AsNoTracking().Where(e => e.SourceIdentityId == gwRow.SourceIdentityId).Select(e => new { e.Code, e.DeviceSerial, e.Detail }).ToListAsync();
            var set1 = codes.Single(x => x.Code == "ACE_CLOCK_SET" && x.DeviceSerial == "M1-A").Detail!.RootElement.GetProperty("acks");
            Assert.True(set1.GetProperty("date").GetBoolean() && set1.GetProperty("time").GetBoolean() && set1.GetProperty("save").GetBoolean());
            Assert.Contains(codes, x => x.Code == "ACE_CLOCK_OK" && x.DeviceSerial == "M1-B");
        }

        // chạy lại CÙNG mốc (vd. khởi động lại giữa chừng) → cùng messageId = không ghi trùng; giờ đã đồng bộ trong ngày → không đọc giờ lại
        await poller.RunCycleAsync(gwId, mark, CancellationToken.None);
        Assert.Equal((1, 2, 1), (fake.Count("com1", "GDD"), fake.Count("com1", "MEA"), fake.Count("com1", "SDD:")));

        // tự dò ADL-200A (QĐ 15/12/2026): M100 giả chỉ trả lời GTT cho ID 1 trên cả 2 cổng → tìm thấy COM1·ID1 + COM2·ID1 (đã khai), ID 2–7 im lặng
        var disc = await poller.DiscoverAsync(gwId, CancellationToken.None);
        var found = disc["found"]!.AsArray().Select(n => (Port: n!["port"]!.GetValue<string>(), Id: n["id"]!.GetValue<int>(), Declared: n["declared"]!.GetValue<bool>())).ToList();
        Assert.Contains(("COM1", 1, true), found);
        Assert.DoesNotContain(found, f => f.Id > 1);
        Assert.True(fake.Count("com1", "GTT") >= 7); // đã hỏi đủ ID 1–7

        // N2 (R04): sự kiện kết nối từ Mosquitto ($SYS/broker/log/N) → gateway «Trực tuyến» ngay; ngắt → hết trực tuyến. Không lộ mật khẩu.
        var t1 = DateTimeOffset.UtcNow.AddSeconds(-5);
        using (var scope = _api!.Services.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<AitoGSM.Infrastructure.Gateway.GatewayService>();
            Assert.True(await svc.NotePresenceAsync(new AitoGSM.Domain.Gateway.MosquittoLogEvent(AitoGSM.Domain.Gateway.MosquittoLog.Connected, "M100A", $"gw-{gwId:N}", t1), CancellationToken.None));
            Assert.False(await svc.NotePresenceAsync(new AitoGSM.Domain.Gateway.MosquittoLogEvent(AitoGSM.Domain.Gateway.MosquittoLog.Connected, "la", "gw-00000000000000000000000000000000", t1), CancellationToken.None));
        }
        var row = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/gateways"))).EnumerateArray().Single(x => x.GetProperty("gatewayId").GetGuid() == gwId);
        Assert.True(row.GetProperty("mqttOnline").GetBoolean());
        Assert.False(row.TryGetProperty("mqttPassword", out _));
        using (var scope = _api!.Services.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<AitoGSM.Infrastructure.Gateway.GatewayService>();
            // ngắt kết nối chỉ biết mã client → tra theo mã gateway trong dự án
            Assert.True(await svc.NotePresenceAsync(new AitoGSM.Domain.Gateway.MosquittoLogEvent(AitoGSM.Domain.Gateway.MosquittoLog.Disconnected, "M100A", null, t1.AddSeconds(2)), CancellationToken.None));
        }
        row = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/gateways"))).EnumerateArray().Single(x => x.GetProperty("gatewayId").GetGuid() == gwId);
        Assert.False(row.GetProperty("mqttOnline").GetBoolean());
        Assert.Equal(JsonValueKind.String, row.GetProperty("mqttDisconnectedAt").ValueKind);
    }
}
