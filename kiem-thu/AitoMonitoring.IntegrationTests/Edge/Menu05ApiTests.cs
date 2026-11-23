using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Contracts.Edge;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AitoMonitoring.IntegrationTests.Edge;

/// <summary>Menu 05 – luồng khai báo thiết bị đến khi collector nhận được cấu hình (REQ-STA-001…007, 013). Dữ liệu HƯ CẤU.</summary>
public sealed class Menu05ApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private async Task<HttpClient> User(Account a)
    {
        var c = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(a.Email, SeedData.Password)))).StatusCode);
        return c;
    }
    private static HttpRequestMessage W(HttpMethod m, string url, object? body = null)
    {
        var r = new HttpRequestMessage(m, url);
        if (body is not null) r.Content = JsonContent.Create(body);
        r.Headers.Add(UserAuth.CsrfHeader, "1");
        return r;
    }
    private static async Task<Guid> Id(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        var j = await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        return j.TryGetProperty("id", out var id) ? id.GetGuid() : j.TryGetProperty("sourceIdentityId", out var s) ? s.GetGuid() : j.GetProperty("quantityId").GetGuid();
    }
    private static string U() => Guid.NewGuid().ToString("N")[..6];

    [PostgresFact]
    public async Task LuongKhaiBao_DenCauHinhCollector()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        // Trạm
        var station = (await (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/stations", new CreateStationRequest("TR-" + U(), "Trạm thử")))).Content.ReadFromJsonAsync<StationDto>())!.StationId;
        // Thiết bị + gán trạm + kênh
        var serial = "Z8-" + U();
        var logger = await Id(await a.SendAsync(W(HttpMethod.Post, "/api/v1/dataloggers", new CreateDataloggerRequest("Seneca", "Z-8AI", serial, null))));
        await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/stations/{station}/device-assignments", new AssignDeviceRequest("DATALOGGER", logger, DateTimeOffset.UtcNow.AddMinutes(-5), "Lắp thử"))));
        var ch1 = await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/dataloggers/{logger}/channels", new CreateChannelRequest("1", "AI"))));
        // Danh tính collector (token một lần)
        var issued = await (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/source-identities", new IssueCredentialRequest("Collector trạm thử")))).Content.ReadFromJsonAsync<IssuedCredentialDto>();
        // Đại lượng: đơn vị chưa đăng ký / sai thứ nguyên bị từ chối
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, "/api/v1/quantities", new CreateQuantityRequest("dong-" + U(), "current", "uA")))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, "/api/v1/quantities", new CreateQuantityRequest("dong-" + U(), "current", "V")))).StatusCode);
        var qcode = "dong-dien-" + U();
        await Id(await a.SendAsync(W(HttpMethod.Post, "/api/v1/quantities", new CreateQuantityRequest(qcode, "current", "mA"))));
        Assert.Equal(HttpStatusCode.Conflict, (await a.SendAsync(W(HttpMethod.Post, "/api/v1/quantities", new CreateQuantityRequest(qcode, "current", "mA")))).StatusCode);
        var meas = await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/measurements", new CreateMeasurementRequest("PZ-" + U() + ".mA", qcode, null))));
        // Nối kênh → phép đo
        var link = new CreateSignalLinkRequest(issued!.SourceIdentityId, ch1, meas, DateTimeOffset.UtcNow.AddMinutes(-1), "Nối kênh thử");
        await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/signal-links", link)));
        Assert.Equal(HttpStatusCode.Conflict, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/signal-links", link))).StatusCode); // trùng kênh+thứ nguyên

        // Danh sách đọc
        var loggers = (await a.GetFromJsonAsync<List<DataloggerDto>>("/api/v1/dataloggers"))!;
        var dl = loggers.Single(x => x.DataloggerId == logger);
        Assert.Equal((station, p), (dl.StationId!.Value, dl.ProjectId!.Value));
        Assert.Equal("1", Assert.Single(dl.Channels).ChannelCode);
        var links = (await a.GetFromJsonAsync<List<SignalLinkDto>>($"/api/v1/projects/{p}/signal-links"))!;
        Assert.Contains(links, l => l.ChannelId == ch1 && l.MeasurementId == meas && l.DataloggerSerial == serial);
        Assert.Contains((await a.GetFromJsonAsync<List<SourceIdentityDto>>($"/api/v1/projects/{p}/source-identities"))!, s => s.SourceIdentityId == issued.SourceIdentityId);
        Assert.Contains((await a.GetFromJsonAsync<List<MeasurementDto>>($"/api/v1/projects/{p}/measurements"))!, m => m.MeasurementId == meas && m.CanonicalUnit == "mA");

        // Collector dùng token vừa cấp nhận đúng thiết bị/kênh/ánh xạ
        var m = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        m.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", issued.Token);
        var cfg = (await m.GetFromJsonAsync<EdgeConfiguration>("/api/v1/edge/configuration"))!;
        Assert.Contains(cfg.Devices, d => d.SerialNumber == serial);
        var sig = Assert.Single(cfg.Signals);
        Assert.Equal((ch1, "current", "mA"), (sig.ChannelId!.Value, sig.Dimension, sig.CanonicalUnit));
    }

    [PostgresFact] // Kênh của thiết bị chưa gán vào trạm thuộc dự án → không nối được (chống chéo dự án)
    public async Task KenhNgoaiDuAn_KhongNoiDuoc()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var logger = await Id(await a.SendAsync(W(HttpMethod.Post, "/api/v1/dataloggers", new CreateDataloggerRequest("Seneca", "Z-8AI", "Z8-" + U(), null))));
        var ch = await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/dataloggers/{logger}/channels", new CreateChannelRequest("1", null))));
        var r = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/signal-links",
            new CreateSignalLinkRequest(fx.Seed.Identity, ch, fx.Seed.Measurement, DateTimeOffset.UtcNow, "thử")));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        Assert.Contains("chưa được gán vào trạm", await r.Content.ReadAsStringAsync());
    }

    [PostgresFact] // REQ-ARC-002 / REQ-SYS-010: khách hàng không gọi được API Menu 05
    public async Task Viewer_KhongDungMenu05()
    {
        var v = await User(fx.Seed.Viewer);
        foreach (var url in new[] { "/api/v1/dataloggers", "/api/v1/quantities", "/api/v1/units", $"/api/v1/projects/{fx.Seed.Project}/signal-links",
                     $"/api/v1/projects/{fx.Seed.Project}/source-identities", $"/api/v1/projects/{fx.Seed.Project}/measurements" })
            Assert.Equal(HttpStatusCode.Forbidden, (await v.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await v.SendAsync(W(HttpMethod.Post, "/api/v1/quantities", new CreateQuantityRequest("x", "current", "mA")))).StatusCode);
    }
}
