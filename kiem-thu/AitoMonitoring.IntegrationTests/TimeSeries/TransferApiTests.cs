using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Api.TruyenDuLieu;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.Infrastructure.TimeSeries;
using AitoMonitoring.Infrastructure.Transfer;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoMonitoring.IntegrationTests.TimeSeries;

/// <summary>Máy nhận giả thay máy chủ của Cục/Sở: ghi lại gói tin, có thể giả lập lỗi.</summary>
public sealed class FakeAgency : ITransferTransport
{
    public ConcurrentQueue<(TransferPayload File, string? Secret)> Received { get; } = new();
    public bool Down { get; set; }
    public Task SendAsync(TransferDestination d, string? secret, IReadOnlyList<TransferPayload> files, CancellationToken ct)
    {
        if (Down) throw new TransferException("Không kết nối được tới máy chủ cơ quan (giả lập).");
        foreach (var f in files) Received.Enqueue((f, secret));
        return Task.CompletedTask;
    }
    public Task<string> TestAsync(TransferDestination d, string? secret, CancellationToken ct) =>
        Down ? throw new TransferException("Máy chủ cơ quan không trả lời (giả lập).") : Task.FromResult($"Kết nối được (giả lập), khóa {(secret is null ? "trống" : "có")}.");
}

/// <summary>
/// Truyền dữ liệu về cơ quan (TT 17/2021 Phụ lục III; TT 64/2025): cấu hình nơi nhận, gửi tự động theo thời điểm số liệu về máy chủ,
/// không truyền trùng, lỗi → truyền bù, số đo về muộn vẫn gửi, mật khẩu không lộ, khách hàng không thấy. Dữ liệu THỬ.
/// </summary>
public sealed class TransferApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private ClickHouseOptions _opts = null!;
    private AitoApiFactory? _base;
    private WebApplicationFactory<Program>? _api;
    private readonly FakeAgency _agency = new();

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
        _base = new AitoApiFactory(fx.ConnectionString, new Dictionary<string, string>
        {
            ["ClickHouse:Url"] = _opts.Url!, ["ClickHouse:Database"] = _opts.Database, ["ClickHouse:User"] = _opts.User, ["ClickHouse:Password"] = _opts.Password ?? "",
            ["Engineering:WorkerEnabled"] = "false", ["Alarms:WorkerEnabled"] = "false", ["Trash:AutoPurge"] = "false", ["Transfer:WorkerEnabled"] = "false",
        });
        _api = _base.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<ITransferTransport>(_agency)));
    }

    public async Task DisposeAsync()
    {
        if (_api is not null) await _api.DisposeAsync();
        if (_base is not null) await _base.DisposeAsync();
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

    /// <summary>Gửi một số đo (Hz) cho phép đo gieo sẵn qua cổng tiếp nhận rồi chờ vào ClickHouse.</summary>
    private async Task Ingest(DateTimeOffset at, double value)
    {
        var c = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fx.Seed.Token);
        var body = $$"""
        {"schemaVersion":"1.0.0","batchId":"{{Guid.NewGuid()}}","sourceIdentityId":"{{fx.Seed.Identity}}","projectId":"{{fx.Seed.Project}}","sentAt":"{{DateTimeOffset.UtcNow:yyyy-MM-ddTHH:mm:ss.fffZ}}","readings":[
          {"sourceSampleId":"xfer-{{Guid.NewGuid():N}}","signalSourceId":"{{fx.Seed.Source}}","measurementId":"{{fx.Seed.Measurement}}","measuredAt":"{{at:yyyy-MM-ddTHH:mm:ss.fffZ}}","rawValue":{"kind":"number","number":{{value.ToString("R", CultureInfo.InvariantCulture)}}},"sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK"}]}
        """;
        Assert.Equal(HttpStatusCode.Accepted, (await c.PostAsync("/api/v1/ingestion/batches", new StringContent(body, Encoding.UTF8, "application/json"))).StatusCode);
        using var s = _api.Services.CreateScope();
        var q = s.ServiceProvider.GetRequiredService<EngineeringQueries>();
        for (var i = 0; i < 60 && !(await q.InputsByTimeAsync(fx.Seed.Project, fx.Seed.Measurement, at, at, 10, default)).Any(r => r.RawNumber == value); i++) await Task.Delay(500);
    }

    /// <summary>Chạy lượt gửi tự động sau mốc an toàn (bỏ qua chờ chu kỳ).</summary>
    private async Task<int> RunDue(Guid id)
    {
        await Task.Delay(TransferService.SettleLag + TimeSpan.FromSeconds(1));
        using var s = _api!.Services.CreateScope();
        var db = s.ServiceProvider.GetRequiredService<AitoDbContext>();
        await db.TransferDestinations.Where(d => d.DestinationId == id).ExecuteUpdateAsync(u => u.SetProperty(d => d.LastRunAt, (DateTimeOffset?)null));
        return await s.ServiceProvider.GetRequiredService<TransferService>().RunDueAsync(default);
    }

    private static List<JsonElement> Rows(TransferPayload f) => JsonDocument.Parse(f.Content).RootElement.GetProperty("DuLieu").EnumerateArray().ToList();

    [ClickHouseFact]
    public async Task NoiNhan_GuiTuDong_KhongTrung_TruyenBu_SoDoVeMuon_BaoMat()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var lib = await Ok(await a.GetAsync("/api/v1/transfer/library"));
        Assert.Equal(63, lib.GetProperty("provinces").GetArrayLength());
        Assert.Equal(HttpStatusCode.Forbidden, (await (await User(fx.Seed.Viewer)).GetAsync($"/api/v1/projects/{p}/transfers")).StatusCode); // khách hàng không thấy

        // Ký hiệu có dấu / khoảng trắng → 422
        TransferRequest Req(string province, bool enabled = true, string? secret = "khoa-bi-mat-cua-cuc") => new("Hệ thống giám sát TNN", "Cục Quản lý tài nguyên nước",
            "HTTPS", "TT17_JSON", province, "TDTHU1", null, null, null, "https://giamsat.example.gov.vn/api/v1/dulieu", "BEARER", null, secret, null, "TAB", 5, enabled,
            [new TransferItemRequest(fx.Seed.Measurement, "THUONGLUU", "MUCNUOC", "m")]);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/transfers", Req("Lào Cai")))).StatusCode);
        var id = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/transfers", Req("LCa"))))).GetProperty("destinationId").GetGuid();

        // QĐ 26/11/2026: mật khẩu luôn hiện cho AITOGY (lưu mã hóa trong CSDL, giải mã khi xem)
        var listText = await (await a.GetAsync($"/api/v1/projects/{p}/transfers")).Content.ReadAsStringAsync();
        Assert.Contains("\"secret\":\"khoa-bi-mat-cua-cuc\"", listText);
        Assert.Contains("\"hasSecret\":true", listText);
        var test = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/transfers/{id}/test")));
        Assert.True(test.GetProperty("ok").GetBoolean());
        Assert.Empty(_agency.Received); // kiểm tra kết nối không gửi số liệu

        // 1. Số đo mới → gửi tự động đúng định dạng, kèm khóa đã giải mã
        var t1 = DateTimeOffset.UtcNow.AddMinutes(-2);
        await Ingest(t1, 1234.56789);
        Assert.Equal(1, await RunDue(id));
        var (f1, secret) = Assert.Single(_agency.Received);
        Assert.Equal("khoa-bi-mat-cua-cuc", secret);
        Assert.StartsWith("LCa_TDTHU1_", f1.FileName);
        var r1 = Assert.Single(Rows(f1));
        Assert.Equal(("THUONGLUU", "MUCNUOC", 1234.568, "m", TransferFormats.Time(t1), "00"), (r1.GetProperty("KyHieuTram").GetString(), r1.GetProperty("ThongSoDo").GetString(),
            r1.GetProperty("GiaTriDo").GetDouble(), r1.GetProperty("DonViTinh").GetString(), r1.GetProperty("ThoiGianDo").GetString(), r1.GetProperty("TrangThaiThietBi").GetString()));

        // 2. Chạy lại không có số mới → không gửi trùng
        _agency.Received.Clear();
        Assert.Equal(0, await RunDue(id));
        Assert.Empty(_agency.Received);

        // 3. Cơ quan mất kết nối → lỗi, giữ mốc; số đo VỀ MUỘN (thời điểm đo cũ hơn lần gửi trước) vẫn phải gửi
        _agency.Down = true;
        var late = DateTimeOffset.UtcNow.AddMinutes(-30);
        await Ingest(late, 1000.5);
        Assert.Equal(0, await RunDue(id));
        Assert.Empty(_agency.Received);
        _agency.Down = false;
        Assert.Equal(1, await RunDue(id)); // truyền bù
        var r3 = Assert.Single(Rows(Assert.Single(_agency.Received).File));
        Assert.Equal((1000.5, TransferFormats.Time(late)), (r3.GetProperty("GiaTriDo").GetDouble(), r3.GetProperty("ThoiGianDo").GetString()));

        var logs = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/transfers/{id}/logs"))).EnumerateArray().ToList();
        Assert.Equal(["OK", "FAILED", "OK"], logs.Select(l => l.GetProperty("status").GetString()).Reverse());

        // 4. Xem trước (không gửi) theo thời điểm đo trong 1 giờ: thấy cả 2 số
        _agency.Received.Clear();
        var pv = await Ok(await a.GetAsync($"/api/v1/projects/{p}/transfers/{id}/preview?hours=1"));
        Assert.Equal(2, pv.GetProperty("records").GetInt32());
        Assert.Empty(_agency.Received);

        // 5. Gửi lại khoảng theo yêu cầu cơ quan: gửi theo thời điểm đo, không đổi mốc tự động
        var rs = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/transfers/{id}/resend", new ResendRequest(late.AddMinutes(-1), late.AddMinutes(1)))));
        Assert.Equal(("OK", 1), (rs.GetProperty("status").GetString(), rs.GetProperty("records").GetInt32()));

        // 6. Sửa không gửi mật khẩu → giữ nguyên; xóa → dừng; hoàn tác → có lại
        await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/transfers/{id}", Req("LCa", enabled: false, secret: null))));
        using (var s = _api!.Services.CreateScope())
        {
            var d = await s.ServiceProvider.GetRequiredService<AitoDbContext>().TransferDestinations.AsNoTracking().SingleAsync(x => x.DestinationId == id);
            Assert.Equal("khoa-bi-mat-cua-cuc", s.ServiceProvider.GetRequiredService<TransferService>().Reveal(d));
            Assert.False(d.Enabled);
            Assert.DoesNotContain("khoa-bi-mat-cua-cuc", Encoding.UTF8.GetString(d.SecretEnc!)); // lưu mã hóa
        }
        await Ok(await a.SendAsync(W(HttpMethod.Delete, $"/api/v1/projects/{p}/transfers/{id}")));
        Assert.Equal(0, (await Ok(await a.GetAsync($"/api/v1/projects/{p}/transfers"))).GetArrayLength());
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/transfers/{id}/restore")));
        Assert.Equal(1, (await Ok(await a.GetAsync($"/api/v1/projects/{p}/transfers"))).GetArrayLength());
    }
}
