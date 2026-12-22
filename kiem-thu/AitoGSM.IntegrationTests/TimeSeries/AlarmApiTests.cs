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
/// ALM-R01 đầu-cuối với PostgreSQL + ClickHouse THẬT: số đo qua tiếp nhận → raw_reading → đánh giá ngưỡng → sự kiện/chuyển cấp/thông báo → Menu Cảnh báo/Bản đồ.
/// Ngưỡng 100/200 Hz là DỮ LIỆU THỬ, không phải ngưỡng vận hành (ALM-SRS-15). Mô phỏng – không thay nghiệm thu bằng số liệu thật (ALM-SRS-53).
/// </summary>
public sealed class AlarmApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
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
            ["Engineering:WorkerEnabled"] = "false", ["Alarms:WorkerEnabled"] = "false", // gọi trực tiếp để tất định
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

    private async Task Ingest(DateTimeOffset at, double hz, string? id = null)
    {
        var c = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fx.Seed.Token);
        var body = $$"""
        {"schemaVersion":"1.0.0","batchId":"{{Guid.NewGuid()}}","sourceIdentityId":"{{fx.Seed.Identity}}","projectId":"{{fx.Seed.Project}}","sentAt":"{{DateTimeOffset.UtcNow:yyyy-MM-ddTHH:mm:ss.fffZ}}","readings":[
          {"sourceSampleId":"{{id ?? "alm-" + Guid.NewGuid().ToString("N")}}","signalSourceId":"{{fx.Seed.Source}}","measurementId":"{{fx.Seed.Measurement}}","measuredAt":"{{at:yyyy-MM-ddTHH:mm:ss.fffZ}}","rawValue":{"kind":"number","number":{{hz.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}}},"sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK"}]}
        """;
        Assert.Equal(HttpStatusCode.Accepted, (await c.PostAsync("/api/v1/ingestion/batches", new StringContent(body, Encoding.UTF8, "application/json"))).StatusCode);
    }

    /// <summary>Chờ số đo vào ClickHouse rồi chạy một lượt đánh giá.</summary>
    private async Task<int> Evaluate(DateTimeOffset at)
    {
        using var scope = _api!.Services.CreateScope();
        var dq = scope.ServiceProvider.GetRequiredService<EngineeringQueries>();
        for (var i = 0; i < 60 && (await dq.InputsByTimeAsync(fx.Seed.Project, fx.Seed.Measurement, at, at, 10, default)).Count == 0; i++) await Task.Delay(500);
        await Task.Delay(2500); // vượt mốc an toàn 2 s của bộ đánh giá
        return await scope.ServiceProvider.GetRequiredService<AlarmService>().RunAsync(default);
    }

    private async Task<MeasurementAlarmState> State(HttpClient a) =>
        (await a.GetFromJsonAsync<List<MeasurementAlarmState>>($"/api/v1/projects/{fx.Seed.Project}/alarm-states"))!.Single(s => s.MeasurementId == fx.Seed.Measurement);

    [ClickHouseFact]
    public async Task DauCuoi_VuotNguong_LenCap_DaXem_GuiBu_HoiPhuc()
    {
        var a = await User(fx.Seed.Admin);
        // ALM-TC-012: chưa có ngưỡng → NOT_CONFIGURED (không phải Bình thường)
        Assert.Equal(AlarmStates.NotConfigured, (await State(a)).State);

        // ALM-TC-002: cấu hình đảo chiều bị từ chối; ALM-TC-047: khách hàng không tạo được ngưỡng
        ThresholdLevel[] bad = [new("YELLOW", 1, "Vàng", ThresholdKinds.Absolute, [new(">", 200)]), new("RED", 2, "Đỏ", ThresholdKinds.Absolute, [new(">", 100)])];
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/alarm-rules",
            new CreateRuleRequest(fx.Seed.Measurement, [.. bad], null, null, null, null)))).StatusCode);
        ThresholdLevel[] lv = [new("YELLOW", 1, "Vàng", ThresholdKinds.Absolute, [new(">", 100)]), new("RED", 2, "Đỏ", ThresholdKinds.Absolute, [new(">", 200)])];
        var v = await User(fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await v.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/alarm-rules",
            new CreateRuleRequest(fx.Seed.Measurement, [.. lv], null, null, null, null)))).StatusCode);
        var now = DateTimeOffset.UtcNow;
        var rule = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/alarm-rules",
            new CreateRuleRequest(fx.Seed.Measurement, [.. lv], now.AddHours(-1), null, "TÀI LIỆU THỬ – KHÔNG VẬN HÀNH", null))));
        Assert.Equal("ACTIVE", rule.GetProperty("status").GetString()); // AITOGY nhập = hiệu lực ngay

        // Bình thường → Vàng → Đỏ
        var t1 = now.AddMinutes(-4); await Ingest(t1, 50); await Evaluate(t1);
        Assert.Equal(AlarmStates.Normal, (await State(a)).State);
        var t2 = now.AddMinutes(-3); await Ingest(t2, 150, "alm-dup"); await Evaluate(t2);
        var s2 = await State(a);
        Assert.Equal(("ACTIVE", "YELLOW"), (s2.State, s2.Level));
        // ALM-TC-019: gửi lại y hệt không tạo đánh giá/sự kiện mới
        await Ingest(t2, 150, "alm-dup"); Assert.Equal(0, await Evaluate(t2));
        var t3 = now.AddMinutes(-2); await Ingest(t3, 250); await Evaluate(t3);
        var s3 = await State(a);
        Assert.Equal(("ACTIVE", "RED"), (s3.State, s3.Level));
        var ep = s3.EpisodeId!.Value;

        // Bảng cảnh báo: khách hàng xem được dự án của mình, người ngoài không (ALM-TC-045/046)
        var list = (await v.GetFromJsonAsync<List<AlarmDto>>($"/api/v1/projects/{fx.Seed.Project}/alarms?status=ACTIVE"))!;
        var al = Assert.Single(list, x => x.EpisodeId == ep);
        Assert.Equal(("RED", 250.0, 200.0, "Hz", false), (al.Level, al.Value!.Value, al.Limit!.Value, al.Unit, al.Read));
        Assert.NotEqual(al.LastMeasuredAt, al.LastReceivedAt); // ALM-TC-051: thời gian đo và nhận khác nhau
        var o = await User(fx.Seed.Outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await o.GetAsync($"/api/v1/projects/{fx.Seed.Project}/alarms")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await o.GetAsync($"/api/v1/alarms/{ep}")).StatusCode);

        // ALM-TC-037: Đã xem không hạ cấp
        Assert.Equal(1, (await (await v.GetAsync("/api/v1/alarms/unread-count")).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("count").GetInt32());
        await Ok(await v.SendAsync(W(HttpMethod.Post, $"/api/v1/alarms/{ep}/read")));
        Assert.Equal(0, (await (await v.GetAsync("/api/v1/alarms/unread-count")).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("count").GetInt32());
        Assert.Equal(("ACTIVE", "RED"), ((await State(a)).State, (await State(a)).Level));

        // ALM-TC-025: gửi bù số đo cũ (vượt ngưỡng) chỉ ghi lịch sử, không đổi trạng thái hiện tại
        var old = now.AddMinutes(-10); await Ingest(old, 999); await Evaluate(old);
        using (var scope = _api!.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            var h = await db.AlarmEvaluations.SingleAsync(e => e.MeasurementId == fx.Seed.Measurement && e.Value == 999);
            Assert.True(h.HistoricalOnly);
            Assert.Equal(3, await db.AlarmTransitions.CountAsync(t => t.EpisodeId == ep) + 1); // 0→1, 1→2 (chưa hồi phục)
            Assert.Equal(2, await db.AlarmNotifications.CountAsync(n => n.EpisodeId == ep)); // mở + lên cấp, không trùng
        }

        // RS-01: Đỏ → Vàng (vẫn vượt) chỉ hạ cấp – hồ sơ giữ ACTIVE, vẫn là hồ sơ đó, vẫn trong danh sách đang hoạt động
        var t35 = now.AddSeconds(-90); await Ingest(t35, 150); await Evaluate(t35);
        var s35 = await State(a);
        Assert.Equal(("ACTIVE", "YELLOW", (Guid?)ep), (s35.State, s35.Level, s35.EpisodeId));
        var mid = await Ok(await a.GetAsync($"/api/v1/alarms/{ep}"));
        Assert.Equal(("ACTIVE", "YELLOW"), (mid.GetProperty("alarm").GetProperty("status").GetString(), mid.GetProperty("alarm").GetProperty("level").GetString()));
        Assert.Contains((await v.GetFromJsonAsync<List<AlarmDto>>($"/api/v1/projects/{fx.Seed.Project}/alarms?status=ACTIVE"))!, x => x.EpisodeId == ep);

        // Hồi phục bằng số đo hợp lệ → CLEARED
        var t4 = now.AddMinutes(-1); await Ingest(t4, 40); await Evaluate(t4);
        Assert.Equal(AlarmStates.Normal, (await State(a)).State);
        var detail = await Ok(await a.GetAsync($"/api/v1/alarms/{ep}"));
        Assert.Equal("CLEARED", detail.GetProperty("alarm").GetProperty("status").GetString());
        Assert.Equal(4, detail.GetProperty("transitions").GetArrayLength()); // 0→1, 1→2, 2→1, 1→0
        Assert.Contains(detail.GetProperty("evaluations").EnumerateArray(), e => e.GetProperty("historicalOnly").GetBoolean());

        // Revision mới: bản cũ đóng hiệu lực (SUPERSEDED), lịch sử giữ nguyên (ALM-SRS-16); thu hồi cần lý do
        var r2 = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{fx.Seed.Project}/alarm-rules",
            new CreateRuleRequest(fx.Seed.Measurement, [.. lv], DateTimeOffset.UtcNow, null, null, "chỉnh"))));
        Assert.Equal(2, r2.GetProperty("revision").GetInt32());
        var rules = (await a.GetFromJsonAsync<List<RuleDto>>($"/api/v1/projects/{fx.Seed.Project}/alarm-rules"))!;
        Assert.Equal("SUPERSEDED", rules.Single(x => x.Revision == 1).Status);
        var rid = r2.GetProperty("ruleId").GetGuid();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/alarm-rules/{rid}/revoke", new ReasonBody(" ")))).StatusCode);
        // RS-02: hồ sơ đang mở (vượt lại Đỏ theo bản 2) → thu hồi quy tắc → số đo kế tiếp kết thúc hồ sơ (không còn quy tắc để hồi phục)
        var t5 = DateTimeOffset.UtcNow; await Ingest(t5, 250); await Evaluate(t5);
        Assert.Equal(("ACTIVE", (Guid?)ep), ((await State(a)).State, (await State(a)).EpisodeId)); // mở lại chính hồ sơ (chưa đóng)
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/alarm-rules/{rid}/revoke", new ReasonBody("Kết thúc thử"))));
        var t6 = DateTimeOffset.UtcNow; await Ingest(t6, 250); await Evaluate(t6);
        Assert.Equal(AlarmStates.NotConfigured, (await State(a)).State);
        var end = await Ok(await a.GetAsync($"/api/v1/alarms/{ep}"));
        Assert.Equal("CLEARED", end.GetProperty("alarm").GetProperty("status").GetString());
        var last = end.GetProperty("transitions").EnumerateArray().Last();
        Assert.Equal((JsonValueKind.Null, "RULE_REMOVED"), (last.GetProperty("toLevel").ValueKind, last.GetProperty("causeReadingKey").GetString()![..12]));
        Assert.DoesNotContain((await v.GetFromJsonAsync<List<AlarmDto>>($"/api/v1/projects/{fx.Seed.Project}/alarms?status=ACTIVE"))!, x => x.EpisodeId == ep);
    }
    /// <summary>
    /// Lỗi bắt được 27/11/2026 (dự án mẫu nạp 10 tháng): mốc lấy từ phép đo CŨ NHẤT của cả nhóm → một phép đo không còn số mới làm mọi lượt
    /// đọc lại đúng 5.000 dòng đầu đã xử lý → bộ đánh giá đứng yên cho MỌI dự án. Nay mỗi phép đo so với mốc của chính nó; lô đầy không cắt giữa
    /// nhóm cùng thời điểm (3 dòng / mili giây ở đây).
    /// </summary>
    [ClickHouseFact]
    public async Task TonDongQuaLo_PhepDoKhacDungYen_VanDiTiep()
    {
        using var scope = _api!.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var ch = scope.ServiceProvider.GetRequiredService<ClickHouseClient>();
        var now = DateTimeOffset.UtcNow;
        var b0 = new DateTimeOffset(now.UtcDateTime.AddMinutes(-10).Ticks / TimeSpan.TicksPerMillisecond * TimeSpan.TicksPerMillisecond, TimeSpan.Zero);
        Guid stale = Guid.CreateVersion7(), busy = Guid.CreateVersion7();
        foreach (var (m, w) in new[] { (stale, b0.AddDays(-1)), (busy, b0.AddSeconds(-1)) })
            db.AlarmStates.Add(new AlarmMeasurementState { MeasurementId = m, ProjectId = fx.Seed.Project, Tracker = JsonDocument.Parse("{}"), Watermark = w, UpdatedAt = now });
        await db.SaveChangesAsync();
        const int n = AlarmService.BatchLimit + 1000;
        await ch.ExecuteAsync($"""
            INSERT INTO {_opts.Database}.raw_reading (project_id, sample_id, source_identity_id, signal_source_id, measurement_id, source_sample_id, measured_at,
              raw_kind, raw_number, source_unit, source_timestamp_quality, payload_hash, batch_id, schema_version, server_received_at, persisted_at)
            SELECT toUUID('{fx.Seed.Project}'), generateUUIDv4(), generateUUIDv4(), generateUUIDv4(), toUUID('{busy}'), toString(number),
              toDateTime64('{b0:yyyy-MM-dd HH:mm:ss.fff}', 3, 'UTC') - toIntervalSecond(number), 'number', 1.0, 'Hz', 'SOURCE_CLOCK', repeat('0', 64), generateUUIDv4(), '1.0.0',
              toDateTime64('{b0:yyyy-MM-dd HH:mm:ss.fff}', 3, 'UTC'), toDateTime64('{b0:yyyy-MM-dd HH:mm:ss.fff}', 3, 'UTC') + toIntervalMillisecond(intDiv(number, 3))
            FROM numbers({n})
            """, default);
        var svc = scope.ServiceProvider.GetRequiredService<AlarmService>();
        for (var i = 0; i < 4; i++) await svc.RunAsync(default);
        db.ChangeTracker.Clear();
        var st = await db.AlarmStates.AsNoTracking().Where(s => s.MeasurementId == stale || s.MeasurementId == busy).ToDictionaryAsync(s => s.MeasurementId, s => s.Watermark);
        Assert.Equal(b0.AddMilliseconds((n - 1) / 3), st[busy]); // đi hết, kể cả nhóm 3 dòng bị LIMIT cắt ở lượt đầu
        Assert.Equal(b0.AddDays(-1), st[stale]);
    }

    /// <summary>
    /// RS-08: số đo GỐC (không qua công thức) – một INSERT gửi bù &gt; hạn mức lô (cùng persisted_at). Trước: «cả lô một nhóm thì giữ cả lô» rồi dời mốc
    /// qua nhóm → 1 000 số đo còn lại không bao giờ được đánh giá. Nay như nhánh ENG: con trỏ (persisted_at, measured_at) trong nhóm, lượt sau đi tiếp.
    /// </summary>
    [ClickHouseFact]
    public async Task SoDoGoc_MotNhomLonHonLo_ConTroDiTiep_KhongBoSot()
    {
        using var scope = _api!.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var ch = scope.ServiceProvider.GetRequiredService<ClickHouseClient>();
        var now = DateTimeOffset.UtcNow;
        var b0 = new DateTimeOffset(now.UtcDateTime.AddMinutes(-10).Ticks / TimeSpan.TicksPerMillisecond * TimeSpan.TicksPerMillisecond, TimeSpan.Zero);
        var m = Guid.CreateVersion7();
        db.AlarmStates.Add(new AlarmMeasurementState { MeasurementId = m, ProjectId = fx.Seed.Project, Tracker = JsonDocument.Parse("{}"), Watermark = b0.AddSeconds(-1), UpdatedAt = now });
        await db.SaveChangesAsync();
        const int n = AlarmQueue.BacklogPerMeasurement + 1000;
        await ch.ExecuteAsync($"""
            INSERT INTO {_opts.Database}.raw_reading (project_id, sample_id, source_identity_id, signal_source_id, measurement_id, source_sample_id, measured_at,
              raw_kind, raw_number, source_unit, source_timestamp_quality, payload_hash, batch_id, schema_version, server_received_at, persisted_at)
            SELECT toUUID('{fx.Seed.Project}'), generateUUIDv4(), generateUUIDv4(), generateUUIDv4(), toUUID('{m}'), toString(number),
              toDateTime64('{b0:yyyy-MM-dd HH:mm:ss.fff}', 3, 'UTC') - toIntervalSecond(number), 'number', 1.0, 'Hz', 'SOURCE_CLOCK', repeat('0', 64), generateUUIDv4(), '1.0.0',
              toDateTime64('{b0:yyyy-MM-dd HH:mm:ss.fff}', 3, 'UTC'), toDateTime64('{b0:yyyy-MM-dd HH:mm:ss.fff}', 3, 'UTC')
            FROM numbers({n})
            """, default);
        var svc = scope.ServiceProvider.GetRequiredService<AlarmService>();
        await svc.RunAsync(default);
        db.ChangeTracker.Clear();
        var st1 = await db.AlarmStates.AsNoTracking().SingleAsync(s => s.MeasurementId == m);
        Assert.Equal(b0, st1.Watermark);
        Assert.True(st1.Tracker.RootElement.TryGetProperty("qat", out var qm) && qm.ValueKind == JsonValueKind.String, st1.Tracker.RootElement.GetRawText()); // con trỏ giữa nhóm
        for (var i = 0; i < 3; i++) await svc.RunAsync(default);
        db.ChangeTracker.Clear();
        var st2 = await db.AlarmStates.AsNoTracking().SingleAsync(s => s.MeasurementId == m);
        Assert.Equal(b0, st2.Watermark);
        Assert.False(st2.Tracker.RootElement.TryGetProperty("qat", out var qm2) && qm2.ValueKind == JsonValueKind.String); // đi hết nhóm
    }

    /// <summary>
    /// QM-02 (21/12/2026, quy mô 1000 cảm biến): tính lại 12 000 kết quả cũ của cảm biến A (một lần tính → CÙNG computed_at, lớn hơn lô 5000)
    /// ghi TRƯỚC một số đo mới vượt ngưỡng của cảm biến B. Trước đây: lượt đầu chỉ đọc 5000 dòng của A (B xếp hàng sau) và 7000 dòng còn lại
    /// của A bị bỏ qua vì mốc nhảy qua cả nhóm computed_at. Nay: B được đánh giá + mở hồ sơ NGAY lượt đầu; lịch sử A đi dần, đủ 12 000, không trùng,
    /// chỉ ghi lịch sử (không mở hồ sơ, không thông báo cho A). Ngưỡng 100 là DỮ LIỆU THỬ.
    /// </summary>
    [ClickHouseFact]
    public async Task TinhLaiHangNghinDong_SoDoMoiCamBienKhac_DanhGiaNgayLuotDau_LichSuDuKhongTrung()
    {
        using var scope = _api!.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var ch = scope.ServiceProvider.GetRequiredService<ClickHouseClient>();
        var now = DateTimeOffset.UtcNow;
        var ms = TimeSpan.TicksPerMillisecond;
        DateTimeOffset Ms(DateTimeOffset d) => new(d.UtcDateTime.Ticks / ms * ms, TimeSpan.Zero);
        var sensor = Guid.CreateVersion7();
        Guid a = Guid.CreateVersion7(), b = Guid.CreateVersion7(), f = Guid.CreateVersion7(), fa = Guid.CreateVersion7(), fb = Guid.CreateVersion7();
        db.PhysicalSensors.Add(new PhysicalSensor { SensorId = sensor, Manufacturer = "HANG-THU", ModelCode = "VW", SerialNumber = $"QM02-{Guid.NewGuid():N}" });
        foreach (var (m, c) in new[] { (a, "A"), (b, "B"), (f, "F") })
            db.Measurements.Add(new Measurement { MeasurementId = m, ProjectId = fx.Seed.Project, QuantityId = fx.Seed.Quantity, Code = $"QM02-{c}-{Guid.NewGuid():N}"[..20] });
        await db.SaveChangesAsync();
        ThresholdLevel[] lv = [new("YELLOW", 1, "Vàng", ThresholdKinds.Absolute, [new(">", 100)])];
        foreach (var (m, fid) in new[] { (a, fa), (b, fb) })
        {
            db.Formulas.Add(new FormulaVersion
            {
                FormulaId = fid, ProjectId = fx.Seed.Project, OutputMeasurementId = m, SensorId = sensor, Method = "LINEAR", FrequencyMeasurementId = f,
                Parameters = JsonDocument.Parse("{}"), EffectiveFrom = now.AddDays(-500), RecordedAt = now, Status = ApprovalStatuses.Approved, CreatedBy = "kiem-thu",
            });
            db.ThresholdRules.Add(new ThresholdRule
            {
                RuleId = Guid.CreateVersion7(), RuleKey = Guid.CreateVersion7(), Revision = 1, ProjectId = fx.Seed.Project, MeasurementId = m, Unit = "mm",
                Levels = JsonSerializer.SerializeToDocument(lv, AlarmService.Json), Status = AlarmRuleStatuses.Active,
                EffectiveFrom = now.AddDays(-500), CreatedBy = "kiem-thu", CreatedAt = now.AddDays(-500),
            });
            db.AlarmStates.Add(new AlarmMeasurementState
            {
                MeasurementId = m, ProjectId = fx.Seed.Project, Tracker = JsonDocument.Parse("{}"), Watermark = Ms(now.AddMinutes(-10)),
                LastLiveMeasuredAt = Ms(now.AddMinutes(-5)), UpdatedAt = now,
            });
        }
        await db.SaveChangesAsync();
        const int n = 12_000;
        var recalcAt = Ms(now.AddMinutes(-2));
        var bAt = Ms(now.AddMinutes(-1));
        string T(DateTimeOffset d) => d.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);
        const string Cols = "project_id, measurement_id, measured_at, run_id, formula_id, method, value, unit, quality, qa_rule_version, input_sample_ids, engine_version, computed_at";
        await ch.ExecuteAsync($"""
            INSERT INTO {_opts.Database}.engineering_result ({Cols})
            SELECT toUUID('{fx.Seed.Project}'), toUUID('{a}'), toDateTime64('{T(Ms(now.AddDays(-400)))}', 3, 'UTC') + toIntervalMinute(number), toUUID('{Guid.CreateVersion7()}'),
              toUUID('{fa}'), 'LINEAR', 500.0, 'mm', 'VALID', '1', [], 'test', toDateTime64('{T(recalcAt)}', 3, 'UTC')
            FROM numbers({n})
            """, default);
        await ch.ExecuteAsync($"""
            INSERT INTO {_opts.Database}.engineering_result ({Cols})
            VALUES (toUUID('{fx.Seed.Project}'), toUUID('{b}'), toDateTime64('{T(bAt)}', 3, 'UTC'), toUUID('{Guid.CreateVersion7()}'), toUUID('{fb}'), 'LINEAR', 150.0, 'mm', 'VALID', '1', [], 'test',
              toDateTime64('{T(bAt)}', 3, 'UTC'))
            """, default);
        await Task.Delay(2500); // vượt mốc an toàn 2 s của bộ đánh giá

        var svc = scope.ServiceProvider.GetRequiredService<AlarmService>();
        await svc.RunAsync(default);
        db.ChangeTracker.Clear();
        var sb = await db.AlarmStates.AsNoTracking().SingleAsync(s => s.MeasurementId == b);
        Assert.Equal(bAt, sb.LastLiveMeasuredAt);
        Assert.NotNull(sb.OpenEpisodeId);                                   // B mở hồ sơ Vàng ngay lượt đầu
        Assert.Equal(1, await db.AlarmNotifications.CountAsync(x => x.EpisodeId == sb.OpenEpisodeId));
        Assert.True(await db.AlarmEvaluations.CountAsync(e => e.MeasurementId == a) <= AlarmService.BatchLimit); // lịch sử A có hạn mức mỗi lượt

        for (var i = 0; i < 5; i++) await svc.RunAsync(default);
        db.ChangeTracker.Clear();
        var ea = db.AlarmEvaluations.AsNoTracking().Where(e => e.MeasurementId == a);
        Assert.Equal(n, await ea.CountAsync());                             // không sót (kể cả phần vượt lô của nhóm cùng computed_at)
        Assert.Equal(n, await ea.Select(e => e.ReadingKey).Distinct().CountAsync()); // không trùng
        Assert.True(await ea.AllAsync(e => e.HistoricalOnly));             // tính lại lịch sử chỉ ghi lịch sử
        var sa = await db.AlarmStates.AsNoTracking().SingleAsync(s => s.MeasurementId == a);
        Assert.Null(sa.OpenEpisodeId);
        Assert.Equal(Ms(now.AddMinutes(-5)), sa.LastLiveMeasuredAt);        // trạng thái hiện hành của A không đổi
        Assert.Equal(recalcAt, sa.Watermark);
        Assert.Equal(1, await db.AlarmEvaluations.CountAsync(e => e.MeasurementId == b));
        Assert.Equal(0, await svc.RunAsync(default));                       // hết hàng đợi
    }

    /// <summary>
    /// QM-04: chỉ mục minmax persisted_at/computed_at đã tạo + dựng (tệp chạy một lần ghi vào schema_version); đọc theo thời điểm lưu có cận measured_at 35 ngày
    /// nhưng số đo GỬI BÙ đo cách đây 400 ngày (lưu bây giờ) vẫn được đọc – không mất số liệu. (Tính lại 400 ngày trước ở ca QM-02 phía trên đi cùng đường này.)
    /// </summary>
    [ClickHouseFact]
    public async Task ChiMucThoiDiem_DaTao_SoDoGuiBuCuHonCuaSo_VanDoc()
    {
        using var scope = _api!.Services.CreateScope();
        var ch = scope.ServiceProvider.GetRequiredService<ClickHouseClient>();
        var q = scope.ServiceProvider.GetRequiredService<EngineeringQueries>();
        var idx = await ch.ColumnAsync($"SELECT name FROM system.data_skipping_indices WHERE database = '{_opts.Database}' ORDER BY name", default);
        Assert.Contains("ix_persisted_at", idx);
        Assert.Contains("ix_computed_at", idx);
        var versions = await ch.ColumnAsync($"SELECT version FROM {_opts.Database}.schema_version", default);
        Assert.Contains("007_raw_reading_materialize_ix_persisted_at", versions);
        Assert.Contains("008_engineering_result_materialize_ix_computed_at", versions);
        await new ClickHouseSchema(ch).EnsureAsync(default); // chạy lại: không lỗi, không ghi trùng phiên bản chạy-một-lần
        Assert.Single(await ch.ColumnAsync($"SELECT version FROM {_opts.Database}.schema_version WHERE version = '007_raw_reading_materialize_ix_persisted_at'", default));

        var m = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        string T(DateTimeOffset d) => d.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);
        foreach (var (at, id) in new[] { (now.AddDays(-400), "cu"), (now.AddMinutes(-1), "moi") })
            await ch.ExecuteAsync($"""
                INSERT INTO {_opts.Database}.raw_reading (project_id, sample_id, source_identity_id, signal_source_id, measurement_id, source_sample_id, measured_at,
                  raw_kind, raw_number, source_unit, source_timestamp_quality, payload_hash, batch_id, schema_version, server_received_at, persisted_at)
                VALUES (toUUID('{fx.Seed.Project}'), generateUUIDv4(), generateUUIDv4(), generateUUIDv4(), toUUID('{m}'), '{id}', toDateTime64('{T(at)}', 3, 'UTC'),
                  'number', 1.0, 'Hz', 'SOURCE_CLOCK', repeat('0', 64), generateUUIDv4(), '1.0.0', toDateTime64('{T(now)}', 3, 'UTC'), toDateTime64('{T(now.AddSeconds(-10))}', 3, 'UTC'))
                """, default);
        var rows = await q.InputsAfterAsync(fx.Seed.Project, m, now.AddMinutes(-1), now, 100, default);
        Assert.Equal(2, rows.Count);                                          // cả số đo gửi bù 400 ngày trước
        Assert.Contains(rows, r => r.MeasuredAt < now.UtcDateTime.AddDays(-399));
        Assert.Empty(await q.InputsAfterAsync(fx.Seed.Project, m, now, now.AddSeconds(1), 100, default)); // sau mốc: không còn gì
    }
}
