using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Contracts.Ingestion;
using AitoMonitoring.Domain.Access;
using AitoMonitoring.Infrastructure.Access;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.IntegrationTests.Hardening;

/// <summary>G1-5: áp lực ngược 429, khóa đăng nhập, API cấu hình theo thời gian, tiếp nhận đồng thời. Dữ liệu HƯ CẤU.</summary>
public sealed class HardeningTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset T1 = new(2026, 6, 15, 0, 0, 0, TimeSpan.Zero);

    private string Batch(Guid batchId, string sampleId) => $$"""
    {"schemaVersion":"1.0.0","batchId":"{{batchId}}","sourceIdentityId":"{{fx.Seed.Identity}}","projectId":"{{fx.Seed.Project}}",
     "sentAt":"2026-11-23T07:00:00Z","readings":[{"sourceSampleId":"{{sampleId}}","signalSourceId":"{{fx.Seed.Source}}",
     "measurementId":"{{fx.Seed.Measurement}}","measuredAt":"2026-11-23T06:59:00Z","rawValue":{"kind":"number","number":7},
     "sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK"}]}
    """;

    private static StringContent J(string s) => new(s, Encoding.UTF8, "application/json");

    private static HttpRequestMessage W(HttpMethod m, string url, object? body = null)
    {
        var r = new HttpRequestMessage(m, url);
        if (body is not null) r.Content = JsonContent.Create(body);
        r.Headers.Add(UserAuth.CsrfHeader, "1");
        return r;
    }

    private static HttpClient Https(AitoApiFactory f) => f.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });

    private async Task<HttpClient> Login(Account a, AitoApiFactory? f = null)
    {
        var c = Https(f ?? fx.Factory);
        var r = await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(a.Email, SeedData.Password)));
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        return c;
    }

    [PostgresFact] // ICD04-T14, NFR-PERF-05: vượt ngưỡng → 429 + Retry-After; danh tính khác không bị ảnh hưởng (NFR-REL-02)
    public async Task VuotNguongTiepNhan_429_KhongAnhHuongNguonKhac()
    {
        await using var f = new AitoApiFactory(fx.ConnectionString, new Dictionary<string, string> { ["RateLimit:IngestionPerMinute"] = "2" });
        var c = f.CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fx.Seed.Token);
        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++) codes.Add((await c.PostAsync("/api/v1/ingestion/batches", J(Batch(Guid.NewGuid(), $"rl-{Guid.NewGuid():N}")))).StatusCode);
        Assert.Equal([HttpStatusCode.Accepted, HttpStatusCode.Accepted, HttpStatusCode.TooManyRequests], codes);

        var limited = await c.PostAsync("/api/v1/ingestion/batches", J(Batch(Guid.NewGuid(), "x")));
        Assert.True(limited.Headers.RetryAfter is not null);
        Assert.Contains("RATE_LIMIT", await limited.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var other = f.CreateClient();
        other.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "token-khac-hu-cau");
        Assert.Equal(HttpStatusCode.Unauthorized, (await other.PostAsync("/api/v1/ingestion/batches", J("{}"))).StatusCode); // không bị 429
    }

    [PostgresFact] // Chống dò mật khẩu: sai 5 lần → khóa tạm; khi khóa, mật khẩu đúng cũng bị từ chối, không lộ trạng thái khóa
    public async Task SaiMatKhau5Lan_KhoaTam_CoAudit()
    {
        var acc = new Account { AccountId = Guid.CreateVersion7(), Email = $"khoa-{Guid.NewGuid():N}@hu-cau.test", DisplayName = "khóa", Role = Roles.CustomerViewer, CustomerId = fx.Seed.Customer, PasswordHash = "", CreatedAt = DateTimeOffset.UtcNow };
        acc.PasswordHash = AccessService.HashPassword(acc, SeedData.Password);
        await using (var db = fx.CreateDb()) { db.Accounts.Add(acc); await db.SaveChangesAsync(); }

        var c = Https(fx.Factory);
        for (var i = 0; i < AccessService.MaxFailedLogins; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(acc.Email, "sai")))).StatusCode);

        var dung = await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(acc.Email, SeedData.Password)));
        Assert.Equal(HttpStatusCode.Unauthorized, dung.StatusCode);
        Assert.Contains("LOGIN_FAILED", await dung.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        await using (var db = fx.CreateDb())
        {
            Assert.True(await db.AuditEvents.AnyAsync(a => a.Action == "account.lockout" && a.TargetId == acc.AccountId));
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE auth.account SET lockout_until = now() - interval '1 minute' WHERE account_id = {acc.AccountId}");
        }
        Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(acc.Email, SeedData.Password)))).StatusCode);
    }

    [PostgresFact] // ICD01-T01/T02 qua API; TC-06/TC-07: thay ánh xạ/cảm biến đóng bản cũ đúng thời điểm
    public async Task CauHinhQuaApi_ThayTheoThoiGian()
    {
        var c = await Login(fx.Seed.Admin);
        async Task<Guid> Post(string url, object body)
        {
            var r = await c.SendAsync(W(HttpMethod.Post, url, body));
            Assert.True(r.StatusCode == HttpStatusCode.Created, $"{url}: {(int)r.StatusCode} {await r.Content.ReadAsStringAsync()}");
            return (await r.Content.ReadFromJsonAsync<IdDto>())!.Id;
        }

        var logger = await Post("/api/v1/dataloggers", new CreateDataloggerRequest("HANG-HU-CAU", "LG", $"L-{Guid.NewGuid():N}", null));
        var ch1 = await Post($"/api/v1/dataloggers/{logger}/channels", new CreateChannelRequest("CH1", "vw"));
        var ch2 = await Post($"/api/v1/dataloggers/{logger}/channels", new CreateChannelRequest("CH2", "vw"));
        var src = await Post($"/api/v1/projects/{fx.Seed.Project}/signal-sources", new CreateSignalSourceRequest("VIA_CHANNEL", fx.Seed.Identity));
        var meas = await Post($"/api/v1/projects/{fx.Seed.Project}/measurements", new CreateMeasurementRequest($"M-{Guid.NewGuid():N}"[..12], "frequency_hu_cau", null));

        await Post($"/api/v1/signal-sources/{src}/mappings", new CreateMappingRequest(meas, ch1, null, T0, "lắp ban đầu"));
        await Post($"/api/v1/signal-sources/{src}/mappings", new CreateMappingRequest(meas, ch2, null, T1, "đổi kênh"));
        var maps = await c.GetFromJsonAsync<List<MappingDto>>($"/api/v1/signal-sources/{src}/mappings");
        Assert.Equal(2, maps!.Count);
        Assert.Equal((T1, (DateTimeOffset?)null), (maps[0].EffectiveTo ?? default, maps[1].EffectiveTo));
        Assert.Equal([1, 2], maps.Select(m => m.Revision));

        // Hồi tố trước bản đang hiệu lực → chồng lấn → 409 (sửa hồi tố bằng supersession chưa thuộc G1)
        var back = await c.SendAsync(W(HttpMethod.Post, $"/api/v1/signal-sources/{src}/mappings", new CreateMappingRequest(meas, ch1, null, T0.AddDays(30), "hồi tố")));
        Assert.Equal(HttpStatusCode.Conflict, back.StatusCode);

        // VIA_CHANNEL thiếu kênh → 422 từ trigger CSDL
        var noCh = await c.SendAsync(W(HttpMethod.Post, $"/api/v1/signal-sources/{src}/mappings", new CreateMappingRequest(meas, null, null, T1.AddDays(30), "thiếu kênh")));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noCh.StatusCode);

        // Thay cảm biến tại cùng điểm
        var point = (await (await c.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/points", new CreatePointRequest($"PZ-{Guid.NewGuid():N}"[..10], "Điểm", "piezometer", null)))).Content.ReadFromJsonAsync<PointDto>())!.PointId;
        var sA = await Post("/api/v1/sensors", new CreateSensorRequest("HANG-HU-CAU", "VW", $"A-{Guid.NewGuid():N}"));
        var sB = await Post("/api/v1/sensors", new CreateSensorRequest("HANG-HU-CAU", "VW", $"B-{Guid.NewGuid():N}"));
        await Post($"/api/v1/sensors/{sA}/installations", new InstallRequest(point, null, T0, "lắp"));
        await Post($"/api/v1/sensors/{sB}/installations", new InstallRequest(point, null, T1, "thay"));
        // A chuyển sang điểm khác từ T1 → bản cũ của A đóng tại T1
        var point2 = (await (await c.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/points", new CreatePointRequest($"PZ-{Guid.NewGuid():N}"[..10], "Điểm 2", "piezometer", null)))).Content.ReadFromJsonAsync<PointDto>())!.PointId;
        await Post($"/api/v1/sensors/{sA}/installations", new InstallRequest(point2, null, T1, "chuyển"));
        var instA = await c.GetFromJsonAsync<List<InstallationDto>>($"/api/v1/sensors/{sA}/installations");
        Assert.Equal([(point, (DateTimeOffset?)T1), (point2, null)], instA!.Select(i => (i.PointId, i.EffectiveTo)));
    }

    [PostgresFact] // Quyết định HN-08: khách hàng không ghi cấu hình
    public async Task KhachHang_GhiCauHinh_BiChan()
    {
        var c = await Login(fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/measurements", new CreateMeasurementRequest("X", "frequency_hu_cau", null)))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.SendAsync(W(HttpMethod.Post, "/api/v1/sensors", new CreateSensorRequest("a", "b", "c")))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.OtherProject}/measurements", new CreateMeasurementRequest("X", "frequency_hu_cau", null)))).StatusCode);
    }

    [PostgresFact] // Đồng thời: 8 lô khác batchId cùng một mẫu gửi song song → đúng 1 bản trong sổ, không lỗi 500
    public async Task TiepNhanDongThoi_CungMau_ChiMotBan()
    {
        var sample = $"song-song-{Guid.NewGuid():N}";
        var tasks = Enumerable.Range(0, 8).Select(async _ =>
        {
            var c = fx.Factory.CreateClient();
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fx.Seed.Token);
            var r = await c.PostAsync("/api/v1/ingestion/batches", J(Batch(Guid.NewGuid(), sample)));
            return (r.StatusCode, await r.Content.ReadFromJsonAsync<BatchReceipt>());
        }).ToList();
        var results = await Task.WhenAll(tasks);

        Assert.All(results, x => Assert.Equal(HttpStatusCode.Accepted, x.StatusCode));
        var statuses = results.Select(x => x.Item2!.Readings.Single().Status).ToList();
        Assert.Equal(1, statuses.Count(s => s == ReadingStatuses.Accepted));
        Assert.All(statuses.Where(s => s != ReadingStatuses.Accepted), s => Assert.Equal(ReadingStatuses.Duplicate, s));
        await using var db = fx.CreateDb();
        Assert.Equal(1, await db.IngestSamples.CountAsync(s => s.SourceSampleId == sample));
    }
}
