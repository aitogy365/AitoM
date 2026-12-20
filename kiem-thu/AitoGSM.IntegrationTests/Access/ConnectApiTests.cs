using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Access;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AitoGSM.IntegrationTests.Access;

/// <summary>Giai đoạn C (15/12/2026): Tổng quan nhẹ (/overview/health) theo quyền xem; Kết nối (/connect/info, /connect/devices) chỉ AITOGY.</summary>
public sealed class ConnectApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private async Task<HttpClient> LoginAs(Account a)
    {
        var c = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true, AllowAutoRedirect = false });
        c.DefaultRequestHeaders.Add(UserAuth.CsrfHeader, "1");
        var r = await c.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(a.Email, SeedData.Password));
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        return c;
    }

    [PostgresFact]
    public async Task TongQuan_TheoQuyenXem_KetNoi_ChiAitogy()
    {
        var admin = await LoginAs(fx.Seed.Admin);
        var h = JsonDocument.Parse(await admin.GetStringAsync("/api/v1/overview/health")).RootElement;
        Assert.Contains(h.GetProperty("projects").EnumerateArray(), p => p.GetProperty("projectId").GetGuid() == fx.Seed.Project);
        var info = JsonDocument.Parse(await admin.GetStringAsync("/api/v1/connect/info")).RootElement;
        Assert.StartsWith("https://", info.GetProperty("baseUrl").GetString());
        Assert.Equal(8883, info.GetProperty("mqtt").GetProperty("port").GetInt32());
        Assert.True(info.GetProperty("endpoints").GetArrayLength() >= 5);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1/connect/devices")).StatusCode);

        var viewer = await LoginAs(fx.Seed.Viewer);
        var hv = JsonDocument.Parse(await viewer.GetStringAsync("/api/v1/overview/health")).RootElement;
        Assert.All(hv.GetProperty("projects").EnumerateArray(), p => Assert.Equal(0, p.GetProperty("gateways").GetInt32())); // khách không thấy thiết bị
        Assert.DoesNotContain(hv.GetProperty("projects").EnumerateArray(), p => p.GetProperty("projectId").GetGuid() == fx.Seed.OtherProject);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync("/api/v1/connect/info")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync("/api/v1/connect/devices")).StatusCode);
    }

    /// <summary>GD-v3 2.1: Tổng quan theo dự án đang chọn (?projectId=) + bản tin trạng thái PDF tải trực tiếp; dự án không được xem → 404.</summary>
    [PostgresFact]
    public async Task TongQuan_TheoDuAn_VaBanTinPdf()
    {
        var viewer = await LoginAs(fx.Seed.Viewer);
        var h = JsonDocument.Parse(await viewer.GetStringAsync($"/api/v1/overview/health?projectId={fx.Seed.Project}")).RootElement;
        var rows = h.GetProperty("projects").EnumerateArray().ToList();
        Assert.Single(rows);
        Assert.Equal(fx.Seed.Project, rows[0].GetProperty("projectId").GetGuid());
        Assert.True(rows[0].TryGetProperty("sensorsWithRule", out _));
        Assert.DoesNotContain("Bình thường", rows[0].GetProperty("statusLabel").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await viewer.GetAsync($"/api/v1/overview/health?projectId={fx.Seed.OtherProject}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await viewer.GetAsync($"/api/v1/alarms/open?projectId={fx.Seed.OtherProject}")).StatusCode);

        var pdf = await viewer.GetAsync($"/api/v1/overview/bulletin.pdf?projectId={fx.Seed.Project}");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        var bytes = await pdf.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/v1/overview/bulletin.pdf?lang=en")).StatusCode);
    }

    [PostgresFact]
    public async Task LuongTongQuan_MoiDuAnDuocXem_SSE()
    {
        var viewer = await LoginAs(fx.Seed.Viewer);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var res = await viewer.GetAsync("/api/v1/stream", HttpCompletionOption.ResponseHeadersRead, cts.Token);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("text/event-stream", res.Content.Headers.ContentType?.MediaType);
        using var reader = new StreamReader(await res.Content.ReadAsStreamAsync(cts.Token));
        Assert.Equal("retry: 3000", await reader.ReadLineAsync(cts.Token));
        Assert.Equal("event: hello", await reader.ReadLineAsync(cts.Token));
        var anon = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/stream", HttpCompletionOption.ResponseHeadersRead)).StatusCode);
    }
}
