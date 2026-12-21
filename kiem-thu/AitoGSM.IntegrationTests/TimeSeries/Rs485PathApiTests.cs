using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Api.ThietLap;
using AitoGSM.Infrastructure.TimeSeries;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AitoGSM.IntegrationTests.TimeSeries;

/// <summary>
/// Đường RS-485 qua máy thu thập cho Z-8AI và ACE ADL-200A (chủ dự án 26/11/2026: "hoàn thiện truyền tin Z-8AI và ADL-200A qua RS-485"):
/// cảm biến lắp TRƯỚC khi gán máy; một PC đọc cả Z-8AI và ADL-200A; PC thứ hai; chuyển datalogger giữa hai PC – mỗi máy nhận đúng thiết bị + đúng kênh,
/// không máy nào mất quyền gửi. Dữ liệu là THỬ.
/// </summary>
public sealed class Rs485PathApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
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
    /// <summary>Máy thu thập như bản thật: khóa tự sinh + tên máy (tự đăng ký ở lần gọi đầu).</summary>
    private HttpClient NewMachine(string hostname)
    {
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var c = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
        c.DefaultRequestHeaders.Add("X-Aito-Machine", hostname);
        return c;
    }
    private static async Task<JsonElement> Cfg(HttpClient m) => await Ok(await m.GetAsync("/api/v1/edge/configuration"));
    /// <summary>Serial datalogger trong cấu hình máy → các thứ nguyên đã nối kênh (signals).</summary>
    private static Dictionary<string, List<string>> Seen(JsonElement cfg)
    {
        var bySerial = cfg.GetProperty("devices").EnumerateArray().ToDictionary(d => d.GetProperty("dataloggerId").GetGuid(), d => d.GetProperty("serialNumber").GetString()!);
        var r = bySerial.Values.ToDictionary(s => s, _ => new List<string>());
        foreach (var s in cfg.GetProperty("signals").EnumerateArray())
            if (s.GetProperty("dataloggerId").ValueKind == JsonValueKind.String && bySerial.TryGetValue(s.GetProperty("dataloggerId").GetGuid(), out var serial))
                r[serial].Add(s.GetProperty("dimension").GetString()!);
        foreach (var l in r.Values) l.Sort(StringComparer.Ordinal);
        return r;
    }

    private static PlanSensor Pz(string name, string ch) => new(null, name, null, "VW_PIEZOMETER", "PRESSURE", "kPa", "GEOSITER_LINEAR", null, null, null, null, null,
        [new PlanSignal("", ch, null, null, null, null, null, null, null)]);
    private static PlanSensor Ma(string name, string ch) => new(null, name, null, "MA_SENSOR", "PRESSURE", "kPa", "ANALOG_CURRENT_4_20", 0, 700, null, null, null,
        [new PlanSignal("", ch, null, null, null, null, null, null, null)]);
    private static PlanConnection Rs485(string port, int id, Guid? machine = null) => new("COLLECTOR", null, port, id, 38400, "NONE", 1, machine);

    [ClickHouseFact]
    public async Task Z8Ai_Va_Adl200a_QuaRs485_CamBienTruocMaySau_HaiPc_ChuyenPc()
    {
        var a = await Admin();
        var project = new PlanProject(null, null, "Khách hàng RS-485", "Đập RS-485 đầu-cuối", null, null, null, null, null, null, 3600);
        var z8 = new PlanDatalogger(null, "SENECA_Z8AI_R02", "Z8-RS-1", Rs485("COM5", 1), [Ma("MN-01", "1")]);
        var adl1 = new PlanDatalogger(null, "ACE_ADL200A_R01", "ADL-RS-1", Rs485("COM7", 1), [Pz("PZ-01", "1"), Pz("PZ-02", "2")]);

        // 1. Lắp cảm biến khi CHƯA có máy thu thập nào
        var pid = (await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(project, null, [], [z8, adl1]))))).GetProperty("projectId").GetGuid();
        var setup = (await Ok(await a.GetAsync($"/api/v1/projects/{pid}/setup"))).EnumerateArray().ToDictionary(x => x.GetProperty("serial").GetString()!, x => x.GetProperty("dataloggerId").GetGuid());
        var customer = (await Ok(await a.GetAsync("/api/v1/projects"))).EnumerateArray().Single(x => x.GetProperty("projectId").GetGuid() == pid).GetProperty("customerId").GetGuid();
        var saved = project with { ProjectId = pid, CustomerId = customer, NewCustomerName = null };

        // 2. PC1 tự đăng ký (chưa gán: cấu hình rỗng) → gán CẢ Z-8AI và ADL-200A cho PC1
        var pc1 = NewMachine("PC-RS485-MOT");
        Assert.Equal(0, (await Cfg(pc1)).GetProperty("devices").GetArrayLength());
        var m1 = (await Ok(await a.GetAsync($"/api/v1/projects/{pid}/collector-machines"))).EnumerateArray().Single(m => m.GetProperty("hostname").GetString() == "PC-RS485-MOT")
            .GetProperty("machineId").GetGuid();
        await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(saved, null, [],
            [z8 with { DataloggerId = setup["Z8-RS-1"], Connection = Rs485("COM5", 1, m1), Sensors = [] },
             adl1 with { DataloggerId = setup["ADL-RS-1"], Connection = Rs485("COM7", 1, m1), Sensors = [] }]))));
        var seen1 = Seen(await Cfg(pc1));
        Assert.Equal(["current"], seen1["Z8-RS-1"]);                                                         // kênh Z-8AI đã nối (cảm biến lắp trước)
        Assert.Equal(["frequency", "frequency", "temperature", "temperature"], seen1["ADL-RS-1"]);          // 2 cảm biến dây rung × (Hz, °C)
        // cùng PC + cùng cổng COM nhưng khác baud → chặn ngay khi lưu (một đường RS-485 chỉ một tốc độ)
        var bad = await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(saved, null, [],
            [new PlanDatalogger(null, "SENECA_Z8AI_R02", "Z8-RS-9", new PlanConnection("COLLECTOR", null, "COM7", 5, 9600, "NONE", 1, m1), [])])));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        Assert.Contains("cùng baud", await bad.Content.ReadAsStringAsync());
        var adlCfg = (await Cfg(pc1)).GetProperty("devices").EnumerateArray().Single(d => d.GetProperty("serialNumber").GetString() == "ADL-RS-1");
        Assert.Equal(("RS485", "COM7", 1, 3600), (adlCfg.GetProperty("transport").GetString(), adlCfg.GetProperty("connectionConfig").GetProperty("port").GetString(),
            adlCfg.GetProperty("connectionConfig").GetProperty("unitId").GetInt32(), adlCfg.GetProperty("connectionConfig").GetProperty("pollSeconds").GetInt32()));

        // 3. PC2 cho ADL-200A thứ hai (lắp cảm biến trước, gán máy sau) – PC1 không bị ảnh hưởng, không mất quyền
        var adl2 = new PlanDatalogger(null, "ACE_ADL200A_R01", "ADL-RS-2", Rs485("COM8", 1), [Pz("PZ-17", "1")]);
        await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(saved, null, [], [adl2]))));
        var id2 = (await Ok(await a.GetAsync($"/api/v1/projects/{pid}/setup"))).EnumerateArray().Single(x => x.GetProperty("serial").GetString() == "ADL-RS-2").GetProperty("dataloggerId").GetGuid();
        Assert.False(Seen(await Cfg(pc1)).ContainsKey("ADL-RS-2"));                                          // chưa gán: PC1 KHÔNG nhận nhầm
        var pc2 = NewMachine("PC-RS485-HAI");
        await Cfg(pc2);
        var m2 = (await Ok(await a.GetAsync($"/api/v1/projects/{pid}/collector-machines"))).EnumerateArray().Single(m => m.GetProperty("hostname").GetString() == "PC-RS485-HAI")
            .GetProperty("machineId").GetGuid();
        await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(saved, null, [],
            [adl2 with { DataloggerId = id2, Connection = Rs485("COM8", 1, m2), Sensors = [] }]))));
        var seen2 = Seen(await Cfg(pc2));
        Assert.Equal(["ADL-RS-2"], seen2.Keys);
        Assert.Equal(["frequency", "temperature"], seen2["ADL-RS-2"]);
        seen1 = Seen(await Cfg(pc1));                                                                        // PC1 vẫn đăng nhập được và giữ nguyên
        Assert.Equal(["ADL-RS-1", "Z8-RS-1"], seen1.Keys.Order());
        Assert.Equal(4, seen1["ADL-RS-1"].Count);

        // 4. Chuyển ADL-RS-1 từ PC1 sang PC2 (cùng cổng tên khác máy) → kênh đi theo, PC1 chỉ còn Z-8AI
        await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(saved, null, [],
            [adl1 with { DataloggerId = setup["ADL-RS-1"], Connection = Rs485("COM3", 1, m2), Sensors = [] }]))));
        seen2 = Seen(await Cfg(pc2));
        Assert.Equal(["ADL-RS-1", "ADL-RS-2"], seen2.Keys.Order());
        Assert.Equal(4, seen2["ADL-RS-1"].Count);
        seen1 = Seen(await Cfg(pc1));
        Assert.Equal(["Z8-RS-1"], seen1.Keys);
        Assert.Equal(["current"], seen1["Z8-RS-1"]);
    }

    private static async Task Beat(HttpClient m, object snapshot) =>
        Assert.Equal(HttpStatusCode.NoContent, (await m.PostAsJsonAsync("/api/v1/edge/heartbeats", new { reportedAt = DateTimeOffset.UtcNow, collectorVersion = "1.1.0", snapshot })).StatusCode);
    private static object Found(string port, int unit, int baud) => new
    {
        port, baudRate = baud, parity = "None", stopBits = 1, unitId = unit, kind = "SENECA_Z8AI", profileCode = "SENECA_Z8AI_R02", machineId = 0x0E02, firmware = 756, seenAt = DateTimeOffset.UtcNow,
    };

    /// <summary>
    /// Tự gán theo thiết bị dò thấy (chủ dự án 28/11/2026 "sao lại phức tạp vậy?"): khai Z-8AI COM + địa chỉ, KHÔNG chọn máy; máy thu thập dò thấy đúng
    /// cổng + địa chỉ → tự gán (theo baud thật); dự án khác khai cùng thiết bị máy đang đọc được → cũng tự gán; đã gán thì máy khác không giành lại.
    /// </summary>
    [ClickHouseFact]
    public async Task TuGan_TheoThietBiDoThay_KhongCanChonMay()
    {
        var a = await Admin();
        async Task<Guid> NewProject(string name, PlanDatalogger d)
        {
            var pr = new PlanProject(null, null, "Khách hàng tự gán", name, null, null, null, null, null, null, 3600);
            return (await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(pr, null, [], [d]))))).GetProperty("projectId").GetGuid();
        }
        async Task<bool> Has(HttpClient m, string serial) => (await Cfg(m)).GetProperty("devices").EnumerateArray().Any(d => d.GetProperty("serialNumber").GetString() == serial);

        var pX = await NewProject("Tự gán X", new PlanDatalogger(null, "SENECA_Z8AI_R02", "Z8-TU-GAN-1", Rs485("COM41", 7), [Ma("TG-X", "1")]));
        var pc = NewMachine("PC-TU-GAN");
        Assert.Equal(0, (await Cfg(pc)).GetProperty("devices").GetArrayLength());

        // (1) máy dò thấy Z-8AI ở COM41 địa chỉ 7 (baud thật 19200) → tự gán, máy đọc ngay, baud theo thiết bị
        await Beat(pc, new Dictionary<string, object?> { ["discovery.found"] = new[] { Found("COM41", 7, 19200) } });
        Assert.Contains((await Ok(await a.GetAsync($"/api/v1/projects/{pX}/collector-machines"))).EnumerateArray(),
            r => r.GetProperty("hostname").GetString() == "PC-TU-GAN" && r.GetProperty("assigned").GetBoolean());
        var dev = (await Cfg(pc)).GetProperty("devices").EnumerateArray().Single(d => d.GetProperty("serialNumber").GetString() == "Z8-TU-GAN-1");
        Assert.Equal(19200, dev.GetProperty("connectionConfig").GetProperty("baudRate").GetInt32());
        Assert.Equal(["current"], Seen(await Cfg(pc))["Z8-TU-GAN-1"]);

        // (2) dự án khác khai CÙNG thiết bị (COM41/7) – máy đang đọc được nó → tự gán thêm dự án này
        var pY = await NewProject("Tự gán Y", new PlanDatalogger(null, "SENECA_Z8AI_R02", "Z8-TU-GAN-2", Rs485("COM41", 7), [Ma("TG-Y", "1")]));
        await Beat(pc, new Dictionary<string, object?> { ["seneca-z8ai.Z8-TU-GAN-1.comm"] = new { code = (string?)null, unitId = 7 } });
        Assert.True(await Has(pc, "Z8-TU-GAN-2"));
        Assert.Equal(["current"], Seen(await Cfg(pc))["Z8-TU-GAN-2"]);

        // (3) hai máy cùng thấy COM42/7: máy báo trước được gán, máy kia không giành lại (đổi máy thì chọn ở bước 3)
        var pZ = await NewProject("Tự gán Z", new PlanDatalogger(null, "SENECA_Z8AI_R02", "Z8-TU-GAN-3", Rs485("COM42", 7), [Ma("TG-Z", "1")]));
        var pc2 = NewMachine("PC-TU-GAN-HAI");
        await Cfg(pc2);
        await Beat(pc2, new Dictionary<string, object?> { ["discovery.found"] = new[] { Found("COM42", 7, 38400) } });
        await Beat(pc, new Dictionary<string, object?> { ["discovery.found"] = new[] { Found("COM42", 7, 38400) } });
        Assert.True(await Has(pc2, "Z8-TU-GAN-3"));   // máy báo thấy trước nhận
        Assert.False(await Has(pc, "Z8-TU-GAN-3"));   // máy sau cũng thấy: không giành lại
        Assert.NotEqual(Guid.Empty, pZ);
    }

    /// <summary>
    /// Một máy – nhiều dự án (chủ dự án 28/11/2026, ảnh DEMO4 "Chưa gán" vì PC đang thuộc GIALAP-Z8AI): máy đã phục vụ dự án A vẫn chọn được ở dự án B;
    /// gán xong máy đọc CẢ HAI, số liệu mỗi dự án vào đúng dự án (khóa máy + sourceIdentityId của dự án), không gửi được cho dự án không gán;
    /// cùng PC + cùng COM khác tốc độ bị chặn kể cả khi thuộc hai dự án.
    /// </summary>
    [ClickHouseFact]
    public async Task MotMay_NhieuDuAn_HaiDuAnCungChay_SoLieuDungDuAn()
    {
        var a = await Admin();
        async Task<(Guid Id, string Code, PlanProject Saved)> NewProject(string name, PlanDatalogger d)
        {
            var pr = new PlanProject(null, null, "Khách hàng nhiều dự án", name, null, null, null, null, null, null, 3600);
            var id = (await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(pr, null, [], [d]))))).GetProperty("projectId").GetGuid();
            var row = (await Ok(await a.GetAsync("/api/v1/projects"))).EnumerateArray().Single(x => x.GetProperty("projectId").GetGuid() == id);
            return (id, row.GetProperty("code").GetString()!, pr with { ProjectId = id, CustomerId = row.GetProperty("customerId").GetGuid(), NewCustomerName = null });
        }
        var zA = new PlanDatalogger(null, "SENECA_Z8AI_R02", "Z8-NDA-A", Rs485("COM4", 1), [Ma("MN-A", "1")]);
        var zB = new PlanDatalogger(null, "SENECA_Z8AI_R02", "Z8-NDA-B", Rs485("COM4", 2), [Ma("MN-B", "1")]);
        var pA = await NewProject("Dự án A – một máy nhiều dự án", zA);
        var pB = await NewProject("Dự án B – một máy nhiều dự án", zB);
        async Task<Guid> LoggerId(Guid p) => (await Ok(await a.GetAsync($"/api/v1/projects/{p}/setup"))).EnumerateArray().Single().GetProperty("dataloggerId").GetGuid();
        async Task<JsonElement> MachineRow(Guid p) => (await Ok(await a.GetAsync($"/api/v1/projects/{p}/collector-machines"))).EnumerateArray()
            .Single(m => m.GetProperty("hostname").GetString() == "PC-NHIEU-DU-AN");

        var pc = NewMachine("PC-NHIEU-DU-AN");
        Assert.Equal(0, (await Cfg(pc)).GetProperty("devices").GetArrayLength());
        var mid = (await MachineRow(pA.Id)).GetProperty("machineId").GetGuid();
        await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(pA.Saved, null, [],
            [zA with { DataloggerId = await LoggerId(pA.Id), Connection = Rs485("COM4", 1, mid), Sensors = [] }]))));

        // dự án B vẫn thấy máy (đang phục vụ A) – trước 28/11 máy này bị ẩn → "Chưa gán"
        var rowB = await MachineRow(pB.Id);
        Assert.False(rowB.GetProperty("assigned").GetBoolean());
        Assert.Equal([pA.Code], rowB.GetProperty("projects").EnumerateArray().Select(x => x.GetString()!).ToArray());
        await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(pB.Saved, null, [],
            [zB with { DataloggerId = await LoggerId(pB.Id), Connection = Rs485("COM4", 2, mid), Sensors = [] }]))));
        var rowA = await MachineRow(pA.Id);
        Assert.True(rowA.GetProperty("assigned").GetBoolean());
        Assert.Equal(new[] { pA.Code, pB.Code }.Order(), rowA.GetProperty("projects").EnumerateArray().Select(x => x.GetString()!).Order());

        // máy đọc CẢ HAI dự án; mỗi thiết bị + nguồn đo mang danh tính dự án của mình
        var cfg = await Cfg(pc);
        Assert.Equal(["Z8-NDA-A", "Z8-NDA-B"], Seen(cfg).Keys.Order());
        var projects = cfg.GetProperty("projects").EnumerateArray().ToDictionary(x => x.GetProperty("projectId").GetGuid(), x => x.GetProperty("sourceIdentityId").GetGuid());
        Assert.Equal(2, projects.Count);
        var idA = projects[pA.Id]; var idB = projects[pB.Id];
        Assert.NotEqual(idA, idB);
        var devs = cfg.GetProperty("devices").EnumerateArray().ToDictionary(d => d.GetProperty("serialNumber").GetString()!, d => d);
        Assert.Equal(idA, devs["Z8-NDA-A"].GetProperty("sourceIdentityId").GetGuid());
        Assert.Equal(idB, devs["Z8-NDA-B"].GetProperty("sourceIdentityId").GetGuid());
        JsonElement Sig(string serial) => cfg.GetProperty("signals").EnumerateArray().Single(s => s.GetProperty("dataloggerId").GetGuid() == devs[serial].GetProperty("dataloggerId").GetGuid());
        Assert.Equal(idB, Sig("Z8-NDA-B").GetProperty("sourceIdentityId").GetGuid());

        // gửi số liệu: cùng khóa máy, mỗi lô một dự án → nhận cả hai; khai sai dự án → 403
        // giờ đo = vừa xong (sau thời điểm ánh xạ có hiệu lực, không ở tương lai); đơn vị đúng đơn vị chuẩn của nguồn đo
        var at = DateTimeOffset.UtcNow.AddSeconds(-5).ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture);
        StringContent Batch(Guid identity, Guid project, JsonElement sig, string tag) => new($$"""
            {"schemaVersion":"1.0.0","batchId":"{{Guid.NewGuid()}}","sourceIdentityId":"{{identity}}","projectId":"{{project}}","sentAt":"{{at}}","readings":[
              {"sourceSampleId":"{{tag}}","signalSourceId":"{{sig.GetProperty("signalSourceId").GetGuid()}}","measurementId":"{{sig.GetProperty("measurementId").GetGuid()}}",
               "measuredAt":"{{at}}","rawValue":{"kind":"number","number":12.5},"sourceUnit":"{{sig.GetProperty("canonicalUnit").GetString()}}","sourceTimestampQuality":"EDGE_ASSIGNED"}]}
            """, System.Text.Encoding.UTF8, "application/json");
        async Task<HttpStatusCode> Post(HttpClient m, StringContent body)
        {
            var r = await m.PostAsync("/api/v1/ingestion/batches", body);
            if (r.StatusCode == HttpStatusCode.UnprocessableEntity) Assert.Fail(await r.Content.ReadAsStringAsync());
            return r.StatusCode;
        }
        Assert.Equal(HttpStatusCode.Accepted, await Post(pc, Batch(idA, pA.Id, Sig("Z8-NDA-A"), "nda-a-1")));
        Assert.Equal(HttpStatusCode.Accepted, await Post(pc, Batch(idB, pB.Id, Sig("Z8-NDA-B"), "nda-b-1")));
        Assert.Equal(HttpStatusCode.Forbidden, await Post(pc, Batch(idB, pA.Id, Sig("Z8-NDA-B"), "nda-x-1")));
        var stranger = NewMachine("PC-LA");
        await Cfg(stranger);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.PostAsync("/api/v1/ingestion/batches", Batch(idA, pA.Id, Sig("Z8-NDA-A"), "nda-l-1"))).StatusCode);

        // cùng PC + cùng COM4 nhưng khác tốc độ, ở dự án KHÁC → vẫn chặn (máy mở cổng một lần)
        var bad = await a.SendAsync(W(HttpMethod.Post, "/api/v1/project-plan", new ProjectPlan(pB.Saved, null, [],
            [new PlanDatalogger(null, "SENECA_Z8AI_R02", "Z8-NDA-C", new PlanConnection("COLLECTOR", null, "COM4", 3, 9600, "NONE", 1, mid), [])])));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        Assert.Contains("cùng baud", await bad.Content.ReadAsStringAsync());
    }
}
