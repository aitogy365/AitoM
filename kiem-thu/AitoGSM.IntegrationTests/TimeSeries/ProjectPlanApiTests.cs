using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Api.ThietLap;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.TimeSeries;

/// <summary>
/// Thiết lập dự án một luồng (QĐ chủ dự án 26/11/2026): Tạo dự án → datalogger → phương thức truyền tin → cảm biến → Lưu một lần.
/// Ví dụ chuẩn của chủ dự án: cảm biến Geositer + 2 ACE ADL-200A + 1 USR-M300, đo 1 giờ/lần. Dữ liệu là THỬ.
/// </summary>
public sealed class ProjectPlanApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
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
            ["Engineering:WorkerEnabled"] = "false", ["Recalc:WorkerEnabled"] = "false", ["Alarms:WorkerEnabled"] = "false", ["Trash:AutoPurge"] = "false",
        });
    }

    public async Task DisposeAsync()
    {
        if (_api is not null) await _api.DisposeAsync();
        if (_opts is not null) await new ClickHouseClient(new HttpClient(), _opts).ExecuteServerAsync($"DROP DATABASE IF EXISTS {_opts.Database}", CancellationToken.None);
    }

    private async Task<HttpClient> Admin()
    {
        var c = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(fx.Seed.Admin.Email, SeedData.Password)))).StatusCode);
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
    private static async Task<string> Bad(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == HttpStatusCode.UnprocessableEntity, $"{(int)r.StatusCode}: {body}");
        return body;
    }

    private static PlanSensor Pz(string name, string ch, Dictionary<string, double>? coef = null, double? r0 = null) =>
        new(null, name, null, "VW_PIEZOMETER", "PRESSURE", "kPa", "GEOSITER_LINEAR", null, null, null, null, null,
            [new PlanSignal("", ch, coef, r0, null, null, null, null, null)]);

    [ClickHouseFact]
    public async Task TaoDuAn_M300_HaiAdl_CamBienChuaHeSo_RoiSuaVaDoiTanSuat()
    {
        var a = await Admin();
        var project = new PlanProject(null, null, "Khách hàng thử luồng mới", "Đập thử luồng mới", null, null, "Quan trắc piezometer thân đập", "Xã A, huyện B",
            21.0, 105.8, 3600);
        var m300 = new PlanGateway("g1", null, "M300 đầu đập");
        var adl1 = new PlanDatalogger(null, "ACE_ADL200A_R01", "ADL-T1", new PlanConnection("USR_M300", "g1", "COM1", 1, null, null, null, null),
            [Pz("PZ-01", "1"), Pz("PZ-02", "2"), Pz("PZ-03", "3")]);
        var adl2 = new PlanDatalogger(null, "ACE_ADL200A_R01", "ADL-T2", new PlanConnection("USR_M300", "g1", "COM2", 1, null, null, null, null), [Pz("PZ-17", "1")]);
        var z8 = new PlanDatalogger(null, "SENECA_Z8AI_R02", "Z8-T1", new PlanConnection("COLLECTOR", null, null, null, null, null, null, null),
            [new PlanSensor(null, "MN-01", null, "MA_SENSOR", "PRESSURE", "kPa", "ANALOG_CURRENT_4_20", 0, 700, null, null, null, [new PlanSignal("", "1", null, null, null, null, null, null, null)])]);

        // Tần suất 1 phút với ADL-200A → 422, không ghi gì
        var before = await CountAsync();
        Assert.Contains("ít nhất 5 phút", await Bad(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan",
            new ProjectPlan(project with { MeasureIntervalSeconds = 60 }, null, [m300], [adl1, adl2, z8])))));
        // Lỗi ở cảm biến (kênh trùng) → cả lần Lưu bị hủy: không có dự án/khách hàng/gateway nào được tạo
        var dupCh = adl1 with { Sensors = [Pz("PZ-01", "1"), Pz("PZ-02", "1")] };
        await Bad(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(project, null, [m300], [dupCh]))));
        Assert.Equal(before, await CountAsync());

        // Lưu một lần: serial cảm biến, hệ số, zero, ngưỡng, tọa độ đều để trống
        var saved = await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(project, null, [m300], [adl1, adl2, z8]))));
        var pid = saved.GetProperty("projectId").GetGuid();
        var pj = (await Ok(await a.GetAsync("/api/v1/projects"))).EnumerateArray().Single(x => x.GetProperty("projectId").GetGuid() == pid);
        Assert.Equal((3600, "Xã A, huyện B"), (pj.GetProperty("measureIntervalSeconds").GetInt32(), pj.GetProperty("address").GetString()));

        var gws = (await Ok(await a.GetAsync($"/api/v1/projects/{pid}/gateways"))).EnumerateArray().ToList();
        var gw = Assert.Single(gws);
        Assert.Equal("USR-M300", gw.GetProperty("model").GetString());
        Assert.Equal(3600, gw.GetProperty("config").GetProperty("pollSeconds").GetInt32());
        // C2 (R04) / B1 (BC 16/12): danh sách KHÔNG trả mật khẩu; chỉ xem qua GET …/mqtt-password (ghi nhật ký)
        Assert.False(gw.GetProperty("config").TryGetProperty("mqttPassword", out _));
        Assert.True(gw.GetProperty("config").GetProperty("hasMqttPassword").GetBoolean());
        var pwView = await Ok(await a.GetAsync($"/api/v1/projects/{pid}/gateways/{gw.GetProperty("gatewayId").GetString()}/mqtt-password"));
        Assert.True(pwView.GetProperty("mqttPassword").GetString()!.Length >= 24);
        var gwId = gw.GetProperty("gatewayId").GetString();

        var setup = (await Ok(await a.GetAsync($"/api/v1/projects/{pid}/setup"))).EnumerateArray().ToList();
        Assert.Equal(3, setup.Count);
        var l1 = setup.Single(x => x.GetProperty("serial").GetString() == "ADL-T1");
        Assert.Equal((gwId, "COM1", 1), (l1.GetProperty("connection").GetProperty("gatewayId").GetString(), l1.GetProperty("connection").GetProperty("port").GetString(),
            l1.GetProperty("connection").GetProperty("slaveId").GetInt32()));
        Assert.Equal(["PZ-01", "PZ-02", "PZ-03"], l1.GetProperty("sensors").EnumerateArray().Select(s => s.GetProperty("name").GetString()).Order());
        Assert.All(l1.GetProperty("sensors").EnumerateArray(), s => Assert.StartsWith("CHUA-CO-", s.GetProperty("serial").GetString()));
        var z = setup.Single(x => x.GetProperty("serial").GetString() == "Z8-T1");
        Assert.True(z.GetProperty("connection").ValueKind == JsonValueKind.Null || !z.TryGetProperty("connection", out _)); // máy thu thập: gán sau

        // Mở lại luồng: bổ sung hệ số PZ-01, gán cổng cho Z-8AI, đổi tần suất 30 phút → mọi thiết bị theo dự án
        var pz1 = l1.GetProperty("sensors").EnumerateArray().Single(s => s.GetProperty("name").GetString() == "PZ-01");
        var plan2 = new ProjectPlan(project with { ProjectId = pid, CustomerId = pj.GetProperty("customerId").GetGuid(), NewCustomerName = null, MeasureIntervalSeconds = 1800 }, null,
            [m300 with { GatewayId = Guid.Parse(gwId!) }],
            [adl1 with { DataloggerId = l1.GetProperty("dataloggerId").GetGuid(), Sensors = [Pz("PZ-01", "1", new() { ["G"] = -0.08937 }, 8153) with { PointId = pz1.GetProperty("pointId").GetGuid() }] },
             z8 with { DataloggerId = z.GetProperty("dataloggerId").GetGuid(), Connection = new PlanConnection("COLLECTOR", null, "COM5", 1, 38400, "NONE", 1, null), Sensors = [] }]);
        await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", plan2)));
        setup = (await Ok(await a.GetAsync($"/api/v1/projects/{pid}/setup"))).EnumerateArray().ToList();
        var pzSig = setup.Single(x => x.GetProperty("serial").GetString() == "ADL-T1").GetProperty("sensors").EnumerateArray()
            .Single(s => s.GetProperty("name").GetString() == "PZ-01").GetProperty("signals")[0];
        Assert.Equal((-0.08937, 8153.0), (pzSig.GetProperty("coefficients").GetProperty("G").GetDouble(), pzSig.GetProperty("zeroR0").GetDouble()));
        var zc = setup.Single(x => x.GetProperty("serial").GetString() == "Z8-T1").GetProperty("connection");
        Assert.Equal(("COM5", 1800), (zc.GetProperty("port").GetString(), zc.GetProperty("pollSeconds").GetInt32()));
        var gw2 = (await Ok(await a.GetAsync($"/api/v1/projects/{pid}/gateways"))).EnumerateArray().Single();
        Assert.Equal(1800, gw2.GetProperty("config").GetProperty("pollSeconds").GetInt32());
    }

    [ClickHouseFact]
    public async Task Adl200a_ChuaCoSerial_VanLuuDuoc_MaTam_BoSungSau()
    {
        // BUG-2 (15/12/2026, phương án a): cấu hình tại văn phòng trước khi có thiết bị – không serial vẫn lưu; bổ sung serial thật khi mở lại
        var a = await Admin();
        var project = new PlanProject(null, null, "Khách hàng thử serial", "Dự án chưa có serial", null, null, null, null, null, null, 3600);
        var adl = new PlanDatalogger(null, "ACE_ADL200A_R01", "", new PlanConnection("COLLECTOR", null, "COM7", 2, 38400, "NONE", 1, null), [Pz("PZ-01", "1")]);
        var pid = (await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(project, null, [], [adl]))))).GetProperty("projectId").GetGuid();
        var l = Assert.Single((await Ok(await a.GetAsync($"/api/v1/projects/{pid}/setup"))).EnumerateArray());
        Assert.StartsWith("CHUA-CO-", l.GetProperty("serial").GetString());
        var did = l.GetProperty("dataloggerId").GetGuid();
        var real = $"ADL{Guid.NewGuid():N}"[..12];
        var pointId = l.GetProperty("sensors")[0].GetProperty("pointId").GetGuid(); // giao diện gửi lại mã điểm của cảm biến đã có
        await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(project with { ProjectId = pid }, null, [],
            [adl with { DataloggerId = did, Serial = real, Sensors = [adl.Sensors[0] with { PointId = pointId }] }]))));
        Assert.Equal(real, Assert.Single((await Ok(await a.GetAsync($"/api/v1/projects/{pid}/setup"))).EnumerateArray()).GetProperty("serial").GetString());
    }

    [ClickHouseFact]
    public async Task Adl200a_QuaMayThuThapRs485_CauHinhChoBoDoc()
    {
        var a = await Admin();
        var project = new PlanProject(null, null, "Khách hàng thử RS-485", "Đập thử RS-485", null, null, null, null, null, null, 3600);
        var adl = new PlanDatalogger(null, "ACE_ADL200A_R01", "ADL-RS1", new PlanConnection("COLLECTOR", null, "COM7", 3, 38400, "NONE", 1, null),
            [Pz("PZ-01", "1"), new PlanSensor(null, "MV-01", null, "V_SENSOR", "PRESSURE", "kPa", "ANALOG_MV_OFFSET", null, null, null, null, null,
                [new PlanSignal("", "2", null, null, null, null, null, null, null)])]);
        // ID ngoài 1–7 → 422
        await Bad(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan",
            new ProjectPlan(project, null, [], [adl with { Connection = adl.Connection! with { SlaveId = 9 } }]))));
        var pid = (await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(project, null, [], [adl]))))).GetProperty("projectId").GetGuid();
        var l = Assert.Single((await Ok(await a.GetAsync($"/api/v1/projects/{pid}/setup"))).EnumerateArray());
        var c = l.GetProperty("connection");
        Assert.Equal(("COLLECTOR", "COM7", 3, 38400, 3600), (c.GetProperty("via").GetString(), c.GetProperty("port").GetString(), c.GetProperty("unitId").GetInt32(),
            c.GetProperty("baudRate").GetInt32(), c.GetProperty("pollSeconds").GetInt32()));
        Assert.Equal(["frequency", "temperature", "voltage"], c.GetProperty("dimensions").EnumerateArray().Select(x => x.GetString())); // có cảm biến analog C/D
        Assert.Equal("RS485", l.GetProperty("transport").GetString());
        Assert.Equal(2, l.GetProperty("sensors").GetArrayLength());
        Assert.DoesNotContain((await Ok(await a.GetAsync($"/api/v1/projects/{pid}/collector-machines"))).EnumerateArray(),
            m => m.GetProperty("assigned").GetBoolean()); // chưa gán máy nào
    }

    [ClickHouseFact]
    public async Task VwRtu_NhanQuaMangTcp_CongNhanVaMuiGioThietBi()
    {
        var a = await Admin();
        var project = new PlanProject(null, null, "Khách hàng thử TCP", "Đập thử TCP", null, null, null, null, null, null, 3600);
        var rtu = new PlanDatalogger(null, "GEOSITER_VWRTU_R03", "0000000007", new PlanConnection("COLLECTOR", null, null, null, null, null, null, null, 5020, "Asia/Shanghai"), [Pz("PZ-01", "1")]);
        await Bad(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan",
            new ProjectPlan(project, null, [], [rtu with { Connection = rtu.Connection! with { ListenPort = 80 } }])))); // cổng < 1024
        var pid = (await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(project, null, [], [rtu]))))).GetProperty("projectId").GetGuid();
        var l = Assert.Single((await Ok(await a.GetAsync($"/api/v1/projects/{pid}/setup"))).EnumerateArray());
        var c = l.GetProperty("connection");
        Assert.Equal(("COLLECTOR", 5020, 3600), (c.GetProperty("via").GetString(), c.GetProperty("listenPort").GetInt32(), c.GetProperty("pollSeconds").GetInt32()));
        Assert.Equal(("TCP_PUSH", "Asia/Shanghai"), (l.GetProperty("transport").GetString(), l.GetProperty("clockTimezone").GetString()));
    }

    [ClickHouseFact] // Z-8AI qua Ethernet (Z-KEY / Modbus TCP) – chủ dự án duyệt cách A 26/11/2026 (giả lập Phase 1)
    public async Task Z8ai_QuaEthernet_ModbusTcp_CauHinhChoMayThuThap()
    {
        var a = await Admin();
        var project = new PlanProject(null, null, "Khách hàng thử Ethernet", "Đập thử Ethernet", null, null, null, null, null, null, 300);
        PlanSensor Mn(string name, string ch) => new(null, name, null, "MA_WATER_LEVEL", "WATER_LEVEL", "m", "ANALOG_CURRENT_4_20", 0, 10, null, null, null,
            [new PlanSignal("", ch, null, null, null, null, null, null, null)]);
        var z = new PlanDatalogger(null, "SENECA_Z8AI_R02", "Z8-ETH-1", new PlanConnection("COLLECTOR", null, null, 2, null, null, null, null, Host: "127.0.0.1", TcpPort: 5502),
            [Mn("MN-01", "1"), Mn("MN-02", "2")]);
        await Bad(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(project, null, [], [z with { Connection = z.Connection! with { TcpPort = 0 } }]))));
        await Bad(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(project, null, [], [z with { Connection = z.Connection! with { Host = "co dau cach" } }]))));
        var pid = (await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(project, null, [], [z]))))).GetProperty("projectId").GetGuid();
        var l = Assert.Single((await Ok(await a.GetAsync($"/api/v1/projects/{pid}/setup"))).EnumerateArray());
        var c = l.GetProperty("connection");
        Assert.Equal(("COLLECTOR", "127.0.0.1", 5502, 2, 300), (c.GetProperty("via").GetString(), c.GetProperty("host").GetString(), c.GetProperty("tcpPort").GetInt32(),
            c.GetProperty("unitId").GetInt32(), c.GetProperty("pollSeconds").GetInt32()));
        Assert.Equal("MODBUS_TCP", l.GetProperty("transport").GetString());
        Assert.Equal(2, l.GetProperty("sensors").GetArrayLength());
    }

    [ClickHouseFact] // "Hiệu lực từ ngày…" (chủ dự án duyệt 27/11/2026 – dự án mẫu 10 tháng, nhập số liệu cũ)
    public async Task HieuLucTuNgay_DuAnMoi_MoiPhienBanLuiVeNgayChon_KhongChongKhoang()
    {
        var a = await Admin();
        var from = new DateTimeOffset(DateTime.UtcNow.Date.AddMonths(-10), TimeSpan.Zero);
        var project = new PlanProject(null, null, "Khách hàng thử hiệu lực", "Đập thử hiệu lực", null, null, null, null, 21.0, 105.8, 3600, from);
        var coef = new Dictionary<string, double> { ["G"] = -0.155, ["K"] = 0.12 };
        PlanSensor Vw(string name, string ch, double? y = null) => new(null, name, null, "VW_PIEZOMETER", "PRESSURE", "kPa", "GEOKON_LINEAR", null, null, 21.0, 105.8, null,
            [new PlanSignal("", ch, coef, 8800, 25, y is null ? null : ">", y, y + 30, y + 60)]);
        var dct = new PlanDatalogger(null, "HUASI_DCT20S_R02", "GLDEMO0000001", new PlanConnection("COLLECTOR", null, null, null, null, null, null, null, 5021, "Asia/Ho_Chi_Minh"),
            [Vw("PZ-01", "1", 150), Vw("PZ-02", "2")]);

        // tương lai / quá 13 tháng / sửa dự án có sẵn → 422, không ghi gì
        var before = await CountAsync();
        Assert.Contains("tương lai", await Bad(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(project with { EffectiveFrom = DateTimeOffset.UtcNow.AddDays(1) }, null, [], [dct])))));
        Assert.Contains("13 tháng", await Bad(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(project with { EffectiveFrom = DateTimeOffset.UtcNow.AddMonths(-14) }, null, [], [dct])))));
        Assert.Equal(before, await CountAsync());

        var pid = (await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(project, null, [], [dct]))))).GetProperty("projectId").GetGuid();
        Assert.Contains("dự án mới", await Bad(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(project with { ProjectId = pid,
            NewCustomerName = "Khách hàng thử hiệu lực" }, null, [], [])))));

        using var scope = _api!.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var sources = db.SignalSources.Where(s => s.ProjectId == pid).Select(s => s.SignalSourceId);
        var points = db.MonitoringPoints.Where(x => x.ProjectId == pid).Select(x => x.PointId);
        var sensors = db.InstallationVersions.Where(i => points.Contains(i.PointId)).Select(i => i.SensorId);
        var maps = await db.SourceMappingVersions.AsNoTracking().Where(v => sources.Contains(v.SignalSourceId) && v.SupersededAt == null).ToListAsync();
        Assert.NotEmpty(maps);
        // phiên bản đang dùng: hiệu lực từ ngày đã chọn; phiên bản trung gian (kênh thô trước khi lắp) đã bị thay, không còn khoảng nào chồng nhau
        Assert.All(maps, v => Assert.Equal((from, (DateTimeOffset?)null), (v.EffectiveFrom, v.EffectiveTo)));
        Assert.Equal(maps.Count, maps.Select(v => v.SignalSourceId).Distinct().Count());
        Assert.All(await db.InstallationVersions.AsNoTracking().Where(v => points.Contains(v.PointId) && v.SupersededAt == null).ToListAsync(), v => Assert.Equal(from, v.EffectiveFrom));
        var cals = await db.CalibrationVersions.AsNoTracking().Where(v => sensors.Contains(v.SensorId) && v.SupersededAt == null).ToListAsync();
        var zeros = await db.ZeroReadings.AsNoTracking().Where(v => sensors.Contains(v.SensorId) && v.SupersededAt == null).ToListAsync();
        var formulas = await db.Formulas.AsNoTracking().Where(v => v.ProjectId == pid && v.SupersededAt == null).ToListAsync();
        var rules = await db.ThresholdRules.AsNoTracking().Where(v => v.ProjectId == pid).ToListAsync();
        Assert.Equal((2, 2, 2, 1), (cals.Count, zeros.Count, formulas.Count, rules.Count));
        Assert.All(cals, v => Assert.Equal(from, v.EffectiveFrom));
        Assert.All(zeros, v => Assert.Equal(from, v.EffectiveFrom));
        Assert.All(formulas, v => Assert.Equal(from, v.EffectiveFrom));
        Assert.All(rules, v => Assert.Equal(from, v.EffectiveFrom));
        // dấu vết giữ nguyên: thời điểm ghi nhận là lúc lưu, không bị lùi
        Assert.All(formulas, v => Assert.True(v.RecordedAt > DateTimeOffset.UtcNow.AddMinutes(-5)));
        Assert.True(await db.AuditEvents.AnyAsync(e => e.Action == "project.backdate" && e.ProjectId == pid));
        // màn hình thiết lập vẫn đọc được bình thường
        var l = Assert.Single((await Ok(await a.GetAsync($"/api/v1/projects/{pid}/setup"))).EnumerateArray());
        Assert.Equal(2, l.GetProperty("sensors").GetArrayLength());
    }

    /// <summary>Ngày bắt đầu lịch sử Thác Bạc dùng chung cho 2 kiểm thử nhập dự án mẫu (chạy theo thứ tự nào cũng cùng trạng thái).</summary>
    private static readonly DateTimeOffset MauStart = new(DateTime.SpecifyKind(DateTime.UtcNow.Date.AddMonths(-10), DateTimeKind.Unspecified), TimeSpan.FromHours(7));

    [ClickHouseFact] // Dự án mẫu dựng hoàn toàn trên VPS (chủ dự án yêu cầu 27/11/2026): gói thật 100 cảm biến → lệnh máy chủ nhap-du-an
    public async Task NhapDuAnMau_LenhMayChu_GanMayThuThap_HieuLucLui_PhieuBaoTri_ChayLaiKhongTrung()
    {
        using (var scope = _api!.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            if (!await db.EdgeMachines.AnyAsync(m => m.Hostname == "gia-lap-demo"))   // kiểm thử dự án 5 lỗ khoan có thể đã tạo (dùng chung máy)
            {
                db.EdgeMachines.Add(new EdgeMachine { MachineId = Guid.CreateVersion7(), SecretHash = "x" + Guid.NewGuid().ToString("N"), Hostname = "gia-lap-demo",
                    FirstSeenAt = DateTimeOffset.UtcNow.AddMinutes(-5), LastSeenAt = DateTimeOffset.UtcNow });
                await db.SaveChangesAsync();
            }
        }
        var start = MauStart;
        var file = Path.Combine(Path.GetTempPath(), $"mau-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(file, JsonSerializer.Serialize(AitoGSM.GiaLap.TaoDuAnMau.Bundle(start)));
        Environment.SetEnvironmentVariable("AITO_LY_DO", "Kiểm thử dự án mẫu");
        try
        {
            Assert.Equal(0, await ImportProjectCli.RunAsync(_api.Services, [ImportProjectCli.Command, file]));
            Assert.Equal(0, await ImportProjectCli.RunAsync(_api.Services, [ImportProjectCli.Command, file]));   // chạy lại: không tạo trùng
        }
        finally { Environment.SetEnvironmentVariable("AITO_LY_DO", null); File.Delete(file); }

        using var sc = _api.Services.CreateScope();
        var d = sc.ServiceProvider.GetRequiredService<AitoDbContext>();
        var p = Assert.Single(await d.Projects.AsNoTracking().Where(x => x.Code == AitoGSM.GiaLap.TaoDuAnMau.ProjectCode).ToListAsync());
        Assert.Equal(3600, p.MeasureIntervalSeconds);
        Assert.NotNull((await d.EdgeMachines.AsNoTracking().SingleAsync(m => m.Hostname == "gia-lap-demo")).SourceIdentityId);   // đã gán máy thu thập
        var points = d.MonitoringPoints.Where(x => x.ProjectId == p.ProjectId).Select(x => x.PointId);
        Assert.Equal(AitoGSM.GiaLap.DemoModel.Sensors.Count, await points.CountAsync());
        var sources = d.SignalSources.Where(s => s.ProjectId == p.ProjectId).Select(s => s.SignalSourceId);
        var maps = await d.SourceMappingVersions.AsNoTracking().Where(v => sources.Contains(v.SignalSourceId) && v.SupersededAt == null).ToListAsync();
        Assert.All(maps, v => Assert.Equal(start, v.EffectiveFrom));
        Assert.All(await d.Formulas.AsNoTracking().Where(v => v.ProjectId == p.ProjectId && v.SupersededAt == null).ToListAsync(), v => Assert.Equal(start, v.EffectiveFrom));
        Assert.Equal(AitoGSM.GiaLap.DemoModel.Signals.Count(g => g.Thresholds is not null), await d.ThresholdRules.CountAsync(v => v.ProjectId == p.ProjectId));
        // Dam Safe (30/11/2026): hồ sơ đập + cấu hình phiên bản 1, mọi cảm biến gán vai trò đã đổi sang phép đo kết quả kỹ thuật
        var dam = Assert.Single(await d.StructureProfiles.AsNoTracking().Where(x => x.ProjectId == p.ProjectId && x.Kind == "DAM_GRAVITY").ToListAsync());
        var dcfg = Assert.Single(await d.DamConfigs.AsNoTracking().Where(x => x.DamId == dam.StructureId).ToListAsync());
        Assert.Equal(AitoGSM.GiaLap.DemoModel.Sensors.Count, dcfg.Config.RootElement.GetProperty("instruments").GetArrayLength());
        var w = Assert.Single(await d.WorkOrders.AsNoTracking().Where(x => x.ProjectId == p.ProjectId).ToListAsync());
        Assert.Equal(("HOAN_THANH", "DATALOGGER"), (w.Status, w.TargetKind));
        Assert.Equal(AitoGSM.GiaLap.DemoModel.LoggerSerial(AitoGSM.GiaLap.DemoModel.MaintenanceLogger), w.TargetSerial);
        Assert.True(await d.AuditEvents.AnyAsync(e => e.Action == "project.import_cli" && e.ProjectId == p.ProjectId));
        // cấu hình gửi cho máy thu thập: 7 DCT20S, cổng 5021, đồng hồ giờ Việt Nam, liên kết hiệu lực từ ngày bắt đầu lịch sử
        var setup = (await Ok(await (await Admin()).GetAsync($"/api/v1/projects/{p.ProjectId}/setup"))).EnumerateArray().ToList();
        Assert.Equal(AitoGSM.GiaLap.DemoModel.Loggers, setup.Count);
        Assert.All(setup, l => Assert.Equal(5021, l.GetProperty("connection").GetProperty("listenPort").GetInt32()));
    }

    [ClickHouseFact] // Bộ giả lập đập đất 150 VW (chủ dự án duyệt 20/12/2026): gói đầy đủ → nhap-du-an: 139 điểm, 7 bản vẽ, tuyến T1, vị trí mặt cắt, vai trò mực nước, tài khoản khách
    public async Task NhapDuAnDapDat_BanVe_Tuyen_ViTri_BanDoTrungDoHoa_TaiKhoanKhach_ChayLaiKhongTrung()
    {
        using (var scope = _api!.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            if (!await db.EdgeMachines.AnyAsync(x => x.Hostname.ToLower() == "gia-lap-demo"))
            {
                db.EdgeMachines.Add(new EdgeMachine { MachineId = Guid.CreateVersion7(), SecretHash = "x" + Guid.NewGuid().ToString("N"), Hostname = "gia-lap-demo",
                    FirstSeenAt = DateTimeOffset.UtcNow.AddMinutes(-5), LastSeenAt = DateTimeOffset.UtcNow });
                await db.SaveChangesAsync();
            }
        }
        var start = new DateTimeOffset(DateTime.SpecifyKind(DateTime.UtcNow.Date.AddDays(-30), DateTimeKind.Unspecified), TimeSpan.FromHours(7));
        var email = $"xem.dd.{Guid.NewGuid():N}"[..20] + "@aitogy.vn";
        var file = Path.Combine(Path.GetTempPath(), $"dd-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(file, JsonSerializer.Serialize(AitoGSM.GiaLap.DapDatGoi.Bundle(start, email)));
        var outText = new StringWriter(); var old = Console.Out;
        Environment.SetEnvironmentVariable("AITO_LY_DO", "Kiểm thử bộ giả lập đập đất");
        try
        {
            Console.SetOut(outText);
            Assert.Equal(0, await ImportProjectCli.RunAsync(_api.Services, [ImportProjectCli.Command, file]));
            Assert.Equal(0, await ImportProjectCli.RunAsync(_api.Services, [ImportProjectCli.Command, file]));   // chạy lại: không tạo trùng
        }
        finally { Console.SetOut(old); Environment.SetEnvironmentVariable("AITO_LY_DO", null); File.Delete(file); }
        Assert.Contains("CHỈ HIỆN MỘT LẦN", outText.ToString());
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(outText.ToString(), "mật khẩu tạm"));

        using var sc = _api.Services.CreateScope();
        var d = sc.ServiceProvider.GetRequiredService<AitoDbContext>();
        var p = Assert.Single(await d.Projects.AsNoTracking().Where(x => x.Code == AitoGSM.GiaLap.DapDatModel.ProjectCode).ToListAsync());
        Assert.Equal(300, p.MeasureIntervalSeconds);
        var pts = await d.MonitoringPoints.AsNoTracking().Where(x => x.ProjectId == p.ProjectId).ToListAsync();
        Assert.Equal(139, pts.Count);
        Assert.Equal(20, pts.Select(x => x.QuantityTerm).Distinct().Count());
        Assert.Equal(AitoGSM.GiaLap.DapDatModel.Signals.Count(g => g.Thresholds is not null), await d.ThresholdRules.CountAsync(v => v.ProjectId == p.ProjectId));
        // bộ bản vẽ: TMB-01 (VN-2000) → MCD-T1 → MC-1…5, mặt cắt gắn tuyến T1
        var dws = await d.Drawings.AsNoTracking().Where(x => x.ProjectId == p.ProjectId).ToListAsync();
        Assert.Equal(7, dws.Count);
        var tmb = Assert.Single(dws, x => x.Group == "TMB");
        Assert.Equal(("PLAN", "EPSG:5899", "TMB-01"), (tmb.Kind, tmb.CrsId, tmb.Code));
        var line = Assert.Single(await d.MonitoringLines.AsNoTracking().Where(x => x.ProjectId == p.ProjectId).ToListAsync());
        Assert.Equal(("T1", tmb.DrawingId), (line.Code, line.PlanDrawingId));
        Assert.All(dws.Where(x => x.Group != "TMB"), x => { Assert.Equal("SECTION", x.Kind); Assert.Equal(line.LineId, x.LineId); });
        Assert.Equal([120.0, 200, 300, 400, 480], dws.Where(x => x.Group == "MCN").Select(x => x.ChainageM!.Value).Order());
        var wantPlaced = AitoGSM.GiaLap.DdBanVe.All().Sum(s => s.Placements.Count);
        Assert.Equal(wantPlaced, await d.DrawingPlacements.CountAsync(x => dws.Select(w => w.DrawingId).Contains(x.DrawingId)));
        Assert.Equal(2, await d.SeriesRoleSet.CountAsync(x => x.ProjectId == p.ProjectId && (x.Role == "RESERVOIR_UP" || x.Role == "RESERVOIR_DOWN")));
        // tài khoản xem cho khách: chỉ dự án này
        var acc = await d.Accounts.AsNoTracking().SingleAsync(a => a.Email == email);
        Assert.Equal(("CUSTOMER_VIEWER", p.CustomerId), (acc.Role, (Guid?)acc.CustomerId));
        Assert.Single(await d.ProjectGrants.AsNoTracking().Where(g => g.AccountId == acc.AccountId).ToListAsync(), g => g.ProjectId == p.ProjectId);

        var admin = await Admin();
        // Bản đồ ↔ Đồ họa: mọi điểm hiện trên TMB-01 (đổi WGS-84 → VN-2000), lệch ≤ 0,1 m so với tọa độ thiết kế; không còn điểm «Chưa đặt»
        var tmbSensors = await Ok(await admin.GetAsync($"/api/v1/projects/{p.ProjectId}/drawings/{tmb.DrawingId}/sensors"));
        Assert.Equal(0, tmbSensors.GetProperty("unplaced").GetArrayLength());
        var onTmb = tmbSensors.GetProperty("points").EnumerateArray().ToList();
        Assert.Equal(139, onTmb.Count);
        foreach (var x in onTmb)
        {
            var pl = AitoGSM.GiaLap.DapDatModel.Places[x.GetProperty("code").GetString()!];
            var (e, n) = AitoGSM.GiaLap.DapDatModel.PlanXY(pl.Ch, pl.Off);
            Assert.True(Math.Abs(x.GetProperty("x").GetDouble() - e) <= 0.1 && Math.Abs(x.GetProperty("y").GetDouble() - n) <= 0.1, $"{x.GetProperty("code")}: lệch mặt bằng");
        }
        // đường cắt tự sinh trên TMB tại 5 lý trình; mỗi mặt cắt có đúng số cảm biến đặt sẵn
        var cuts = await Ok(await admin.GetAsync($"/api/v1/projects/{p.ProjectId}/drawings/{tmb.DrawingId}/section-lines"));
        Assert.Equal(5, cuts.GetProperty("sections").GetArrayLength());
        var mc3 = dws.Single(x => x.Code == "MC-3");
        var s3 = await Ok(await admin.GetAsync($"/api/v1/projects/{p.ProjectId}/drawings/{mc3.DrawingId}/sensors"));
        Assert.Equal(AitoGSM.GiaLap.DdBanVe.Mcn(3).Placements.Count, s3.GetProperty("points").GetArrayLength());
    }

    [ClickHouseFact] // Dự án mẫu 5 lỗ khoan (chủ dự án 04/12/2026): gói 25 cảm biến → nhap-du-an, DÙNG CHUNG máy thu thập GIA-LAP-DEMO với Thác Bạc
    public async Task NhapDuAnLoKhoan_DungChungMayThuThapVoiThacBac_DuLieuDo_Nguong()
    {
        Guid machineId;
        using (var scope = _api!.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            var m = await db.EdgeMachines.FirstOrDefaultAsync(x => x.Hostname.ToLower() == "gia-lap-demo");
            if (m is null)
            {
                m = new EdgeMachine { MachineId = Guid.CreateVersion7(), SecretHash = "x" + Guid.NewGuid().ToString("N"), Hostname = "gia-lap-demo",
                    FirstSeenAt = DateTimeOffset.UtcNow.AddMinutes(-5), LastSeenAt = DateTimeOffset.UtcNow };
                db.EdgeMachines.Add(m);
                await db.SaveChangesAsync();
            }
            machineId = m.MachineId;
        }
        var start = new DateTimeOffset(DateTime.SpecifyKind(DateTime.UtcNow.Date.AddMonths(-3), DateTimeKind.Unspecified), TimeSpan.FromHours(7));
        var mau = Path.Combine(Path.GetTempPath(), $"mau-{Guid.NewGuid():N}.json");
        var lk = Path.Combine(Path.GetTempPath(), $"lk-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(mau, JsonSerializer.Serialize(AitoGSM.GiaLap.TaoDuAnMau.Bundle(MauStart)));
        await File.WriteAllTextAsync(lk, JsonSerializer.Serialize(new { plan = AitoGSM.GiaLap.LkModel.Plan(start), machineHostname = AitoGSM.GiaLap.TaoDuAnMau.MachineHost }));
        Environment.SetEnvironmentVariable("AITO_LY_DO", "Kiểm thử dự án mẫu 5 lỗ khoan");
        try
        {
            Assert.Equal(0, await ImportProjectCli.RunAsync(_api.Services, [ImportProjectCli.Command, mau]));   // Thác Bạc có sẵn trên máy (hoặc đã có → bỏ qua)
            Assert.Equal(0, await ImportProjectCli.RunAsync(_api.Services, [ImportProjectCli.Command, lk]));
            Assert.Equal(0, await ImportProjectCli.RunAsync(_api.Services, [ImportProjectCli.Command, lk]));    // chạy lại: không tạo trùng
        }
        finally { Environment.SetEnvironmentVariable("AITO_LY_DO", null); File.Delete(mau); File.Delete(lk); }

        using var sc = _api.Services.CreateScope();
        var d = sc.ServiceProvider.GetRequiredService<AitoDbContext>();
        var p = Assert.Single(await d.Projects.AsNoTracking().Where(x => x.Code == AitoGSM.GiaLap.LkModel.ProjectCode).ToListAsync());
        Assert.Equal(3600, p.MeasureIntervalSeconds);
        var pts = await d.MonitoringPoints.AsNoTracking().Where(x => x.ProjectId == p.ProjectId).ToListAsync();
        Assert.Equal(25, pts.Count);
        Assert.Equal(15, pts.Count(x => x.QuantityTerm == "PORE_WATER_PRESSURE"));
        Assert.Equal(5, pts.Count(x => x.QuantityTerm == "SETTLEMENT"));
        Assert.Equal(AitoGSM.GiaLap.LkModel.Signals.Count(g => g.Thresholds is not null), await d.ThresholdRules.CountAsync(v => v.ProjectId == p.ProjectId));
        var sources = d.SignalSources.Where(s => s.ProjectId == p.ProjectId).Select(s => s.SignalSourceId);
        Assert.All(await d.SourceMappingVersions.AsNoTracking().Where(v => sources.Contains(v.SignalSourceId) && v.SupersededAt == null).ToListAsync(),
            v => Assert.Equal(start, v.EffectiveFrom));
        // cùng một máy thu thập phục vụ cả hai dự án mẫu (máy nhận DCT20S theo số serial trên cùng cổng 5021)
        var linked = await (from l in d.EdgeMachineIdentities.AsNoTracking() join s in d.SourceIdentities.AsNoTracking() on l.SourceIdentityId equals s.SourceIdentityId
                            where l.MachineId == machineId && s.Status == "active" select s.ProjectId).Distinct().ToListAsync();
        Assert.Contains(p.ProjectId, linked);
        Assert.Contains((await d.Projects.AsNoTracking().SingleAsync(x => x.Code == AitoGSM.GiaLap.TaoDuAnMau.ProjectCode)).ProjectId, linked);
        var setup = (await Ok(await (await Admin()).GetAsync($"/api/v1/projects/{p.ProjectId}/setup"))).EnumerateArray().ToList();
        Assert.Equal(AitoGSM.GiaLap.LkModel.Loggers, setup.Count);
        Assert.All(setup, l => Assert.Equal(5021, l.GetProperty("connection").GetProperty("listenPort").GetInt32()));
    }

    private async Task<(int, int, int)> CountAsync()
    {
        using var scope = _api!.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        return (await db.Projects.CountAsync(), await db.Customers.CountAsync(), await db.Gateways.CountAsync());
    }

    // ===== Check theo phiếu hiệu chuẩn (29/11/2026) – phiếu THẬT Geositer GS-P01 số 22035230710011
    private static readonly double[] GsMean = [8153.1, 7363.0, 6573.0, 5785.6, 5006.6, 4241.9];
    private static readonly double[] GsLine = [-0.694, 69.914, 140.52, 210.89, 280.51, 348.86];

    [ClickHouseFact]
    public async Task CheckPhieuHieuChuan_LuuLamBangChung_MayChuTuTinhLai_KhongGhiTrungLap()
    {
        var a = await Admin();
        var rows = GsLine.Select((x, i) => new AitoGSM.Domain.Engineering.SheetRow(x, GsMean[i])).ToList();
        var good = new Dictionary<string, double> { ["G"] = -0.0893715, ["K"] = -0.03364106 };
        var typo = new Dictionary<string, double> { ["G"] = -0.0839715, ["K"] = -0.03364106 };
        PlanSensor S(string name, string ch, Dictionary<string, double> coef, PlanSheetCheck ck) => new(null, name, null, "VW_PIEZOMETER", "PRESSURE", "kPa", "GEOSITER_LINEAR",
            0, 350, null, null, null, [new PlanSignal("", ch, coef, 8153.1, 25, null, null, null, null, ck)]);
        var dct = new PlanDatalogger(null, "HUASI_DCT20S_R02", "GLCHECK000001", new PlanConnection("COLLECTOR", null, null, null, null, null, null, null, 5031, "Asia/Ho_Chi_Minh"),
            [S("PZ-01", "1", good, new PlanSheetCheck("DIGIT", "CALCULATED", null, rows, null)),
             S("PZ-02", "2", typo, new PlanSheetCheck("DIGIT", "CALCULATED", null, rows, null)),
             S("PZ-03", "3", good, new PlanSheetCheck("DIGIT", "CALCULATED", null, null, "Phiếu bản chụp mờ, chờ bản gốc"))]);
        var plan = new ProjectPlan(new PlanProject(null, null, "Khách hàng thử Check", "Đập thử Check phiếu", null, null, null, null, 21.0, 105.8, 3600), null, [], [dct]);
        var pid = (await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", plan)))).GetProperty("projectId").GetGuid();

        var list = await Ok(await a.GetAsync($"/api/v1/projects/{pid}/calibration-checks"));
        var setup = await Ok(await a.GetAsync($"/api/v1/projects/{pid}/setup"));
        Guid Pt(string name) => setup.EnumerateArray().SelectMany(d => d.GetProperty("sensors").EnumerateArray()).Single(x => x.GetProperty("name").GetString() == name).GetProperty("pointId").GetGuid();
        JsonElement Of(string name) => list.EnumerateArray().Single(x => x.GetProperty("pointId").GetGuid() == Pt(name));
        Assert.Equal("PASS", Of("PZ-01").GetProperty("verdict").GetString());
        Assert.Equal(8153.1, Of("PZ-01").GetProperty("rows")[0].GetProperty("reading").GetDouble()); // giao diện nạp lại bảng đã lưu (khóa camelCase)
        Assert.True(Of("PZ-01").GetProperty("maxDiffPctFs").GetDouble() < 0.01);
        Assert.Equal("FAIL", Of("PZ-02").GetProperty("verdict").GetString()); // máy chủ tự tính lại – không tin kết quả trình duyệt
        Assert.Contains("chép sai", Of("PZ-02").GetProperty("diagnosis").GetString());
        Assert.Equal("SKIPPED", Of("PZ-03").GetProperty("verdict").GetString());
        Assert.Equal("Phiếu bản chụp mờ, chờ bản gốc", Of("PZ-03").GetProperty("skipReason").GetString());

        // Lưu lại y nguyên → không ghi trùng bằng chứng
        var sensors = setup.EnumerateArray().Single().GetProperty("sensors").EnumerateArray().ToList();
        var again = plan with { Project = plan.Project with { ProjectId = pid }, Dataloggers = [dct with {
            DataloggerId = setup.EnumerateArray().Single().GetProperty("dataloggerId").GetGuid(),
            Sensors = [.. dct.Sensors.Select(x => x with { PointId = Pt(x.Name) })] }] };
        await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", again)));
        await using var db = fx.CreateDb();
        Assert.Equal(3, await db.CalibrationChecks.CountAsync(x => x.ProjectId == pid));

        // Check tức thời (không lưu) + chỉ AITOGY
        var now = await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/setup/calibration-check",
            new { method = "GEOSITER_LINEAR", coefficients = good, readingUnit = "DIGIT", rows, factoryZero = (double?)null, unit = "kPa", basis = "CALCULATED" })));
        Assert.Equal("PASS", now.GetProperty("verdict").GetString());
    }

    [ClickHouseFact] // Đại lượng theo bảng thuật ngữ (tn.xlsx 29/11/2026): khai → lưu → menu Dữ liệu nhóm đúng tên, đồng bộ ngay
    public async Task DaiLuongTheoThuatNgu_KhaiCamBien_DongBoMenuDuLieu()
    {
        var a = await Admin();
        PlanSensor S(string name, string ch, string? term) => new(null, name, null, "VW_PIEZOMETER", "PRESSURE", "kPa", "GEOSITER_LINEAR", null, null, null, null, null,
            [new PlanSignal("", ch, null, null, null, null, null, null, null)], null, term);
        PlanDatalogger D(params PlanSensor[] ss) => new(null, "HUASI_DCT20S_R02", "GLTERM0000001", new PlanConnection("COLLECTOR", null, null, null, null, null, null, null, 5032, "Asia/Ho_Chi_Minh"), [.. ss]);
        var project = new PlanProject(null, null, "Khách hàng thử thuật ngữ", "Đập thử thuật ngữ", null, null, null, null, 21.0, 105.8, 3600);
        Assert.Contains("bảng thuật ngữ", await Bad(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(project, null, [], [D(S("PZ-09", "1", "AP_LUC_LA"))])))));

        var pid = (await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(project, null, [], [D(S("PZ-01", "1", "UPLIFT_PRESSURE"), S("PZ-02", "2", null))]))))).GetProperty("projectId").GetGuid();
        var data = await Ok(await a.GetAsync($"/api/v1/projects/{pid}/data/measurements"));
        string? Term(string point, string field) => data.EnumerateArray().Where(x => x.GetProperty("pointCode").GetString() == point).Select(x => x.GetProperty(field).GetString()).First();
        Assert.Equal("Áp lực đẩy nổi", Term("PZ-01", "quantityTermVi"));
        Assert.Equal("Uplift Pressure", Term("PZ-01", "quantityTermEn"));
        Assert.Equal("PORE_WATER_PRESSURE", Term("PZ-02", "quantityTerm")); // chưa chọn → tự gán theo loại Piezometer

        var setup = await Ok(await a.GetAsync($"/api/v1/projects/{pid}/setup"));
        var pz1 = setup.EnumerateArray().Single().GetProperty("sensors").EnumerateArray().Single(x => x.GetProperty("name").GetString() == "PZ-01");
        Assert.Equal("UPLIFT_PRESSURE", pz1.GetProperty("quantityTerm").GetString());
        var lib = await Ok(await a.GetAsync("/api/v1/setup/library"));
        Assert.Equal(28, lib.GetProperty("quantityTerms").GetArrayLength());   // danh mục tn.docx 04/12/2026 (28 cặp)
    }

    // GD-4 (hồ sơ giao diện v3 – 5.2): «Lưu và gửi duyệt» – thay đổi nằm ở Chờ duyệt, CHƯA áp; quản trị khác duyệt mới áp; trả lại bắt buộc lý do
    [ClickHouseFact]
    public async Task ThietLap_GuiDuyet_ChuaAp_NguoiKhacDuyetMoiAp()
    {
        await SetAdmin2(true);
        try
        {
            var a = await Admin();
            var a2 = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
            Assert.Equal(HttpStatusCode.NoContent, (await a2.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(fx.Seed.Admin2.Email, SeedData.Password)))).StatusCode);
            var project = new PlanProject(null, null, "Khách hàng thử duyệt", "Dự án thử duyệt thiết lập", null, null, null, null, null, null, 3600);
            var adl = new PlanDatalogger(null, "ACE_ADL200A_R01", $"ADL{Guid.NewGuid():N}"[..12], new PlanConnection("COLLECTOR", null, "COM7", 2, 38400, "NONE", 1, null), [Pz("PZ-01", "1")]);
            // dự án mới không gửi duyệt được – phải Lưu để tạo
            await Bad(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan/submit", new ProjectPlan(project, null, [], [adl]))));
            var pid = (await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(project, null, [], [adl]))))).GetProperty("projectId").GetGuid();
            var l = Assert.Single((await Ok(await a.GetAsync($"/api/v1/projects/{pid}/setup"))).EnumerateArray());
            var did = l.GetProperty("dataloggerId").GetGuid();
            var pointId = l.GetProperty("sensors")[0].GetProperty("pointId").GetGuid();
            var withTwo = new ProjectPlan(project with { ProjectId = pid }, null, [], [adl with { DataloggerId = did, Sensors = [adl.Sensors[0] with { PointId = pointId }, Pz("PZ-02", "2")] }]);

            var id = (await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan/submit", withTwo)))).GetProperty("changeId").GetGuid();
            Assert.Single(Assert.Single((await Ok(await a.GetAsync($"/api/v1/projects/{pid}/setup"))).EnumerateArray()).GetProperty("sensors").EnumerateArray()); // chưa áp
            Assert.Equal(HttpStatusCode.Conflict, (await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan/submit", withTwo))).StatusCode);   // một bản chờ duyệt / dự án
            Assert.Equal(HttpStatusCode.Conflict, (await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", withTwo))).StatusCode);          // không lưu thẳng khi đang chờ
            var list = await Ok(await a.GetAsync($"/api/v1/projects/{pid}/setup/changes"));
            Assert.Equal("PENDING", list[0].GetProperty("status").GetString());
            Assert.False(list[0].GetProperty("canApprove").GetBoolean());  // người lập không tự duyệt (có 2 quản trị)
            Assert.Equal(HttpStatusCode.Forbidden, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/setup-changes/{id}/approve"))).StatusCode);

            await Ok(await a2.SendAsync(W(HttpMethod.Post, $"/api/v1/setup-changes/{id}/approve")));
            Assert.Equal(2, Assert.Single((await Ok(await a.GetAsync($"/api/v1/projects/{pid}/setup"))).EnumerateArray()).GetProperty("sensors").GetArrayLength()); // đã áp

            // trả lại: bắt buộc lý do, thiết lập giữ nguyên
            var l2 = Assert.Single((await Ok(await a.GetAsync($"/api/v1/projects/{pid}/setup"))).EnumerateArray());
            var id2 = (await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan/submit", withTwo with { Dataloggers = [adl with { DataloggerId = did, Sensors = [adl.Sensors[0] with { PointId = pointId }] }] })))).GetProperty("changeId").GetGuid();
            // RS-07: «hủy bản chờ duyệt của chính mình» – quản trị khác không hủy được (phải Trả lại, có lý do)
            Assert.Equal(HttpStatusCode.Forbidden, (await a2.SendAsync(W(HttpMethod.Delete, $"/api/v1/setup-changes/{id2}"))).StatusCode);
            await Bad(await a2.SendAsync(W(HttpMethod.Post, $"/api/v1/setup-changes/{id2}/reject", new SetupReason(""))));
            Assert.Equal(HttpStatusCode.NoContent, (await a2.SendAsync(W(HttpMethod.Post, $"/api/v1/setup-changes/{id2}/reject", new SetupReason("Thiếu hệ số PZ-02")))).StatusCode);
            Assert.Equal(2, Assert.Single((await Ok(await a.GetAsync($"/api/v1/projects/{pid}/setup"))).EnumerateArray()).GetProperty("sensors").GetArrayLength());
            _ = l2;
        }
        finally { await SetAdmin2(false); }

    }

    /// <summary>Quản trị thứ hai chỉ bật trong ca cần duyệt hai người (≥ 2 quản trị bật quy tắc tách nhiệm vụ) – như SetupApiTests.</summary>
    private async Task SetAdmin2(bool active)
    {
        using var scope = _api!.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var acc = await db.Accounts.SingleOrDefaultAsync(a => a.AccountId == fx.Seed.Admin2.AccountId);
        if (acc is null) { if (!active) return; db.Accounts.Add(fx.Seed.Admin2); }
        else acc.Status = active ? "active" : "disabled";
        await db.SaveChangesAsync();
    }
}
