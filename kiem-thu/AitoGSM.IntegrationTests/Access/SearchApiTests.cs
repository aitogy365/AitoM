using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AitoGSM.IntegrationTests.Access;

/// <summary>
/// GD-3 (hồ sơ giao diện v3 – khung 12): Tìm nhanh cảm biến, điểm đo, dự án – chỉ trong dữ liệu được phép xem; gõ ≥ 2 ký tự.
/// </summary>
public sealed class SearchApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private AitoApiFactory _api = null!;
    public Task InitializeAsync() { _api = new AitoApiFactory(fx.ConnectionString); return Task.CompletedTask; }
    public async Task DisposeAsync() => await _api.DisposeAsync();

    private async Task<HttpClient> User(Account a)
    {
        var c = _api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        var r = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new LoginRequest(a.Email, SeedData.Password)) };
        r.Headers.Add(UserAuth.CsrfHeader, "1");
        Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(r)).StatusCode);
        return c;
    }
    private static IEnumerable<string> Codes(JsonElement j, string group) => j.GetProperty(group).EnumerateArray().Select(x => x.GetProperty("code").GetString()!);

    [Fact]
    public async Task TimNhanh_TheoQuyenXem()
    {
        var admin = await User(fx.Seed.Admin);
        var viewer = await User(fx.Seed.Viewer);
        var outsider = await User(fx.Seed.Outsider);

        var a = await admin.GetFromJsonAsync<JsonElement>("/api/v1/search?q=da-");
        Assert.Contains("DA-01", Codes(a, "projects"));
        Assert.Contains("DA-KH2", Codes(a, "projects")); // AITOGY thấy mọi dự án

        var v = await viewer.GetFromJsonAsync<JsonElement>("/api/v1/search?q=da-");
        Assert.Contains("DA-01", Codes(v, "projects"));
        Assert.DoesNotContain("DA-KH2", Codes(v, "projects")); // dự án của khách hàng khác
        Assert.Contains("PZ-HC-01.freq", Codes(await viewer.GetFromJsonAsync<JsonElement>("/api/v1/search?q=pz-hc"), "sensors"));

        var o = await outsider.GetFromJsonAsync<JsonElement>("/api/v1/search?q=pz-hc");
        Assert.Empty(Codes(o, "sensors"));

        // < 2 ký tự: không tìm (trả nhóm rỗng)
        var one = await admin.GetFromJsonAsync<JsonElement>("/api/v1/search?q=d");
        Assert.Empty(Codes(one, "projects"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") })
            .GetAsync("/api/v1/search?q=da")).StatusCode);
    }
}
