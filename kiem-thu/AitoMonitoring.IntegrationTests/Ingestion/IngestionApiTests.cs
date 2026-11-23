using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Contracts.Ingestion;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.IntegrationTests.Ingestion;

/// <summary>
/// POST /api/v1/ingestion/batches với PostgreSQL thật – ICD-04 §4, ICD-02 §5. Tên test gắn mã ca ICD.
/// Toàn bộ dữ liệu HƯ CẤU.
/// </summary>
public sealed class IngestionApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private HttpClient Client(string? token)
    {
        var c = fx.Factory.CreateClient();
        if (token is not null) c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    private string Batch(Guid batchId, string sampleId, double value = 1824.6, Guid? project = null, Guid? measurement = null) => $$"""
    {"schemaVersion":"1.0.0","batchId":"{{batchId}}","sourceIdentityId":"{{fx.Seed.Identity}}",
     "projectId":"{{project ?? fx.Seed.Project}}","sentAt":"2026-11-23T07:00:00Z",
     "readings":[{"sourceSampleId":"{{sampleId}}","signalSourceId":"{{fx.Seed.Source}}",
       "measurementId":"{{measurement ?? fx.Seed.Measurement}}","measuredAt":"2026-11-23T06:59:00Z",
       "rawValue":{"kind":"number","number":{{value.ToString(System.Globalization.CultureInfo.InvariantCulture)}}},
       "sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK"}]}
    """;

    private static StringContent Json(string s) => new(s, Encoding.UTF8, "application/json");

    private static async Task<BatchReceipt> Receipt(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        // Biên nhận phải đúng batch-receipt.schema.json của ICD-R01.
        var check = ContractSchemas.ValidateReceipt(JsonDocument.Parse(body).RootElement);
        Assert.True(check.IsValid, string.Join("; ", check.Violations));
        return JsonSerializer.Deserialize<BatchReceipt>(body, Web)!;
    }

    [PostgresFact] // ICD04-T01, ICD02-T01
    public async Task LoHopLe_Tra202_SauKhiGhiBen_DayDuJournalSoMauOutbox()
    {
        var id = Guid.NewGuid();
        var r = await Client(fx.Seed.Token).PostAsync("/api/v1/ingestion/batches", Json(Batch(id, $"s-{id:N}")));
        Assert.Equal(HttpStatusCode.Accepted, r.StatusCode);
        var receipt = await Receipt(r);
        Assert.Equal(BatchStatuses.DurableAccepted, receipt.Status);
        Assert.Equal(1, receipt.AcceptedCount);

        await using var db = fx.CreateDb();
        Assert.True(await db.IngestBatchJournals.AnyAsync(j => j.BatchId == id));
        Assert.Equal(1, await db.IngestSamples.CountAsync(s => s.BatchId == id && s.Status == ReadingStatuses.Accepted));
        Assert.Equal(1, await db.IngestOutbox.CountAsync(o => o.BatchId == id && o.Status == "PENDING"));
    }

    [PostgresFact] // ICD04-T02, ICD04-T05, ICD02-T05
    public async Task GuiLaiCungLo3Lan_Tra200_CungBienNhan_KhongNhanBan()
    {
        var id = Guid.NewGuid();
        var body = Batch(id, $"s-{id:N}");
        var first = await Receipt(await Client(fx.Seed.Token).PostAsync("/api/v1/ingestion/batches", Json(body)));
        for (var i = 0; i < 3; i++)
        {
            var again = await Client(fx.Seed.Token).PostAsync("/api/v1/ingestion/batches", Json(body));
            Assert.Equal(HttpStatusCode.OK, again.StatusCode);
            var rc = await Receipt(again);
            Assert.Equal(BatchStatuses.AlreadyAccepted, rc.Status);
            Assert.Equal(first.ReceiptId, rc.ReceiptId);
        }
        await using var db = fx.CreateDb();
        Assert.Equal(1, await db.IngestSamples.CountAsync(s => s.BatchId == id));
    }

    [PostgresFact] // ICD04-T03
    public async Task CungBatchIdKhacNoiDung_Tra409_KhongGhiDe()
    {
        var id = Guid.NewGuid();
        await Client(fx.Seed.Token).PostAsync("/api/v1/ingestion/batches", Json(Batch(id, $"s-{id:N}", 1.0)));
        var r = await Client(fx.Seed.Token).PostAsync("/api/v1/ingestion/batches", Json(Batch(id, $"s-{id:N}", 2.0)));
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        await using var db = fx.CreateDb();
        var j = await db.IngestBatchJournals.SingleAsync(x => x.BatchId == id);
        Assert.Contains("1.0", j.Payload.RootElement.GetRawText(), StringComparison.Ordinal);
    }

    [PostgresFact] // ICD04-T02 (lô mới chứa mẫu cũ), ICD02-T12
    public async Task MauCuTrongLoMoi_LaTrungLap_KhacNoiDung_LaXungDot()
    {
        var sample = $"s-{Guid.NewGuid():N}";
        await Client(fx.Seed.Token).PostAsync("/api/v1/ingestion/batches", Json(Batch(Guid.NewGuid(), sample, 5.0)));

        var dup = await Receipt(await Client(fx.Seed.Token).PostAsync("/api/v1/ingestion/batches", Json(Batch(Guid.NewGuid(), sample, 5.0))));
        Assert.Equal(ReadingStatuses.Duplicate, dup.Readings.Single().Status);

        var conflictBatch = Guid.NewGuid();
        var conf = await Receipt(await Client(fx.Seed.Token).PostAsync("/api/v1/ingestion/batches", Json(Batch(conflictBatch, sample, 6.0))));
        Assert.Equal(ReadingStatuses.Conflict, conf.Readings.Single().Status);
        Assert.Equal(1, conf.PendingCount);

        await using var db = fx.CreateDb();
        Assert.Equal(1, await db.IngestSamples.CountAsync(s => s.SourceSampleId == sample));
        Assert.Equal(1, await db.IngestSampleConflicts.CountAsync(c => c.BatchId == conflictBatch));
    }

    [PostgresFact] // GAP-01: measurementId không khớp ánh xạ → cách ly, vẫn lưu bằng chứng bền
    public async Task MeasurementIdSai_BiCachLy_VanLuuBen()
    {
        var id = Guid.NewGuid();
        var rc = await Receipt(await Client(fx.Seed.Token).PostAsync("/api/v1/ingestion/batches",
            Json(Batch(id, $"s-{id:N}", measurement: Guid.NewGuid()))));
        Assert.Equal(ReadingStatuses.Quarantined, rc.Readings.Single().Status);
        Assert.Equal(IngestionErrorCodes.SourceNotMapped, rc.Readings.Single().Code);
        await using var db = fx.CreateDb();
        Assert.Equal(1, await db.IngestSamples.CountAsync(s => s.BatchId == id && s.Status == ReadingStatuses.Quarantined));
        Assert.Equal(0, await db.IngestOutbox.CountAsync(o => o.BatchId == id)); // chưa đưa sang raw khi chưa có ánh xạ
    }

    [PostgresFact] // ICD03-T11, ICD06-T11
    public async Task KhongToken_TokenSai_TokenThuHoi_Tra401()
    {
        foreach (var token in new string?[] { null, "sai", fx.Seed.RevokedToken })
        {
            var r = await Client(token).PostAsync("/api/v1/ingestion/batches", Json(Batch(Guid.NewGuid(), "x")));
            Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        }
    }

    [PostgresFact] // ICD04-T13
    public async Task DanhTinhDuAnAGuiChoDuAnB_Tra403()
    {
        var r = await Client(fx.Seed.Token).PostAsync("/api/v1/ingestion/batches",
            Json(Batch(Guid.NewGuid(), "x", project: fx.Seed.OtherProject)));
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    [PostgresFact] // ICD06-T12, ICD08-T01
    public async Task SaiHopDong_Tra422ProblemDetails_JsonHong_Tra400()
    {
        var bad = await Client(fx.Seed.Token).PostAsync("/api/v1/ingestion/batches", Json("""{"schemaVersion":"9"}"""));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        Assert.Equal("application/problem+json", bad.Content.Headers.ContentType?.MediaType);
        var problem = JsonDocument.Parse(await bad.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(IngestionErrorCodes.ContractInvalid, problem.GetProperty("code").GetString());
        Assert.True(problem.TryGetProperty("correlationId", out _));
        Assert.True(problem.GetProperty("violations").GetArrayLength() > 0);

        var malformed = await Client(fx.Seed.Token).PostAsync("/api/v1/ingestion/batches", Json("{khong-phai-json"));
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
    }

    [PostgresFact] // ICD08-T02, ICD02-T03, ICD04-T11: kho không sẵn sàng → 503, không xác nhận giả
    public async Task CsdlKhongSanSang_Tra503()
    {
        await using var broken = new AitoApiFactory("Host=127.0.0.1;Port=1;Database=khong;Username=x;Password=x;Timeout=2");
        var c = broken.CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fx.Seed.Token);
        var r = await c.PostAsync("/api/v1/ingestion/batches", Json(Batch(Guid.NewGuid(), "x")));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
    }

    [PostgresFact] // ICD01-T05: hai ánh xạ chồng lấn bị CSDL từ chối
    public async Task AnhXaChongLan_BiCsdlTuChoi()
    {
        await using var db = fx.CreateDb();
        db.SourceMappingVersions.Add(new SourceMappingVersion
        {
            MappingVersionId = Guid.CreateVersion7(), SignalSourceId = fx.Seed.Source, MeasurementId = fx.Seed.Measurement,
            EffectiveFrom = SeedData.MappingFrom.AddDays(10), RecordedAt = DateTimeOffset.UtcNow, Revision = 2,
            ChangeReason = "thử chồng lấn", ChangedBy = "kiem-thu",
        });
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Contains("ex_source_mapping_no_overlap", ex.InnerException?.Message ?? "", StringComparison.Ordinal);
    }

    [PostgresFact] // NFR-DATA-01: bằng chứng tiếp nhận bất biến
    public async Task SuaPayloadJournal_BiCsdlChan()
    {
        var id = Guid.NewGuid();
        await Client(fx.Seed.Token).PostAsync("/api/v1/ingestion/batches", Json(Batch(id, $"s-{id:N}")));
        await using var db = fx.CreateDb();
        var ex = await Assert.ThrowsAnyAsync<Exception>(() =>
            db.Database.ExecuteSqlRawAsync("UPDATE ingest.batch_journal SET payload_hash = repeat('0',64) WHERE batch_id = {0}", id));
        Assert.Contains("bat bien", ex.Message, StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task TraBienNhanTheoBatchId_ChiChoDungNguon()
    {
        var id = Guid.NewGuid();
        await Client(fx.Seed.Token).PostAsync("/api/v1/ingestion/batches", Json(Batch(id, $"s-{id:N}")));
        Assert.Equal(HttpStatusCode.OK, (await Client(fx.Seed.Token).GetAsync($"/api/v1/ingestion/batches/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client(fx.Seed.Token).GetAsync($"/api/v1/ingestion/batches/{Guid.NewGuid()}")).StatusCode);
    }
}
