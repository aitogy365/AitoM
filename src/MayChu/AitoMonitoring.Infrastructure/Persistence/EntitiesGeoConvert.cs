using System.Text.Json;

namespace AitoMonitoring.Infrastructure.Persistence;

/// <summary>
/// AitoGeoConvert R02 (29/11/2026) – tệp tải lên (ICD FileAsset). Tệp nằm trong vùng lưu tạm theo dự án, hết hạn tự xóa (NFR-005);
/// dòng CSDL giữ lại làm nhật ký (đường dẫn máy chủ không bao giờ trả ra API).
/// </summary>
public sealed class GcFile
{
    public Guid FileId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid OwnerId { get; set; }
    public required string OriginalName { get; set; }
    /// <summary>Thư mục tương đối (giữ cấu trúc thư mục khi chuyển hàng loạt – FR-003), đã làm sạch.</summary>
    public string? RelativeDir { get; set; }
    public required string Format { get; set; }
    public long ByteSize { get; set; }
    public required string Sha256 { get; set; }
    public string? MimeDetected { get; set; }
    /// <summary>UPLOADING | UPLOADED | REJECTED | EXPIRED</summary>
    public required string UploadStatus { get; set; }
    public required string StorageKey { get; set; }
    public int ChunkSize { get; set; }
    public int PartCount { get; set; }
    /// <summary>Danh sách phần đã nhận (bitmap base64) – tải tiếp khi mất kết nối.</summary>
    public string PartsReceived { get; set; } = "";
    public JsonDocument? Metadata { get; set; }
    public string? RejectReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}

/// <summary>Tác vụ chuyển đổi (ICD Job). Máy trạng thái theo 04_Contracts_R02.json; kết quả chỉ công bố sau xác minh (NFR-006).</summary>
public sealed class GcJob
{
    public Guid JobId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid OwnerId { get; set; }
    public required string IdempotencyKey { get; set; }
    public required Guid[] FileIds { get; set; }
    public required JsonDocument Spec { get; set; }
    public required string Status { get; set; }
    /// <summary>READ | TRANSFORM | WRITE | VERIFY | PACKAGE</summary>
    public string? Stage { get; set; }
    public double Progress { get; set; }
    public string? ProgressNote { get; set; }
    public JsonDocument? Counts { get; set; }
    public JsonDocument? Warnings { get; set; }
    public JsonDocument? Errors { get; set; }
    public JsonDocument? ResultAssets { get; set; }
    public JsonDocument? Verification { get; set; }
    /// <summary>Các mục người dùng phải xác nhận (NEEDS_CONFIRMATION) và các mục đã xác nhận.</summary>
    public JsonDocument? Confirmations { get; set; }
    public bool CancelRequested { get; set; }
    public int Attempt { get; set; }
    public string? WorkerId { get; set; }
    public DateTimeOffset? HeartbeatAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}
