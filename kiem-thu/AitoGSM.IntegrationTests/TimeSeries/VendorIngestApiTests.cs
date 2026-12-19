using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Api.Gateway;
using AitoGSM.Domain.Gateway;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.TimeSeries;

/// <summary>
/// G0–G2 đầu-cuối (Thiết kế "Kênh truyền dữ liệu" 15/12/2026, chủ dự án duyệt): thiết bị của hãng đẩy HTTP mở về máy chủ với PostgreSQL + ClickHouse THẬT.
/// MQTT "…/data" dùng CHUNG GatewayService.ProcessVendorAsync nên logic được kiểm ở đây; kết nối Mosquitto/TLS nghiệm thu trên hạ tầng thật.
/// Dữ liệu là THỬ (không phải số đo thật).
/// </summary>
public sealed class VendorIngestApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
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
    private async Task<HttpResponseMessage> Push(string path, string body, string? token, string contentType = "application/json")
    {
        var c = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var req = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(body, Encoding.UTF8, contentType) };
        if (token is not null) req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return await c.SendAsync(req);
    }

    [ClickHouseFact]
    public async Task ThietBiHang_HttpMo_Hoc_LapMau_XuLyLai_ChongTrung_CachLy_TokenUrl()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        // 1. Tạo thiết bị chung → phiếu cài đặt: MQTT 5 trường + HTTP URL/token do hệ thống sinh
        var created = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/vendor-gateways", new CreateVendorGatewayRequest("GEN01", "Logger hãng thử", "ST09"))));
        var gwId = created.GetProperty("gatewayId").GetGuid();
        var sheet = created.GetProperty("sheet");
        Assert.EndsWith("/ST09/GEN01/data", sheet.GetProperty("mqtt").GetProperty("topic").GetString());
        // B1/C2 (16/12, 19/12): phiếu cài đặt KHÔNG chứa mật khẩu – xem qua GET …/mqtt-password (quyền quản trị, có nhật ký)
        Assert.Equal("(ẩn – bấm Xem)", sheet.GetProperty("mqtt").GetProperty("password").GetString());
        Assert.True((await Ok(await a.GetAsync($"/api/v1/projects/{p}/gateways/{gwId}/mqtt-password"))).GetProperty("mqttPassword").GetString()!.Length >= 24);
        var token = sheet.GetProperty("http").GetProperty("token").GetString()!;
        Assert.True(token.Length >= 40);
        Assert.Equal(JsonValueKind.Null, sheet.GetProperty("http").GetProperty("urlWithToken").ValueKind); // token trong URL mặc định TẮT
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/vendor-gateways",
            new CreateVendorGatewayRequest("GEN02", "Thử", "ST09", "aitomonitoring/x")))).StatusCode); // topic tùy chỉnh không được đè không gian hệ thống

        // 2. Xác thực: thiếu / sai token / sai mã → 401 như nhau; đường nhận diện bằng mã (WECON) không nhận gateway GENERIC
        const string m1 = """{"ts":"2026-12-15 09:00:00","CH1":812.4,"T1":25.1,"rssi":-71}""";
        Assert.Equal(HttpStatusCode.Unauthorized, (await Push("/api/v1/ingest/GEN01", m1, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Push("/api/v1/ingest/GEN01", m1, "sai")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Push("/api/v1/ingest/KHONGCO", m1, token)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Push("/api/v1/gateway-ingestion/heartbeat", """{"gatewayId":"GEN01"}""", null)).StatusCode);

        // 3. Chưa có mẫu → LEARNING: giữ bản tin, học trường (không tạo số liệu)
        var learn0 = await Ok(await Push("/api/v1/ingest/GEN01", m1, token));
        Assert.Equal("LEARNING", learn0.GetProperty("status").GetString());
        var learn = await Ok(await a.GetAsync($"/api/v1/projects/{p}/vendor-gateways/{gwId}/learn"));
        var disc = learn.GetProperty("sample").GetProperty("discovery");
        Assert.Equal("JSON", disc.GetProperty("format").GetString());
        Assert.Equal("ts", disc.GetProperty("suggestedTimeField").GetString());
        Assert.Contains(disc.GetProperty("fields").EnumerateArray(), f => f.GetProperty("field").GetString() == "CH1" && f.GetProperty("numeric").GetBoolean());
        Assert.Equal(1, learn.GetProperty("pending").GetInt32());

        // 4. Mẫu sai → 422; mẫu đúng → lưu và xử lý lại ngay bản tin đang chờ (2 giá trị)
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/vendor-gateways/{gwId}/template", new VendorTemplate()))).StatusCode);
        var tpl = new VendorTemplate(TimeField: "ts", Fields: [new VendorField("CH1", "1", "frequency", "Hz"), new VendorField("T1", "1", "temperature", "°C")]);
        var saved = await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/vendor-gateways/{gwId}/template", tpl)));
        Assert.Equal((1, 2, 0), (saved.GetProperty("reprocessed").GetInt32(), saved.GetProperty("readings").GetInt32(), saved.GetProperty("stillPending").GetInt32()));

        // 5. Gửi lại đúng bản tin → DUPLICATE; bản tin mới → ACCEPTED, trường chưa gán được liệt kê
        Assert.Equal("DUPLICATE", (await Ok(await Push("/api/v1/ingest/GEN01", m1, token))).GetProperty("status").GetString());
        var r2 = await Ok(await Push("/api/v1/ingest/GEN01", """{"ts":"2026-12-15 10:00:00","CH1":813.0,"T1":25.2,"rssi":-70}""", token));
        Assert.Equal(("ACCEPTED", 2), (r2.GetProperty("status").GetString(), r2.GetProperty("readings").GetInt32()));
        Assert.Contains(r2.GetProperty("unmapped").EnumerateArray(), x => x.GetString() == "rssi");

        // 6. Bản tin hỏng → 400 QUARANTINED, bản gốc vẫn được giữ trong kho
        var bad = await Push("/api/v1/ingest/GEN01", "{\"CH1\":", token);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Contains("QUARANTINED", await bad.Content.ReadAsStringAsync());
        using (var scope = _api!.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            var arts = await db.RawArtifacts.AsNoTracking().Where(x => x.Adapter == "VENDOR_PAYLOAD").ToListAsync();
            Assert.Equal(3, arts.Count);
            Assert.Single(arts, x => x.ParseStatus == "QUARANTINED");
        }

        // 7. Token trong URL: tắt → 401; bật theo thiết bị → nhận
        const string m3 = """{"ts":"2026-12-15 11:00:00","CH1":814.0,"T1":25.3}""";
        Assert.Equal(HttpStatusCode.Unauthorized, (await Push($"/api/v1/ingest/GEN01/{token}", m3, null)).StatusCode);
        await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/vendor-gateways/{gwId}/options", new VendorOptionsRequest(null, true, null))));
        Assert.Equal(HttpStatusCode.Accepted, (await Push($"/api/v1/ingest/GEN01/{token}", m3, null)).StatusCode);

        // 8. Cấp lại token → token cũ hết hiệu lực ngay
        var newToken = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/vendor-gateways/{gwId}/token")))).GetProperty("token").GetString()!;
        Assert.Equal(HttpStatusCode.Unauthorized, (await Push("/api/v1/ingest/GEN01", m3.Replace("11:00", "12:00"), token)).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await Push("/api/v1/ingest/GEN01", m3.Replace("11:00", "12:00"), newToken)).StatusCode);

        // 9. Trang Thiết lập thấy datalogger của thiết bị chung ở trạm ST09, kênh 1 có số đọc thô mới nhất (Hz) – lắp cảm biến dây rung lên được
        JsonElement lg = default;
        for (var i = 0; i < 40; i++)
        {
            var all = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup"))).EnumerateArray().ToList();
            lg = all.SingleOrDefault(x => x.GetProperty("serial").GetString() == "GEN01");
            if (lg.ValueKind == JsonValueKind.Object)
            {
                var raw = lg.GetProperty("channels").EnumerateArray().Single(c => c.GetProperty("code").GetString() == "1").GetProperty("raw");
                if (raw.EnumerateArray().Any(r => r.GetProperty("value").ValueKind == JsonValueKind.Number && r.GetProperty("unit").GetString() == "Hz")) break;
            }
            await Task.Delay(500);
        }
        Assert.Equal(JsonValueKind.Object, lg.ValueKind);
        var hz = lg.GetProperty("channels").EnumerateArray().Single(c => c.GetProperty("code").GetString() == "1").GetProperty("raw").EnumerateArray()
            .Single(r => r.GetProperty("unit").GetString() == "Hz");
        Assert.Equal(814.0, hz.GetProperty("value").GetDouble(), 6);
    }
}
