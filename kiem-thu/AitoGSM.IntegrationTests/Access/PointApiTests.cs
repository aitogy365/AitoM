using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AitoMonitoring.IntegrationTests.Access;

/// <summary>Menu 03 – Điểm quan trắc (REQ-PNT-001/003/005/006/008). Dữ liệu HƯ CẤU.</summary>
public sealed class PointApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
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
    private static async Task<Guid> Id(HttpResponseMessage r, string prop = "id")
    {
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty(prop).GetGuid();
    }
    private static string U() => Guid.NewGuid().ToString("N")[..6];

    [PostgresFact]
    public async Task ThayCamBien_GiuIdDiem_LichSuDayDu()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var point = await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/points", new CreatePointRequest("PZ-" + U(), "Áp kế thử", "PIEZOMETER", "Thân đập"))), "pointId");
        var s1 = await Id(await a.SendAsync(W(HttpMethod.Post, "/api/v1/sensors", new CreateSensorRequest("BGK", "4500SV/SVR", "S1-" + U()))));
        var s2 = await Id(await a.SendAsync(W(HttpMethod.Post, "/api/v1/sensors", new CreateSensorRequest("BGK", "4500SV/SVR", "S2-" + U()))));
        var t1 = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var t2 = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
        var i1 = await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/sensors/{s1}/installations", new InstallRequest(point, null, t1, "Lắp ban đầu"))));
        // Tháo trước thời điểm lắp → từ chối
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/installations/{i1}/end", new EndInstallationRequest(t1.AddDays(-1), "sai")))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/installations/{i1}/end", new EndInstallationRequest(t2, "Cảm biến hỏng")))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/installations/{i1}/end", new EndInstallationRequest(t2.AddDays(1), "lần 2")))).StatusCode);
        await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/sensors/{s2}/installations", new InstallRequest(point, null, t2, "Thay cảm biến"))));

        // Gắn phép đo vào điểm; điểm khác dự án bị từ chối
        Assert.Equal(HttpStatusCode.NoContent, (await a.SendAsync(W(HttpMethod.Put, $"/api/v1/measurements/{fx.Seed.Measurement}/point", new SetMeasurementPointRequest(point, "Gắn phép đo")))).StatusCode);
        var otherPoint = await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.OtherProject}/points", new CreatePointRequest("X-" + U(), "Khác", "OTHER", null))), "pointId");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Put, $"/api/v1/measurements/{fx.Seed.Measurement}/point", new SetMeasurementPointRequest(otherPoint, "sai")))).StatusCode);

        var d = (await a.GetFromJsonAsync<PointDetailDto>($"/api/v1/points/{point}"))!;
        Assert.Equal(point, d.Point.PointId);
        Assert.Equal(2, d.Installations.Count);
        Assert.Equal(1, d.Point.CurrentSensors);
        var cur = Assert.Single(d.Installations, x => x.Current);
        Assert.Equal(s2, cur.SensorId);
        var old = d.Installations.Single(x => !x.Current);
        Assert.Equal((s1, t2, "Lắp ban đầu"), (old.SensorId, old.EffectiveTo!.Value, old.ChangeReason));
        Assert.Contains(d.Measurements, m => m.MeasurementId == fx.Seed.Measurement);

        // Sửa thông tin: ID và mã giữ nguyên
        Assert.Equal(HttpStatusCode.NoContent, (await a.SendAsync(W(HttpMethod.Put, $"/api/v1/points/{point}", new UpdatePointRequest("Áp kế PZ đổi tên", "PIEZOMETER", "Vai đập", "active", "Chuẩn hóa tên")))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Put, $"/api/v1/points/{point}", new UpdatePointRequest("x", "y", null, "bay", "z")))).StatusCode);
        var sum = (await a.GetFromJsonAsync<List<PointSummaryDto>>($"/api/v1/projects/{p}/points/summary"))!;
        var me = sum.Single(x => x.PointId == point);
        Assert.Equal(("Áp kế PZ đổi tên", d.Point.Code), (me.Name, me.Code));

        // Viewer: xem được, không sửa; khách hàng khác: 404
        var v = await User(fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.OK, (await v.GetAsync($"/api/v1/points/{point}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await v.SendAsync(W(HttpMethod.Put, $"/api/v1/points/{point}", new UpdatePointRequest("x", "y", null, "active", "z")))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await v.SendAsync(W(HttpMethod.Post, $"/api/v1/installations/{i1}/end", new EndInstallationRequest(t2, "x")))).StatusCode);
        var o = await User(fx.Seed.Outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await o.GetAsync($"/api/v1/points/{point}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await o.GetAsync($"/api/v1/projects/{p}/points/summary")).StatusCode);
    }

    [PostgresFact] // REQ-PNT-008: chứng chỉ đang hiệu lực hiện tại điểm (liên kết Menu 06) – chỉ AITOGY
    public async Task ChungChiTaiDiem_ChiAitogyThay()
    {
        var a = await User(fx.Seed.Admin);
        var point = await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/points", new CreatePointRequest("JM-" + U(), "Khe nứt", "CRACK", null))), "pointId");
        var s = await Id(await a.SendAsync(W(HttpMethod.Post, "/api/v1/sensors", new CreateSensorRequest("Geositer", "VW Crack Meter", "JM-" + U()))));
        await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/sensors/{s}/installations", new InstallRequest(point, null, DateTimeOffset.UtcNow.AddDays(-1), "Lắp"))));
        var cal = await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/sensors/{s}/calibrations", new
        {
            certificateNo = "CC-DIEM-1", coefficients = new Dictionary<string, double> { ["G"] = 0.00356 }, outputUnit = "mm",
            effectiveFrom = DateTimeOffset.UtcNow.AddDays(-2), note = (string?)null, certificateBase64 = (string?)null, certificateFileName = (string?)null,
        })), "calibrationId");
        Assert.Equal(HttpStatusCode.NoContent, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/calibrations/{cal}/approve"))).StatusCode);
        Assert.Equal("CC-DIEM-1", Assert.Single((await a.GetFromJsonAsync<PointDetailDto>($"/api/v1/points/{point}"))!.Installations).CertificateNo);
        var v = await User(fx.Seed.Viewer);
        Assert.Null(Assert.Single((await v.GetFromJsonAsync<PointDetailDto>($"/api/v1/points/{point}"))!.Installations).CertificateNo);
    }
}
