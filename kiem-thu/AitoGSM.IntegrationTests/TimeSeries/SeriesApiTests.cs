using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.TimeSeries;

/// <summary>
/// Trang Dữ liệu (tái cấu trúc 25/11): chuỗi mới nhất trước + cuộn tự tải tiếp (không hở, không trùng), gộp Giờ/Ngày theo múi giờ dự án
/// (TB, nhỏ nhất, lớn nhất, số mẫu), tóm tắt khoảng, phân quyền. Dữ liệu THỬ (Hz).
/// </summary>
public sealed class SeriesApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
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
            ["Engineering:WorkerEnabled"] = "false", ["Alarms:WorkerEnabled"] = "false", ["Trash:AutoPurge"] = "false", ["Transfer:WorkerEnabled"] = "false",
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
        var r = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new LoginRequest(a.Email, SeedData.Password)) };
        r.Headers.Add(UserAuth.CsrfHeader, "1");
        Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(r)).StatusCode);
        return c;
    }

    // 23/11/2026 giờ Việt Nam: 08:10, 08:40 (giờ 08) · 09:05, 09:20, 09:50 (giờ 09) · 24/11 07:30 (ngày khác)
    private static readonly (DateTimeOffset At, double V)[] Samples =
    [
        (new(2026, 11, 23, 8, 10, 0, TimeSpan.FromHours(7)), 100), (new(2026, 11, 23, 8, 40, 0, TimeSpan.FromHours(7)), 110),
        (new(2026, 11, 23, 9, 5, 0, TimeSpan.FromHours(7)), 120), (new(2026, 11, 23, 9, 20, 0, TimeSpan.FromHours(7)), 90),
        (new(2026, 11, 23, 9, 50, 0, TimeSpan.FromHours(7)), 150), (new(2026, 11, 24, 7, 30, 0, TimeSpan.FromHours(7)), 200),
    ];

    private async Task IngestAll(Guid? source = null, Guid? measurement = null)
    {
        var src = source ?? fx.Seed.Source; var mea = measurement ?? fx.Seed.Measurement;
        var c = _api!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fx.Seed.Token);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var readings = string.Join(",", Samples.Select((s, i) =>
            $$"""{"sourceSampleId":"{{tag}}-{{i}}","signalSourceId":"{{src}}","measurementId":"{{mea}}","measuredAt":"{{s.At.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffZ}}","rawValue":{"kind":"number","number":{{s.V.ToString(CultureInfo.InvariantCulture)}}},"sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK"}"""));
        var body = $$"""{"schemaVersion":"1.0.0","batchId":"{{Guid.NewGuid()}}","sourceIdentityId":"{{fx.Seed.Identity}}","projectId":"{{fx.Seed.Project}}","sentAt":"2026-11-24T08:00:00Z","readings":[{{readings}}]}""";
        Assert.Equal(HttpStatusCode.Accepted, (await c.PostAsync("/api/v1/ingestion/batches", new StringContent(body, Encoding.UTF8, "application/json"))).StatusCode);
        using var s = _api.Services.CreateScope();
        var q = s.ServiceProvider.GetRequiredService<EngineeringQueries>();
        for (var i = 0; i < 60 && (await q.InputsByTimeAsync(fx.Seed.Project, mea, Samples[0].At, Samples[^1].At, 100, default)).Count < Samples.Length; i++)
            await Task.Delay(500);
    }

    private static string Q(DateTimeOffset t) => Uri.EscapeDataString(t.UtcDateTime.ToString("O"));

    [ClickHouseFact]
    public async Task MoiNhatTruoc_CuonKhongHoKhongTrung_GopGioNgay_TomTat_PhanQuyen()
    {
        // múi giờ dự án = Asia/Ho_Chi_Minh (fixture)
        await IngestAll();
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project; var m = fx.Seed.Measurement;
        var from = new DateTimeOffset(2026, 11, 23, 0, 0, 0, TimeSpan.FromHours(7)); var to = from.AddDays(2);
        var basis = $"/api/v1/projects/{p}/data/series?ids={m}&from={Q(from)}&to={Q(to)}";

        // 1. Từng lần đo, mới nhất trước, trang 4 + cuộn tiếp 4 → đủ 6, không trùng, không hở
        var p1 = await a.GetFromJsonAsync<JsonElement>(basis + "&res=RAW&limit=4");
        var r1 = p1.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("t").GetDateTimeOffset()).ToList();
        Assert.Equal(4, r1.Count);
        Assert.Equal(Samples[^1].At, r1[0]);
        Assert.True(r1.SequenceEqual(r1.OrderDescending()));
        var next = p1.GetProperty("nextBefore").GetDateTimeOffset();
        var p2 = await a.GetFromJsonAsync<JsonElement>(basis + $"&res=RAW&limit=4&before={Q(next)}");
        var r2 = p2.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("t").GetDateTimeOffset()).ToList();
        Assert.Equal(JsonValueKind.Null, p2.GetProperty("nextBefore").ValueKind);
        Assert.Equal(Samples.Select(s => s.At).OrderDescending(), r1.Concat(r2));
        Assert.Equal(150, p1.GetProperty("rows")[1].GetProperty("cells")[0].GetProperty("avg").GetDouble());

        // 2. Gộp theo giờ (múi giờ dự án): giờ 09 → TB 120, nhỏ nhất 90, lớn nhất 150, 3 mẫu; giờ 08 → TB 105, 2 mẫu
        var h = await a.GetFromJsonAsync<JsonElement>(basis + "&res=HOUR");
        var rows = h.GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal(3, rows.Count);
        var h09 = rows.Single(r => r.GetProperty("t").GetDateTimeOffset() == new DateTimeOffset(2026, 11, 23, 9, 0, 0, TimeSpan.FromHours(7))).GetProperty("cells")[0];
        Assert.Equal((120d, 90d, 150d, 3), (h09.GetProperty("avg").GetDouble(), h09.GetProperty("min").GetDouble(), h09.GetProperty("max").GetDouble(), h09.GetProperty("n").GetInt32()));
        var h08 = rows.Single(r => r.GetProperty("t").GetDateTimeOffset() == new DateTimeOffset(2026, 11, 23, 8, 0, 0, TimeSpan.FromHours(7))).GetProperty("cells")[0];
        Assert.Equal((105d, 2), (h08.GetProperty("avg").GetDouble(), h08.GetProperty("n").GetInt32()));

        // 3. Gộp theo ngày (nửa đêm giờ Việt Nam, không phải UTC): 23/11 có 5 mẫu, 24/11 có 1 mẫu
        var d = (await a.GetFromJsonAsync<JsonElement>(basis + "&res=DAY")).GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal([1, 5], d.Select(r => r.GetProperty("cells")[0].GetProperty("n").GetInt32()));
        Assert.Equal(new DateTimeOffset(2026, 11, 23, 0, 0, 0, TimeSpan.FromHours(7)), d[1].GetProperty("t").GetDateTimeOffset());

        // 4. Tóm tắt khoảng
        var s = (await a.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{p}/data/summary?ids={m}&from={Q(from)}&to={Q(to)}"))[0];
        Assert.Equal((6, 90d, 200d, 100d, 200d), (s.GetProperty("n").GetInt32(), s.GetProperty("min").GetDouble(), s.GetProperty("max").GetDouble(),
            s.GetProperty("first").GetDouble(), s.GetProperty("last").GetDouble()));

        // 5. Phân quyền / kiểm tra đầu vào
        var viewer = await User(fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync(basis + "&res=DAY")).StatusCode);       // khách hàng được cấp dự án: xem được
        var outsider = await User(fx.Seed.Outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(basis + "&res=DAY")).StatusCode); // dự án khác: 404 đồng nhất
        // TR-05 (23/12/2026): bỏ trần 12 cảm biến và 10 năm – 13 mã lạ không còn 422 vì «quá nhiều» mà 404 (không thuộc dự án); khoảng 15 năm đọc được
        var many = string.Join(",", Enumerable.Range(0, 13).Select(_ => Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.NotFound, (await a.GetAsync($"/api/v1/projects/{p}/data/series?ids={many}&from={Q(from)}&to={Q(to)}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.GetAsync($"/api/v1/projects/{p}/data/series?ids={m}&from={Q(to.AddYears(-15))}&to={Q(to)}&res=DAY")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.GetAsync($"/api/v1/projects/{p}/data/series?ids={m}&from={Q(to)}&to={Q(from)}")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.GetAsync(basis + "&res=MONTH")).StatusCode);
    }

    /// <summary>
    /// QĐ 25/11 – giá trị tại mốc: thiết bị khai chu kỳ 1 giờ → mỗi mốc giờ (giờ dự án) chỉ hiện số đo gần mốc nhất; all=true hiện đủ số đo gốc.
    /// Mốc 08:00 ← 08:10 · mốc 09:00 ← 09:05 (gần hơn 08:40, 09:20) · mốc 10:00 ← 09:50 · mốc 08:00 hôm sau ← 07:30 (đầu khoảng xét).
    /// </summary>
    [ClickHouseFact]
    public async Task GiaTriTaiMoc_MoiMocMotSoGanNhat_XemDuSoGoc()
    {
        // cảm biến thử RIÊNG (nguồn VIA_CHANNEL + kênh của thiết bị khai chu kỳ 1 giờ) – không đụng chuỗi gieo dùng chung với kiểm thử khác
        var logger = Guid.CreateVersion7(); var ch = Guid.CreateVersion7(); var src = Guid.CreateVersion7(); var meas = Guid.CreateVersion7();
        using (var s = _api!.Services.CreateScope())
        {
            var db = s.ServiceProvider.GetRequiredService<AitoDbContext>();
            db.Dataloggers.Add(new Datalogger { DataloggerId = logger, Manufacturer = "HANG-HU-CAU", ModelCode = "LG", SerialNumber = $"L-{Guid.NewGuid():N}",
                ConnectionConfig = JsonDocument.Parse("{\"pollSeconds\":3600}") });
            db.PhysicalChannels.Add(new PhysicalChannel { ChannelId = ch, DataloggerId = logger, ChannelCode = "CH1" });
            db.SignalSources.Add(new SignalSource { SignalSourceId = src, ProjectId = fx.Seed.Project, SourceIdentityId = fx.Seed.Identity, Kind = "VIA_CHANNEL" });
            db.Measurements.Add(new Measurement { MeasurementId = meas, ProjectId = fx.Seed.Project, QuantityId = fx.Seed.Quantity, Code = $"MOC-{Guid.NewGuid():N}"[..12] });
            await db.SaveChangesAsync();
            db.SourceMappingVersions.Add(new SourceMappingVersion
            {
                MappingVersionId = Guid.CreateVersion7(), SignalSourceId = src, MeasurementId = meas, ChannelId = ch, EffectiveFrom = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
                RecordedAt = DateTimeOffset.UtcNow, Revision = 1, ChangeReason = "Kiểm thử giá trị tại mốc", ChangedBy = "kiem-thu",
            });
            await db.SaveChangesAsync();
        }
        await IngestAll(src, meas);
        {
            var a = await User(fx.Seed.Admin);
            var p = fx.Seed.Project; var m = meas;
            var from = new DateTimeOffset(2026, 11, 23, 0, 0, 0, TimeSpan.FromHours(7)); var to = from.AddDays(2);
            var basis = $"/api/v1/projects/{p}/data/series?ids={m}&from={Q(from)}&to={Q(to)}&res=RAW";
            var page = await a.GetFromJsonAsync<JsonElement>(basis);
            Assert.Equal(3600, page.GetProperty("columns")[0].GetProperty("atMarkSeconds").GetInt32());
            Assert.Equal([200d, 150d, 120d, 100d], page.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("cells")[0].GetProperty("avg").GetDouble()));
            var full = await a.GetFromJsonAsync<JsonElement>(basis + "&all=true");
            Assert.Equal(6, full.GetProperty("rows").GetArrayLength());
            Assert.Equal(JsonValueKind.Null, full.GetProperty("columns")[0].GetProperty("atMarkSeconds").ValueKind);
            var sum = (await a.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{p}/data/summary?ids={m}&from={Q(from)}&to={Q(to)}"))[0];
            Assert.Equal((4, 100d, 200d), (sum.GetProperty("n").GetInt32(), sum.GetProperty("min").GetDouble(), sum.GetProperty("max").GetDouble()));
            // GD-v3 3.1: «Mẫu hợp lệ x / y – n thiếu · n nghi vấn» theo lịch đo (chu kỳ 1 giờ, 2 ngày = 48 mốc; 4 mốc có số → 44 thiếu)
            Assert.Equal((48, 44, 0, 3600), (sum.GetProperty("expected").GetInt32(), sum.GetProperty("missing").GetInt32(), sum.GetProperty("suspect").GetInt32(),
                sum.GetProperty("cycleSeconds").GetInt32()));
            // GD-v3 3.2: cột Nguồn «model · kênh» và chu kỳ đo để giao diện sinh dòng «Thiếu số liệu»
            Assert.Equal("LG · CH1", page.GetProperty("columns")[0].GetProperty("source").GetString());
            Assert.Equal(3600, page.GetProperty("columns")[0].GetProperty("cycleSeconds").GetInt32());
            // gộp theo giờ dùng giá trị tại mốc: giờ 09 chỉ còn 09:05 (120) và 09:50 (150)
            var h = (await a.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{p}/data/series?ids={m}&from={Q(from)}&to={Q(to)}&res=HOUR")).GetProperty("rows").EnumerateArray()
                .Single(r => r.GetProperty("t").GetDateTimeOffset() == new DateTimeOffset(2026, 11, 23, 9, 0, 0, TimeSpan.FromHours(7))).GetProperty("cells")[0];
            Assert.Equal(2, h.GetProperty("n").GetInt32());
        }
    }
}
