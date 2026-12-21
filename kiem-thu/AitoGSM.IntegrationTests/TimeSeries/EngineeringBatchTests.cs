using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using AitoGSM.Domain.Engineering;
using AitoGSM.Infrastructure.Engineering;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AitoGSM.IntegrationTests.TimeSeries;

/// <summary>
/// QM-09 (quy mô 1000 cảm biến): lõi tính AUTO chỉ xử lý công thức có số mới và gộp INSERT engineering_result. PostgreSQL THẬT + ClickHouse GIẢ
/// (bộ xử lý HTTP đếm từng lượt hỏi, trả số đo theo đúng điều kiện của câu SQL) – đo được số lượt hỏi ClickHouse / INSERT không tỉ lệ với số công thức.
/// Hệ số HƯ CẤU (G = 0.00356 mm/digit, R0 = 3000 – số trong tài liệu Geositer): R1 = 4100 digit → 3.916 mm như EngineeringApiTests.
/// Kiểm thử với ClickHouse thật: EngineeringApiTests ([ClickHouseFact]).
/// </summary>
public sealed class EngineeringBatchTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private static readonly double Hz4100 = Math.Sqrt(4100 * 1000.0);
    private static readonly JsonDocument Linear = JsonSerializer.SerializeToDocument(new FormulaParameters(OutputKinds.Displacement, false), EngineeringService.ParamJson);
    private static readonly JsonDocument LinearTemp = JsonSerializer.SerializeToDocument(new FormulaParameters(OutputKinds.Displacement, true), EngineeringService.ParamJson);

    private sealed record Raw(Guid Project, Guid Measurement, Guid Sample, DateTime MeasuredAt, double Value, DateTime PersistedAt);

    /// <summary>ClickHouse giả: phân loại câu SQL của EngineeringQueries, lọc số đo theo tham số, ghi lại INSERT.</summary>
    private sealed class FakeClickHouse : HttpMessageHandler
    {
        public readonly ConcurrentBag<Raw> Raws = [];
        public readonly List<JsonElement> Results = [];
        public readonly ConcurrentQueue<string> Calls = new();
        public int Inserts;
        public bool FailInserts;

        private static DateTime P(IDictionary<string, Microsoft.Extensions.Primitives.StringValues> q, string k) =>
            DateTime.SpecifyKind(DateTime.ParseExact(q[k]!, "yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), DateTimeKind.Utc);
        private static string Iso(DateTime t) => t.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
        private static string Line(Raw r) =>
            $$"""{"sample_id":"{{r.Sample}}","measured_at":"{{Iso(r.MeasuredAt)}}","raw_kind":"number","raw_number":{{r.Value.ToString("R", CultureInfo.InvariantCulture)}},"quality_source":null,"persisted_at":"{{Iso(r.PersistedAt)}}"}""";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var q = QueryHelpers.ParseQuery(request.RequestUri!.Query);
            var body = await request.Content!.ReadAsStringAsync(ct);
            if (q.TryGetValue("query", out var insertSql))
            {
                Calls.Enqueue("INSERT");
                if (FailInserts) return new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("Too many parts (giả lập)") };
                Assert.Contains("engineering_result", insertSql.ToString());
                lock (Results) { Inserts++; foreach (var l in body.Split('\n', StringSplitOptions.RemoveEmptyEntries)) Results.Add(JsonDocument.Parse(l).RootElement.Clone()); }
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("") };
            }
            var sql = body;
            string answer;
            if (sql.Contains("raw_reading") && sql.Contains("GROUP BY project_id, measurement_id"))
            {
                Calls.Enqueue("FRESH");
                var a = P(q, "param_a"); var b = P(q, "param_b");
                answer = string.Join('\n', Raws.Where(r => r.PersistedAt > a && r.PersistedAt <= b).GroupBy(r => (r.Project, r.Measurement))
                    .Select(g => $$"""{"p":"{{g.Key.Project}}","m":"{{g.Key.Measurement}}","last":"{{Iso(g.Max(r => r.PersistedAt))}}"}"""));
            }
            else if (sql.Contains("raw_reading") && sql.Contains("persisted_at >"))
            {
                Calls.Enqueue("AFTER");
                var (p, m, a, b) = (Guid.Parse(q["param_p"]!), Guid.Parse(q["param_m"]!), P(q, "param_a"), P(q, "param_b"));
                answer = string.Join('\n', Raws.Where(r => r.Project == p && r.Measurement == m && r.PersistedAt > a && r.PersistedAt <= b).OrderBy(r => r.PersistedAt).Select(Line));
            }
            else if (sql.Contains("raw_reading") && sql.Contains("measured_at >="))
            {
                Calls.Enqueue("BYTIME");
                var (p, m, a, b) = (Guid.Parse(q["param_p"]!), Guid.Parse(q["param_m"]!), P(q, "param_a"), P(q, "param_b"));
                answer = string.Join('\n', Raws.Where(r => r.Project == p && r.Measurement == m && r.MeasuredAt >= a && r.MeasuredAt <= b).OrderBy(r => r.MeasuredAt).Select(Line));
            }
            else if (sql.Contains("engineering_result"))
            {
                Calls.Enqueue("CURRENT");
                var (p, m, a, b) = (q["param_p"].ToString(), q["param_m"].ToString(), P(q, "param_a"), P(q, "param_b"));
                lock (Results)
                    answer = string.Join('\n', Results.Where(e => e.GetProperty("project_id").GetString() == p && e.GetProperty("measurement_id").GetString() == m)
                        .Select(e => (e, at: DateTime.SpecifyKind(DateTime.ParseExact(e.GetProperty("measured_at").GetString()!, "yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), DateTimeKind.Utc)))
                        .Where(x => x.at >= a && x.at < b).GroupBy(x => x.at)
                        .Select(g => $$"""{"measured_at":"{{Iso(g.Key)}}","value":null,"unit":"mm","quality":"UNAVAILABLE","reason":null,"run_id":"{{Guid.Empty}}","method":"x","computed_at":"{{Iso(g.Key)}}","versions":1}"""));
            }
            else throw new InvalidOperationException("SQL lạ trong kiểm thử: " + sql);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer, Encoding.UTF8) };
        }

        public int Count(string kind) => Calls.Count(c => c == kind);
        public void ResetCalls() => Calls.Clear();
    }

    /// <summary>Giờ hiện tại làm tròn mili giây (độ phân giải persisted_at của ClickHouse).</summary>
    private static DateTime Now() { var t = DateTime.UtcNow; return t.AddTicks(-(t.Ticks % TimeSpan.TicksPerMillisecond)); }

    private EngineeringService Engine(AitoDbContext db, FakeClickHouse ch) =>
        new(db, new EngineeringQueries(new ClickHouseClient(new HttpClient(ch), new ClickHouseOptions { Url = "http://ch-gia.invalid:8123", Database = "aito_gia" })),
            TimeProvider.System, NullLogger<EngineeringService>.Instance);

    /// <summary>Gieo n công thức (mỗi công thức một phép đo vào/ra riêng) dùng chung một cảm biến có hiệu chuẩn + zero ĐÃ DUYỆT. Công thức cũ của lớp test bị thay thế.</summary>
    private async Task<List<FormulaVersion>> SeedAsync(int n, bool temperature = false)
    {
        await using var db = fx.CreateDb();
        await db.Formulas.Where(f => f.SupersededAt == null).ExecuteUpdateAsync(s => s.SetProperty(f => f.SupersededAt, DateTimeOffset.UtcNow));
        var tag = Guid.NewGuid().ToString("N")[..6];
        var len = new QuantityDefinition { QuantityId = Guid.CreateVersion7(), Code = "qm09-len-" + tag, Dimension = "length", CanonicalUnit = "mm" };
        var tmp = new QuantityDefinition { QuantityId = Guid.CreateVersion7(), Code = "qm09-temp-" + tag, Dimension = "temperature", CanonicalUnit = "°C" };
        var sensor = new PhysicalSensor { SensorId = Guid.CreateVersion7(), Manufacturer = "Geositer", ModelCode = "VW-HU-CAU", SerialNumber = "QM09-" + tag };
        db.QuantityDefinitions.AddRange(len, tmp);
        db.PhysicalSensors.Add(sensor);
        var from = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        db.CalibrationVersions.Add(new CalibrationVersion
        {
            CalibrationId = Guid.CreateVersion7(), SensorId = sensor.SensorId, CertificateNo = "CC-HU-CAU-" + tag, Coefficients = JsonSerializer.SerializeToDocument(new Dictionary<string, double> { ["G"] = 0.00356, ["K"] = 0.0 }),
            OutputUnit = "mm", EffectiveFrom = from, RecordedAt = from, Status = ApprovalStatuses.Approved, CreatedBy = "kiem-thu",
        });
        db.ZeroReadings.Add(new ZeroReadingVersion
        {
            ZeroId = Guid.CreateVersion7(), SensorId = sensor.SensorId, R0Digit = 3000, T0Celsius = 25, ReadAt = from, Method = "Số đọc sau lắp đặt", EffectiveFrom = from, RecordedAt = from,
            Status = ApprovalStatuses.Approved, CreatedBy = "kiem-thu",
        });
        var list = new List<FormulaVersion>(n);
        for (var i = 0; i < n; i++)
        {
            var input = new Measurement { MeasurementId = Guid.CreateVersion7(), ProjectId = fx.Seed.Project, QuantityId = fx.Seed.Quantity, Code = $"QM09-{tag}-{i}.freq" };
            var output = new Measurement { MeasurementId = Guid.CreateVersion7(), ProjectId = fx.Seed.Project, QuantityId = len.QuantityId, Code = $"QM09-{tag}-{i}.disp" };
            Measurement? temp = temperature ? new Measurement { MeasurementId = Guid.CreateVersion7(), ProjectId = fx.Seed.Project, QuantityId = tmp.QuantityId, Code = $"QM09-{tag}-{i}.temp" } : null;
            db.Measurements.AddRange(temp is null ? [input, output] : [input, output, temp]);
            var f = new FormulaVersion
            {
                FormulaId = Guid.CreateVersion7(), ProjectId = fx.Seed.Project, OutputMeasurementId = output.MeasurementId, SensorId = sensor.SensorId, Method = EngineeringMethods.VwLinear,
                FrequencyMeasurementId = input.MeasurementId, TemperatureMeasurementId = temp?.MeasurementId, Parameters = temperature ? LinearTemp : Linear,
                EffectiveFrom = from, RecordedAt = from, Status = ApprovalStatuses.Approved, CreatedBy = "kiem-thu",
            };
            db.Formulas.Add(f);
            list.Add(f);
        }
        await db.SaveChangesAsync();
        return list;
    }

    private static async Task SetMarksAsync(AitoDbContext db, IEnumerable<FormulaVersion> fs, DateTimeOffset mark)
    {
        db.FormulaWatermarks.AddRange(fs.Select(f => new FormulaWatermark { FormulaId = f.FormulaId, LastPersistedAt = mark }));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    [PostgresFact]
    public async Task NghinCongThuc_BaCoSoMoi_ChiTinhBa_MotTruyVanTongHop_MotInsert()
    {
        var fs = await SeedAsync(1000);
        var now = Now();
        await using var db = fx.CreateDb();
        await SetMarksAsync(db, fs, new DateTimeOffset(now.AddMinutes(-10), TimeSpan.Zero));   // mọi công thức đã xử lý tới 10 phút trước
        var ch = new FakeClickHouse();
        var hot = new[] { fs[3], fs[456], fs[998] };
        var at = new DateTime(2026, 11, 20, 5, 0, 0, DateTimeKind.Utc);
        foreach (var f in hot) ch.Raws.Add(new Raw(f.ProjectId, f.FrequencyMeasurementId, Guid.NewGuid(), at, Hz4100, now.AddSeconds(-60)));
        foreach (var f in fs.Take(50)) ch.Raws.Add(new Raw(f.ProjectId, f.FrequencyMeasurementId, Guid.NewGuid(), at.AddMinutes(-5), Hz4100, now.AddMinutes(-20))); // cũ – đã xử lý

        var eng = Engine(db, ch);
        Assert.Equal(3, await eng.RunAutoAsync(default));

        Assert.Equal(1, ch.Count("FRESH"));            // MỘT truy vấn tổng hợp thay cho 1000 lượt hỏi
        Assert.Equal(3, ch.Count("AFTER"));            // chỉ công thức có số mới mới đọc số đo
        Assert.Equal(1, ch.Inserts);                   // MỘT INSERT cho cả lượt (trước: 3)
        Assert.True(ch.Calls.Count <= 3 * 4 + 2, $"Quá nhiều lượt hỏi ClickHouse: {ch.Calls.Count} ({string.Join(",", ch.Calls)})");
        Assert.Equal(3, ch.Results.Count);
        Assert.All(ch.Results, r => Assert.Equal(3.916, r.GetProperty("value").GetDouble(), 9));   // số học không đổi
        Assert.Equal(hot.Select(f => f.OutputMeasurementId.ToString()).Order(), ch.Results.Select(r => r.GetProperty("measurement_id").GetString()!).Order());

        db.ChangeTracker.Clear();
        var runs = await db.CalculationRuns.AsNoTracking().Where(r => hot.Select(h => h.FormulaId).Contains(r.FormulaId)).ToListAsync();
        Assert.Equal(3, runs.Count);
        Assert.All(runs, r => Assert.Equal(("AUTO", "DONE", 1, 1), (r.Kind, r.Status, r.InputCount, r.ResultCount)));
        var marks = await db.FormulaWatermarks.AsNoTracking().Where(w => hot.Select(h => h.FormulaId).Contains(w.FormulaId)).ToListAsync();
        Assert.All(marks, w => Assert.Equal(now.AddSeconds(-60), w.LastPersistedAt.UtcDateTime, TimeSpan.FromMilliseconds(1)));
        var latest = await db.LatestValues.AsNoTracking().Where(v => hot.Select(h => h.OutputMeasurementId).Contains(v.MeasurementId)).ToListAsync();
        Assert.Equal(3, latest.Count);

        // lượt sau: không còn số mới → không tính lại, không INSERT
        ch.ResetCalls();
        Assert.Equal(0, await Engine(db, ch).RunAutoAsync(default));
        Assert.Equal(1, ch.Inserts);
        Assert.Equal(0, ch.Count("AFTER"));
    }

    [PostgresFact]
    public async Task ChoDauVaoDiKem_GiuWatermark_LuotSauXetLai_DuThiTinh()
    {
        var fs = await SeedAsync(20, temperature: true);
        var now = Now();
        await using var db = fx.CreateDb();
        await SetMarksAsync(db, fs, new DateTimeOffset(now.AddMinutes(-10), TimeSpan.Zero));
        var ch = new FakeClickHouse();
        var f = fs[5];
        var at = new DateTime(2026, 11, 20, 5, 0, 0, DateTimeKind.Utc);
        ch.Raws.Add(new Raw(f.ProjectId, f.FrequencyMeasurementId, Guid.NewGuid(), at, Hz4100, now.AddSeconds(-30)));   // tần số về, nhiệt độ CHƯA về

        Assert.Equal(0, await Engine(db, ch).RunAutoAsync(default));
        Assert.Empty(ch.Results);
        db.ChangeTracker.Clear();
        var held = await db.FormulaWatermarks.AsNoTracking().SingleAsync(w => w.FormulaId == f.FormulaId);
        Assert.True(held.LastPersistedAt.UtcDateTime < now.AddSeconds(-30), "watermark không được vượt số đo đang chờ");

        // nhiệt độ về lô sau → lượt sau công thức vẫn được chọn (số đang chờ > watermark) và tính đủ
        ch.Raws.Add(new Raw(f.ProjectId, f.TemperatureMeasurementId!.Value, Guid.NewGuid(), at, 25, now.AddSeconds(-20)));
        ch.ResetCalls();
        Assert.Equal(1, await Engine(db, ch).RunAutoAsync(default));
        Assert.Equal(1, ch.Count("FRESH"));
        var r = Assert.Single(ch.Results);
        Assert.Equal(3.916, r.GetProperty("value").GetDouble(), 9);   // K = 0 → bù nhiệt không đổi số
        Assert.Equal(2, r.GetProperty("input_sample_ids").GetArrayLength());
    }

    [PostgresFact]
    public async Task ChoQuaHan_VanTinh_CongThucChuaCoWatermark_XetRieng()
    {
        var fs = await SeedAsync(5, temperature: true);
        var now = Now();
        await using var db = fx.CreateDb();
        var ch = new FakeClickHouse();
        var at = new DateTime(2026, 11, 20, 5, 0, 0, DateTimeKind.Utc);
        // công thức mới (chưa có watermark): số đo về 11 phút trước, nhiệt độ không bao giờ về → quá hạn chờ → tính (UNAVAILABLE có lý do)
        ch.Raws.Add(new Raw(fs[0].ProjectId, fs[0].FrequencyMeasurementId, Guid.NewGuid(), at, Hz4100, now.AddMinutes(-11)));
        Assert.Equal(0, await Engine(db, ch).RunAutoAsync(default));   // 0 kết quả CÓ GIÁ TRỊ
        var r = Assert.Single(ch.Results);
        Assert.Equal(JsonValueKind.Null, r.GetProperty("value").ValueKind);
        Assert.StartsWith("INPUT_TEMPERATURE_MISSING", r.GetProperty("reason").GetString());
        db.ChangeTracker.Clear();
        // công thức chưa có số nào: watermark được đặt tới mốc đã lắng → các lượt sau đi qua truy vấn tổng hợp, không hỏi riêng nữa
        var marks = await db.FormulaWatermarks.AsNoTracking().Where(w => fs.Select(x => x.FormulaId).Contains(w.FormulaId)).ToListAsync();
        Assert.Equal(5, marks.Count);
        ch.ResetCalls();
        await Engine(db, ch).RunAutoAsync(default);
        Assert.Equal(0, ch.Count("AFTER"));
    }

    [PostgresFact]
    public async Task InsertLoi_WatermarkKhongTien_LanTinhFailed()
    {
        var fs = await SeedAsync(10);
        var now = Now();
        var mark = new DateTimeOffset(now.AddMinutes(-10), TimeSpan.Zero);
        await using var db = fx.CreateDb();
        await SetMarksAsync(db, fs, mark);
        var ch = new FakeClickHouse { FailInserts = true };
        var at = new DateTime(2026, 11, 20, 5, 0, 0, DateTimeKind.Utc);
        foreach (var f in fs.Take(4)) ch.Raws.Add(new Raw(f.ProjectId, f.FrequencyMeasurementId, Guid.NewGuid(), at, Hz4100, now.AddSeconds(-40)));

        await Assert.ThrowsAsync<ClickHouseException>(() => Engine(db, ch).RunAutoAsync(default));
        db.ChangeTracker.Clear();
        var ids = fs.Take(4).Select(f => f.FormulaId).ToList();
        Assert.All(await db.FormulaWatermarks.AsNoTracking().Where(w => ids.Contains(w.FormulaId)).ToListAsync(), w => Assert.Equal(mark, w.LastPersistedAt));
        var runs = await db.CalculationRuns.AsNoTracking().Where(r => ids.Contains(r.FormulaId)).ToListAsync();
        Assert.Equal(4, runs.Count);
        Assert.All(runs, r => Assert.Equal("FAILED", r.Status));

        // ClickHouse trở lại → lượt sau tính đủ 4, một INSERT
        ch.FailInserts = false;
        Assert.Equal(4, await Engine(db, ch).RunAutoAsync(default));
        Assert.Equal(1, ch.Inserts);
    }
}
