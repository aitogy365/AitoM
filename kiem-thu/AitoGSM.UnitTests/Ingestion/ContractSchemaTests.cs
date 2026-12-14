using System.Text.Json;
using AitoMonitoring.Contracts.Ingestion;

namespace AitoMonitoring.UnitTests.Ingestion;

/// <summary>Kiểm tra schema nhúng nguyên văn từ ICD-R01 (canonical-reading-batch v1.0.0). Dữ liệu HƯ CẤU.</summary>
public class ContractSchemaTests
{
    private const string Valid = """
    {"schemaVersion":"1.0.0","batchId":"b9a37e20-41d8-4440-8b1c-fd4149717a10",
     "sourceIdentityId":"8cbe4204-a07e-4937-abd9-9fcfcb025728","projectId":"12b134c5-97ea-444e-b6be-bd64ab18a50a",
     "sentAt":"2026-11-23T07:00:00Z",
     "readings":[{"sourceSampleId":"sim-sample-001","signalSourceId":"aa9a37fb-f115-4ac2-aea5-b66fa99b8898",
       "measurementId":"651dd273-aaba-4fda-b743-29a8034e3a53","measuredAt":"2026-11-23T06:59:00Z",
       "rawValue":{"kind":"number","number":1824.6},"sourceUnit":"Hz","sourceTimestampQuality":"SOURCE_CLOCK"}]}
    """;

    private static SchemaCheck Check(string json) => ContractSchemas.ValidateBatch(JsonDocument.Parse(json).RootElement);

    [Fact]
    public void FixtureHuCauCuaIcd_HopLe() => Assert.True(Check(Valid).IsValid, string.Join("; ", Check(Valid).Violations));

    [Fact]
    public void FixtureGocTrongGoiIcd_HopLe()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixture_canonical_batch_FICTIONAL.json");
        var check = Check(File.ReadAllText(path));
        Assert.True(check.IsValid, string.Join("; ", check.Violations));
    }

    [Theory]
    [InlineData("\"schemaVersion\":\"1.0.0\"", "\"schemaVersion\":\"2.0.0\"")]          // version không hỗ trợ
    [InlineData("\"measuredAt\":\"2026-11-23T06:59:00Z\",", "")]                          // thiếu measuredAt
    [InlineData("\"sourceUnit\":\"Hz\"", "\"sourceUnit\":\"Hz\",\"extra\":1")]              // trường lạ (additionalProperties=false)
    [InlineData("\"kind\":\"number\",\"number\":1824.6", "\"kind\":\"number\",\"number\":null")] // null không phải số (missing ≠ 0)
    [InlineData("\"batchId\":\"b9a37e20-41d8-4440-8b1c-fd4149717a10\"", "\"batchId\":\"khong-phai-uuid\"")]
    [InlineData("\"sentAt\":\"2026-11-23T07:00:00Z\"", "\"sentAt\":\"23/11/2026\"")]
    [InlineData("\"sourceTimestampQuality\":\"SOURCE_CLOCK\"", "\"sourceTimestampQuality\":\"GPS\"")]
    public void BanTinSai_BiTuChoi(string from, string to)
    {
        var json = Valid.Replace(from, to, StringComparison.Ordinal);
        Assert.NotEqual(Valid, json);
        var check = Check(json);
        Assert.False(check.IsValid);
        Assert.NotEmpty(check.Violations);
    }

    [Fact]
    public void LoRong_BiTuChoi() =>
        Assert.False(Check(Valid[..Valid.IndexOf("\"readings\"", StringComparison.Ordinal)] + "\"readings\":[]}").IsValid);
}
