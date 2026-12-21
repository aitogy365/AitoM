using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Api.ThietLap;
using AitoGSM.Domain.Alarms;
using AitoGSM.Infrastructure.Engineering;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.Setup;
using AitoGSM.Infrastructure.TimeSeries;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.TimeSeries;

/// <summary>
/// Thiết lập theo cảm biến (QĐ 24/11/2026) đầu-cuối với PostgreSQL + ClickHouse THẬT: thêm datalogger → lắp cảm biến một lần Lưu (1 kênh, 2 kênh)
/// → số đọc thô → giá trị kỹ thuật; kênh đã có số liệu thô (khai báo muộn) tính lại số liệu cũ (3a); tính thử; sửa; chuyển kênh; thay serial; gỡ.
/// Hệ số/ngưỡng/tọa độ là DỮ LIỆU THỬ.
/// </summary>
public sealed class SetupApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private ClickHouseOptions _opts = null!;
    private static readonly string BackupDir = Path.Combine(Path.GetTempPath(), "aito-sao-luu-" + Guid.NewGuid().ToString("N")[..8]);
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
            ["Engineering:WorkerEnabled"] = "false", ["Recalc:WorkerEnabled"] = "false", ["Alarms:WorkerEnabled"] = "false", ["Trash:AutoPurge"] = "false", ["Trash:BackupDir"] = BackupDir,
        });
    }

    public async Task DisposeAsync()
    {
        if (_api is not null) await _api.DisposeAsync();
        if (_opts is not null) await new ClickHouseClient(new HttpClient(), _opts).ExecuteServerAsync($"DROP DATABASE IF EXISTS {_opts.Database}", CancellationToken.None);
    }

    /// <summary>C1 phần 2 (R04): xóa vĩnh viễn cần 2 quản trị – người thứ nhất đề nghị, người thứ hai (khác) duyệt.</summary>
    private async Task<HttpResponseMessage> Purge(HttpClient first, Guid trashId, string confirm)
    {
        var r1 = await first.SendAsync(W(HttpMethod.Post, $"/api/v1/trash/{trashId}/purge", new PurgeRequest(confirm)));
        if (!r1.IsSuccessStatusCode) return r1;
        Assert.Equal(System.Net.HttpStatusCode.Accepted, r1.StatusCode); // bước 1: chỉ ghi đề nghị, chưa xóa
        Assert.Equal(System.Net.HttpStatusCode.Conflict,                  // người đề nghị không tự duyệt
            (await first.SendAsync(W(HttpMethod.Post, $"/api/v1/trash/{trashId}/purge", new PurgeRequest(confirm)))).StatusCode);
        await SetAdmin2(true); // quản trị thứ hai chỉ hoạt động trong bước duyệt (≥ 2 quản trị bật quy tắc tách nhiệm vụ ở chỗ khác)
        try
        {
            var second = await User(fx.Seed.Admin2);
            return await second.SendAsync(W(HttpMethod.Post, $"/api/v1/trash/{trashId}/purge", new PurgeRequest(confirm)));
        }
        finally { await SetAdmin2(false); }
    }

    private async Task SetAdmin2(bool active)
    {
        using var scope = _api!.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var acc = await db.Accounts.SingleOrDefaultAsync(a => a.AccountId == fx.Seed.Admin2.AccountId);
        if (acc is null) { if (!active) return; db.Accounts.Add(fx.Seed.Admin2); }
        else acc.Status = active ? "active" : "disabled";
        await db.SaveChangesAsync();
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
    private static async Task<string> Bad(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == HttpStatusCode.UnprocessableEntity, $"{(int)r.StatusCode}: {body}");
        return body;
    }

    /// <summary>Số đọc thô qua cổng tiếp nhận, theo đúng ánh xạ (nguồn, phép đo) hiện hành của kênh và thứ nguyên.</summary>
    private async Task Ingest(Guid channelId, string dimension, DateTimeOffset at, double value, string unit)
    {
        Guid source, meas;
        using (var scope = _api!.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            var m = await (from x in db.SourceMappingVersions
                           join me in db.Measurements on x.MeasurementId equals me.MeasurementId
                           join q in db.QuantityDefinitions on me.QuantityId equals q.QuantityId
                           where x.ChannelId == channelId && q.Dimension == dimension && x.SupersededAt == null && x.EffectiveFrom <= at
                                 && (x.EffectiveTo == null || x.EffectiveTo > at)
                           select new { x.SignalSourceId, x.MeasurementId }).SingleAsync();
            (source, meas) = (m.SignalSourceId, m.MeasurementId);
        }
        var c = _api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fx.Seed.Token);
        var body = $$"""
        {"schemaVersion":"1.0.0","batchId":"{{Guid.NewGuid()}}","sourceIdentityId":"{{fx.Seed.Identity}}","projectId":"{{fx.Seed.Project}}","sentAt":"{{DateTimeOffset.UtcNow:yyyy-MM-ddTHH:mm:ss.fffZ}}","readings":[
          {"sourceSampleId":"set-{{Guid.NewGuid():N}}","signalSourceId":"{{source}}","measurementId":"{{meas}}","measuredAt":"{{at:yyyy-MM-ddTHH:mm:ss.fffZ}}","rawValue":{"kind":"number","number":{{value.ToString("R", CultureInfo.InvariantCulture)}}},"sourceUnit":"{{unit}}","sourceTimestampQuality":"EDGE_ASSIGNED"}]}
        """;
        var res = await c.PostAsync("/api/v1/ingestion/batches", new StringContent(body, Encoding.UTF8, "application/json"));
        Assert.True(res.StatusCode == HttpStatusCode.Accepted, $"{(int)res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        using var s2 = _api.Services.CreateScope();
        var q2 = s2.ServiceProvider.GetRequiredService<EngineeringQueries>();
        for (var i = 0; i < 60 && (await q2.InputsByTimeAsync(fx.Seed.Project, meas, at, at, 10, default)).Count == 0; i++) await Task.Delay(500);
    }

    private async Task RunEngine()
    {
        await Task.Delay(EngineeringService.SettleDelay + TimeSpan.FromSeconds(1));
        using var scope = _api!.Services.CreateScope();
        // QM-13: sửa hệ số chỉ XẾP tính lại nền → chạy hết hàng đợi ở đây (thay worker thu-nhan) để kiểm thử tất định
        var jobs = scope.ServiceProvider.GetRequiredService<RecalcJobService>();
        var runner = scope.ServiceProvider.GetRequiredService<IRecalcChunkRunner>();
        while (await jobs.RunNextAsync("kiem-thu", runner, default)) { }
        await scope.ServiceProvider.GetRequiredService<EngineeringService>().RunAutoAsync(default);
    }

    private static object Sig(string code, Guid? ch, double y = 400, double o = 500, double r = 600, Dictionary<string, double>? coef = null, double? r0 = null, double? t0 = null) =>
        new { code, channelId = ch, coefficients = coef ?? new Dictionary<string, double>(), zeroR0 = r0, zeroT0 = t0, direction = ">", yellow = y, orange = o, red = r };

    private static object Install(string name, string type, string quantity, string unit, string method, string serial, double lo, double hi, params object[] signals) =>
        new { name, sensorType = type, quantity, unit, method, serial, rangeMin = lo, rangeMax = hi, lat = 21.0285, lon = 105.8542, elevation = 12.5, signals };

    private static JsonElement Logger(JsonElement setup, Guid id) => setup.EnumerateArray().Single(x => x.GetProperty("dataloggerId").GetGuid() == id);
    private static Guid Ch(JsonElement logger, string code) =>
        logger.GetProperty("channels").EnumerateArray().Single(c => c.GetProperty("code").GetString() == code).GetProperty("channelId").GetGuid();

    [ClickHouseFact]
    public async Task ThietLap_DauCuoi_LapCamBien_GiaTriKyThuat_SuaChuyenThayGo()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var lib = await Ok(await a.GetAsync("/api/v1/setup/library"));
        Assert.Contains(lib.GetProperty("sensorTypes").EnumerateArray(), t => t.GetProperty("code").GetString() == "MA_TILT_2AXIS");
        Assert.Equal(HttpStatusCode.Forbidden, (await (await User(fx.Seed.Viewer)).GetAsync($"/api/v1/projects/{p}/setup")).StatusCode); // khách hàng không thiết lập

        // Thêm datalogger: chỉ loại · serial · tên → tự có 8 kênh
        await Bad(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/dataloggers", new AddDataloggerRequest("HUASI_C2000_R02", "C2K-1", "Trạm thử", null)))); // chưa sẵn sàng
        var dl = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/dataloggers", new AddDataloggerRequest("SENECA_Z8AI_R02", "Z8-SET-1", "Trạm đập chính", null))));
        var dlId = dl.GetProperty("dataloggerId").GetGuid();
        Assert.Equal(8, dl.GetProperty("channels").GetInt32());
        await Bad(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/dataloggers", new AddDataloggerRequest("SENECA_Z8AI_R02", "Z8-SET-1", "Trùng", null))));
        var lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        Assert.Equal(8, lg.GetProperty("channels").GetArrayLength());
        Assert.Equal("Trạm đập chính", lg.GetProperty("station").GetString());
        var url = $"/api/v1/projects/{p}/setup/dataloggers/{dlId}/sensors";

        // Kiểm tra: thiếu ngưỡng / ngưỡng sai thứ tự / cảm biến dây rung trên kênh analog / thiếu tọa độ → 422, không ghi gì
        var bad1 = await Bad(await a.SendAsync(W(HttpMethod.Post, url, Install("PZ-01", "MA_SENSOR", "PRESSURE", "kPa", "ANALOG_CURRENT_4_20", "SN-P1", 0, 700,
            new { code = "", channelId = Ch(lg, "1"), direction = ">", yellow = 400, orange = (double?)null, red = 600 }))));
        Assert.Contains("ba ngưỡng", bad1);
        Assert.Contains("tăng dần", await Bad(await a.SendAsync(W(HttpMethod.Post, url, Install("PZ-01", "MA_SENSOR", "PRESSURE", "kPa", "ANALOG_CURRENT_4_20", "SN-P1", 0, 700,
            Sig("", Ch(lg, "1"), 600, 500, 400))))));
        Assert.Contains("không nhận tín hiệu", await Bad(await a.SendAsync(W(HttpMethod.Post, url, Install("VW-01", "VW_PIEZOMETER", "PRESSURE", "kPa", "VW_LINEAR", "SN-V1", 0, 700,
            Sig("", Ch(lg, "1"), coef: new() { ["G"] = 0.1 }, r0: 8000, t0: 25))))));

        // Lắp cảm biến 4–20 mA ở kênh 1 – một lần Lưu
        var pz = await Ok(await a.SendAsync(W(HttpMethod.Post, url, Install("PZ-01", "MA_SENSOR", "PRESSURE", "kPa", "ANALOG_CURRENT_4_20", "SN-P1", 0, 700, Sig("", Ch(lg, "1"))))));
        var pzId = pz.GetProperty("pointId").GetGuid();
        Assert.Contains("đã có cảm biến", await Bad(await a.SendAsync(W(HttpMethod.Post, url, Install("PZ-02", "MA_SENSOR", "PRESSURE", "kPa", "ANALOG_CURRENT_4_20", "SN-P2", 0, 700, Sig("", Ch(lg, "1")))))));
        Assert.Contains("Serial", await Bad(await a.SendAsync(W(HttpMethod.Post, url, Install("PZ-02", "MA_SENSOR", "PRESSURE", "kPa", "ANALOG_CURRENT_4_20", "sn-p1", 0, 700, Sig("", Ch(lg, "2")))))));
        Assert.Contains("đã có trong dự án", await Bad(await a.SendAsync(W(HttpMethod.Post, url, Install("PZ-01", "MA_SENSOR", "PRESSURE", "kPa", "ANALOG_CURRENT_4_20", "SN-P9", 0, 700, Sig("", Ch(lg, "2")))))));

        // Đo nghiêng 2 trục: 2 tín hiệu chiếm 2 kênh, ngưỡng riêng từng trục; kênh trùng bị chặn
        Assert.Contains("đã chọn", await Bad(await a.SendAsync(W(HttpMethod.Post, url, Install("NG-01", "MA_TILT_2AXIS", "ANGLE", "°", "ANALOG_CURRENT_4_20", "SN-T1", -15, 15,
            Sig("A", Ch(lg, "3"), 5, 8, 10), Sig("B", Ch(lg, "3"), 5, 8, 10))))));
        var ng = await Ok(await a.SendAsync(W(HttpMethod.Post, url, Install("NG-01", "MA_TILT_2AXIS", "ANGLE", "°", "ANALOG_CURRENT_4_20", "SN-T1", -15, 15,
            Sig("A", Ch(lg, "3"), 5, 8, 10), Sig("B", Ch(lg, "4"), 6, 9, 12)))));
        var ngId = ng.GetProperty("pointId").GetGuid();

        lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        var sensors = lg.GetProperty("sensors").EnumerateArray().ToList();
        Assert.Equal(["PZ-01", "NG-01"], sensors.Select(s => s.GetProperty("name").GetString()));
        var ngView = sensors[1];
        Assert.Equal(["3", "4"], ngView.GetProperty("signals").EnumerateArray().Select(s => s.GetProperty("channelCode").GetString()));
        Assert.Equal(12, ngView.GetProperty("signals")[1].GetProperty("red").GetDouble());
        Assert.Equal(21.0285, sensors[0].GetProperty("lat").GetDouble(), 6);

        // Số đọc thô → giá trị kỹ thuật (12 mA → 350 kPa; trục B 16 mA → +7,5°)
        var t1 = DateTimeOffset.UtcNow; // sau lúc nối kênh
        await Ingest(Ch(lg, "1"), "current", t1, 12, "mA");
        await Ingest(Ch(lg, "4"), "current", t1, 16, "mA");
        await RunEngine();
        lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        sensors = lg.GetProperty("sensors").EnumerateArray().ToList();
        Assert.Equal(350, sensors[0].GetProperty("signals")[0].GetProperty("value").GetDouble(), 6);
        Assert.Equal(7.5, sensors[1].GetProperty("signals")[1].GetProperty("value").GetDouble(), 6);

        // 25/11: bảng số liệu kèm SỐ ĐO GỐC (12 mA) của từng kết quả kỹ thuật
        var outPz = sensors[0].GetProperty("signals")[0].GetProperty("outputMeasurementId").GetGuid();
        var engRows = await Ok(await a.GetAsync($"/api/v1/projects/{p}/data/engineering?measurementId={outPz}" +
            $"&from={Uri.EscapeDataString(t1.AddMinutes(-1).ToString("O"))}&to={Uri.EscapeDataString(t1.AddMinutes(1).ToString("O"))}"));
        var inp = Assert.Single(engRows.GetProperty("rows")[0].GetProperty("inputs").EnumerateArray());
        Assert.Equal((12d, "mA"), (inp.GetProperty("value").GetDouble(), inp.GetProperty("unit").GetString()));

        // 25/11: cảm biến lắp ở Thiết lập (kèm 3 ngưỡng) phải được bộ cảnh báo đánh giá – trước đây thiếu trạng thái theo dõi nên bị bỏ qua
        await Task.Delay(TimeSpan.FromSeconds(3)); // bộ đánh giá chỉ lấy kết quả tính xong trước "now − 2 s" (chừa độ trễ ghi ClickHouse)
        using (var sc = _api!.Services.CreateScope())
        {
            await sc.ServiceProvider.GetRequiredService<AitoGSM.Infrastructure.Alarms.AlarmService>().RunAsync(default);
            var adb = sc.ServiceProvider.GetRequiredService<AitoDbContext>();
            Assert.True(await adb.AlarmStates.AnyAsync(x => x.MeasurementId == outPz));
            Assert.Contains(await adb.AlarmEvaluations.Where(e => e.MeasurementId == outPz).ToListAsync(), e => e.State == AlarmStates.Normal && e.Value == 350);
        }

        // 25/11: bản đồ – ba trục nối dữ liệu thật: chất lượng theo lần đánh giá, độ mới theo chu kỳ đọc, kết nối theo datalogger (chưa có máy báo về)
        var fc = await Ok(await a.GetAsync($"/api/v1/projects/{p}/map/features"));
        var pzProps = fc.GetProperty("features").EnumerateArray().Single(f => f.GetProperty("properties").GetProperty("code").GetString() == "PZ-01").GetProperty("properties");
        Assert.Equal(("VALID", "NOT_CONNECTED", "FRESH"), (pzProps.GetProperty("dataQuality").GetString(), pzProps.GetProperty("connectivity").GetString(),
            pzProps.GetProperty("freshness").GetString()));

        // Tính thử (không ghi): dải 0–1000 → 500 kPa; ngoài dải → InRange = false
        var pv = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/preview",
            Install("X", "MA_SENSOR", "PRESSURE", "kPa", "ANALOG_CURRENT_4_20", "X", 0, 1000, Sig("", Ch(lg, "1"))))));
        Assert.Equal(500, pv[0].GetProperty("value").GetDouble(), 6);
        Assert.True(pv[0].GetProperty("inRange").GetBoolean());

        // Sửa ngưỡng + tọa độ → hiệu lực ngay
        await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/setup/sensors/{pzId}",
            new { lat = 21.03, lon = 105.86, elevation = 13.0, signals = new[] { Sig("", null, 300, 450, 550) } })));
        lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        var pzv = lg.GetProperty("sensors")[0];
        Assert.Equal((21.03, 550d), (pzv.GetProperty("lat").GetDouble(), pzv.GetProperty("signals")[0].GetProperty("red").GetDouble()));

        // Chuyển kênh 1 → 2: cảm biến đi theo, cùng chuỗi số liệu
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/sensors/{pzId}/move", new { signals = new[] { new { code = "", channelId = Ch(lg, "2") } } })));
        lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        Assert.Equal("2", lg.GetProperty("sensors")[0].GetProperty("signals")[0].GetProperty("channelCode").GetString());
        Assert.Equal(JsonValueKind.Null, lg.GetProperty("channels")[0].GetProperty("pointId").ValueKind); // kênh 1 thành Trống

        // Thay cảm biến (serial mới) – vị trí đo, ngưỡng, chuỗi số liệu giữ nguyên
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/sensors/{pzId}/replace", new { serial = "SN-P1-NEW", signals = new[] { Sig("", null) } })));
        lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        pzv = lg.GetProperty("sensors")[0];
        Assert.Equal(("SN-P1-NEW", "PZ-01", 550d), (pzv.GetProperty("serial").GetString(), pzv.GetProperty("name").GetString(), pzv.GetProperty("signals")[0].GetProperty("red").GetDouble()));
        var t2 = DateTimeOffset.UtcNow; // sau lúc thay serial
        await Ingest(Ch(lg, "2"), "current", t2, 20, "mA");
        await RunEngine();
        lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        Assert.Equal(700, lg.GetProperty("sensors")[0].GetProperty("signals")[0].GetProperty("value").GetDouble(), 6);

        // Gỡ đo nghiêng: kênh 3, 4 thành Trống; số liệu cũ vẫn còn
        Assert.Equal(HttpStatusCode.NoContent, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/sensors/{ngId}/remove"))).StatusCode);
        lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        Assert.Single(lg.GetProperty("sensors").EnumerateArray());
        Assert.All(lg.GetProperty("channels").EnumerateArray().Where(c => c.GetProperty("code").GetString() is "3" or "4"),
            c => Assert.Equal(JsonValueKind.Null, c.GetProperty("pointId").ValueKind));
    }

    [ClickHouseFact]
    public async Task KhaiBaoMuon_KenhDaCoSoDocTho_TinhLaiSoLieuCu_DungLaiChuoiThoKhongDut()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        // Kiểu cũ (thiết lập nhanh Z-8AI): kênh 5 đã nối, có số đọc thô TRƯỚC khi khai báo cảm biến
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/quick-setup/z8ai",
            new QuickZ8AiRequest("Z8-LATE", [5], "COM9", 9600, "None", 1, 1, 10, null))));
        var lg = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup"))).EnumerateArray().Single(x => x.GetProperty("serial").GetString() == "Z8-LATE");
        var ch5 = Ch(lg, "5");
        var old = lg.GetProperty("channels")[4].GetProperty("raw")[0];
        Assert.Equal("Z8-LATE-K5", old.GetProperty("code").GetString());
        // sau lúc kênh được nối (thiết lập nhanh), trước lúc khai báo cảm biến; đo SÁT MỐC 10 s như bộ thu thật (giá trị tại mốc – QĐ 25/11: chốt ngay)
        var now0 = DateTimeOffset.UtcNow;
        var t0 = new DateTimeOffset((now0.UtcTicks / TimeSpan.TicksPerSecond / 10 + 1) * 10 * TimeSpan.TicksPerSecond, TimeSpan.Zero).AddMilliseconds(200);
        await Task.Delay(t0 - now0 + TimeSpan.FromMilliseconds(50));
        await Ingest(ch5, "current", t0, 8, "mA");
        // Ngưỡng cũ đặt theo mA trên chuỗi thô
        var rawId = old.GetProperty("measurementId").GetGuid();
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/alarm-rules", new AitoGSM.Api.CanhBao.CreateRuleRequest(rawId,
            [new("YELLOW", 1, "Vàng", "ABSOLUTE", [new(">", 15)]), new("RED", 2, "Đỏ", "ABSOLUTE", [new(">", 18)])], null, null, null, null))));

        // Đặt tên cảm biến trùng tên chuỗi thô cũ: được phép, chuỗi thô đổi tên chuẩn, mã định danh giữ nguyên
        Guid ptId;
        using (var scope = _api!.Services.CreateScope()) // gọi thẳng dịch vụ: lỗi (nếu có) hiện đủ vết ngăn xếp
            ptId = await scope.ServiceProvider.GetRequiredService<SensorSetupService>().InstallAsync(p, lg.GetProperty("dataloggerId").GetGuid(),
                new InstallSensorRequest("Z8-LATE-K5", "MA_SENSOR", "WATER_LEVEL", "m", "ANALOG_CURRENT_4_20", "SN-LATE", 0, 10, 21.0285, 105.8542, null,
                    [new SignalInput("", ch5, [], null, null, ">", 5, 6, 7)]), fx.Seed.Admin.AccountId.ToString(), default);
        await RunEngine();
        lg = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup"))).EnumerateArray().Single(x => x.GetProperty("serial").GetString() == "Z8-LATE");
        var raw = lg.GetProperty("channels")[4].GetProperty("raw")[0];
        Assert.Equal(old.GetProperty("measurementId").GetGuid(), raw.GetProperty("measurementId").GetGuid());
        Assert.Equal("Z8-LATE-K5-I", raw.GetProperty("code").GetString());
        var sig = lg.GetProperty("sensors")[0].GetProperty("signals")[0];
        Assert.Equal(ptId, lg.GetProperty("sensors")[0].GetProperty("pointId").GetGuid());
        Assert.Equal(2.5, sig.GetProperty("value").GetDouble(), 6); // 8 mA trên dải 0–10 m, số đọc TRƯỚC lúc khai báo
        Assert.Equal("m", sig.GetProperty("unit").GetString());

        // Ngưỡng cũ theo mA đã thay bằng ngưỡng của cảm biến
        using (var scope = _api!.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            Assert.False(await db.ThresholdRules.AnyAsync(r => r.MeasurementId == rawId && r.Status == AlarmRuleStatuses.Active));
            Assert.True(await db.ThresholdRules.AnyAsync(r => r.MeasurementId == sig.GetProperty("outputMeasurementId").GetGuid() && r.Status == AlarmRuleStatuses.Active));
        }
        // Hiển thị theo cảm biến: Tổng quan hiện giá trị kỹ thuật, không liệt kê số đọc thô đầu vào
        var ov = await Ok(await a.GetAsync($"/api/v1/projects/{p}/overview"));
        var os = ov.GetProperty("sensors").EnumerateArray().ToList();
        Assert.DoesNotContain(os, x => x.GetProperty("measurementId").GetGuid() == rawId);
        var mine = os.Single(x => x.GetProperty("code").GetString() == "Z8-LATE-K5");
        Assert.Equal((2.5, "m", "5"), (mine.GetProperty("value").GetDouble(), mine.GetProperty("unit").GetString(), mine.GetProperty("channel").GetString()));
        // Dữ liệu: phân vai; giá trị kỹ thuật mang thống kê của số đọc đầu vào
        var dm = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/data/measurements"))).EnumerateArray().ToList();
        Assert.Equal("INPUT", dm.Single(x => x.GetProperty("measurementId").GetGuid() == rawId).GetProperty("role").GetString());
        var outRow = dm.Single(x => x.GetProperty("code").GetString() == "Z8-LATE-K5");
        Assert.Equal("OUTPUT", outRow.GetProperty("role").GetString());
        Assert.True(outRow.GetProperty("acceptedSamples").GetInt64() >= 1);
        // Bản đồ: thẻ điểm không liệt kê số đọc thô đầu vào
        var pm = await Ok(await a.GetAsync($"/api/v1/projects/{p}/map/points/{ptId}"));
        Assert.Equal(["Z8-LATE-K5"], pm.GetProperty("measurements").EnumerateArray().Select(x => x.GetProperty("code").GetString()));
        Assert.Equal(21.0285, pm.GetProperty("location").GetProperty("coordinates")[1].GetDouble(), 6);
    }

    private async Task<long> ChCount(string table, Guid measurementId)
    {
        using var scope = _api!.Services.CreateScope();
        var ch = scope.ServiceProvider.GetRequiredService<ClickHouseClient>();
        return await ch.ScalarLongAsync($"SELECT count() FROM {ch.Database}.{table} WHERE measurement_id = toUUID('{measurementId:D}')", default);
    }

    [ClickHouseFact]
    public async Task ThemSuaXoa_ThungRac_KhoiPhuc_XoaVinhVien_SuaMoiTruong()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var dl = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/dataloggers", new AddDataloggerRequest("SENECA_Z8AI_R02", "Z8-TRASH", "Trạm thùng rác", null))));
        var dlId = dl.GetProperty("dataloggerId").GetGuid();
        var lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        var url = $"/api/v1/projects/{p}/setup/dataloggers/{dlId}/sensors";

        // Sửa mọi trường: tên, serial, dải đo (analog: hệ số suy từ dải đo → tính lại)
        var s1 = (await Ok(await a.SendAsync(W(HttpMethod.Post, url, Install("TR-01", "MA_SENSOR", "PRESSURE", "kPa", "ANALOG_CURRENT_4_20", "SN-TR1", 0, 700, Sig("", Ch(lg, "1"))))))).GetProperty("pointId").GetGuid();
        await Ingest(Ch(lg, "1"), "current", DateTimeOffset.UtcNow, 12, "mA");
        await RunEngine();
        await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/setup/sensors/{s1}", new
        {
            name = "TR-10", serial = "SN-TR10", rangeMin = 0, rangeMax = 1000, lat = 21.0285, lon = 105.8542, elevation = (double?)null, signals = new[] { Sig("", null) },
        })));
        await RunEngine();
        lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        var v = lg.GetProperty("sensors")[0];
        Assert.Equal(("TR-10", "SN-TR10", 1000d), (v.GetProperty("name").GetString(), v.GetProperty("serial").GetString(), v.GetProperty("rangeMax").GetDouble()));
        Assert.Equal(500, v.GetProperty("signals")[0].GetProperty("value").GetDouble(), 6); // 12 mA trên dải mới 0–1000
        var hist = await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup/sensors/{s1}/history"));
        Assert.Contains(hist.EnumerateArray(), h => h.GetProperty("action").GetString() == "setup.sensor.update");

        // Sửa datalogger: thêm kênh, bớt kênh chưa dùng; không bớt được kênh đã dùng
        await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/setup/dataloggers/{dlId}", new UpdateDataloggerRequest("Z8-TRASH-B", "Trạm thùng rác 2", 10))));
        lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        Assert.Equal((10, "Z8-TRASH-B", "Trạm thùng rác 2"), (lg.GetProperty("channels").GetArrayLength(), lg.GetProperty("serial").GetString(), lg.GetProperty("station").GetString()));
        await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/setup/dataloggers/{dlId}", new UpdateDataloggerRequest(null, null, 8))));
        await Bad(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/setup/dataloggers/{dlId}", new UpdateDataloggerRequest(null, null, 0))));

        // Xóa cảm biến → Thùng rác: biến mất khỏi mọi màn hình, kênh trống, tên/serial dùng lại được
        var outId = v.GetProperty("signals")[0].GetProperty("outputMeasurementId").GetGuid();
        var tr = await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/trash", new TrashRequest("SENSOR", s1))));
        var trashId = tr.GetProperty("trashId").GetGuid();
        lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        Assert.Empty(lg.GetProperty("sensors").EnumerateArray());
        Assert.DoesNotContain((await Ok(await a.GetAsync($"/api/v1/projects/{p}/data/measurements"))).EnumerateArray(), m => m.GetProperty("measurementId").GetGuid() == outId);
        Assert.Contains((await Ok(await a.GetAsync($"/api/v1/trash?projectId={p}"))).EnumerateArray(), t => t.GetProperty("trashId").GetGuid() == trashId);

        // Khôi phục → nối lại kênh 1, có giá trị lại
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/trash/{trashId}/restore")));
        await Ingest(Ch(lg, "1"), "current", DateTimeOffset.UtcNow, 20, "mA");
        await RunEngine();
        lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        Assert.Equal(("TR-10", "1"), (lg.GetProperty("sensors")[0].GetProperty("name").GetString(), lg.GetProperty("sensors")[0].GetProperty("signals")[0].GetProperty("channelCode").GetString()));
        Assert.Equal(1000, lg.GetProperty("sensors")[0].GetProperty("signals")[0].GetProperty("value").GetDouble(), 6);

        // Xóa vĩnh viễn: phải gõ đúng tên; có tệp sao lưu; PostgreSQL + ClickHouse sạch
        Assert.True(await ChCount("engineering_result", outId) > 0);
        var tr2 = (await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/trash", new TrashRequest("SENSOR", s1))))).GetProperty("trashId").GetGuid();
        await Bad(await Purge(a, tr2, "sai tên"));
        var pg = await Ok(await Purge(a, tr2, "TR-10"));
        var file = Path.Combine(BackupDir, pg.GetProperty("backupFile").GetString()!);
        Assert.True(File.Exists(file));
        await using (var gz = new System.IO.Compression.GZipStream(File.OpenRead(file), System.IO.Compression.CompressionMode.Decompress))
        {
            var backup = await JsonDocument.ParseAsync(gz);
            Assert.Equal("SENSOR", backup.RootElement.GetProperty("loai").GetString());
            Assert.True(backup.RootElement.GetProperty("postgres")[0].GetProperty("tables").TryGetProperty("core.monitoring_point", out _));
            Assert.Contains("SN-TR10", backup.RootElement.GetRawText());
        }
        using (var scope = _api!.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            Assert.False(await db.MonitoringPoints.IgnoreQueryFilters().AnyAsync(x => x.PointId == s1));
            Assert.False(await db.Measurements.IgnoreQueryFilters().AnyAsync(x => x.MeasurementId == outId));
            Assert.False(await db.PhysicalSensors.IgnoreQueryFilters().AnyAsync(x => x.SerialNumber == "SN-TR10"));
        }
        Assert.True(await ChCount("engineering_result", outId) > 0); // C1 (R04): kết quả kỹ thuật gốc được giữ lại
        Assert.DoesNotContain((await Ok(await a.GetAsync($"/api/v1/trash?projectId={p}"))).EnumerateArray(), t => t.GetProperty("trashId").GetGuid() == tr2);

        // Xóa datalogger kèm cảm biến → khôi phục cả hai
        var s2 = (await Ok(await a.SendAsync(W(HttpMethod.Post, url, Install("TR-02", "MA_SENSOR", "PRESSURE", "kPa", "ANALOG_CURRENT_4_20", "SN-TR2", 0, 700, Sig("", Ch(lg, "2"))))))).GetProperty("pointId").GetGuid();
        var trd = (await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/trash", new TrashRequest("DATALOGGER", dlId))))).GetProperty("trashId").GetGuid();
        Assert.DoesNotContain((await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup"))).EnumerateArray(), x => x.GetProperty("dataloggerId").GetGuid() == dlId);
        Assert.Equal(1, (await Ok(await a.GetAsync($"/api/v1/trash?projectId={p}"))).EnumerateArray().Single(t => t.GetProperty("trashId").GetGuid() == trd).GetProperty("children").GetInt32());
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/trash/{trd}/restore")));
        lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        Assert.Equal(s2, lg.GetProperty("sensors")[0].GetProperty("pointId").GetGuid());

        // Thêm kênh / xóa kênh trống; kênh còn lịch sử số liệu thì không xóa thẳng được
        var k9 = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/dataloggers/{dlId}/channels", new AddChannelRequest("k9"))))).GetProperty("channelId").GetGuid();
        await Bad(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/dataloggers/{dlId}/channels", new AddChannelRequest("k9"))));
        Assert.Equal("k9", (await Ok(await a.SendAsync(W(HttpMethod.Delete, $"/api/v1/projects/{p}/setup/channels/{k9}")))).GetProperty("code").GetString());
        lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        Assert.DoesNotContain(lg.GetProperty("channels").EnumerateArray(), c => c.GetProperty("code").GetString() == "k9");
        Assert.Contains("lịch sử số liệu", await Bad(await a.SendAsync(W(HttpMethod.Delete, $"/api/v1/projects/{p}/setup/channels/{Ch(lg, "2")}")))); // kênh 2 đang có cảm biến TR-02

        // Không tự xóa tài khoản đang đăng nhập
        await Bad(await a.SendAsync(W(HttpMethod.Post, "/api/v1/trash", new TrashRequest("ACCOUNT", fx.Seed.Admin.AccountId))));
    }

    [ClickHouseFact]
    public async Task XoaCamBienKhaiBaoMuon_TraSoDocThoVeKenh_KhongXoaSoLieuCu()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/quick-setup/z8ai", new QuickZ8AiRequest("Z8-OLD2", [3], "COM8", 9600, "None", 1, 1, 60, null))));
        var lg = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup"))).EnumerateArray().Single(x => x.GetProperty("serial").GetString() == "Z8-OLD2");
        var ch3 = Ch(lg, "3");
        var rawId = lg.GetProperty("channels")[2].GetProperty("raw")[0].GetProperty("measurementId").GetGuid();
        await Ingest(ch3, "current", DateTimeOffset.UtcNow, 8, "mA");
        var pt = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/dataloggers/{lg.GetProperty("dataloggerId").GetGuid()}/sensors",
            Install("OLD-3", "MA_SENSOR", "PRESSURE", "kPa", "ANALOG_CURRENT_4_20", "SN-OLD3", 0, 700, Sig("", ch3)))))).GetProperty("pointId").GetGuid();
        var tid = (await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/trash", new TrashRequest("SENSOR", pt))))).GetProperty("trashId").GetGuid();
        await Ok(await Purge(a, tid, "OLD-3"));
        lg = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup"))).EnumerateArray().Single(x => x.GetProperty("serial").GetString() == "Z8-OLD2");
        var c3 = lg.GetProperty("channels")[2];
        Assert.Equal(JsonValueKind.Null, c3.GetProperty("pointId").ValueKind);
        Assert.Equal(rawId, c3.GetProperty("raw")[0].GetProperty("measurementId").GetGuid()); // số đọc thô có trước vẫn ở kênh
        Assert.True(await ChCount("raw_reading", rawId) > 0);                                  // và không bị xóa theo cảm biến

        // Xóa "kênh" (số đọc thô chưa thuộc cảm biến): Thùng rác → kênh trống; khôi phục → số đọc thô về lại; xóa vĩnh viễn → sạch cả ClickHouse
        var tc = await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/trash", new TrashRequest("CHANNEL", ch3))));
        Assert.Equal("Z-8AI Z8-OLD2 · kênh 3", tc.GetProperty("label").GetString());
        lg = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup"))).EnumerateArray().Single(x => x.GetProperty("serial").GetString() == "Z8-OLD2");
        Assert.Equal(0, lg.GetProperty("channels")[2].GetProperty("raw").GetArrayLength());
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/trash/{tc.GetProperty("trashId").GetGuid()}/restore")));
        lg = (await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup"))).EnumerateArray().Single(x => x.GetProperty("serial").GetString() == "Z8-OLD2");
        Assert.Equal(rawId, lg.GetProperty("channels")[2].GetProperty("raw")[0].GetProperty("measurementId").GetGuid());
        var tc2 = await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/trash", new TrashRequest("CHANNEL", ch3))));
        await Ok(await Purge(a, tc2.GetProperty("trashId").GetGuid(), "Z-8AI Z8-OLD2 · kênh 3"));
        Assert.True(await ChCount("raw_reading", rawId) > 0); // C1 (R04): xóa vĩnh viễn KHÔNG xóa số liệu đo gốc
        await Bad(await a.SendAsync(W(HttpMethod.Post, "/api/v1/trash", new TrashRequest("CHANNEL", ch3)))); // kênh đã trống
    }

    /// <summary>
    /// Danh mục cấu trúc lại 25/11: datalogger dây rung lắp Temperature (chỉ nhiệt điện trở của kênh) và Weir Monitor chữ V;
    /// số đọc → giá trị kỹ thuật đúng tài liệu: ISO 1438:2017 §12.5 (90°, h = 212 mm, Cd = 0,600) → 0,029 6 m³/s = 29,6 L/s.
    /// </summary>
    [ClickHouseFact]
    public async Task DanhMucMoi_NhietDo_DapTranChuV_TinhDung()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var lib = await Ok(await a.GetAsync("/api/v1/setup/library"));
        Assert.Contains(lib.GetProperty("sensorTypes").EnumerateArray(), t => t.GetProperty("code").GetString() == "VW_WEIR_V" && t.GetProperty("group").GetString() == "VW");
        var dl = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/dataloggers", new AddDataloggerRequest("GEOSITER_VWRTU_R03", "VWRTU-DM-1", "Trạm danh mục", null))));
        var dlId = dl.GetProperty("dataloggerId").GetGuid();
        var lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        var url = $"/api/v1/projects/{p}/setup/dataloggers/{dlId}/sensors";

        await Ok(await a.SendAsync(W(HttpMethod.Post, url, Install("TEMP-01", "VW_TEMPERATURE", "TEMPERATURE", "°C", "TEMPERATURE_DIRECT", "SN-TEMP-1", -20, 80,
            Sig("", Ch(lg, "1"), 40, 50, 60)))));
        await Ok(await a.SendAsync(W(HttpMethod.Post, url, Install("WEIR-01", "VW_WEIR_V", "FLOW", "L/s", "VW_WEIR_VNOTCH", "SN-WEIR-1", 0, 100,
            Sig("", Ch(lg, "2"), 50, 60, 70, new() { ["G"] = -0.05, ["E"] = 212, ["CD"] = 0.600, ["THETA"] = 90, ["KH"] = 0.85 }, r0: 4000)))));

        var t = DateTimeOffset.UtcNow;
        await Ingest(Ch(lg, "1"), "temperature", t, 24.5, "°C");
        await Ingest(Ch(lg, "2"), "frequency", t, 2000, "Hz"); // R = 2000²/1000 = 4000 = R0 → H = E = 212 mm
        await RunEngine();
        lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        var sensors = lg.GetProperty("sensors").EnumerateArray().ToDictionary(x => x.GetProperty("name").GetString()!, x => x.GetProperty("signals")[0]);
        Assert.Equal(24.5, sensors["TEMP-01"].GetProperty("value").GetDouble(), 6);
        Assert.Equal(29.6, sensors["WEIR-01"].GetProperty("value").GetDouble(), 1);
        Assert.Equal("L/s", sensors["WEIR-01"].GetProperty("unit").GetString());
    }

    /// <summary>
    /// Công thức gộp nhiều dây (25/11): Load Cell 3 dây (trung bình – Geokon 4900), Settlement có cảm biến chuẩn (Geokon 4650: ví dụ hãng 0,416 m),
    /// Inclinometer chuỗi 3 đoạn cộng dồn từ đáy (Geokon 6300 Eq.4); đổi tên cảm biến giữ đúng tên kết quả của tín hiệu chính.
    /// </summary>
    /// <summary>
    /// GL-SP (sự cố VPS 20/12/2026): tần số và nhiệt độ của CÙNG một mốc về hai lô cách nhau ~1 phút → lõi tính đã tính ngay khi có tần số
    /// (thiếu nhiệt độ → UNAVAILABLE INPUT_TEMPERATURE_MISSING) và không bao giờ tính lại (1 137 mốc rỗng ở dự án đập đất).
    /// Yêu cầu: (1) công thức có bù nhiệt CHỜ nhiệt độ đi kèm (≤ CompanionWait) rồi mới tính; (2) kết quả rỗng vì thiếu đầu vào được TỰ TÍNH LẠI khi đầu vào về.
    /// </summary>
    [ClickHouseFact]
    public async Task NhietDoVeMuon_ChoRoiTinh_KetQuaRongDuocTinhLai()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var dl = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/dataloggers", new AddDataloggerRequest("GEOSITER_VWRTU_R03", "VWRTU-TRE-1", "Trạm nhiệt độ về muộn", null))));
        var dlId = dl.GetProperty("dataloggerId").GetGuid();
        var lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/dataloggers/{dlId}/sensors", Install("PZT-01", "VW_PIEZOMETER", "PRESSURE", "kPa", "GEOKON_LINEAR", "SN-PZT-1", 0, 700,
            Sig("", Ch(lg, "1"), 400, 500, 600, new() { ["G"] = -0.155, ["K"] = 0.12 }, r0: 8800, t0: 25)))));
        Guid output, formula;
        using (var scope = _api!.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            var f = await (from x in db.Formulas join m in db.Measurements on x.OutputMeasurementId equals m.MeasurementId
                           join pt in db.MonitoringPoints on m.PointId equals pt.PointId
                           where pt.ProjectId == p && pt.Code == "PZT-01" && x.SupersededAt == null select x).SingleAsync();
            (output, formula) = (f.OutputMeasurementId, f.FormulaId);
        }
        async Task<List<EngineeringRow>> Current(DateTimeOffset at)
        {
            using var s = _api!.Services.CreateScope();
            return await s.ServiceProvider.GetRequiredService<EngineeringQueries>().CurrentAsync(p, output, at, at.AddSeconds(1), 10, default);
        }
        var hz = Math.Sqrt(8000 * 1000.0);   // R1 = 8000 → P = −0,155·(8000 − 8800) + 0,12·(27 − 25) = 124,24 kPa
        const double want = 124.24;

        // (1) tần số về trước, nhiệt độ chưa về → lượt AUTO CHỜ (không ghi kết quả rỗng); nhiệt độ về → tính đúng
        // thời điểm đo phải sau lúc lắp (ánh xạ kênh có hiệu lực từ lúc lưu) và không ở tương lai; làm tròn giây (ClickHouse lưu tới ms)
        static DateTimeOffset NowSec() { var n = DateTimeOffset.UtcNow; return new DateTimeOffset(n.Ticks - n.Ticks % TimeSpan.TicksPerSecond, TimeSpan.Zero); }
        await Task.Delay(1100);
        var t1 = NowSec();
        await Ingest(Ch(lg, "1"), "frequency", t1, hz, "Hz");
        await RunEngine();
        Assert.Empty(await Current(t1));                       // mã cũ: 1 kết quả UNAVAILABLE INPUT_TEMPERATURE_MISSING, không bao giờ tính lại
        await Ingest(Ch(lg, "1"), "temperature", t1, 27, "°C");
        await RunEngine();
        var r1 = Assert.Single(await Current(t1));
        Assert.Equal(("VALID", want), (r1.Quality, Math.Round(r1.Value!.Value, 6)));

        // (2) kết quả đã lỡ ghi rỗng (tính lại khi chưa có nhiệt độ) → nhiệt độ về sau → tự tính lại thành có số
        await Task.Delay(1100);
        var t2 = NowSec();
        await Ingest(Ch(lg, "1"), "frequency", t2, hz, "Hz");
        using (var scope = _api!.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<EngineeringService>().RecalculateAsync(formula, t2.AddMinutes(-1), t2.AddMinutes(1), "Thử: tính khi chưa có nhiệt độ", "kiem-thu", default);
        var empty = Assert.Single(await Current(t2));
        Assert.Equal(("UNAVAILABLE", "INPUT_TEMPERATURE_MISSING"), (empty.Quality, empty.Reason));
        await Ingest(Ch(lg, "1"), "temperature", t2, 27, "°C");
        using (var scope = _api!.Services.CreateScope())
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<EngineeringService>().RepairMissingInputsAsync(p, t1.AddHours(-1), "Thử: nhiệt độ về muộn", "kiem-thu", default));
        var fixedRow = Assert.Single(await Current(t2));
        Assert.Equal(("VALID", want, 2), (fixedRow.Quality, Math.Round(fixedRow.Value!.Value, 6), fixedRow.Versions));
        using (var scope = _api!.Services.CreateScope())   // chạy lại: không còn gì để sửa
            Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<EngineeringService>().RepairMissingInputsAsync(p, t1.AddHours(-1), "Thử lần 2", "kiem-thu", default));
    }

    [ClickHouseFact]
    public async Task CongThucGop_LoadCell_LunChuan_IpiCongDon()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var dl = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/dataloggers", new AddDataloggerRequest("GEOSITER_VWRTU_R03", "VWRTU-GOP-1", "Trạm gộp", null))));
        var dlId = dl.GetProperty("dataloggerId").GetGuid();
        var lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        var url = $"/api/v1/projects/{p}/setup/dataloggers/{dlId}/sensors";
        static double Hz(double digit) => Math.Sqrt(digit * 1000);

        // Load Cell 3 dây: hệ số + zero (trung bình không tải) ở dây 1; dây 2, 3 chỉ chọn kênh
        await Ok(await a.SendAsync(W(HttpMethod.Post, url, Install("LC-01", "VW_LOAD_CELL_3", "FORCE", "kN", "VW_LOADCELL_AVG", "SN-LC-1", 0, 1000,
            Sig("G1", Ch(lg, "1"), 400, 500, 600, new() { ["G"] = -0.5 }, r0: 7000), Sig("G2", Ch(lg, "2")), Sig("G3", Ch(lg, "3"))))));
        // Settlement + cảm biến chuẩn (hệ số, zero riêng)
        await Ok(await a.SendAsync(W(HttpMethod.Post, url, Install("LUN-01", "VW_SETTLEMENT_REF", "SETTLEMENT", "m", "VW_SETTLEMENT_REF", "SN-LUN-1", 0, 3.5,
            Sig("S", Ch(lg, "4"), 1, 2, 3, new() { ["G"] = -0.001765 }, r0: 9030), Sig("REF", Ch(lg, "5"), coef: new() { ["G"] = -0.001765 }, r0: 9000)))));
        // Inclinometer chuỗi 3 đoạn
        Dictionary<string, double> seg() => new() { ["G"] = 0.001, ["L"] = 1000 };
        await Ok(await a.SendAsync(W(HttpMethod.Post, url, Install("IPI-01", "VW_IPI_STRING_3", "DEFLECTION", "mm", "VW_IPI_CUMULATIVE", "SN-IPI-1", -50, 50,
            Sig("S1", Ch(lg, "6"), 20, 30, 40, seg(), r0: 6000), Sig("S2", Ch(lg, "7"), 20, 30, 40, seg(), r0: 6000), Sig("S3", Ch(lg, "8"), 20, 30, 40, seg(), r0: 6000)))));

        var t = DateTimeOffset.UtcNow;
        foreach (var (ch, d) in new[] { ("1", 6000.0), ("2", 6100.0), ("3", 6200.0), ("4", 8800.0), ("5", 9000 + 0.010 / 0.001765), ("6", 6100.0), ("7", 6200.0), ("8", 6300.0) })
            await Ingest(Ch(lg, ch), "frequency", t, Hz(d), "Hz");
        await RunEngine();
        lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        var sensors = lg.GetProperty("sensors").EnumerateArray().ToDictionary(x => x.GetProperty("name").GetString()!, x => x.GetProperty("signals"));
        Assert.Equal(3, sensors["LC-01"].GetArrayLength());                                  // dây 2, 3 hiện là dây phụ của cùng cảm biến
        Assert.Equal(450, sensors["LC-01"][0].GetProperty("value").GetDouble(), 6);          // −0,5·(6100 − 7000)
        Assert.Equal(0.41595, sensors["LUN-01"][0].GetProperty("value").GetDouble(), 6);    // ví dụ Geokon 4650: 0,416 m
        double D(double deg) => 1000 * Math.Sin(deg * Math.PI / 180);
        var ipi = sensors["IPI-01"].EnumerateArray().Select(x => x.GetProperty("value").GetDouble()).ToArray();
        Assert.Equal(3, ipi.Length);
        Assert.Equal(D(0.1), ipi[0], 6);
        Assert.Equal(D(0.1) + D(0.2), ipi[1], 6);
        Assert.Equal(D(0.1) + D(0.2) + D(0.3), ipi[2], 6);

        // Đổi tên Load Cell: kết quả vẫn mang tên tín hiệu chính (không bị đổi theo dây phụ)
        var lc = lg.GetProperty("sensors").EnumerateArray().Single(x => x.GetProperty("name").GetString() == "LC-01");
        var pid = lc.GetProperty("pointId").GetGuid();
        var sigs = lc.GetProperty("signals").EnumerateArray().Select(g => new
        {
            code = g.GetProperty("code").GetString(), channelId = (Guid?)null,
            coefficients = g.GetProperty("coefficients").Deserialize<Dictionary<string, double>>(),
            zeroR0 = g.TryGetProperty("zeroR0", out var z) && z.ValueKind == JsonValueKind.Number ? z.GetDouble() : (double?)null, zeroT0 = (double?)null,
            direction = ">", yellow = 400.0, orange = 500.0, red = 600.0,
        }).ToArray();
        await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/projects/{p}/setup/sensors/{pid}", new { name = "LC-99", lat = 21.0285, lon = 105.8542, elevation = 12.5, signals = sigs })));
        lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        var lc2 = lg.GetProperty("sensors").EnumerateArray().Single(x => x.GetProperty("name").GetString() == "LC-99").GetProperty("signals");
        Assert.All(lc2.EnumerateArray(), g => Assert.Equal("LC-99-G1", g.GetProperty("outputCode").GetString()));
    }

    /// <summary>
    /// Công thức THEO HÃNG (QĐ 25/11/2026 "chốt theo ★"): thư viện trả Hãng → Model; lắp ACE tuyến tính (phiếu 1510 số 572594, kg/cm²), GINTEC XTP mực nước
    /// (chiều ngược, Hm = Pm/9,81 + H), ACE 1010 (zero theo phiếu – không cần zero hiện trường), ACE 1380 MPBX (đoạn = điểm − điểm 1), ACE 1810 lún trừ cảm biến chuẩn;
    /// "Mực nước" của piezometer mọi hãng (Q1a 26/11/2026): Geositter kPa có cao độ đầu đo H, ACE kg/cm² tương đối (3,5 kg/cm² ≈ 35 m), thiếu đơn vị áp lực theo
    /// phiếu bị từ chối; Ougan OG-YB01 µε = G·C·(R1 − R0). Hệ số GINTEC/MPBX/1810/OG-YB01 HƯ CẤU.
    /// </summary>
    [ClickHouseFact]
    public async Task CongThucTheoHang_Ace_Gintec_TinhDung()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var lib = await Ok(await a.GetAsync("/api/v1/setup/library"));
        Assert.Equal(["GEOKON", "ACE", "GEOSITER", "GINTEC"], lib.GetProperty("brands").EnumerateArray().Select(b => b.GetProperty("code").GetString()));
        var pz = lib.GetProperty("sensorTypes").EnumerateArray().Single(t => t.GetProperty("code").GetString() == "VW_PIEZOMETER");
        Assert.Contains(pz.GetProperty("methods").EnumerateArray(), m => m.GetProperty("code").GetString() == "ACE_POLY_HZ" && m.GetProperty("brand").GetString() == "ACE");
        var dl = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/setup/dataloggers", new AddDataloggerRequest("GEOSITER_VWRTU_R03", "VWRTU-HANG-1", "Trạm hãng", null))));
        var dlId = dl.GetProperty("dataloggerId").GetGuid();
        var lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        var url = $"/api/v1/projects/{p}/setup/dataloggers/{dlId}/sensors";
        static double Hz(double digit) => Math.Sqrt(digit * 1000);

        await Ok(await a.SendAsync(W(HttpMethod.Post, url, Install("ACE-PZ", "VW_PIEZOMETER", "PRESSURE", "kg/cm²", "ACE_LINEAR", "SN-ACE-1", 0, 3.5,
            Sig("", Ch(lg, "1"), 2, 3, 4, new() { ["GF"] = -0.00118 }, r0: 8843.99)))));
        // QĐ 26/11/2026: hệ số không bắt buộc – thiếu PU_KPA không chặn lưu (chưa tính kỹ thuật tới khi bổ sung); hệ số SAI công thức vẫn bị chặn
        Assert.Contains("PU_KPA", await Bad(await a.SendAsync(W(HttpMethod.Post, url, Install("XTP-BAD", "VW_PIEZOMETER", "HEAD", "m", "GINTEC_XTP", "SN-XTP-0", 0, 500,
            Sig("", Ch(lg, "2"), 200, 300, 400, new() { ["k"] = 0.15, ["H"] = 100, ["PU_KPA"] = 1 }, r0: 8000))))));
        await Ok(await a.SendAsync(W(HttpMethod.Post, url, Install("GS-H", "VW_PIEZOMETER", "HEAD", "m", "GEOSITER_LINEAR", "SN-GSH-1", 0, 100,
            Sig("", Ch(lg, "9"), 60, 70, 80, new() { ["G"] = -0.08937, ["PU_KPA"] = 1, ["H"] = 50 }, r0: 8153)))));
        await Ok(await a.SendAsync(W(HttpMethod.Post, url, Install("ACE-H", "VW_PIEZOMETER", "HEAD", "m", "ACE_LINEAR", "SN-ACEH-1", 0, 50,
            Sig("", Ch(lg, "10"), 40, 45, 48, new() { ["GF"] = -0.00118, ["PU_KPA"] = 98.0665 }, r0: 8843.99)))));
        await Ok(await a.SendAsync(W(HttpMethod.Post, url, Install("OG-YB", "VW_STRAIN", "STRAIN", "µε", "GEOSITER_OGYB01", "SN-OGYB-1", 0, 3000,
            Sig("", Ch(lg, "11"), 1000, 1500, 2000, new() { ["G"] = 4.0, ["C"] = 0.98 }, r0: 1700)))));
        await Ok(await a.SendAsync(W(HttpMethod.Post, url, Install("XTP-H", "VW_PIEZOMETER", "HEAD", "m", "GINTEC_XTP", "SN-XTP-1", 0, 500,
            Sig("", Ch(lg, "2"), 200, 300, 400, new() { ["k"] = 0.15, ["H"] = 100 }, r0: 8000)))));
        await Ok(await a.SendAsync(W(HttpMethod.Post, url, Install("T-1010", "VW_TEMPERATURE_VW", "TEMPERATURE", "°C", "ACE_1010", "SN-1010-1", -40, 150,
            Sig("", Ch(lg, "3"), 40, 50, 60, new() { ["GF"] = 0.03209, ["ZR"] = 5697.63955 })))));
        // ACE 1380 theo phiếu (QĐ 29/11/2026): A·Hz² + B·Hz + C, C ĐÚNG như phiếu – ở đây C của từng điểm làm giá trị = 0 tại số đọc lắp đặt f0
        Dictionary<string, double> ab(double f0) => new() { ["A"] = 0.00001, ["B"] = 0.01, ["C"] = -(0.00001 * f0 * f0 + 0.01 * f0) };
        await Ok(await a.SendAsync(W(HttpMethod.Post, url, Install("MPBX-1", "VW_MPBX_SECTION_3", "DISPLACEMENT", "mm", "ACE_MPBX_SECTION", "SN-MPBX-1", 0, 100,
            Sig("P1", Ch(lg, "4"), 20, 30, 40, ab(1500), r0: 1500.0 * 1500 / 1000), Sig("P2", Ch(lg, "5"), 20, 30, 40, ab(1700), r0: 1700.0 * 1700 / 1000),
            Sig("P3", Ch(lg, "6"), 20, 30, 40, ab(1800), r0: 1800.0 * 1800 / 1000)))));
        await Ok(await a.SendAsync(W(HttpMethod.Post, url, Install("LUN-ACE", "VW_SETTLEMENT_REF", "SETTLEMENT", "mm", "ACE_SETTLEMENT_REF", "SN-1810-1", 0, 3500,
            Sig("S", Ch(lg, "7"), 1000, 2000, 3000, new() { ["GF"] = -0.00071 }, r0: 8900), Sig("REF", Ch(lg, "8"), coef: new() { ["GF"] = -0.00075 }, r0: 8900)))));

        var t = DateTimeOffset.UtcNow;
        foreach (var (ch, f) in new[] { ("1", 2424.1), ("2", Hz(7000)), ("3", 2539.6), ("4", 1600.0), ("5", 1700.0), ("6", 2000.0),
            ("7", Hz(8900 - 0.1 / 0.00071)), ("8", Hz(8900 - 0.02 / 0.00075)), ("9", Hz(6200)), ("10", 2424.1), ("11", Hz(1800)) })
            await Ingest(Ch(lg, ch), "frequency", t, f, "Hz");
        await RunEngine();
        lg = Logger(await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup")), dlId);
        var s = lg.GetProperty("sensors").EnumerateArray().ToDictionary(x => x.GetProperty("name").GetString()!, x => x.GetProperty("signals"));
        double Val(string n, int i = 0)
        {
            var g = s[n][i].GetProperty("value");
            Assert.True(g.ValueKind == JsonValueKind.Number, $"{n}[{i}] chưa có giá trị kỹ thuật: {s[n][i]}"); // in lý do (reason) khi lõi tính không ra số
            return g.GetDouble();
        }
        Assert.Equal(-0.00118 * (2424.1 * 2424.1 / 1000 - 8843.99), Val("ACE-PZ"), 6);   // ≈ 3,50 kg/cm² (phiếu 572594)
        Assert.Equal(150.0 / 9.81 + 100, Val("XTP-H"), 6);                                  // số đọc giảm → áp lực dương → mực nước
        Assert.Equal(0.03209 * (2539.6 * 2539.6 / 1000 - 5697.63955), Val("T-1010"), 6);
        double D(double f, double f0) => 0.00001 * (f * f - f0 * f0) + 0.01 * (f - f0);
        Assert.Equal(D(1600, 1500), Val("MPBX-1", 0), 6);
        Assert.Equal(D(1700, 1700) - D(1600, 1500), Val("MPBX-1", 1), 6);
        Assert.Equal(D(2000, 1800) - D(1600, 1500), Val("MPBX-1", 2), 6);
        Assert.Equal(800, Val("LUN-ACE"), 4);                                                // (0,1 − 0,02) kg/cm² = 800 mm nước
        Assert.Equal(-0.08937 * (6200 - 8153) / 9.80665 + 50, Val("GS-H"), 6);              // H = P·0,10197 + cao độ đặt đầu đo
        Assert.Equal(-0.00118 * (2424.1 * 2424.1 / 1000 - 8843.99) * 10, Val("ACE-H"), 6);  // 1 kg/cm² = 10 m nước, tương đối
        Assert.Equal(4.0 * 0.98 * 100, Val("OG-YB"), 6);
        var pz2 = lib.GetProperty("sensorTypes").EnumerateArray().Single(t => t.GetProperty("code").GetString() == "VW_PIEZOMETER")
            .GetProperty("quantities").EnumerateArray().Single(q => q.GetProperty("code").GetString() == "HEAD");
        Assert.Equal(["PU_KPA", "H"], pz2.GetProperty("extraFields").EnumerateArray().Select(f => f.GetProperty("name").GetString()));
        Assert.Contains(lib.GetProperty("pressureUnits").EnumerateArray(), u => u.GetProperty("unit").GetString() == "kg/cm²" && u.GetProperty("kpa").GetDouble() == 98.0665);
    }
}
