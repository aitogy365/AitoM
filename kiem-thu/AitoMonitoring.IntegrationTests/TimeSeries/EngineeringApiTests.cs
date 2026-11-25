using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Api.KyThuat;
using AitoMonitoring.Domain.Engineering;
using AitoMonitoring.Infrastructure.Engineering;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.Infrastructure.TimeSeries;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoMonitoring.IntegrationTests.TimeSeries;

/// <summary>
/// G3 – Engineering Engine đầu-cuối với PostgreSQL + ClickHouse THẬT. Hệ số/serial HƯ CẤU (không phải chứng chỉ thật):
/// dùng G = 0.00356 mm/digit, R0 = 3000 (số trong tài liệu Geositer) để đối chiếu đáp số 3.916 mm theo công thức.
/// </summary>
public sealed class EngineeringApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private ClickHouseOptions _opts = null!;
    private AitoApiFactory? _api;
    private static readonly double Hz4100 = Math.Sqrt(4100 * 1000.0); // R1 = 4100 digit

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
            ["Engineering:WorkerEnabled"] = "false", // gọi engine trực tiếp để kiểm thử tất định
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
    private static string U() => Guid.NewGuid().ToString("N")[..6];

    private async Task<Guid> Measurement(HttpClient a, string quantity, string dim, string unit)
    {
        var q = await a.SendAsync(W(HttpMethod.Post, "/api/v1/quantities", new CreateQuantityRequest(quantity, dim, unit)));
        Assert.True(q.IsSuccessStatusCode || q.StatusCode == HttpStatusCode.Conflict);
        return (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/measurements", new CreateMeasurementRequest("OUT-" + U(), quantity, null))))).GetProperty("id").GetGuid();
    }

    private async Task<Guid> Sensor(HttpClient a)
    {
        var id = (await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/sensors", new CreateSensorRequest("Geositer", "VW Crack Meter", "JM-HU-CAU-" + U()))))).GetProperty("id").GetGuid();
        await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/sensors/{id}/profile", new SetSensorProfileRequest("GEOSITER_VW_CRACK", "Gán hồ sơ thử"))));
        return id;
    }

    private async Task Ingest(DateTimeOffset at, double hz)
    {
        var c = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fx.Seed.Token);
        var body = $$"""
        {"schemaVersion":"1.0.0","batchId":"{{Guid.NewGuid()}}","sourceIdentityId":"{{fx.Seed.Identity}}","projectId":"{{fx.Seed.Project}}","sentAt":"2026-11-23T07:00:00Z","readings":[
          {"sourceSampleId":"eng-{{Guid.NewGuid():N}}","signalSourceId":"{{fx.Seed.Source}}","measurementId":"{{fx.Seed.Measurement}}","measuredAt":"{{at:yyyy-MM-ddTHH:mm:ss.fffZ}}","rawValue":{"kind":"number","number":{{hz.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}}},"sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK"}]}
        """;
        Assert.Equal(HttpStatusCode.Accepted, (await c.PostAsync("/api/v1/ingestion/batches", new StringContent(body, Encoding.UTF8, "application/json"))).StatusCode);
    }

    private async Task<List<EngineeringReadingDto>> Read(HttpClient c, Guid measurement)
    {
        var r = await c.GetAsync($"/api/v1/projects/{fx.Seed.Project}/data/engineering?measurementId={measurement}&from=2026-11-01T00:00:00Z&to=2026-12-01T00:00:00Z");
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return (await r.Content.ReadFromJsonAsync<EngineeringReadingsDto>())!.Rows.ToList();
    }

    private async Task WaitRawAsync(DateTimeOffset at)
    {
        var dq = _api!.Services.CreateScope().ServiceProvider.GetRequiredService<EngineeringQueries>();
        for (var i = 0; i < 60; i++)
        {
            if ((await dq.InputsByTimeAsync(fx.Seed.Project, fx.Seed.Measurement, at, at, 10, default)).Count > 0) return;
            await Task.Delay(500);
        }
        Assert.Fail("Raw chưa vào ClickHouse");
    }

    [ClickHouseFact]
    public async Task DauCuoi_KheNut_TinhDung_TinhLai_GiuPhienCu()
    {
        var a = await User(fx.Seed.Admin);
        var sensor = await Sensor(a);
        var output = await Measurement(a, "do-mo-khe-hu-cau", "length", "mm");
        var at = new DateTimeOffset(2026, 11, 20, 5, 0, 0, TimeSpan.Zero);
        await Ingest(at, Hz4100);

        // Công thức: chưa duyệt hiệu chuẩn → kết quả UNAVAILABLE, không có số (ICD05-T01)
        var formula = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/formulas", new CreateFormulaRequest(output, sensor,
            EngineeringMethods.VwLinear, fx.Seed.Measurement, null, new FormulaParameters(OutputKinds.Displacement, false),
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), null))))).GetProperty("formulaId").GetGuid();
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/formulas/{formula}/approve")));
        await WaitRawAsync(at);
        var r0 = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/formulas/{formula}/recalculate", new RecalcRequest(at.AddHours(-1), at.AddHours(1), "Thử trước khi duyệt hiệu chuẩn"))));
        Assert.Equal(0, r0.GetProperty("resultCount").GetInt32());
        var noCal = Assert.Single(await Read(a, output));
        Assert.Equal((null, ResultQuality.Unavailable, "NO_APPROVED_CALIBRATION"), (noCal.Value, noCal.Quality, noCal.Reason));

        // Nhập hiệu chuẩn + zero (AITOGY nhập = tự duyệt, QĐ 24/11) → tính lại: 3.916 mm VALID
        var cal = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/sensors/{sensor}/calibrations", new CreateCalibrationRequest("CC-HU-CAU-1",
            new() { ["G"] = 0.00356 }, "mm", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), "chứng chỉ hư cấu", Convert.ToBase64String("PDF-HU-CAU"u8.ToArray()), "cc.pdf"))))).GetProperty("calibrationId").GetGuid();
        var zero = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/sensors/{sensor}/zeros", new CreateZeroRequest(3000, null,
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), "Số đọc sau lắp đặt", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), null))))).GetProperty("zeroId").GetGuid();
        Assert.Equal("APPROVED", (await a.GetFromJsonAsync<List<CalibrationDto>>($"/api/v1/sensors/{sensor}/calibrations"))!.Single(c => c.CalibrationId == cal).Status);
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/calibrations/{cal}/approve"))); // duyệt lại: không lỗi (không còn bước bắt buộc)
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/formulas/{formula}/recalculate", new RecalcRequest(at.AddHours(-1), at.AddHours(1), "Sau khi duyệt hiệu chuẩn"))));
        var v1 = Assert.Single(await Read(a, output));
        Assert.Equal(3.916, v1.Value!.Value, 9);
        Assert.Equal(("mm", ResultQuality.Valid, 2), (v1.Unit, v1.Quality, v1.Versions));

        // Chứng chỉ mới từ 01/11 (hệ số khác) → bản cũ tự đóng tại 01/11; tính lại → giá trị mới, phiên cũ vẫn lưu (ICD05-T11, SE-T18)
        var cal2 = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/sensors/{sensor}/calibrations", new CreateCalibrationRequest("CC-HU-CAU-2",
            new() { ["G"] = 0.004 }, "mm", new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero), null, null, null))))).GetProperty("calibrationId").GetGuid();
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/calibrations/{cal2}/approve")));
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/formulas/{formula}/recalculate", new RecalcRequest(at.AddHours(-1), at.AddHours(1), "Chứng chỉ hiệu chuẩn lại"))));
        var v2 = Assert.Single(await Read(a, output));
        Assert.Equal(1100 * 0.004, v2.Value!.Value, 9);
        Assert.Equal(3, v2.Versions);
        var cals = (await a.GetFromJsonAsync<List<CalibrationDto>>($"/api/v1/sensors/{sensor}/calibrations"))!;
        Assert.Equal(new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero), cals.Single(c => c.CalibrationId == cal).EffectiveTo);
        Assert.Equal(10, (await a.GetByteArrayAsync($"/api/v1/calibrations/{cal}/certificate")).Length);

        // Chứng chỉ có hiệu lực TRƯỚC bản đang mở → chồng lấn → 409 (SE-T19)
        Assert.Equal(HttpStatusCode.Conflict, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/sensors/{sensor}/calibrations", new CreateCalibrationRequest("CC-HU-CAU-3",
            new() { ["G"] = 0.005 }, "mm", new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero), null, null, null)))).StatusCode);

        // AUTO: mẫu mới được tính tự động một lần (watermark), lần sau không tính lại
        var at2 = at.AddMinutes(5);
        await Ingest(at2, Hz4100);
        await WaitRawAsync(at2);
        await Task.Delay(EngineeringService.SettleDelay + TimeSpan.FromSeconds(1));
        using (var scope = _api!.Services.CreateScope())
        {
            var eng = scope.ServiceProvider.GetRequiredService<EngineeringService>();
            Assert.True(await eng.RunAutoAsync(default) >= 1);
            Assert.Equal(0, await eng.RunAutoAsync(default));
        }
        Assert.Equal(2, (await Read(a, output)).Count);

        // Viewer xem được kết quả dự án được cấp nhưng không tạo/duyệt; khách hàng khác 404
        var viewer = await User(fx.Seed.Viewer);
        Assert.Equal(2, (await Read(viewer, output)).Count);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.SendAsync(W(HttpMethod.Post, $"/api/v1/formulas/{formula}/recalculate", new RecalcRequest(at, at2, "x")))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync($"/api/v1/projects/{fx.Seed.Project}/formulas")).StatusCode);
        var outsider = await User(fx.Seed.Outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/v1/projects/{fx.Seed.Project}/data/engineering?measurementId={output}")).StatusCode);
    }

    [ClickHouseFact] // REQ-ENG-008 / REQ-ENG-009: công thức sai nhóm hoặc thiếu cao độ đầu đo bị từ chối khi tạo
    public async Task CongThucKhongHopLe_TuChoi()
    {
        var a = await User(fx.Seed.Admin);
        var sensor = await Sensor(a); // hồ sơ khe nứt
        var pressure = await Measurement(a, "ap-luc-hu-cau", "pressure", "kPa");
        var r1 = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/formulas", new CreateFormulaRequest(pressure, sensor, EngineeringMethods.BgkLinear,
            fx.Seed.Measurement, null, new FormulaParameters(OutputKinds.Pressure, false), DateTimeOffset.UtcNow, null)));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r1.StatusCode);
        Assert.Contains("không thuộc hồ sơ", await r1.Content.ReadAsStringAsync());
        var level = await Measurement(a, "muc-nuoc-hu-cau", "length", "m");
        var r2 = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/formulas", new CreateFormulaRequest(level, sensor, EngineeringMethods.BgkLinear,
            fx.Seed.Measurement, null, new FormulaParameters(OutputKinds.WaterLevel, false, 0.10197), DateTimeOffset.UtcNow, null)));
        Assert.Contains("cao độ đầu đo", await r2.Content.ReadAsStringAsync());
        var r3 = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/formulas", new CreateFormulaRequest(pressure, sensor, EngineeringMethods.GeositerCrack,
            fx.Seed.Measurement, null, new FormulaParameters(OutputKinds.Displacement, true), DateTimeOffset.UtcNow, null)));
        Assert.Contains("thứ nguyên length", await r3.Content.ReadAsStringAsync());
        Assert.Contains("phép đo nhiệt độ", await r3.Content.ReadAsStringAsync());
    }

    [ClickHouseFact] // QĐ đơn giản hóa 24/11 (thay QĐ-G3-04): AITOGY nhập là có hiệu lực ngay; duyệt lại không lỗi; bản đã hiệu lực không từ chối được
    public async Task TuDuyet_KhiAitogyNhap()
    {
        var a = await User(fx.Seed.Admin);
        var sensor = await Sensor(a);
        var zero = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/sensors/{sensor}/zeros", new CreateZeroRequest(5000, 25, DateTimeOffset.UtcNow, "thử", DateTimeOffset.UtcNow, null)))));
        Assert.Equal("APPROVED", zero.GetProperty("status").GetString());
        var id = zero.GetProperty("zeroId").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/zeros/{id}/approve"))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/zeros/{id}/reject", new DecisionRequest("x")))).StatusCode);
        // zero mới → bản cũ tự đóng tại hiệu lực bản mới
        var z2 = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/sensors/{sensor}/zeros", new CreateZeroRequest(5001, 25, DateTimeOffset.UtcNow, "thử", DateTimeOffset.UtcNow.AddDays(1), null))))).GetProperty("zeroId").GetGuid();
        var zeros = (await a.GetFromJsonAsync<List<JsonElement>>($"/api/v1/sensors/{sensor}/zeros"))!;
        Assert.NotEqual(JsonValueKind.Null, zeros.Single(z => z.GetProperty("zeroId").GetGuid() == id).GetProperty("effectiveTo").ValueKind);
        Assert.Equal("APPROVED", zeros.Single(z => z.GetProperty("zeroId").GetGuid() == z2).GetProperty("status").GetString());
    }

    [ClickHouseFact] // QĐ-SE-05/06: mực nước tuyệt đối H = z_tip + P/(ρg) với z_tip từ vị trí chiều sâu ĐÃ DUYỆT; lưu giá trị trung gian + dấu vân tay
    public async Task MucNuoc_CaoDoTuViTriChieuSau_LuuVet()
    {
        var a = await User(fx.Seed.Admin);
        var t0 = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var sensor = (await Ok(await a.SendAsync(W(HttpMethod.Post, "/api/v1/sensors", new CreateSensorRequest("Geokon", "4500", "PZ-HU-CAU-" + U()))))).GetProperty("id").GetGuid();
        await Ok(await a.SendAsync(W(HttpMethod.Put, $"/api/v1/sensors/{sensor}/profile", new SetSensorProfileRequest("GEOKON_4500", "Gán hồ sơ thử"))));
        var point = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/points", new CreatePointRequest("PZ-" + U(), "Áp kế hư cấu", "PIEZOMETER", null))))).GetProperty("pointId").GetGuid();
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/sensors/{sensor}/installations", new { pointId = point, elementId = (Guid?)null, effectiveFrom = t0, reason = "Lắp đặt hư cấu" })));
        var depth = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/depths", new
        {
            pointId = point, sensorId = sensor, elementId = (Guid?)null, measuredDepthM = 20.0, tipElevationM = 80.5, verticalDatum = "Hòn Dấu", inclined = false,
            sourceDoc = "BIÊN BẢN HƯ CẤU", effectiveFrom = t0, note = (string?)null,
        })))).GetProperty("depthId").GetGuid();
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/depths/{depth}/approve")));

        var cal = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/sensors/{sensor}/calibrations", new CreateCalibrationRequest("CC-HU-CAU-PZ",
            new() { ["G"] = -0.1 }, "kPa", t0, "AITOGY thiết lập (hư cấu)", null, null, new() { ["G"] = "kPa/digit" }))))).GetProperty("calibrationId").GetGuid();
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/calibrations/{cal}/approve")));
        var zero = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/sensors/{sensor}/zeros", new CreateZeroRequest(8000, null, t0, "Zero hiện trường", t0, null, "FIELD"))))).GetProperty("zeroId").GetGuid();
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/zeros/{zero}/approve")));
        var level = await Measurement(a, "cao-trinh-do-ap-hu-cau", "length", "m");

        // Cao độ nhập tay cho công thức MỚI bị từ chối (QĐ-SE-05); mã cũ không dùng để tạo mới (QĐ-SE-02)
        var manual = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/formulas", new CreateFormulaRequest(level, sensor, EngineeringMethods.VwLinear,
            fx.Seed.Measurement, null, new FormulaParameters(OutputKinds.WaterLevel, false, 0.10197, SensorElevationM: 80.5), t0, null)));
        Assert.Contains("QĐ-SE-05", await manual.Content.ReadAsStringAsync());

        var formula = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/formulas", new CreateFormulaRequest(level, sensor, EngineeringMethods.VwLinear,
            fx.Seed.Measurement, null, new FormulaParameters(OutputKinds.WaterLevel, false, WaterDensityKgM3: 1000, GravityMS2: 9.81, ElevationSource: ElevationSources.DepthPosition), t0, null))))).GetProperty("formulaId").GetGuid();
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/formulas/{formula}/approve")));

        // Ngoài cửa sổ 01/11–01/12 mà ca khe nứt đọc (cùng phép đo tần số đầu vào của dữ liệu gieo) → không ảnh hưởng chéo
        var at = new DateTimeOffset(2026, 10, 15, 5, 0, 0, TimeSpan.Zero);
        await Ingest(at, Math.Sqrt(7000 * 1000.0));   // R1 = 7000 digit → P = −0,1·(7000−8000) = 100 kPa
        await WaitRawAsync(at);
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/formulas/{formula}/recalculate", new RecalcRequest(at.AddMinutes(-1), at.AddMinutes(1), "Kiểm thử QĐ-SE-05"))));
        var rr = await a.GetAsync($"/api/v1/projects/{fx.Seed.Project}/data/engineering?measurementId={level}&from=2026-10-01T00:00:00Z&to=2026-11-01T00:00:00Z");
        var row = Assert.Single((await rr.Content.ReadFromJsonAsync<EngineeringReadingsDto>())!.Rows);
        Assert.Equal(ResultQuality.Valid, row.Quality);
        Assert.Equal(80.5 + 100 * 1000 / (1000 * 9.81), row.Value!.Value, 6);   // H = z_tip + h

        var ch = _api!.Services.GetRequiredService<ClickHouseClient>();
        var text = await ch.QueryAsync($"SELECT intermediate, input_fingerprint FROM {ch.Database}.engineering_result WHERE measurement_id = {{m:UUID}} FORMAT JSONEachRow",
            new Dictionary<string, string> { ["param_m"] = level.ToString() }, default);
        var lineage = JsonDocument.Parse(text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Single()).RootElement;
        var mid = JsonDocument.Parse(lineage.GetProperty("intermediate").GetString()!).RootElement;
        Assert.Equal(80.5, mid.GetProperty("z_tip").GetDouble());
        Assert.Equal(7000, mid.GetProperty("R1").GetDouble(), 6);
        Assert.Matches("^[0-9a-f]{64}$", lineage.GetProperty("input_fingerprint").GetString()!);
    }

    /// <summary>
    /// QĐ 25/11 – giá trị tại mốc: thiết bị khai chu kỳ 10 phút → lõi tính chỉ tính MỘT số đo mỗi mốc (gần mốc nhất), số đo khác giữ làm số gốc;
    /// số về muộn sau khi mốc đã chốt không đổi kết quả; tính lại giữ đúng thời điểm đã chọn.
    /// </summary>
    [ClickHouseFact]
    public async Task GiaTriTaiMoc_MoiMocMotKetQua_SoVeMuonKhongDoi_TinhLaiGiuMoc()
    {
        var a = await User(fx.Seed.Admin);
        var sensor = await Sensor(a);
        var output = await Measurement(a, "do-mo-khe-moc", "length", "mm");
        var t0 = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/sensors/{sensor}/calibrations", new CreateCalibrationRequest("CC-MOC-" + U(),
            new() { ["G"] = 0.00356 }, "mm", t0, null, null, null))));
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/sensors/{sensor}/zeros", new CreateZeroRequest(3000, null, t0, "Số đọc sau lắp đặt", t0, null))));
        // Cảm biến thử RIÊNG (nguồn VIA_CHANNEL + kênh của thiết bị khai chu kỳ 10 phút) – không đụng chuỗi gieo dùng chung của các kiểm thử khác
        var logger = Guid.CreateVersion7(); var ch = Guid.CreateVersion7(); var src = Guid.CreateVersion7(); var freq = Guid.CreateVersion7();
        using (var s = _api!.Services.CreateScope())
        {
            var db = s.ServiceProvider.GetRequiredService<AitoDbContext>();
            db.Dataloggers.Add(new Datalogger { DataloggerId = logger, Manufacturer = "HANG-HU-CAU", ModelCode = "LG", SerialNumber = $"L-{Guid.NewGuid():N}",
                ConnectionConfig = JsonDocument.Parse("{\"pollSeconds\":600}") });
            db.PhysicalChannels.Add(new PhysicalChannel { ChannelId = ch, DataloggerId = logger, ChannelCode = "CH1" });
            db.SignalSources.Add(new SignalSource { SignalSourceId = src, ProjectId = fx.Seed.Project, SourceIdentityId = fx.Seed.Identity, Kind = "VIA_CHANNEL" });
            db.Measurements.Add(new Measurement { MeasurementId = freq, ProjectId = fx.Seed.Project, QuantityId = fx.Seed.Quantity, Code = $"MOC-{U()}" });
            await db.SaveChangesAsync();
            db.SourceMappingVersions.Add(new SourceMappingVersion
            {
                MappingVersionId = Guid.CreateVersion7(), SignalSourceId = src, MeasurementId = freq, ChannelId = ch, EffectiveFrom = t0,
                RecordedAt = DateTimeOffset.UtcNow, Revision = 1, ChangeReason = "Kiểm thử giá trị tại mốc", ChangedBy = "kiem-thu",
            });
            await db.SaveChangesAsync();
        }
        async Task Push(DateTimeOffset at)
        {
            var c = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fx.Seed.Token);
            var body = $$"""
            {"schemaVersion":"1.0.0","batchId":"{{Guid.NewGuid()}}","sourceIdentityId":"{{fx.Seed.Identity}}","projectId":"{{fx.Seed.Project}}","sentAt":"2026-11-23T07:00:00Z","readings":[
              {"sourceSampleId":"moc-{{Guid.NewGuid():N}}","signalSourceId":"{{src}}","measurementId":"{{freq}}","measuredAt":"{{at:yyyy-MM-ddTHH:mm:ss.fffZ}}","rawValue":{"kind":"number","number":{{Hz4100.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}}},"sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK"}]}
            """;
            var r = await c.PostAsync("/api/v1/ingestion/batches", new StringContent(body, Encoding.UTF8, "application/json"));
            Assert.True(r.StatusCode == HttpStatusCode.Accepted, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
            var dq = _api!.Services.CreateScope().ServiceProvider.GetRequiredService<EngineeringQueries>();
            for (var i = 0; i < 60 && (await dq.InputsByTimeAsync(fx.Seed.Project, freq, at, at, 10, default)).Count == 0; i++) await Task.Delay(500);
        }
        async Task Auto()
        {
            await Task.Delay(EngineeringService.SettleDelay + TimeSpan.FromSeconds(1));
            using var scope = _api!.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<EngineeringService>().RunAutoAsync(default);
        }

        // giờ Việt Nam 13:00 = 06:00 UTC; mốc 06:00 xét [05:55, 06:05) · mốc 06:10 xét [06:05, 06:15)
        var b = new DateTimeOffset(2026, 11, 20, 6, 0, 0, TimeSpan.Zero);
        foreach (var t in new[] { b.AddMinutes(-2), b.AddSeconds(20), b.AddMinutes(3), b.AddMinutes(7) }) await Push(t);
        var formula = (await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/formulas", new CreateFormulaRequest(output, sensor,
            EngineeringMethods.VwLinear, freq, null, new FormulaParameters(OutputKinds.Displacement, false), t0, null))))).GetProperty("formulaId").GetGuid();
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/formulas/{formula}/approve")));
        await Auto();
        var r1 = (await Read(a, output)).Select(x => x.MeasuredAt).Order().ToList();
        Assert.Equal([b.AddSeconds(20), b.AddMinutes(7)], r1); // 06:00:20 (gần mốc 06:00 nhất) · 06:07 (duy nhất của mốc 06:10)

        // số về muộn 06:09 (gần mốc 06:10 hơn) – mốc đã chốt → không thêm kết quả, số gốc vẫn lưu
        await Push(b.AddMinutes(9));
        await Auto();
        Assert.Equal(r1, (await Read(a, output)).Select(x => x.MeasuredAt).Order().ToList());

        // tính lại: đúng các thời điểm đã chọn, mỗi thời điểm thêm một phiên
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/formulas/{formula}/recalculate", new RecalcRequest(b.AddMinutes(-10), b.AddMinutes(20), "Kiểm thử tính lại theo mốc"))));
        var r2 = await Read(a, output);
        Assert.Equal(r1, r2.Select(x => x.MeasuredAt).Order().ToList());
        Assert.All(r2, x => Assert.Equal(2, x.Versions));
    }
}
