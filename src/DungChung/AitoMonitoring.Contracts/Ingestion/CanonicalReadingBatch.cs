using System.Text.Json.Serialization;

namespace AitoMonitoring.Contracts.Ingestion;

/// <summary>
/// Lô dữ liệu tiếp nhận chuẩn – ICD-R01-04 §1, canonical-reading-batch.schema.json v1.0.0.
/// projectId/measurementId do nguồn gửi chỉ là bộ chọn: máy chủ đối chiếu với danh tính máy và
/// ánh xạ có hiệu lực tại measuredAt, không coi là bằng chứng cấp quyền (ICD-01 §5, ICD-04 §1).
/// </summary>
public sealed record CanonicalReadingBatch(
    [property: JsonPropertyName("schemaVersion")] string SchemaVersion,
    [property: JsonPropertyName("batchId")] Guid BatchId,
    [property: JsonPropertyName("sourceIdentityId")] Guid SourceIdentityId,
    [property: JsonPropertyName("projectId")] Guid ProjectId,
    [property: JsonPropertyName("sentAt")] DateTimeOffset SentAt,
    [property: JsonPropertyName("readings")] IReadOnlyList<CanonicalReading> Readings);

/// <summary>Một giá trị đo trong lô – ICD-04 §1–3.</summary>
public sealed record CanonicalReading(
    [property: JsonPropertyName("sourceSampleId")] string SourceSampleId,
    [property: JsonPropertyName("signalSourceId")] Guid SignalSourceId,
    [property: JsonPropertyName("measurementId")] Guid MeasurementId,
    [property: JsonPropertyName("measuredAt")] DateTimeOffset MeasuredAt,
    [property: JsonPropertyName("rawValue")] RawValue RawValue,
    [property: JsonPropertyName("sourceUnit")] string SourceUnit,
    [property: JsonPropertyName("sourceTimestampQuality")] string SourceTimestampQuality,
    [property: JsonPropertyName("sequence")] long? Sequence = null,
    [property: JsonPropertyName("channelId")] Guid? ChannelId = null,
    [property: JsonPropertyName("dataloggerId")] Guid? DataloggerId = null,
    [property: JsonPropertyName("sensorId")] Guid? SensorId = null,
    [property: JsonPropertyName("measurementElementId")] Guid? MeasurementElementId = null,
    [property: JsonPropertyName("mappingRevision")] int? MappingRevision = null,
    [property: JsonPropertyName("qualitySource")] string? QualitySource = null);

/// <summary>
/// Giá trị nguồn có kiểu (number/text/boolean). Giữ nguyên biểu diễn nguồn; không có "null = 0"
/// (ICD-04 §2: phân biệt missing với số 0).
/// </summary>
public sealed record RawValue(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("number")] double? Number = null,
    [property: JsonPropertyName("text")] string? Text = null,
    [property: JsonPropertyName("boolean")] bool? Boolean = null)
{
    public const string KindNumber = "number";
    public const string KindText = "text";
    public const string KindBoolean = "boolean";
}

public static class SourceTimestampQualities
{
    public const string SourceClock = "SOURCE_CLOCK";
    public const string EdgeAssigned = "EDGE_ASSIGNED";
    public const string ManualRecorded = "MANUAL_RECORDED";
    public const string Unknown = "UNKNOWN";
}
