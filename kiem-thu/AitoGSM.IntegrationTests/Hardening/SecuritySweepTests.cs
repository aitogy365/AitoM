using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AitoGSM.Api.Access;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using AitoGSM.IntegrationTests.Infrastructure;
using AitoGSM.IntegrationTests.TimeSeries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.Hardening;

/// <summary>
/// G5-B (HN-10, NFR-SEC-01…04, G5-04): quét TỰ ĐỘNG mọi API người dùng lấy từ bảng định tuyến của chính ứng dụng (API thêm sau cũng được quét):
///  1. Khách hàng KHÔNG được cấp dự án gọi mọi API (thay {projectId} = dự án của khách khác, id khác = id thật của dự án đó):
///     phản hồi thành công KHÔNG được chứa mã/id/số liệu của dự án kia; không có 5xx.
///  2. Khách hàng chỉ xem (được cấp dự án) gọi mọi thao tác GHI: phải bị từ chối, trừ danh sách cho phép có lý do; không có 5xx.
///  3. Máy chưa gán (QĐ 25/11) không gửi được số liệu; mã gateway WECON không tồn tại bị từ chối.
/// </summary>
public sealed class SecuritySweepTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private ClickHouseOptions _opts = null!;
    private AitoApiFactory? _api;

    /// <summary>Thao tác ghi mà khách hàng chỉ xem ĐƯỢC phép (tài khoản của chính mình / đánh dấu đã xem / xem trước báo cáo – NFR-SEC-01 "View + Download";
/// mở / gia hạn / đóng phiên xem Camera của chính mình – AitoCamera R04, QĐ Q5; kiểm tra định nghĩa hệ tọa độ – chỉ tính, không ghi gì).</summary>
    private static readonly Regex ViewerWriteAllowed = new(
        @"^(POST|PUT|DELETE) /api/v1/(auth/.*|me(/.*)?|account/.*|mfa/.*|alarms/.*/read|alarms/read.*|projects/\{projectId\}/alarms/.*read.*|projects/\{projectId\}/reports/(preview|export).*|reports/.*/(preview|export).*|projects/\{projectId\}/cameras/\{cameraId\}/view-sessions|view-sessions/\{token\}(/keepalive)?|geoconvert/crs/validate)$",
        RegexOptions.CultureInvariant);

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
            ["Engineering:WorkerEnabled"] = "false", ["Alarms:WorkerEnabled"] = "false", ["Trash:AutoPurge"] = "false", ["Transfer:WorkerEnabled"] = "false",
        });
    }

    public async Task DisposeAsync()
    {
        if (_api is not null) await _api.DisposeAsync();
        if (_opts is not null) await new ClickHouseClient(new HttpClient(), _opts).ExecuteServerAsync($"DROP DATABASE IF EXISTS {_opts.Database}", CancellationToken.None);
    }

    private async Task<HttpClient> User(Account a)
    {
        var c = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true, AllowAutoRedirect = false });
        var r = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new LoginRequest(a.Email, SeedData.Password)) };
        r.Headers.Add(UserAuth.CsrfHeader, "1");
        Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(r)).StatusCode);
        return c;
    }

    private sealed record Route(string Method, string Template, string Url);

    /// <summary>Mọi endpoint /api/ yêu cầu phiên người dùng, kèm URL đã thay tham số bằng id THẬT của dự án mục tiêu.</summary>
    private List<Route> UserRoutes(IReadOnlyDictionary<string, string> ids)
    {
        var list = new List<Route>();
        foreach (var ep in _api!.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
        {
            var raw = "/" + (ep.RoutePattern.RawText ?? "").TrimStart('/');
            if (!raw.StartsWith("/api/", StringComparison.Ordinal)) continue;
            if (ep.Metadata.GetMetadata<IAuthorizeData>() is null) continue; // API máy (thiết bị/gateway/tiếp nhận) hoặc công khai – kiểm riêng
            var template = Regex.Replace(raw, @"\{(\w+)(:[^}]*)?\}", m => "{" + m.Groups[1].Value + "}");
            var url = Regex.Replace(raw, @"\{(\w+)(:[^}]*)?\}", m =>
            {
                var name = m.Groups[1].Value; var c = m.Groups[2].Value;
                if (ids.TryGetValue(name, out var v)) return v;
                return c.Contains("guid", StringComparison.Ordinal) ? Guid.NewGuid().ToString() : c.Contains("int", StringComparison.Ordinal) ? "1" : "x";
            });
            var q = $"measurementId={ids["measurementId"]}&pointId={ids["pointId"]}&from=2026-01-01T00:00:00Z&to=2027-01-01T00:00:00Z&projectId={ids["projectId"]}";
            url += (url.Contains('?') ? "&" : "?") + q;
            foreach (var m in ep.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["GET"])
                list.Add(new(m, template, url));
        }
        return list.DistinctBy(r => (r.Method, r.Url)).ToList();
    }

    private static async Task<(int Status, string Body)> Call(HttpClient c, Route r)
    {
        var req = new HttpRequestMessage(new HttpMethod(r.Method), r.Url);
        if (r.Method != "GET") { req.Headers.Add(UserAuth.CsrfHeader, "1"); req.Content = new StringContent("{}", Encoding.UTF8, "application/json"); }
        // Luồng cập nhật trực tiếp (SSE – /stream) không bao giờ tự kết thúc: chỉ đọc tiêu đề, không chờ thân (trước 15/12/2026 CI treo 100 s rồi đỏ)
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        using var res = await c.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
        if (res.Content.Headers.ContentType?.MediaType == "text/event-stream") return ((int)res.StatusCode, "");
        return ((int)res.StatusCode, await res.Content.ReadAsStringAsync(cts.Token));
    }

    [ClickHouseFact]
    public async Task QuetMoiApi_KhachNgoaiDuAnKhongThayDuLieu_KhachChiXemKhongGhiDuoc_KhongLoi500()
    {
        var p = fx.Seed.Project;
        Guid point;
        using (var s = _api!.Services.CreateScope())
        {
            var db = s.ServiceProvider.GetRequiredService<AitoDbContext>();
            point = Guid.CreateVersion7();
            db.MonitoringPoints.Add(new MonitoringPoint { PointId = point, ProjectId = p, Code = "BM-QUET-01", Name = "Điểm bảo mật thử", PointType = "OTHER" });
            await db.SaveChangesAsync();
        }
        var ids = new Dictionary<string, string>
        {
            ["projectId"] = p.ToString(), ["measurementId"] = fx.Seed.Measurement.ToString(), ["pointId"] = point.ToString(),
            ["customerId"] = fx.Seed.Customer.ToString(), ["sourceIdentityId"] = fx.Seed.Identity.ToString(),
        };
        // Dấu hiệu rò rỉ: id/mã của dự án mục tiêu
        string[] secrets = [p.ToString(), fx.Seed.Measurement.ToString(), point.ToString(), "PZ-HC-01", "BM-QUET-01", "Dự án hư cấu 01", fx.Seed.Identity.ToString()];
        var routes = UserRoutes(ids);
        Assert.True(routes.Count > 80, $"Chỉ thấy {routes.Count} API người dùng – bảng định tuyến bất thường?");

        var violations = new List<string>();
        var outsider = await User(fx.Seed.Outsider);
        foreach (var r in routes.Where(r => !r.Template.EndsWith("/auth/logout", StringComparison.Ordinal)))
        {
            var (st, body) = await Call(outsider, r);
            if (st >= 500) violations.Add($"[NGOÀI] {r.Method} {r.Template} → {st}");
            else if (st is >= 200 and < 300 && secrets.FirstOrDefault(x => body.Contains(x, StringComparison.OrdinalIgnoreCase)) is { } leak)
                violations.Add($"[NGOÀI-RÒ RỈ] {r.Method} {r.Template} → {st} chứa \"{leak}\"");
        }

        var viewer = await User(fx.Seed.Viewer);
        foreach (var r in routes.Where(r => r.Method != "GET" && !r.Template.EndsWith("/auth/logout", StringComparison.Ordinal)))
        {
            var (st, _) = await Call(viewer, r);
            if (st >= 500) violations.Add($"[XEM] {r.Method} {r.Template} → {st}");
            else if (st is >= 200 and < 300 && !ViewerWriteAllowed.IsMatch($"{r.Method} {r.Template}"))
                violations.Add($"[XEM-GHI] {r.Method} {r.Template} → {st} (khách hàng chỉ xem nhưng ghi được)");
        }

        Assert.True(violations.Count == 0, $"{violations.Count} vi phạm / {routes.Count} API:\n" + string.Join("\n", violations));
    }

    [ClickHouseFact]
    public async Task MayChuaGan_KhongGuiDuocSoLieu_GatewayGia_BiTuChoi()
    {
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var m = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        m.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
        Assert.Equal(HttpStatusCode.OK, (await m.GetAsync("/api/v1/edge/configuration")).StatusCode); // tự đăng ký, cấu hình rỗng
        var batch = $$"""
        {"schemaVersion":"1.0.0","batchId":"{{Guid.NewGuid()}}","sourceIdentityId":"{{fx.Seed.Identity}}","projectId":"{{fx.Seed.Project}}","sentAt":"{{DateTimeOffset.UtcNow:yyyy-MM-ddTHH:mm:ss.fffZ}}","readings":[
          {"sourceSampleId":"gia-1","signalSourceId":"{{fx.Seed.Source}}","measurementId":"{{fx.Seed.Measurement}}","measuredAt":"{{DateTimeOffset.UtcNow:yyyy-MM-ddTHH:mm:ss.fffZ}}","rawValue":{"kind":"number","number":1},"sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK"}]}
        """;
        // giả danh tính/dự án của collector khác bằng khóa máy chưa gán → 401
        Assert.Equal(HttpStatusCode.Unauthorized, (await m.PostAsync("/api/v1/ingestion/batches", new StringContent(batch, Encoding.UTF8, "application/json"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await m.PostAsJsonAsync("/api/v1/edge/raw-artifacts", new { sha256 = "x" })).StatusCode);

        var anon = _api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsync("/api/v1/gateway-ingestion/config",
            new StringContent("""{"gatewayId":"KHONG-TON-TAI"}""", Encoding.UTF8, "application/json"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/edge/configuration")).StatusCode); // không khóa
    }
}
