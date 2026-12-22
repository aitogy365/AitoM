using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Api.DuBao;
using AitoGSM.Domain.DamSafe;
using AitoGSM.Domain.Forecast;
using AitoGSM.Infrastructure.Analytics;
using AitoGSM.Infrastructure.DamSafe;
using AitoGSM.Infrastructure.Forecast;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using AitoGSM.IntegrationTests.Infrastructure;
using AitoGSM.IntegrationTests.TimeSeries;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.Forecast;

/// <summary>
/// Đầu cuối AitoDam Safety (R09; QĐ 30/11/2026): hồ sơ đập + cấu hình phiên bản → phân tích (HST, cột nước, đẩy nổi thực đo, ổn định, FEM, bằng chứng) lưu BẤT BIẾN
/// → sự kiện (vòng đời, khóa chống lặp, tiếp nhận không hạ cấp) → báo cáo có phiên bản → phân quyền (khách hàng xem đầy đủ, không thao tác – Q2). Dữ liệu HƯ CẤU.
/// </summary>
public sealed class DamSafeApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private ClickHouseOptions _opts = null!;
    private AitoApiFactory? _api;
    private static readonly DateTimeOffset T0 = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public async Task InitializeAsync()
    {
        var url = Environment.GetEnvironmentVariable("AITO_TEST_CH");
        if (string.IsNullOrWhiteSpace(url)) return;
        _opts = new ClickHouseOptions { Url = url, Database = $"aito_it_{Guid.NewGuid():N}"[..24], User = Environment.GetEnvironmentVariable("AITO_TEST_CH_USER") ?? "default", Password = Environment.GetEnvironmentVariable("AITO_TEST_CH_PASSWORD") };
        await new ClickHouseSchema(new ClickHouseClient(new HttpClient(), _opts)).EnsureAsync(CancellationToken.None);
        _api = new AitoApiFactory(fx.ConnectionString, new Dictionary<string, string>
        {
            ["ClickHouse:Url"] = _opts.Url!, ["ClickHouse:Database"] = _opts.Database, ["ClickHouse:User"] = _opts.User, ["ClickHouse:Password"] = _opts.Password ?? "",
            ["Engineering:WorkerEnabled"] = "false", ["Alarms:WorkerEnabled"] = "false", ["DamSafe:AlertWorker"] = "false",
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
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }
    private async Task<Guid> Point(HttpClient a, string code, string type, string role, string? unit = null)
    {
        var pt = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/manual-points", new ManualPointRequest(code, null, type, [new ManualPointRole(role, unit)]))));
        return pt.GetProperty("measurements")[0].GetProperty("measurementId").GetGuid();
    }
    private async Task Write(IEnumerable<ManualReading> rows, Guid m, int expected)
    {
        using var scope = _api!.Services.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<ManualEntryService>();
        var list = rows.ToList();
        for (var i = 0; i < list.Count; i += 2000) Assert.Equal(Math.Min(2000, list.Count - i), (await svc.CommitAsync(fx.Seed.Project, list.Skip(i).Take(2000).ToList(), "kt", default)).Accepted);
        var an = scope.ServiceProvider.GetRequiredService<AnalyticsService>();
        for (var k = 0; k < 120; k++)
        {
            var (pts, _, _, _, _) = await an.SeriesAsync(fx.Seed.Project, m, T0.AddYears(-1), T0.AddYears(5), DateTimeOffset.UtcNow, new AnalysisParams(), default);
            if (pts.Count >= expected) return;
            await Task.Delay(500);
        }
        Assert.Fail("ClickHouse chưa nhận đủ số liệu");
    }

    [ClickHouseFact]
    public async Task DauCuoi_PhanTich_SuKien_BaoCao_PhanQuyen()
    {
        var a = await User(fx.Seed.Admin); var p = fx.Seed.Project;
        // ---- số liệu: mực nước hồ / hạ lưu, con lắc, 3 áp lực đáy (HST-2 có thành phần mùa + thủy tĩnh)
        var up = await Point(a, "DS-TL", "WATER_GAUGE", "RESERVOIR_UP"); var dn = await Point(a, "DS-HL", "WATER_GAUGE", "RESERVOIR_DOWN");
        var cl = await Point(a, "DS-CL1", "PLUMB", "DISP_X");
        var pz = new[] { await Point(a, "DS-PZ1", "OTHER", "PORE_PRESSURE"), await Point(a, "DS-PZ2", "OTHER", "PORE_PRESSURE"), await Point(a, "DS-PZ3", "OTHER", "PORE_PRESSURE") };
        double H(int d) => 150 + 8 * Math.Sin(2 * Math.PI * d / 365.25 + 1) + 2 * Math.Sin(2 * Math.PI * d / 61);
        const int days = 800;
        await Write(Enumerable.Range(0, days).Select(d => new ManualReading(up, T0.AddDays(d), H(d), "m")), up, days);
        await Write(Enumerable.Range(0, days).Select(d => new ManualReading(dn, T0.AddDays(d), 104, "m")), dn, days);
        await Write(Enumerable.Range(0, days / 2).Select(i => new ManualReading(cl, T0.AddDays(2 * i), 3 + 0.4 * (H(2 * i) - 140) + Math.Sin(HstCore.SeasonPhase(T0.AddDays(2 * i))) + 0.002 * i, "mm")), cl, days / 2);
        double[] xs = [2, 6, 20];
        for (var k = 0; k < 3; k++)
        {
            var x = xs[k];
            await Write(Enumerable.Range(0, days / 4).Select(i => { var hu = H(4 * i) - 100; var hd = 4.0; var hdr = hd + 0.4 * (hu + (hd - hu) * 6 / 48 - hd);
                var h = x <= 6 ? hu + (hdr - hu) * x / 6 : hdr + (hd - hdr) * (x - 6) / 42; return new ManualReading(pz[k], T0.AddDays(4 * i), 9.81 * h, "kPa"); }), pz[k], days / 4);
        }
        // ---- hồ sơ đập + cấu hình (phiên bản 1)
        var dam = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/structures",
            new StructureRequest("DAM_GRAVITY", "Đập thử nghiệm", "Hòn Dấu – VN-2000", null, null, "Khai báo"))))).GetProperty("structureId").GetGuid();
        var cfg = new
        {
            instruments = new object[]
            {
                new { measurementId = up, role = "RESERVOIR_UP" }, new { measurementId = dn, role = "RESERVOIR_DOWN" }, new { measurementId = cl, role = "DISPLACEMENT", section = "A", x = 4, y = 58 },
                new { measurementId = pz[0], role = "PIEZOMETER", section = "A", zone = "NEN", tipElevation = 100, x = 2, y = 0 },
                new { measurementId = pz[1], role = "PIEZOMETER", section = "A", zone = "NEN", tipElevation = 100, x = 6, y = 0 },
                new { measurementId = pz[2], role = "PIEZOMETER", section = "A", zone = "NEN", tipElevation = 100, x = 20, y = 0 },
            },
            sections = new[] { new { code = "A", name = "Mặt cắt A", polygon = new[] { new[] { 0.0, 0 }, new[] { 48.0, 0 }, new[] { 8.0, 60 }, new[] { 0.0, 60 } }, baseElevation = 100, concreteUnitWeight = 24,
                cohesionKpa = 300, frictionDeg = 45, strengthSource = "thử nghiệm", drainX = 6, drainEfficiency = 0.6, siltEquivalentFluid = 0, loadCases = Array.Empty<object>(),
                eGpa = 25, poisson = 0.2, alphaPerC = 1e-5, foundationTemp = 21, meshSize = 4 } },
        };
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/damsafe/dams/{dam}/config",
            new { config = new { instruments = new[] { new { measurementId = pz[0], role = "PIEZOMETER" } } }, reason = "thiếu cao độ" }))).StatusCode); // R07.2 T06
        var rev = await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/damsafe/dams/{dam}/config", new { config = cfg, reason = "Khai báo" })));
        Assert.Equal(1, rev.GetProperty("data").GetProperty("revision").GetInt32());

        // ---- phân tích (gọi thẳng dịch vụ như damsafe-worker)
        using (var scope = _api!.Services.CreateScope())
        {
            var runs = await scope.ServiceProvider.GetRequiredService<DamSafeAnalysis>().RunAsync(p, dam, "kt", default);
            Assert.Contains(runs, r => r.Module == DsModules.Hst && r.Status == ResultStatus.Valid);
            Assert.Contains(runs, r => r.Module == DsModules.Uplift && r.Status == ResultStatus.Valid);
            Assert.Contains(runs, r => r.Module == DsModules.Stability && r.Status == ResultStatus.Valid);
            Assert.Contains(runs, r => r.Module == DsModules.SectionFem && r.Status == ResultStatus.Valid);
            Assert.Contains(runs, r => r.Module == DsModules.Evidence);
            // chạy lại cùng dữ liệu → dùng lại (chống trùng kết quả)
            var again = await scope.ServiceProvider.GetRequiredService<DamSafeAnalysis>().RunAsync(p, dam, "kt", default);
            Assert.All(again.Where(r => r.Module == DsModules.Hst), r => Assert.True(r.Reused));
            // bất biến: không sửa được lần phân tích
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlRawAsync("UPDATE ds.analysis_run SET status = 'VALID'"));
        }
        var summary = await Ok(await a.GetAsync($"/api/v1/projects/{p}/damsafe/dams"));
        Assert.Equal("damsafe-1", summary.GetProperty("schemaVersion").GetString());
        var d0 = summary.GetProperty("data").EnumerateArray().Single(x => x.GetProperty("damId").GetGuid() == dam);
        Assert.Equal(1, d0.GetProperty("configRevision").GetInt32());
        var list = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/damsafe/dams/{dam}/runs"))).GetProperty("data");
        var hst = list.EnumerateArray().First(x => x.GetProperty("module").GetString() == DsModules.Hst);
        var detail = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/damsafe/runs/{hst.GetProperty("runId").GetGuid()}"))).GetProperty("data");
        Assert.Equal(HstCore.Version, detail.GetProperty("algorithmVersion").GetString());
        Assert.Equal(1, detail.GetProperty("result").GetProperty("result").GetProperty("selected").GetProperty("harmonics").GetInt32());

        // ---- sự kiện: tạo, tiếp nhận (khóa chống lặp), không đóng thẳng, đóng phải có ghi chú
        Guid evId;
        using (var scope = _api.Services.CreateScope())
        {
            var ev = await scope.ServiceProvider.GetRequiredService<DamSafeEvents>().RaiseAnalysisAsync(p, dam, Mechanisms.AbnormalSeepage, "Mặt cắt A", "IT:1", 0, "Thử",
                JsonDocument.Parse("{}"), new DamSafeConfig(), default);
            evId = ev.EventId;
        }
        var key = Guid.NewGuid().ToString();
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/damsafe/events/{evId}/actions", new { type = "ACKNOWLEDGE", idempotencyKey = key })));
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/damsafe/events/{evId}/actions", new { type = "ACKNOWLEDGE", idempotencyKey = key }))); // lặp → không lỗi, không thêm
        var evd = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/damsafe/events/{evId}"))).GetProperty("data");
        Assert.Equal(EventStatus.Acknowledged, evd.GetProperty("evt").GetProperty("status").GetString());
        Assert.Equal(2, evd.GetProperty("actions").GetArrayLength()); // CREATE + một ACKNOWLEDGE
        Assert.Equal(HttpStatusCode.Conflict, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/damsafe/events/{evId}/actions",
            new { type = "STATUS", toStatus = "CLOSED", idempotencyKey = Guid.NewGuid().ToString(), note = "x" }))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/damsafe/events/{evId}/actions",
            new { type = "STATUS", toStatus = "RESOLVED", idempotencyKey = Guid.NewGuid().ToString() }))).StatusCode);

        // ---- RS-06: thêm / xóa kênh nhận cảnh báo đập có nhật ký (ai đổi người nhận sang địa chỉ nào)
        var ch = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/damsafe/channels",
            new { kind = "EMAIL", target = "truc-ban@vi-du.vn", label = "Trực ban", minRank = 1, isBackup = false })))).GetProperty("data");
        await Ok(await a.SendAsync(W(HttpMethod.Delete, $"/api/v1/projects/{p}/damsafe/channels/{ch.GetProperty("channelId").GetGuid()}")));
        using (var scope = _api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            var ev = await db.AuditEvents.AsNoTracking().Where(e => e.ProjectId == p && e.Action.StartsWith("damsafe.channel.")).ToListAsync();
            Assert.Contains(ev, e => e.Action == "damsafe.channel.create" && e.Detail!.RootElement.GetRawText().Contains("truc-ban@vi-du.vn"));
            Assert.Contains(ev, e => e.Action == "damsafe.channel.delete" && e.TargetId == ch.GetProperty("channelId").GetGuid());
            Assert.Contains(await db.AuditEvents.AsNoTracking().Where(e => e.ProjectId == p).Select(e => e.Action).ToListAsync(), x => x == "damsafe.config");
        }

        // ---- khách hàng: xem đầy đủ, lập báo cáo, KHÔNG thao tác (Q2)
        var v = await User(fx.Seed.Viewer);
        await Ok(await v.GetAsync($"/api/v1/projects/{p}/damsafe/events?damId={dam}"));
        Assert.Equal(HttpStatusCode.Forbidden, (await v.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/damsafe/events/{evId}/actions", new { type = "NOTE", idempotencyKey = "v", note = "x" }))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await v.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/damsafe/dams/{dam}/config", new { config = cfg }))).StatusCode);
        var rep = (await Ok(await v.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/damsafe/reports", new { damId = dam, scope = "DAY", layer = "ENGINEER", date = (string?)null, format = "PDF" })))).GetProperty("data");
        var rep2 = (await Ok(await v.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/damsafe/reports", new { damId = dam, scope = "DAY", layer = "ENGINEER", date = (string?)null, format = "PDF" })))).GetProperty("data");
        Assert.Equal(rep.GetProperty("version").GetInt32() + 1, rep2.GetProperty("version").GetInt32()); // phiên bản mới, bản cũ giữ
        var pdf = await v.GetByteArrayAsync($"/api/v1/projects/{p}/damsafe/reports/{rep.GetProperty("reportId").GetGuid()}/file");
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }
}
