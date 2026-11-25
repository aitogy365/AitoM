using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Api.Edge;
using AitoMonitoring.Contracts.Edge;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AitoMonitoring.IntegrationTests.Edge;

/// <summary>G2-1: API collector (ICD-R01-03 §8) và quản trị thiết bị. Thiết bị/serial HƯ CẤU.</summary>
public sealed class EdgeApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private HttpClient Machine(string? token)
    {
        var c = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        if (token is not null) c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    private async Task<HttpClient> User(Account a)
    {
        var c = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        var r = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new LoginRequest(a.Email, SeedData.Password)) };
        r.Headers.Add(UserAuth.CsrfHeader, "1");
        Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(r)).StatusCode);
        return c;
    }

    private static HttpRequestMessage Put(string url, object body)
    {
        var r = new HttpRequestMessage(HttpMethod.Put, url) { Content = JsonContent.Create(body) };
        r.Headers.Add(UserAuth.CsrfHeader, "1");
        return r;
    }

    private static RawArtifactUpload Raw(byte[] content, string? sha = null) => new(
        sha ?? Convert.ToHexStringLower(SHA256.HashData(content)), Convert.ToBase64String(content), "application/octet-stream",
        "huasi-dct20s", "0.1.0", "HS-HU-CAU-01", DateTimeOffset.UtcNow, RawParseStatuses.Parsed, null);

    [PostgresFact]
    public async Task KhongKhoa_401_KhoaThuHoi_ThanhMayChuaGan_KhongThayDuLieu()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Machine(null).GetAsync("/api/v1/edge/configuration")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Machine("ngan").GetAsync("/api/v1/edge/configuration")).StatusCode); // sai định dạng khóa
        // QĐ 25/11 (bỏ mã kết nối): khóa đã thu hồi = máy CHƯA GÁN → cấu hình rỗng, không gửi được bản tin gốc/số liệu
        var cfg = (await Machine(fx.Seed.RevokedToken).GetFromJsonAsync<EdgeConfiguration>("/api/v1/edge/configuration"))!;
        Assert.Equal((Guid.Empty, 0, 0), (cfg.ProjectId, cfg.Devices.Count, cfg.Signals.Count));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Machine(fx.Seed.RevokedToken).PostAsJsonAsync("/api/v1/edge/raw-artifacts", Raw([1, 2, 3]))).StatusCode);
    }

    [PostgresFact] // Phiên người dùng (kể cả AITOGY) không dùng được API collector
    public async Task PhienNguoiDung_KhongGoiDuocApiCollector()
    {
        var admin = await User(fx.Seed.Admin);
        Assert.Equal(HttpStatusCode.Unauthorized, (await admin.GetAsync("/api/v1/edge/configuration")).StatusCode);
    }

    [PostgresFact] // ICD03-T04: cấu hình chứa thiết bị/kênh/ánh xạ của đúng danh tính – không lẫn dự án khác
    public async Task CauHinh_DungPhamViDanhTinh()
    {
        Guid logger = Guid.CreateVersion7(), ch = Guid.CreateVersion7(), src = Guid.CreateVersion7(), foreignLogger = Guid.CreateVersion7();
        var serial = "HS-HU-CAU-" + Guid.NewGuid().ToString("N")[..6];
        await using (var db = fx.CreateDb())
        {
            db.Dataloggers.Add(new Datalogger { DataloggerId = logger, Manufacturer = "Huasi", ModelCode = "DCT20S", SerialNumber = serial, ProfileCode = "HUASI_DCT20S_R02", Transport = "TCP_PUSH", ClockTimezone = "Asia/Ho_Chi_Minh" });
            db.Dataloggers.Add(new Datalogger { DataloggerId = foreignLogger, Manufacturer = "Huasi", ModelCode = "DCT20S", SerialNumber = serial + "-KHAC" });
            db.PhysicalChannels.Add(new PhysicalChannel { ChannelId = ch, DataloggerId = logger, ChannelCode = "1", SignalKind = "VW" });
            db.SignalSources.Add(new SignalSource { SignalSourceId = src, ProjectId = fx.Seed.Project, SourceIdentityId = fx.Seed.Identity, Kind = "VIA_CHANNEL" });
            await db.SaveChangesAsync();
            db.SourceMappingVersions.Add(new SourceMappingVersion
            {
                MappingVersionId = Guid.CreateVersion7(), SignalSourceId = src, MeasurementId = fx.Seed.Measurement, ChannelId = ch,
                EffectiveFrom = SeedData.MappingFrom, RecordedAt = DateTimeOffset.UtcNow, Revision = 1, ChangeReason = "kiểm thử G2", ChangedBy = "kiem-thu",
            });
            await db.SaveChangesAsync();
        }

        var cfg = (await Machine(fx.Seed.Token).GetFromJsonAsync<EdgeConfiguration>("/api/v1/edge/configuration"))!;
        Assert.Equal(fx.Seed.Project, cfg.ProjectId);
        Assert.Equal(64, cfg.ConfigRevision.Length);
        var dev = Assert.Single(cfg.Devices, d => d.SerialNumber == serial);
        Assert.Equal("APPROVED", dev.ProfileApproval);
        Assert.Equal(300, dev.MinCycleSeconds);
        Assert.Equal("Asia/Ho_Chi_Minh", dev.ClockTimezone);
        Assert.Equal("1", Assert.Single(dev.Channels).ChannelCode);
        Assert.DoesNotContain(cfg.Devices, d => d.DataloggerId == foreignLogger);
        var sig = Assert.Single(cfg.Signals, s => s.SignalSourceId == src);
        Assert.Equal(logger, sig.DataloggerId);
        Assert.Equal("Hz", sig.CanonicalUnit);
        Assert.Contains(cfg.Signals, s => s.SignalSourceId == fx.Seed.Source && s.ChannelId == null);

        // Cùng dữ liệu → cùng revision
        var again = (await Machine(fx.Seed.Token).GetFromJsonAsync<EdgeConfiguration>("/api/v1/edge/configuration"))!;
        Assert.Equal(cfg.ConfigRevision, again.ConfigRevision);
    }

    [PostgresFact] // Bản tin gốc: lưu một lần theo SHA-256, gửi lại trả bản cũ, sai hash bị từ chối, CSDL chặn sửa/xóa
    public async Task BanTinGoc_BatBien_Idempotent()
    {
        var m = Machine(fx.Seed.Token);
        var content = Encoding.ASCII.GetBytes("FE-KHUNG-HU-CAU-" + Guid.NewGuid());
        var r1 = await m.PostAsJsonAsync("/api/v1/edge/raw-artifacts", Raw(content));
        Assert.Equal(HttpStatusCode.Created, r1.StatusCode);
        var rc1 = (await r1.Content.ReadFromJsonAsync<RawArtifactReceipt>())!;
        Assert.False(rc1.Duplicate);
        var r2 = await m.PostAsJsonAsync("/api/v1/edge/raw-artifacts", Raw(content));
        Assert.Equal(HttpStatusCode.OK, r2.StatusCode);
        Assert.Equal(rc1.ArtifactId, (await r2.Content.ReadFromJsonAsync<RawArtifactReceipt>())!.ArtifactId);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await m.PostAsJsonAsync("/api/v1/edge/raw-artifacts", Raw(content, new string('0', 64)))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await m.PostAsJsonAsync("/api/v1/edge/raw-artifacts", Raw(content) with { ParseStatus = "OK" })).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await m.PostAsJsonAsync("/api/v1/edge/raw-artifacts", Raw(content) with { ContentBase64 = "@@" })).StatusCode);

        await using var db = fx.CreateDb();
        var stored = await db.RawArtifacts.AsNoTracking().SingleAsync(a => a.ArtifactId == rc1.ArtifactId);
        Assert.Equal(content, stored.Content);
        Assert.Equal(fx.Seed.Project, stored.ProjectId);
        var ex1 = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"UPDATE ingest.raw_artifact SET content = '\\x00' WHERE artifact_id = {rc1.ArtifactId}"));
        Assert.Equal("23000", ex1.SqlState);
        var ex2 = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM ingest.raw_artifact WHERE artifact_id = {rc1.ArtifactId}"));
        Assert.Equal("23000", ex2.SqlState);
        // Trạng thái phân tích được phép cập nhật (không phải nội dung bằng chứng)
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE ingest.raw_artifact SET parse_status = 'QUARANTINED' WHERE artifact_id = {rc1.ArtifactId}");
    }

    [PostgresFact] // ICD03-T10 / cách ly: heartbeat + chẩn đoán thiết bị chưa đăng ký → admin xem được, viewer không
    public async Task Heartbeat_ChanDoan_SucKhoe()
    {
        var m = Machine(fx.Seed.Token);
        using var snap = JsonDocument.Parse("""{"spoolPending":3,"lastServerAckAt":"2026-11-23T12:00:00Z","devices":[{"serial":"HS-X","lastSampleAt":null}]}""");
        Assert.Equal(HttpStatusCode.NoContent, (await m.PostAsJsonAsync("/api/v1/edge/heartbeats", new HeartbeatRequest(DateTimeOffset.UtcNow, "0.1.0", snap.RootElement))).StatusCode);
        using var arr = JsonDocument.Parse("[1]");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await m.PostAsJsonAsync("/api/v1/edge/heartbeats", new HeartbeatRequest(DateTimeOffset.UtcNow, "0.1.0", arr.RootElement))).StatusCode);

        var serial = "LA-" + Guid.NewGuid().ToString("N")[..8];
        for (var i = 0; i < 2; i++)
            Assert.Equal(HttpStatusCode.NoContent, (await m.PostAsJsonAsync("/api/v1/edge/diagnostics",
                new DiagnosticRequest(DateTimeOffset.UtcNow, EdgeDiagnosticCodes.UnregisteredDevice, "Huasi", serial, null))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await m.PostAsJsonAsync("/api/v1/edge/diagnostics",
            new DiagnosticRequest(DateTimeOffset.UtcNow, "TU_CHE", null, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await m.PostAsJsonAsync("/api/v1/edge/diagnostics",
            new DiagnosticRequest(DateTimeOffset.UtcNow, EdgeDiagnosticCodes.UnregisteredDevice, null, null, null))).StatusCode);

        var admin = await User(fx.Seed.Admin);
        var health = (await admin.GetFromJsonAsync<CollectorHealthDto>($"/api/v1/collectors/{fx.Seed.Identity}/health"))!;
        Assert.Equal(3, health.Snapshot!.Value.GetProperty("spoolPending").GetInt32());
        Assert.Equal("0.1.0", health.CollectorVersion);
        var u = Assert.Single(health.UnregisteredDevices, x => x.SerialNumber == serial);
        Assert.Equal(2, u.SeenCount);

        var viewer = await User(fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync($"/api/v1/collectors/{fx.Seed.Identity}/health")).StatusCode);
        var outsider = await User(fx.Seed.Outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/v1/collectors/{fx.Seed.Identity}/health")).StatusCode);
    }

    [PostgresFact] // QĐ 25/11 đồng bộ thời gian: phản hồi mang giờ máy chủ; heartbeat lệch 90 s → BAD; đã hiệu chỉnh → OK + báo máy tính lệch
    public async Task DongHo_GioMayChu_DoLech()
    {
        var m = Machine(fx.Seed.Token);
        using var empty = JsonDocument.Parse("{}");
        var r = await m.PostAsJsonAsync("/api/v1/edge/heartbeats", new HeartbeatRequest(DateTimeOffset.UtcNow.AddSeconds(-90), "0.1.0", empty.RootElement));
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        Assert.True(DateTimeOffset.TryParse(Assert.Single(r.Headers.GetValues("X-Aito-Server-Time")), out var server));
        Assert.True(Math.Abs((server - DateTimeOffset.UtcNow).TotalSeconds) < 5);

        var admin = await User(fx.Seed.Admin);
        var h = (await admin.GetFromJsonAsync<CollectorHealthDto>($"/api/v1/collectors/{fx.Seed.Identity}/health"))!;
        Assert.Equal("BAD", h.Clock.State);
        Assert.InRange(h.Clock.TimestampSkewMs!.Value, -95_000, -85_000);
        Assert.False(h.Clock.Corrected);

        // bộ thu mới: máy tính chậm 90 s nhưng đã hiệu chỉnh → giờ số liệu đúng
        using var snap = JsonDocument.Parse("""{"clock":{"verified":true,"corrected":true,"offsetMs":90000,"rttMs":40}}""");
        Assert.Equal(HttpStatusCode.NoContent, (await m.PostAsJsonAsync("/api/v1/edge/heartbeats", new HeartbeatRequest(DateTimeOffset.UtcNow, "0.2.0", snap.RootElement))).StatusCode);
        h = (await admin.GetFromJsonAsync<CollectorHealthDto>($"/api/v1/collectors/{fx.Seed.Identity}/health"))!;
        Assert.Equal("OK", h.Clock.State);
        Assert.True(h.Clock.Corrected);
        Assert.Equal(90000, h.Clock.PcOffsetMs);
    }

    [PostgresFact] // Hồ sơ thiết bị gieo từ tài liệu đã duyệt; C2000 và OG-MIX bị khóa
    public async Task HoSoThietBi_TrangThaiDung()
    {
        var admin = await User(fx.Seed.Admin);
        var list = (await admin.GetFromJsonAsync<List<DeviceProfileDto>>("/api/v1/device-profiles"))!;
        Assert.Equal("APPROVED", list.Single(p => p.Code == "SENECA_Z8AI_R02").ApprovalStatus);
        Assert.Equal("EDGE_ASSIGNED", list.Single(p => p.Code == "SENECA_Z8AI_R02").ClockPolicy);
        Assert.Equal("APPROVED", list.Single(p => p.Code == "HUASI_DCT20S_R02").ApprovalStatus);
        Assert.Equal("APPROVED", list.Single(p => p.Code == "GEOSITER_VWRTU_R03").ApprovalStatus);
        Assert.Equal("BLOCKED_VENDOR_SPEC", list.Single(p => p.Code == "HUASI_C2000_R02").ApprovalStatus);
        Assert.Equal("BLOCKED_VENDOR_SPEC", list.Single(p => p.Code == "GEOSITER_OGMIX2026_R03").ApprovalStatus);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await User(fx.Seed.Viewer)).GetAsync("/api/v1/device-profiles")).StatusCode);
    }

    [PostgresFact] // Cấu hình kết nối: đúng model, không bí mật, múi giờ IANA, có audit
    public async Task CauHinhKetNoi_KiemTraVaAudit()
    {
        var id = Guid.CreateVersion7();
        await using (var db = fx.CreateDb())
        {
            db.Dataloggers.Add(new Datalogger { DataloggerId = id, Manufacturer = "Seneca", ModelCode = "Z-8AI", SerialNumber = "SN-" + Guid.NewGuid().ToString("N")[..8] });
            await db.SaveChangesAsync();
        }
        var admin = await User(fx.Seed.Admin);
        using var ok = JsonDocument.Parse("""{"slaveId":1,"port":"/dev/ttyUSB0"}""");
        using var secret = JsonDocument.Parse("""{"host":"10.0.0.2","apnPassword":"x"}""");
        var url = $"/api/v1/dataloggers/{id}/connection";
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.SendAsync(Put(url, new DataloggerConnectionRequest("HUASI_DCT20S_R02", "RS485", ok.RootElement, null, "thử")))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.SendAsync(Put(url, new DataloggerConnectionRequest("SENECA_Z8AI_R02", "RS485", secret.RootElement, null, "thử")))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.SendAsync(Put(url, new DataloggerConnectionRequest("SENECA_Z8AI_R02", "SERIAL", ok.RootElement, null, "thử")))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.SendAsync(Put(url, new DataloggerConnectionRequest("SENECA_Z8AI_R02", "RS485", ok.RootElement, "GMT+7", "thử")))).StatusCode);
        // QĐ 24/11: đổi kết nối không đổi kết quả đo → lý do tùy chọn (nhật ký vẫn ghi)
        Assert.Equal(HttpStatusCode.NoContent, (await admin.SendAsync(Put(url, new DataloggerConnectionRequest("SENECA_Z8AI_R02", "RS485", ok.RootElement, null, "Lắp tại trạm thử")))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await User(fx.Seed.Viewer)).SendAsync(Put(url, new DataloggerConnectionRequest(null, null, null, null, "x")))).StatusCode);

        await using var db2 = fx.CreateDb();
        var d = await db2.Dataloggers.AsNoTracking().SingleAsync(x => x.DataloggerId == id);
        Assert.Equal("SENECA_Z8AI_R02", d.ProfileCode);
        Assert.Equal(1, d.ConnectionConfig!.RootElement.GetProperty("slaveId").GetInt32());
        Assert.True(await db2.AuditEvents.AnyAsync(a => a.Action == "datalogger.connection" && a.TargetId == id));
    }
}
