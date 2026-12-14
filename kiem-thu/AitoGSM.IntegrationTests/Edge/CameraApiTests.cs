using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.IntegrationTests.Infrastructure;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoMonitoring.IntegrationTests.Edge;

/// <summary>
/// AitoCamera R04 – API trên PostgreSQL thật (CAM_001): AT-04 không có bộ kết nối → báo đúng, không kết quả giả; AT-08 không lưu VERIFIED khi chưa thấy hình;
/// AT-09 một Camera nhiều cảm biến, bỏ liên kết không xóa Camera; AT-10 Camera không cảm biến khai theo vị trí; AT-20 chặn khác dự án / khách không thao tác /
/// API nội bộ MediaMTX không đi qua proxy; không endpoint nào trả bí mật. Dữ liệu HƯ CẤU.
/// </summary>
public sealed class CameraApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private AitoApiFactory _api = null!;

    public Task InitializeAsync()
    {
        _api = new AitoApiFactory(fx.ConnectionString, new Dictionary<string, string>
        {
            ["Engineering:WorkerEnabled"] = "false", ["Alarms:WorkerEnabled"] = "false", ["DamSafe:AlertWorker"] = "false", ["Camera:Worker"] = "false",
            ["Camera:InternalSecret"] = "kiem-thu-bi-mat-noi-bo-0123456789",
        });
        return Task.CompletedTask;
    }
    public async Task DisposeAsync() => await _api.DisposeAsync();

    private async Task<HttpClient> User(Account a)
    {
        var c = _api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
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
        var t = await r.Content.ReadAsStringAsync();
        return t.Length == 0 ? default : JsonDocument.Parse(t).RootElement.Clone();
    }
    private static async Task<string> Code(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString()!;

    private async Task<Guid> NewPoint(HttpClient a, string code) =>
        (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/points", new { code, name = "Điểm " + code, pointType = "PIEZOMETER", structureElement = (string?)null }))))
        .GetProperty("pointId").GetGuid();

    [Fact]
    public async Task Camera_EndToEnd_WithoutDevice()
    {
        var p = fx.Seed.Project; var admin = await User(fx.Seed.Admin);

        // AT-04: không có bộ kết nối công trường → mã lỗi đúng, không tạo phiên tìm / kết quả giả
        var d = await admin.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/cameras/discovery", new { machineId = (Guid?)null }));
        Assert.Equal(HttpStatusCode.Conflict, d.StatusCode); Assert.Equal("DISCOVERY_CONNECTOR_MISSING", await Code(d));
        using (var scope = _api.Services.CreateScope()) Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<AitoDbContext>().CameraDiscoverySessions.CountAsync(s => s.ProjectId == p));
        var t = await Ok(await admin.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/cameras/tests", new { manualHost = "192.168.1.64" })));
        Assert.Equal("DISCOVERY_CONNECTOR_MISSING", t.GetProperty("errorCode").GetString()); Assert.Equal("FAILED", t.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, t.GetProperty("preview").ValueKind);

        // AT-08: lưu kèm lần kiểm tra không tồn tại / chưa thấy hình → từ chối; khai báo nháp → UNVERIFIED (không bao giờ VERIFIED khi chưa có khung hình)
        var bad = await admin.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/cameras", new { testId = Guid.NewGuid(), displayName = "Giả" }));
        Assert.Equal(HttpStatusCode.NotFound, bad.StatusCode);
        var p1 = await NewPoint(admin, "CAM-P1"); var p2 = await NewPoint(admin, "CAM-P2");
        var cam = (await Ok(await admin.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/cameras",
            new { displayName = "Camera cửa nhận nước", brand = "HIKVISION", linkPointIds = new[] { p1, p2 }, locationPointId = p1, transportKind = "CELLULAR" })))).GetProperty("cameraId").GetGuid();
        // AT-10: Camera không cảm biến, theo tọa độ
        var cam2 = (await Ok(await admin.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/cameras",
            new { displayName = "Camera toàn cảnh", latitude = 21.03, longitude = 105.85 })))).GetProperty("cameraId").GetGuid();

        var list = await Ok(await admin.GetAsync($"/api/v1/projects/{p}/cameras"));
        var c1 = list.EnumerateArray().Single(x => x.GetProperty("cameraId").GetGuid() == cam);
        Assert.Equal("UNVERIFIED", c1.GetProperty("status").GetString());
        Assert.Equal(2, c1.GetProperty("links").GetArrayLength());
        Assert.Equal(0, list.EnumerateArray().Single(x => x.GetProperty("cameraId").GetGuid() == cam2).GetProperty("links").GetArrayLength());
        var raw = list.GetRawText();
        Assert.DoesNotContain("password", raw, StringComparison.OrdinalIgnoreCase); Assert.DoesNotContain("rtsp://", raw, StringComparison.OrdinalIgnoreCase);

        // chưa kiểm chứng → không cấp phiên xem
        var v = await admin.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/cameras/{cam}/view-sessions", new { quality = "sub" }));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, v.StatusCode);

        // AT-09: theo cảm biến; bỏ liên kết p1 → Camera còn, vẫn gắn p2
        Assert.Single((await Ok(await admin.GetAsync($"/api/v1/projects/{p}/points/{p2}/cameras"))).EnumerateArray());
        await Ok(await admin.SendAsync(W(HttpMethod.Delete, $"/api/v1/projects/{p}/cameras/{cam}/links/{p1}")));
        var after = (await Ok(await admin.GetAsync($"/api/v1/projects/{p}/cameras"))).EnumerateArray().Single(x => x.GetProperty("cameraId").GetGuid() == cam);
        Assert.Equal(1, after.GetProperty("links").GetArrayLength());

        // AT-20: khách hàng chỉ xem – không thêm / sửa / xóa / tìm; người ngoài không thấy dự án
        var viewer = await User(fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync($"/api/v1/projects/{p}/cameras")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/cameras", new { displayName = "X" }))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.SendAsync(W(HttpMethod.Delete, $"/api/v1/projects/{p}/cameras/{cam}"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/cameras/discovery", new { }))).StatusCode);
        var outsider = await User(fx.Seed.Outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/v1/projects/{p}/cameras")).StatusCode);
        // khác dự án: liên kết điểm của dự án này vào Camera dự án khác / đọc camera qua dự án khác → 404
        Assert.Equal(HttpStatusCode.NotFound, (await admin.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.OtherProject}/cameras/{cam}/links", new { pointId = p2 }))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/cameras", new { displayName = "Y", linkPointIds = new[] { Guid.NewGuid() } }))).StatusCode);

        // tài khoản đám mây: chỉ máy chủ HTTPS chính thức (chống SSRF), không trả lại khóa
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/cameras/cloud-accounts",
            new { provider = "IMOU", appId = "a", appSecret = "s", endpoint = "http://169.254.169.254/latest" }))).StatusCode);

        // API nội bộ MediaMTX: yêu cầu đi qua proxy → 404; vé lạ → 401; mật khẩu nội bộ đúng → 204
        var mtx = _api.CreateClient();
        var fwd = new HttpRequestMessage(HttpMethod.Post, "/api/v1/internal/mediamtx/auth") { Content = JsonContent.Create(new { action = "api", user = "aito-api", password = "kiem-thu-bi-mat-noi-bo-0123456789" }) };
        fwd.Headers.Add("X-Forwarded-For", "8.8.8.8");
        Assert.Equal(HttpStatusCode.NotFound, (await mtx.SendAsync(fwd)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await mtx.PostAsJsonAsync("/api/v1/internal/mediamtx/auth", new { action = "read", path = "cabc", query = "t=khong-co" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await mtx.PostAsJsonAsync("/api/v1/internal/mediamtx/auth", new { action = "api", user = "aito-api", password = "kiem-thu-bi-mat-noi-bo-0123456789" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await mtx.PostAsJsonAsync("/api/v1/internal/mediamtx/auth", new { action = "publish", path = "x" })).StatusCode);

        // máy thu thập không có khóa máy → 401 (không lộ việc)
        Assert.Equal(HttpStatusCode.Unauthorized, (await mtx.GetAsync("/api/v1/edge/camera/poll")).StatusCode);

        // xóa Camera: liên kết đi theo; điểm đo (cảm biến) còn nguyên; nhật ký ghi đủ thao tác, không bí mật
        await Ok(await admin.SendAsync(W(HttpMethod.Delete, $"/api/v1/projects/{p}/cameras/{cam}")));
        using (var scope = _api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            Assert.False(await db.CameraSensorLinks.AnyAsync(l => l.CameraId == cam));
            Assert.True(await db.MonitoringPoints.AnyAsync(x => x.PointId == p2));
            var acts = await db.CameraAudits.Where(a => a.ProjectId == p).Select(a => a.Action).ToListAsync();
            Assert.Contains("CREATE", acts); Assert.Contains("UNLINK", acts); Assert.Contains("DELETE", acts);
            // nhật ký bất biến
            await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM cam.audit"));
        }
    }
}
