using System.Text.Json.Serialization;

namespace AitoMonitoring.Contracts.Ingestion;

/// <summary>Biên nhận lô – batch-receipt.schema.json; ICD-04 §4.</summary>
public sealed record BatchReceipt(
    [property: JsonPropertyName("receiptId")] Guid ReceiptId,
    [property: JsonPropertyName("batchId")] Guid BatchId,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("acceptedCount")] int AcceptedCount,
    [property: JsonPropertyName("rejectedCount")] int RejectedCount,
    [property: JsonPropertyName("pendingCount")] int PendingCount,
    [property: JsonPropertyName("readings")] IReadOnlyList<ReadingReceipt> Readings);

public sealed record ReadingReceipt(
    [property: JsonPropertyName("sourceSampleId")] string SourceSampleId,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("code")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Code = null);

/// <summary>Trạng thái lô (receipt schema enum).</summary>
public static class BatchStatuses
{
    public const string DurableAccepted = "DURABLE_ACCEPTED";
    public const string PartialAccepted = "PARTIAL_ACCEPTED";
    public const string AlreadyAccepted = "ALREADY_ACCEPTED";
    public const string Rejected = "REJECTED";
}

/// <summary>Trạng thái từng giá trị (receipt schema enum).</summary>
public static class ReadingStatuses
{
    public const string Accepted = "ACCEPTED";
    public const string Duplicate = "DUPLICATE";
    public const string Rejected = "REJECTED";
    public const string Quarantined = "QUARANTINED";
    public const string Conflict = "CONFLICT";
}

/// <summary>Mã lỗi – ICD-06 §7, ICD-08 §2.</summary>
public static class IngestionErrorCodes
{
    public const string ContractInvalid = "CONTRACT_INVALID";
    public const string SourceNotMapped = "SOURCE_NOT_MAPPED";
    public const string SourceAuthFailed = "SOURCE_AUTH_FAILED";
    public const string SampleIdCollision = "SAMPLE_ID_COLLISION";
    public const string ClockUnreliable = "CLOCK_UNRELIABLE";
    public const string DurableStoreUnavailable = "DURABLE_STORE_UNAVAILABLE";
    public const string ValidationError = "VALIDATION_ERROR";
    public const string ProjectAccessDenied = "PROJECT_ACCESS_DENIED";
    public const string ResourceNotFound = "RESOURCE_NOT_FOUND";
    /// <summary>Đơn vị nguồn không có trong danh mục – cách ly, không tự chuyển đổi (ICD-04 §2; ICD04-T07). Mã bổ sung G1-3.</summary>
    public const string UnitNotRegistered = "UNIT_NOT_REGISTERED";
    /// <summary>Đơn vị khác thứ nguyên với đại lượng của ánh xạ (ICD-01 §5; ICD01-T11). Mã bổ sung G1-3.</summary>
    public const string UnitDimensionMismatch = "UNIT_DIMENSION_MISMATCH";
}
