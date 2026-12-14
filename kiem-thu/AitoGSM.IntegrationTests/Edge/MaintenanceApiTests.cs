using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Api.BaoTri;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoMonitoring.IntegrationTests.Edge;

/// <summary>Menu 13 Bảo trì R01 – các ca TC-MNT chạy được không cần phần cứng. Dữ liệu HƯ CẤU.</summary>
public sealed class MaintenanceApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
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
    public async Task CongViec_TuCanhBao_PhienBan_TrangThai_TroLaiVanHanh_BangChung_LichSu()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        // Một sự kiện cảnh báo của dự án (ghi thẳng – kiểm thử không đi qua bộ đánh giá)
        Guid ep;
        using (var scope = fx.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            var rule = new ThresholdRule { RuleId = Guid.CreateVersion7(), RuleKey = Guid.CreateVersion7(), Revision = 1, ProjectId = p, MeasurementId = fx.Seed.Measurement, Unit = "Hz",
                Levels = JsonDocument.Parse("[]"), Status = "ACTIVE", EffectiveFrom = DateTimeOffset.UtcNow.AddDays(-1), CreatedBy = "x", CreatedAt = DateTimeOffset.UtcNow };
            db.ThresholdRules.Add(rule);
            var e = new AlarmEpisode { EpisodeId = Guid.CreateVersion7(), ProjectId = p, MeasurementId = fx.Seed.Measurement, RuleId = rule.RuleId, Status = "ACTIVE", LevelRank = 1,
                LevelCode = "YELLOW", LevelLabel = "Vàng", OpenedAt = DateTimeOffset.UtcNow, OpenedReadingKey = "k", DetectedAt = DateTimeOffset.UtcNow, Unit = "Hz",
                LastMeasuredAt = DateTimeOffset.UtcNow, LastReceivedAt = DateTimeOffset.UtcNow };
            db.AlarmEpisodes.Add(e);
            await db.SaveChangesAsync();
            ep = e.EpisodeId;
        }
        var station = (await (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/stations", new CreateStationRequest("TR-BT", "Trạm bảo trì")))).Content.ReadFromJsonAsync<StationDto>())!.StationId;
        var targets = await a.GetFromJsonAsync<List<JsonElement>>($"/api/v1/projects/{p}/maintenance/targets");
        Assert.Contains(targets!, t => t.GetProperty("id").GetGuid() == station);

        // TC-MNT-04/05: tạo từ cảnh báo – gọi 2 lần chỉ một phiếu; cảnh báo không đổi
        var req = new CreateWorkOrderRequest("STATION", station, null, "XAC_MINH_LOI", "CAO", "Xác minh nguyên nhân vượt ngưỡng", DateTimeOffset.UtcNow.AddDays(-1), "Tổ hiện trường", "ALARM", ep, null);
        var w1 = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/maintenance/work-orders", req)));
        var w2 = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/maintenance/work-orders", req)));
        var id = w1.GetProperty("workOrderId").GetGuid();
        Assert.Equal(id, w2.GetProperty("workOrderId").GetGuid());
        Assert.Equal("CAN_THUC_HIEN", w1.GetProperty("status").GetString());
        Assert.True(w1.GetProperty("checklist").GetArrayLength() > 0);
        using (var scope = fx.Factory.Services.CreateScope())
            Assert.Equal("ACTIVE", (await scope.ServiceProvider.GetRequiredService<AitoDbContext>().AlarmEpisodes.SingleAsync(x => x.EpisodeId == ep)).Status);

        // Danh sách: quá hạn đếm đúng
        var list = await Ok(await a.GetAsync($"/api/v1/projects/{p}/maintenance/work-orders?due=overdue"));
        Assert.Equal(1, list.GetProperty("stats").GetProperty("overdue").GetInt32());
        Assert.Single(list.GetProperty("items").EnumerateArray(), x => x.GetProperty("workOrderId").GetGuid() == id);

        // TC-MNT-33: sửa đồng thời → xung đột phiên bản
        var upd = new UpdateWorkOrderRequest(0, null, null, null, null, null, null, "Đo kiểm điện trở cuộn dây", null,
            [new(DateTimeOffset.UtcNow, "Điện trở cuộn dây", null, "Ω", "Đồng hồ vạn năng", null, "Chưa đo được")], null, null, null, null, null, null, null);
        var u1 = await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/maintenance/work-orders/{id}", upd)));
        Assert.Equal(1, u1.GetProperty("version").GetInt32());
        Assert.Equal(JsonValueKind.Null, u1.GetProperty("before")[0].GetProperty("value").ValueKind); // không có số đo → null, không phải 0 (TC-MNT-10)
        Assert.Equal(HttpStatusCode.Conflict, (await a.SendAsync(W(HttpMethod.Put, $"/api/v1/maintenance/work-orders/{id}", upd))).StatusCode);

        // TC-MNT-02/12: hoàn thành KHÔNG tự xác nhận trở lại vận hành; kết quả Có hạn chế cần ghi hạn chế
        var done = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/maintenance/work-orders/{id}/transition", new TransitionRequest(1, "HOAN_THANH", null))));
        Assert.Equal(JsonValueKind.Null, done.GetProperty("returnToService").ValueKind);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Put, $"/api/v1/maintenance/work-orders/{id}", upd with { ExpectedVersion = 2 }))).StatusCode); // sửa sau hoàn thành cần lý do
        var rts = upd with { ExpectedVersion = 2, EditReason = "Bổ sung đánh giá trở lại vận hành", ReturnToService = new("CO_HAN_CHE", null, ["Nguồn", "Đơn vị"], "KS A", null) };
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Put, $"/api/v1/maintenance/work-orders/{id}", rts))).StatusCode);
        var r2 = await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/maintenance/work-orders/{id}", rts with { ReturnToService = rts.ReturnToService! with { Restrictions = "Chỉ dùng tham khảo đến khi đo lại zero" } })));
        Assert.Equal(("HOAN_THANH", "CO_HAN_CHE"), (r2.GetProperty("status").GetString(), r2.GetProperty("returnToService").GetProperty("outcome").GetString()));

        // Hủy cần lý do; phiếu hủy vẫn trong lịch sử (TC-MNT-32)
        var w3 = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/maintenance/work-orders", new CreateWorkOrderRequest("OTHER", null, "Modem 4G tủ trạm", "KIEM_TRA", null, "Kiểm tra định kỳ", null, null, null, null, null))));
        var id3 = w3.GetProperty("workOrderId").GetGuid();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/maintenance/work-orders/{id3}/transition", new TransitionRequest(0, "DA_HUY", " ")))).StatusCode);
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/maintenance/work-orders/{id3}/transition", new TransitionRequest(0, "DA_HUY", "Trùng việc đã giao"))));
        var hist = await a.GetFromJsonAsync<List<JsonElement>>($"/api/v1/projects/{p}/maintenance/history?q=modem");
        Assert.Contains(hist!, h => h.GetProperty("kind").GetString() == "WORK_ORDER" && h.GetProperty("status").GetString() == "DA_HUY");

        // Bằng chứng: loại sai/nội dung giả bị từ chối; hợp lệ lưu kèm SHA-256; tải trái quyền bị từ chối (TC-MNT-28/44/45)
        async Task<HttpResponseMessage> Upload(HttpClient c, string name, byte[] bytes)
        {
            var form = new MultipartFormDataContent { { new ByteArrayContent(bytes), "file", name }, { new StringContent("ANH"), "kind" } };
            var m = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/maintenance/work-orders/{id}/evidence") { Content = form };
            m.Headers.Add(UserAuth.CsrfHeader, "1");
            return await c.SendAsync(m);
        }
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Upload(a, "x.exe", [0x4D, 0x5A, 1, 2])).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Upload(a, "anh.png", "khong-phai-png"u8.ToArray())).StatusCode);
        var ev = await Ok(await Upload(a, "anh hien truong.png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13]));
        Assert.Equal(64, ev.GetProperty("sha256").GetString()!.Length);
        var evId = ev.GetProperty("evidenceId").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await a.GetAsync($"/api/v1/maintenance/evidence/{evId}")).StatusCode);
        var o = await User(fx.Seed.Outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await o.GetAsync($"/api/v1/maintenance/evidence/{evId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await o.GetAsync($"/api/v1/maintenance/work-orders/{id}")).StatusCode);

        // TC-MNT-30: khách hàng của chính dự án cũng không ghi được
        var v = await User(fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await v.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/maintenance/work-orders", req with { IdempotencyKey = "v" }))).StatusCode);

        // Nhật ký trước/sau truy được (TC-MNT-39)
        var detail = await Ok(await a.GetAsync($"/api/v1/maintenance/work-orders/{id}"));
        Assert.Contains(detail.GetProperty("audit").EnumerateArray(), x => x.GetProperty("action").GetString() == "work_order.update");
        Assert.Single(detail.GetProperty("evidence").EnumerateArray());
    }

    [PostgresFact] // TC-MNT-06/07/42 + REQ-MNT-032: kế hoạch có nguồn chu kỳ, không mặc định 6 tháng, sinh việc không trùng
    public async Task KeHoach_NguonChuKy_SinhViecKhongTrung()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/maintenance/plans",
            new PlanRequest("OTHER", null, "Ắc quy trạm", "BAO_DUONG", 90, " ", DateOnly.FromDateTime(DateTime.UtcNow), null, null, null, null)))).StatusCode);
        var plan = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/maintenance/plans",
            new PlanRequest("OTHER", null, "Ắc quy trạm", "BAO_DUONG", 90, "Hướng dẫn hãng ắc quy", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(3), null, null, null, null))));
        var g1 = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/maintenance/plans/generate?days=14")));
        var g2 = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/maintenance/plans/generate?days=14")));
        Assert.Equal((1, 0), (g1.GetProperty("created").GetInt32(), g2.GetProperty("created").GetInt32()));
        var plans = await a.GetFromJsonAsync<List<JsonElement>>($"/api/v1/projects/{p}/maintenance/plans");
        var pl = Assert.Single(plans!, x => x.GetProperty("planId").GetGuid() == plan.GetProperty("planId").GetGuid());
        Assert.Equal("Hướng dẫn hãng ắc quy", pl.GetProperty("intervalSource").GetString());
        Assert.Contains("90 ngày", pl.GetProperty("dueRule").GetString());
    }
}
