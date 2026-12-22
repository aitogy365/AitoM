using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Api.CanhBao;
using AitoGSM.Domain.Alarms;
using AitoGSM.Infrastructure.Alarms;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.TimeSeries;

/// <summary>
/// GD-2 (hồ sơ giao diện v3 – 2.1, 4.1): vòng đời xử lý hồ sơ cảnh báo thường với PostgreSQL + ClickHouse THẬT –
/// hạn tiếp nhận theo cấp, Tiếp nhận (khách hàng được), Ghi kiểm tra hiện trường, Đóng (bắt buộc kết quả + nguyên nhân; chưa hồi phục phải có lý do),
/// danh sách «đang mở» toàn bộ dự án được xem (Tổng quan, chuông). Ngưỡng 100/200 Hz là DỮ LIỆU THỬ.
/// </summary>
public sealed class AlarmHandlingApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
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
            ["Engineering:WorkerEnabled"] = "false", ["Alarms:WorkerEnabled"] = "false",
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

    private async Task Ingest(DateTimeOffset at, double hz)
    {
        var c = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fx.Seed.Token);
        var body = $$"""
        {"schemaVersion":"1.0.0","batchId":"{{Guid.NewGuid()}}","sourceIdentityId":"{{fx.Seed.Identity}}","projectId":"{{fx.Seed.Project}}","sentAt":"{{DateTimeOffset.UtcNow:yyyy-MM-ddTHH:mm:ss.fffZ}}","readings":[
          {"sourceSampleId":"gd2-{{Guid.NewGuid():N}}","signalSourceId":"{{fx.Seed.Source}}","measurementId":"{{fx.Seed.Measurement}}","measuredAt":"{{at:yyyy-MM-ddTHH:mm:ss.fffZ}}","rawValue":{"kind":"number","number":{{hz.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}}},"sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK"}]}
        """;
        Assert.Equal(HttpStatusCode.Accepted, (await c.PostAsync("/api/v1/ingestion/batches", new StringContent(body, Encoding.UTF8, "application/json"))).StatusCode);
    }

    private async Task Evaluate(DateTimeOffset at)
    {
        using var scope = _api!.Services.CreateScope();
        var dq = scope.ServiceProvider.GetRequiredService<EngineeringQueries>();
        for (var i = 0; i < 60 && (await dq.InputsByTimeAsync(fx.Seed.Project, fx.Seed.Measurement, at, at, 10, default)).Count == 0; i++) await Task.Delay(500);
        await Task.Delay(2500);
        await scope.ServiceProvider.GetRequiredService<AlarmService>().RunAsync(default);
    }

    private async Task<AlarmDto> One(HttpClient c, Guid ep, string q = "") =>
        (await c.GetFromJsonAsync<List<AlarmDto>>($"/api/v1/projects/{fx.Seed.Project}/alarms{q}"))!.Single(x => x.EpisodeId == ep);

    [ClickHouseFact]
    public async Task TiepNhan_KiemTraHienTruong_Dong()
    {
        var a = await User(fx.Seed.Admin);
        var v = await User(fx.Seed.Viewer);
        var o = await User(fx.Seed.Outsider);
        var now = DateTimeOffset.UtcNow;
        // Vàng hạn 24 giờ (3 lần xác nhận đơn giản hóa = 1 cho dữ liệu thử), Đỏ báo ngay hạn 30 phút – như bảng 4.2
        ThresholdLevel[] lv = [new("YELLOW", 1, "Vàng", ThresholdKinds.Absolute, [new(">", 100)], AckMinutes: 1440),
                               new("RED", 2, "Đỏ", ThresholdKinds.Absolute, [new(">", 200)], Immediate: true, AckMinutes: 30)];
        var rule = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/alarm-rules",
            new CreateRuleRequest(fx.Seed.Measurement, [.. lv], now.AddHours(-1), null, "TÀI LIỆU THỬ – KHÔNG VẬN HÀNH", null,
                Escalation: new EscalationPolicy([new(1, "truc-ban@vi-du.vn", ["IN_APP", "EMAIL"]), new(2, "-1001234567890", ["TELEGRAM"]), new(3, null, ["CALL"])])))));

        var t1 = now.AddMinutes(-3); await Ingest(t1, 250); await Evaluate(t1);
        var ep = (await v.GetFromJsonAsync<List<AlarmDto>>($"/api/v1/projects/{fx.Seed.Project}/alarms?status=ACTIVE"))!.Single().EpisodeId;
        var d0 = await One(v, ep);
        Assert.Equal(("RED", true, 1), (d0.Level, d0.AwaitingAck, d0.Tier));
        Assert.Equal(t1.AddMinutes(30).ToUnixTimeMilliseconds(), d0.AckDueAt!.Value.ToUnixTimeMilliseconds()); // hạn = lúc lên Đỏ + 30 phút

        // Danh sách đang mở của mọi dự án được xem (Tổng quan «Cần xử lý ngay», chuông)
        Assert.Contains((await v.GetFromJsonAsync<List<AlarmDto>>("/api/v1/alarms/open"))!, x => x.EpisodeId == ep);
        Assert.DoesNotContain((await o.GetFromJsonAsync<List<AlarmDto>>("/api/v1/alarms/open"))!, x => x.EpisodeId == ep);

        // RS-26: leo thang bậc 1 gửi EMAIL tới người nhận của bậc ngay khi mở (CI không cấu hình SMTP → FAILED kèm lý do, KHÔNG im lặng);
        // lượt sau không gửi trùng / không thử lại trước 5 phút; bậc 2 (TELEGRAM) chưa tới hạn
        async Task<List<AlarmNotification>> Esc()
        {
            using var sc = _api!.Services.CreateScope();
            await sc.ServiceProvider.GetRequiredService<AlarmEscalationService>().RunAsync(default);
            return await sc.ServiceProvider.GetRequiredService<AitoDbContext>().AlarmNotifications.AsNoTracking().Where(n => n.EpisodeId == ep && n.Channel != "IN_APP").ToListAsync();
        }
        var e1 = Assert.Single(await Esc());
        Assert.Equal(("EMAIL", 1, 0, "truc-ban@vi-du.vn", "FAILED", 1), (e1.Channel, e1.Tier, e1.Reminder, e1.Target, e1.State, e1.Attempts));
        Assert.Contains("Smtp", e1.Error);
        Assert.Equal(1, Assert.Single(await Esc()).Attempts);

        // Tiếp nhận: người ngoài không thấy; khách hàng được tiếp nhận (ghi người + giờ, dừng nhắc lặp)
        Assert.Equal(HttpStatusCode.NotFound, (await o.SendAsync(W(HttpMethod.Post, $"/api/v1/alarms/{ep}/ack"))).StatusCode);
        await Ok(await v.SendAsync(W(HttpMethod.Post, $"/api/v1/alarms/{ep}/ack")));
        var d1 = await One(a, ep);
        Assert.False(d1.AwaitingAck);
        Assert.NotNull(d1.AckedAt);
        Assert.False(string.IsNullOrWhiteSpace(d1.AckedBy));
        await Ok(await v.SendAsync(W(HttpMethod.Post, $"/api/v1/alarms/{ep}/ack"))); // bấm lại: không lỗi, giữ người tiếp nhận đầu
        Assert.Single(await Esc()); // RS-26: đã tiếp nhận → dừng leo thang

        // Ghi kiểm tra hiện trường: chỉ AITOGY; lưu vào diễn biến hồ sơ
        Assert.Equal(HttpStatusCode.Forbidden, (await v.SendAsync(W(HttpMethod.Post, $"/api/v1/alarms/{ep}/field-checks", new FieldCheckRequest(now, 251.2, "Hz", "Đọc cầm tay")))).StatusCode);
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/alarms/{ep}/field-checks", new FieldCheckRequest(now, 251.2, "Hz", "Đọc cầm tay tại hố PZ-B3"))));
        var detail = await Ok(await a.GetAsync($"/api/v1/alarms/{ep}"));
        Assert.Equal(1, detail.GetProperty("fieldChecks").GetArrayLength());

        // RS-07: tệp Dam Safe của DỰ ÁN KHÁC gắn nhầm / cố ý vào mã lần kiểm tra này → không hiện, không tải được trong hồ sơ cảnh báo
        var checkId = detail.GetProperty("fieldChecks")[0].GetProperty("checkId").GetGuid();
        var form = new MultipartFormDataContent();
        var png = new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]); png.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(png, "file", "du-an-khac.png");
        var up = await a.SendAsync(new HttpRequestMessage(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.OtherProject}/damsafe/attachments?entryId={checkId}") { Content = form, Headers = { { UserAuth.CsrfHeader, "1" } } });
        var other = (await Ok(up)).GetProperty("data").GetProperty("attachmentId").GetGuid();
        Assert.DoesNotContain((await Ok(await a.GetAsync($"/api/v1/alarms/{ep}"))).GetProperty("photos").EnumerateArray(), x => x.GetProperty("attachmentId").GetGuid() == other);
        Assert.Equal(HttpStatusCode.NotFound, (await v.GetAsync($"/api/v1/alarms/{ep}/photos/{other}")).StatusCode);

        // Đóng: khách hàng không được; chưa hồi phục → phải có lý do; thiếu nguyên nhân → từ chối
        Assert.Equal(HttpStatusCode.Forbidden, (await v.SendAsync(W(HttpMethod.Post, $"/api/v1/alarms/{ep}/close", new CloseAlarmRequest("Đã kiểm tra", "Mưa lớn", null)))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/alarms/{ep}/close", new CloseAlarmRequest("Đã kiểm tra", "Mưa lớn", null)))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/alarms/{ep}/close", new CloseAlarmRequest("Đã kiểm tra", " ", "Đầu đo hỏng")))).StatusCode);

        // Hồi phục rồi đóng: không cần lý do
        var t2 = now.AddMinutes(-1); await Ingest(t2, 40); await Evaluate(t2);
        Assert.Equal("CLEARED", (await One(a, ep)).Status);
        Assert.Contains((await a.GetFromJsonAsync<List<AlarmDto>>("/api/v1/alarms/open"))!, x => x.EpisodeId == ep); // hồi phục nhưng CHƯA đóng → vẫn cần xử lý
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/alarms/{ep}/close", new CloseAlarmRequest("Đã kiểm tra hiện trường, số đo trở lại bình thường", "Mực nước hồ lên nhanh", null))));
        var d2 = await One(a, ep);
        Assert.NotNull(d2.ClosedAt);
        Assert.Equal("Mực nước hồ lên nhanh", d2.CloseCause);
        Assert.DoesNotContain((await a.GetFromJsonAsync<List<AlarmDto>>("/api/v1/alarms/open"))!, x => x.EpisodeId == ep);
        Assert.Equal(HttpStatusCode.Conflict, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/alarms/{ep}/close", new CloseAlarmRequest("x", "y", null)))).StatusCode);

        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/alarm-rules/{rule.GetProperty("ruleId").GetGuid()}/revoke", new ReasonBody("Kết thúc thử"))));
    }
}
