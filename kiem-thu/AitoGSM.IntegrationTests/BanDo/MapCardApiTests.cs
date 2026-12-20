using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AitoGSM.IntegrationTests.BanDo;

/// <summary>
/// GD-v3 2.2 (hồ sơ giao diện v3 trang 21–23) – API ngăn chi tiết điểm, nhãn hồ, lớp bản vẽ nền: quyền như API bản đồ (404 đồng nhất),
/// không bịa số khi chưa có số đo / ngưỡng (không tô xanh giả). Dữ liệu HƯ CẤU.
/// </summary>
public sealed class MapCardApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private async Task<HttpClient> User(Account a)
    {
        var c = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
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
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    [PostgresFact]
    public async Task NganChiTiet_ChuaCoSoDo_KhongBiaSo_PhanQuyen404()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var code = "CARD-" + Guid.NewGuid().ToString("N")[..6];
        var pt = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/points", new CreatePointRequest(code, "Điểm thử ngăn chi tiết", "PIEZOMETER", null)))))
            .GetProperty("pointId").GetGuid();

        var v = await User(fx.Seed.Viewer);
        var c = await Ok(await v.GetAsync($"/api/v1/projects/{p}/map/points/{pt}/card"));
        Assert.Equal(code, c.GetProperty("point").GetProperty("code").GetString());
        Assert.Equal(JsonValueKind.Null, c.GetProperty("measurement").ValueKind);
        Assert.Equal(JsonValueKind.Null, c.GetProperty("value").ValueKind);
        Assert.Equal("NOT_CONFIGURED", c.GetProperty("alarm").GetProperty("state").GetString()); // không ngưỡng → không «Không vượt» giả
        Assert.Equal(JsonValueKind.Null, c.GetProperty("alarm").GetProperty("episodeId").ValueKind);
        Assert.False(c.GetProperty("alarm").GetProperty("awaitingAck").GetBoolean());
        Assert.Equal(0, c.GetProperty("thresholds").GetArrayLength());
        Assert.Equal(0, c.GetProperty("series").GetArrayLength());
        Assert.Equal("NO_DATA", c.GetProperty("freshness").GetProperty("state").GetString());
        Assert.Equal(JsonValueKind.Null, c.GetProperty("tipElevationM").ValueKind);
        Assert.Equal(JsonValueKind.Null, c.GetProperty("device").ValueKind);

        // Nhãn hồ: dự án chưa có điểm «Mực nước hồ» → null; lớp bản vẽ nền: chưa có ảnh nắn có hệ tọa độ → rỗng
        Assert.Equal(JsonValueKind.Null, (await Ok(await v.GetAsync($"/api/v1/projects/{p}/map/reservoir"))).GetProperty("reservoir").ValueKind);
        Assert.Equal(JsonValueKind.Array, (await Ok(await v.GetAsync($"/api/v1/projects/{p}/map/drawing-overlays"))).GetProperty("items").ValueKind);

        // Người ngoài dự án / điểm thuộc dự án khác → 404 đồng nhất
        var o = await User(fx.Seed.Outsider);
        foreach (var url in new[] { $"map/points/{pt}/card", "map/reservoir", "map/drawing-overlays" })
            Assert.Equal(HttpStatusCode.NotFound, (await o.GetAsync($"/api/v1/projects/{p}/{url}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.GetAsync($"/api/v1/projects/{fx.Seed.OtherProject}/map/points/{pt}/card")).StatusCode);
    }
}
