using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AitoGSM.Api.Access;
using AitoGSM.Contracts.Edge;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AitoGSM.IntegrationTests.Edge;

/// <summary>Menu 05 – luồng khai báo thiết bị đến khi collector nhận được cấu hình (REQ-STA-001…007, 013). Dữ liệu HƯ CẤU.</summary>
public sealed class Menu05ApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private async Task<HttpClient> User(Account a)
    {
        var c = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(a.Email, SeedData.Password)))).StatusCode);
        return c;
    }
    private static HttpRequestMessage W(HttpMethod m, string url, object? body = null)
    {
        var r = new HttpRequestMessage(m, url);
        if (body is not null) r.Content = JsonContent.Create(body);
        r.Headers.Add(UserAuth.CsrfHeader, "1");
        return r;
    }
    private static async Task<Guid> Id(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        var j = await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        return j.TryGetProperty("id", out var id) ? id.GetGuid() : j.TryGetProperty("sourceIdentityId", out var s) ? s.GetGuid() : j.GetProperty("quantityId").GetGuid();
    }
    private static string U() => Guid.NewGuid().ToString("N")[..6];

    [PostgresFact]
    public async Task LuongKhaiBao_DenCauHinhCollector()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        // Trạm
        var station = (await (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/stations", new CreateStationRequest("TR-" + U(), "Trạm thử")))).Content.ReadFromJsonAsync<StationDto>())!.StationId;
        // Thiết bị + gán trạm + kênh
        var serial = "Z8-" + U();
        var logger = await Id(await a.SendAsync(W(HttpMethod.Post, "/api/v1/dataloggers", new CreateDataloggerRequest("Seneca", "Z-8AI", serial, null))));
        await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/stations/{station}/device-assignments", new AssignDeviceRequest("DATALOGGER", logger, DateTimeOffset.UtcNow.AddMinutes(-5), "Lắp thử"))));
        var ch1 = await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/dataloggers/{logger}/channels", new CreateChannelRequest("1", "AI"))));
        // Danh tính collector (token một lần)
        var issued = await (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/source-identities", new IssueCredentialRequest("Collector trạm thử")))).Content.ReadFromJsonAsync<IssuedCredentialDto>();
        // Đại lượng: đơn vị chưa đăng ký / sai thứ nguyên bị từ chối
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, "/api/v1/quantities", new CreateQuantityRequest("dong-" + U(), "current", "uA")))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, "/api/v1/quantities", new CreateQuantityRequest("dong-" + U(), "current", "V")))).StatusCode);
        var qcode = "dong-dien-" + U();
        await Id(await a.SendAsync(W(HttpMethod.Post, "/api/v1/quantities", new CreateQuantityRequest(qcode, "current", "mA"))));
        Assert.Equal(HttpStatusCode.Conflict, (await a.SendAsync(W(HttpMethod.Post, "/api/v1/quantities", new CreateQuantityRequest(qcode, "current", "mA")))).StatusCode);
        var meas = await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/measurements", new CreateMeasurementRequest("PZ-" + U() + ".mA", qcode, null))));
        // Nối kênh → phép đo
        var link = new CreateSignalLinkRequest(issued!.SourceIdentityId, ch1, meas, DateTimeOffset.UtcNow.AddMinutes(-1), "Nối kênh thử");
        await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/signal-links", link)));
        Assert.Equal(HttpStatusCode.Conflict, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/signal-links", link))).StatusCode); // trùng kênh+thứ nguyên

        // Danh sách đọc
        var loggers = (await a.GetFromJsonAsync<List<DataloggerDto>>("/api/v1/dataloggers"))!;
        var dl = loggers.Single(x => x.DataloggerId == logger);
        Assert.Equal((station, p), (dl.StationId!.Value, dl.ProjectId!.Value));
        Assert.Equal("1", Assert.Single(dl.Channels).ChannelCode);
        var links = (await a.GetFromJsonAsync<List<SignalLinkDto>>($"/api/v1/projects/{p}/signal-links"))!;
        Assert.Contains(links, l => l.ChannelId == ch1 && l.MeasurementId == meas && l.DataloggerSerial == serial);
        Assert.Contains((await a.GetFromJsonAsync<List<SourceIdentityDto>>($"/api/v1/projects/{p}/source-identities"))!, s => s.SourceIdentityId == issued.SourceIdentityId);
        Assert.Contains((await a.GetFromJsonAsync<List<MeasurementDto>>($"/api/v1/projects/{p}/measurements"))!, m => m.MeasurementId == meas && m.CanonicalUnit == "mA");

        // Collector dùng token vừa cấp nhận đúng thiết bị/kênh/ánh xạ
        var m = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        m.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", issued.Token);
        var cfg = (await m.GetFromJsonAsync<EdgeConfiguration>("/api/v1/edge/configuration"))!;
        Assert.Contains(cfg.Devices, d => d.SerialNumber == serial);
        var sig = Assert.Single(cfg.Signals);
        Assert.Equal((ch1, "current", "mA"), (sig.ChannelId!.Value, sig.Dimension, sig.CanonicalUnit));
    }

    [PostgresFact] // Thiết lập nhanh Z-8AI: một lần bấm tạo đủ phần bên trong; chạy lại không tạo trùng; collector nhận đúng cấu hình
    public async Task ThietLapNhanh_Z8AI()
    {
        var a = await User(fx.Seed.Admin);
        var pr = await a.SendAsync(W(HttpMethod.Post, "/api/v1/projects", new CreateProjectRequest(fx.Seed.Customer, "QS-" + U(), "Thử nhanh", "Asia/Ho_Chi_Minh")));
        Assert.True(pr.IsSuccessStatusCode, await pr.Content.ReadAsStringAsync());
        var p = (await pr.Content.ReadFromJsonAsync<ProjectDto>())!.ProjectId;
        var serial = "Z8Q-" + U();
        var req = new QuickZ8AiRequest(serial, [1, 2, 3, 5, 6], "com4", 38400, "None", 1, 1, 60, null);
        var r1 = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/quick-setup/z8ai", req));
        Assert.True(r1.IsSuccessStatusCode, await r1.Content.ReadAsStringAsync());
        var res = (await r1.Content.ReadFromJsonAsync<QuickZ8AiResult>())!;
        Assert.Equal("TRAM-1", res.StationCode);
        Assert.Null(res.NewToken); // QĐ 25/11: không còn mã kết nối – máy thu thập tự đăng ký rồi Gán
        Assert.Equal([1, 2, 3, 5, 6], res.Channels.Select(c => c.Channel));
        Assert.All(res.Channels, c => Assert.Equal("Mới nối", c.Status));
        Assert.Equal(5, res.Channels.Select(c => c.MeasurementCode).Distinct().Count()); // mỗi kênh một phép đo
        var dl = (await a.GetFromJsonAsync<List<DataloggerDto>>("/api/v1/dataloggers"))!.Single(x => x.DataloggerId == res.DataloggerId);
        Assert.Equal(8, dl.Channels.Count);
        Assert.Equal(p, dl.ProjectId);

        // Chạy lại (thêm kênh 4) → không tạo trùng, chỉ nối thêm kênh 4
        var r2 = (await (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/quick-setup/z8ai", req with { Channels = [1, 4] }))).Content.ReadFromJsonAsync<QuickZ8AiResult>())!;
        Assert.Null(r2.NewToken);
        Assert.Equal(("Đã nối từ trước", "Mới nối"), (r2.Channels[0].Status, r2.Channels[1].Status));
        Assert.Equal(8, (await a.GetFromJsonAsync<List<DataloggerDto>>("/api/v1/dataloggers"))!.Single(x => x.DataloggerId == res.DataloggerId).Channels.Count);

        // Máy thu thập tự đăng ký (khóa tự sinh) → báo Z-8AI ở COM4 → "Gán vào <serial>" → nhận thiết bị + 6 nguồn
        var m = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        m.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "khoa-may-" + Guid.NewGuid().ToString("N"));
        m.DefaultRequestHeaders.Add("X-Aito-Machine", "PC-" + serial);
        Assert.Empty((await m.GetFromJsonAsync<EdgeConfiguration>("/api/v1/edge/configuration"))!.Devices); // chưa gán
        var found = new { port = "COM4", baudRate = 38400, parity = "None", stopBits = 1, unitId = 1, kind = "SENECA_Z8AI", profileCode = "SENECA_Z8AI_R02", machineId = 0x0E02 };
        Assert.Equal(HttpStatusCode.NoContent, (await m.PostAsJsonAsync("/api/v1/edge/heartbeats", new { reportedAt = DateTimeOffset.UtcNow, collectorVersion = "t",
            snapshot = new Dictionary<string, object> { ["discovery.found"] = new[] { found } } })).StatusCode);
        // 28/11/2026: máy thấy đúng COM4 + địa chỉ 1 + Z-8AI → TỰ GÁN ngay (không còn bấm "Gán"); CSDL kiểm thử dùng chung có thể có
        // datalogger khác cũng khai COM4/1 chưa gán – máy nhận cả chúng (cùng đường RS-485), nên chỉ xét datalogger của dự án này
        var cfg = (await m.GetFromJsonAsync<EdgeConfiguration>("/api/v1/edge/configuration"))!;
        var dev = Assert.Single(cfg.Devices, d => d.SerialNumber == serial);
        Assert.Equal((serial, "SENECA_Z8AI_R02", "RS485"), (dev.SerialNumber, dev.ProfileCode, dev.Transport));
        Assert.Equal(6, cfg.Signals.Count(s => s.DataloggerId == dev.DataloggerId));

        // Tổng quan: 1 thiết bị chưa có máy trạm báo về, 6 cảm biến chưa có số liệu – người xem không cần hiểu khái niệm nội bộ
        var ov = (await a.GetFromJsonAsync<AitoGSM.Api.TongQuan.OverviewDto>($"/api/v1/projects/{p}/overview"))!;
        Assert.Equal(("CHUA_KET_NOI", serial), (Assert.Single(ov.Devices).Status, ov.Devices[0].Serial));
        Assert.Equal(6, ov.Sensors.Count);
        Assert.All(ov.Sensors, x => Assert.Equal(("CHUA_CO_SO_LIEU", serial), (x.Status, x.Device)));
        Assert.Equal((0, 1, 6), (ov.DevicesOk, ov.DevicesProblem, ov.SensorsNoData));

        // Sự cố 26/11/2026: máy thu thập báo cổng không có (rút bộ chuyển USB–RS485) → elapsedMs = null; Tổng quan vẫn mở được và báo LỖI rõ ràng
        Assert.Equal(HttpStatusCode.NoContent, (await m.PostAsJsonAsync("/api/v1/edge/heartbeats", new { reportedAt = DateTimeOffset.UtcNow, collectorVersion = "t",
            snapshot = new Dictionary<string, object?> { [$"seneca-z8ai.{serial}.comm"] = new Dictionary<string, object?> { ["code"] = "PORT_NOT_FOUND",
                ["error"] = "Không có cổng COM4 trên máy (các cổng hiện có: COM1)", ["unitId"] = 1, ["elapsedMs"] = null } } })).StatusCode);
        var ovLoi = await a.GetAsync($"/api/v1/projects/{p}/overview");
        Assert.True(ovLoi.IsSuccessStatusCode, await ovLoi.Content.ReadAsStringAsync());
        var dLoi = Assert.Single((await ovLoi.Content.ReadFromJsonAsync<AitoGSM.Api.TongQuan.OverviewDto>())!.Devices);
        Assert.Equal("LOI", dLoi.Status);
        Assert.Contains("COM4", dLoi.Detail);

        // Thiếu thông tin → báo lỗi dễ hiểu
        var bad = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/quick-setup/z8ai", req with { SerialNumber = "", Channels = [] }));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        Assert.Contains("serial", await bad.Content.ReadAsStringAsync());
    }

    [PostgresFact] // Một phép đo chỉ nhận một kênh; nối nhầm → đổi phép đo (đóng bản cũ, mở bản mới) từ giao diện
    public async Task MotPhepDo_MotKenh_DoiPhepDo()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var station = (await (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/stations", new CreateStationRequest("TR-" + U(), "Trạm thử")))).Content.ReadFromJsonAsync<StationDto>())!.StationId;
        var logger = await Id(await a.SendAsync(W(HttpMethod.Post, "/api/v1/dataloggers", new CreateDataloggerRequest("Seneca", "Z-8AI", "Z8-" + U(), null))));
        await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/stations/{station}/device-assignments", new AssignDeviceRequest("DATALOGGER", logger, DateTimeOffset.UtcNow.AddMinutes(-5), "Lắp thử"))));
        var ch1 = await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/dataloggers/{logger}/channels", new CreateChannelRequest("1", null))));
        var ch2 = await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/dataloggers/{logger}/channels", new CreateChannelRequest("2", null))));
        var qcode = "dong-" + U();
        await Id(await a.SendAsync(W(HttpMethod.Post, "/api/v1/quantities", new CreateQuantityRequest(qcode, "current", "mA"))));
        var m1 = await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/measurements", new CreateMeasurementRequest("K1-" + U(), qcode, null))));
        var m2 = await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/measurements", new CreateMeasurementRequest("K2-" + U(), qcode, null))));
        var t0 = DateTimeOffset.UtcNow.AddMinutes(-2);
        await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/signal-links", new CreateSignalLinkRequest(fx.Seed.Identity, ch1, m1, t0, "k1"))));
        // kênh 2 vào CÙNG phép đo của kênh 1 → từ chối
        var dup = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/signal-links", new CreateSignalLinkRequest(fx.Seed.Identity, ch2, m1, t0, "nhầm")));
        Assert.Equal(HttpStatusCode.Conflict, dup.StatusCode);
        Assert.Contains("MEASUREMENT_IN_USE", await dup.Content.ReadAsStringAsync());
        // RS-07: người không có quyền ghi không được dùng kiểm trùng để dò mã phép đo / kênh (trước: 409 kèm mã, trước cả kiểm quyền)
        var src0 = (await a.GetFromJsonAsync<List<SignalLinkDto>>($"/api/v1/projects/{p}/signal-links"))!.Single(l => l.ChannelId == ch1).SignalSourceId;
        var viewer = await User(fx.Seed.Viewer);
        var probe = await viewer.SendAsync(W(HttpMethod.Post, $"/api/v1/signal-sources/{src0}/mappings", new CreateMappingRequest(m1, ch2, null, t0, "dò")));
        Assert.NotEqual(HttpStatusCode.Conflict, probe.StatusCode);
        Assert.DoesNotContain("MEASUREMENT_IN_USE", await probe.Content.ReadAsStringAsync());
        // đổi phép đo của nguồn kênh 1 sang m2 → bản cũ đóng tại thời điểm đổi
        var src = (await a.GetFromJsonAsync<List<SignalLinkDto>>($"/api/v1/projects/{p}/signal-links"))!.Single(l => l.ChannelId == ch1).SignalSourceId;
        var t1 = DateTimeOffset.UtcNow.AddSeconds(-5);
        await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/signal-sources/{src}/mappings", new CreateMappingRequest(m2, ch1, null, t1, "đổi phép đo"))));
        var rows = (await a.GetFromJsonAsync<List<SignalLinkDto>>($"/api/v1/projects/{p}/signal-links"))!.Where(l => l.SignalSourceId == src).ToList();
        Assert.Equal(2, rows.Count);
        Assert.Contains(rows, l => l.MeasurementId == m1 && l.EffectiveTo is not null);
        Assert.Contains(rows, l => l.MeasurementId == m2 && l.EffectiveTo is null && l.Revision == 2);
        // m1 đã rảnh từ t1 → kênh 2 nối vào m1 được
        await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/signal-links", new CreateSignalLinkRequest(fx.Seed.Identity, ch2, m1, t1.AddSeconds(1), "k2"))));
    }

    [PostgresFact] // Kênh của thiết bị chưa gán vào trạm thuộc dự án → không nối được (chống chéo dự án)
    public async Task KenhNgoaiDuAn_KhongNoiDuoc()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var logger = await Id(await a.SendAsync(W(HttpMethod.Post, "/api/v1/dataloggers", new CreateDataloggerRequest("Seneca", "Z-8AI", "Z8-" + U(), null))));
        var ch = await Id(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/dataloggers/{logger}/channels", new CreateChannelRequest("1", null))));
        var r = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/signal-links",
            new CreateSignalLinkRequest(fx.Seed.Identity, ch, fx.Seed.Measurement, DateTimeOffset.UtcNow, "thử")));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        Assert.Contains("chưa được gán vào trạm", await r.Content.ReadAsStringAsync());
    }

    [PostgresFact] // REQ-ARC-002 / REQ-SYS-010: khách hàng không gọi được API Menu 05
    public async Task Viewer_KhongDungMenu05()
    {
        var v = await User(fx.Seed.Viewer);
        foreach (var url in new[] { "/api/v1/dataloggers", "/api/v1/quantities", "/api/v1/units", $"/api/v1/projects/{fx.Seed.Project}/signal-links",
                     $"/api/v1/projects/{fx.Seed.Project}/source-identities", $"/api/v1/projects/{fx.Seed.Project}/measurements" })
            Assert.Equal(HttpStatusCode.Forbidden, (await v.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await v.SendAsync(W(HttpMethod.Post, "/api/v1/quantities", new CreateQuantityRequest("x", "current", "mA")))).StatusCode);
    }
}
