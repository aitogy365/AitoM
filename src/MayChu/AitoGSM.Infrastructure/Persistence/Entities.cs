using System.Text.Json;

namespace AitoGSM.Infrastructure.Persistence;

// =====================================================================================
// Mô hình G1 – phần tối thiểu cho đường tiếp nhận (ICD-01 §2, ICD-02 §3, SQL REFERENCE).
// Tên bảng/cột snake_case do EFCore.NamingConventions sinh. Schema "core" và "ingest".
// Các thực thể còn lại của G1 (station, datalogger, sensor, installation…) bổ sung ở bước G1-3.
// =====================================================================================

public sealed class Customer
{
    /// <summary>Thùng rác (QĐ 24/11/2026): khác null = đã xóa – ẩn khỏi mọi truy vấn (bộ lọc toàn cục), khôi phục được trong 30 ngày.</summary>
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid CustomerId { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string Status { get; set; } = "active";
    /// <summary>Trợ lý AI (dịch vụ trả phí – chủ dự án 29/11/2026): khách hàng dùng chế độ AI đến hết thời điểm này; null = chỉ trợ lý ngoại tuyến.</summary>
    public DateTimeOffset? AiAssistantUntil { get; set; }
}

/// <summary>Đếm lượt hỏi Trợ lý AI theo tháng (để tính phí): khóa = tháng + khách hàng ("AITOGY" cho quản trị nội bộ).</summary>
public sealed class AssistantUsage
{
    public DateOnly Month { get; set; }
    public required string CustomerKey { get; set; }
    public int Questions { get; set; }
    public long InputTokens { get; set; }
    public long OutputTokens { get; set; }
    public long CacheReadTokens { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Câu hỏi Trợ lý để cải thiện bộ tri thức (giai đoạn 1, 29/11/2026): câu chưa hiểu (matched = null) và đánh giá 👍/👎.
/// Không lưu tài khoản/tên – chỉ vai trò, màn hình, câu hỏi (cắt 300 ký tự).</summary>
/// <summary>
/// Bằng chứng "Check theo phiếu hiệu chuẩn" (chủ dự án 29/11/2026): khai báo hệ số đã được tính lại theo bảng số trên phiếu của hãng trước khi dùng.
/// Chỉ ghi thêm (mỗi lần Check khác lần trước = một bản ghi); máy chủ tự tính lại kết quả, không tin kết quả do trình duyệt gửi.
/// </summary>
public sealed class CalibrationCheckRecord
{
    public Guid CheckId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid PointId { get; set; }
    public required string SignalCode { get; set; }
    public required string Method { get; set; }
    public required JsonDocument Coefficients { get; set; }
    public required string ReadingUnit { get; set; }
    public required string Basis { get; set; }
    public double? FactoryZero { get; set; }
    /// <summary>Các dòng của bảng + giá trị tính lại + % lệch (JSON).</summary>
    public required JsonDocument Rows { get; set; }
    /// <summary>PASS / WARN / FAIL / SKIPPED.</summary>
    public required string Verdict { get; set; }
    public double? MaxDiffPctFs { get; set; }
    public string? Diagnosis { get; set; }
    public string? SkipReason { get; set; }
    public DateTimeOffset At { get; set; }
    public required string Actor { get; set; }
}

public sealed class AssistantQuestion
{
    public Guid QuestionId { get; set; }
    public DateTimeOffset At { get; set; }
    public required string Role { get; set; }
    public string? Route { get; set; }
    public required string Question { get; set; }
    public string? Matched { get; set; }
    public double? Score { get; set; }
    public bool? Helpful { get; set; }
    public required string Mode { get; set; }
}

public sealed class Project
{
    /// <summary>Thùng rác (QĐ 24/11/2026): khác null = đã xóa – ẩn khỏi mọi truy vấn (bộ lọc toàn cục), khôi phục được trong 30 ngày.</summary>
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid ProjectId { get; set; }
    public Guid CustomerId { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public required string Timezone { get; set; }
    public string Status { get; set; } = "active";
    /// <summary>Thông tin dự án (mô tả tự do) – QĐ 26/11/2026: mọi thiết lập gộp vào một luồng theo dự án.</summary>
    public string? Description { get; set; }
    /// <summary>Vị trí: địa chỉ + tọa độ WGS84 (độ thập phân) – không bắt buộc; cảm biến chưa nhập tọa độ lấy vị trí dự án.</summary>
    public string? Address { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    /// <summary>Tần suất quan trắc của CẢ dự án (giây) – QĐ 26/11/2026: một chu kỳ, mọi datalogger/gateway đo cùng mốc, đo xong gửi luôn.
    /// Ghi xuống connectionConfig.pollSeconds của datalogger và config.pollSeconds của gateway (bộ đọc giữ nguyên). Null = dự án cũ chưa đặt.</summary>
    public int? MeasureIntervalSeconds { get; set; }
}

/// <summary>Danh tính máy (machine credential) – một dự án; token chỉ lưu bản băm (ICD-06 §6; REQ-STA-013).</summary>
public sealed class SourceIdentity
{
    public Guid SourceIdentityId { get; set; }
    public Guid ProjectId { get; set; }
    public required string DisplayName { get; set; }
    /// <summary>SHA-256 (hex) của token ngẫu nhiên entropy cao; không lưu token thô.</summary>
    public required string SecretHash { get; set; }
    public int CredentialVersion { get; set; } = 1;
    public string Status { get; set; } = "active";
    public DateTimeOffset? RevokedAt { get; set; }
    /// <summary>AR1 (R04): nguồn của bộ giả lập thiết bị (dự án mẫu / GIẢ LẬP) – môi trường chính thức từ chối số liệu từ nguồn này.</summary>
    public bool Simulated { get; set; }
}

public sealed class SignalSource
{
    public Guid SignalSourceId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid SourceIdentityId { get; set; }
    /// <summary>VIA_CHANNEL / DIRECT (DMD-R01 §8.2 [QA-02]).</summary>
    public required string Kind { get; set; }
}

public sealed class QuantityDefinition
{
    public Guid QuantityId { get; set; }
    public required string Code { get; set; }
    public required string Dimension { get; set; }
    public required string CanonicalUnit { get; set; }
}

public sealed class Measurement
{
    /// <summary>Thùng rác (QĐ 24/11/2026): khác null = đã xóa – ẩn khỏi mọi truy vấn (bộ lọc toàn cục), khôi phục được trong 30 ngày.</summary>
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid MeasurementId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid? PointId { get; set; }
    public Guid QuantityId { get; set; }
    public required string Code { get; set; }
}

/// <summary>Ánh xạ nguồn → đại lượng có hiệu lực [effective_from, effective_to) và thời gian ghi nhận (QA-06).</summary>
public sealed class SourceMappingVersion
{
    public Guid MappingVersionId { get; set; }
    public Guid SignalSourceId { get; set; }
    public Guid MeasurementId { get; set; }
    public Guid? SensorId { get; set; }
    public Guid? ChannelId { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveTo { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public int Revision { get; set; }
    public DateTimeOffset? SupersededAt { get; set; }
    public required string ChangeReason { get; set; }
    public required string ChangedBy { get; set; }
}

/// <summary>Nhật ký lô bền vững (ingest_batch_journal – ICD-02 §3). Payload lưu trong PostgreSQL ở G1 (GAP-05).</summary>
public sealed class IngestBatchJournal
{
    public Guid BatchId { get; set; }
    public Guid SourceIdentityId { get; set; }
    public Guid ProjectId { get; set; }
    public required string SchemaVersion { get; set; }
    public required string PayloadHash { get; set; }
    public required JsonDocument Payload { get; set; }
    public DateTimeOffset AcceptedAt { get; set; }
    public int SampleCount { get; set; }
    public required string Status { get; set; }
    public Guid ReceiptId { get; set; }
    public required JsonDocument Receipt { get; set; }
}

/// <summary>Sổ chống trùng theo danh tính mẫu (ICD-04 §3). Khóa duy nhất 4 trường.</summary>
public sealed class IngestSample
{
    public Guid SampleId { get; set; }
    public Guid SourceIdentityId { get; set; }
    public required string SourceSampleId { get; set; }
    public Guid SignalSourceId { get; set; }
    public Guid MeasurementId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid BatchId { get; set; }
    public DateTimeOffset MeasuredAt { get; set; }
    public DateTimeOffset ServerReceivedAt { get; set; }
    public required string PayloadHash { get; set; }
    /// <summary>ACCEPTED / QUARANTINED.</summary>
    public required string Status { get; set; }
    public string? ReasonCode { get; set; }
    public int? MappingRevision { get; set; }
}

/// <summary>Sổ xung đột: cùng danh tính khác nội dung – giữ hai bằng chứng, không ghi đè (ICD-02 §6).</summary>
public sealed class IngestSampleConflict
{
    public Guid ConflictId { get; set; }
    public Guid SourceIdentityId { get; set; }
    public required string SourceSampleId { get; set; }
    public Guid SignalSourceId { get; set; }
    public Guid MeasurementId { get; set; }
    public Guid BatchId { get; set; }
    public required string ExistingPayloadHash { get; set; }
    public required string NewPayloadHash { get; set; }
    public DateTimeOffset DetectedAt { get; set; }
    public string Resolution { get; set; } = "OPEN";
}

/// <summary>Hàng đợi outbox – chỉ tạo trong cùng giao dịch với journal (ICD-02 §3).</summary>
public sealed class IngestOutbox
{
    public Guid JobId { get; set; }
    public Guid BatchId { get; set; }
    public required string Action { get; set; }
    public required string Status { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public DateTimeOffset? LeasedUntil { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Lịch sử đối soát PostgreSQL ↔ ClickHouse (ICD-02 §6; ICD-04 §7).</summary>
public sealed class ReconciliationRun
{
    public Guid RunId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset FinishedAt { get; set; }
    public int BatchesChecked { get; set; }
    public int BatchesRepaired { get; set; }
    public long SamplesInserted { get; set; }
}

/// <summary>GD-5 (hồ sơ giao diện v3 – 3.2): quyết định xem xét một lần đo (Chấp nhận / Loại / Ghi chú). Số gốc trong ClickHouse giữ nguyên (C1).
/// Mỗi lần đo một bản ghi hiện hành; lịch sử thay đổi nằm trong nhật ký (audit «data.review»).</summary>
public sealed class ReadingReview
{
    public Guid ReviewId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid MeasurementId { get; set; }
    public DateTimeOffset MeasuredAt { get; set; }
    public required string Decision { get; set; }
    public string? Note { get; set; }
    public Guid ReviewedBy { get; set; }
    public DateTimeOffset ReviewedAt { get; set; }
}

/// <summary>GD-4 (hồ sơ giao diện v3 – 3.3): bản nháp báo cáo chờ phê duyệt. Lưu nguyên yêu cầu (mẫu, kỳ, phạm vi, MỐC CHỐT số liệu) để bản duyệt
/// sinh lại đúng nội dung đã xem. Trạng thái: PENDING → APPROVED | REJECTED (có lý do) → gửi lại.</summary>
public sealed class ReportDraft
{
    public Guid DraftId { get; set; }
    public Guid ProjectId { get; set; }
    public required string Title { get; set; }
    public required string PeriodLabel { get; set; }
    public required string Format { get; set; }
    public required string RequestJson { get; set; }
    public required string Status { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public string? RejectReason { get; set; }
    /// <summary>GD-v3 3.3: bước «Kiểm tra» của trình tự ký Lập › Kiểm tra › Phê duyệt (null = chưa kiểm tra).</summary>
    public Guid? CheckedBy { get; set; }
    public DateTimeOffset? CheckedAt { get; set; }
}

/// <summary>GD-4 (hồ sơ giao diện v3 – 5.2): «Lưu và gửi duyệt» thiết lập dự án (datalogger, kênh, cảm biến, hệ số). Bản thiết lập nằm ở «Chờ duyệt»,
/// CHƯA áp vào dự án cho tới khi quản trị khác người lập duyệt. Trạng thái PENDING → APPROVED | REJECTED (có lý do).</summary>
public sealed class SetupChange
{
    public Guid ChangeId { get; set; }
    public Guid ProjectId { get; set; }
    public required string PlanJson { get; set; }
    public required string Summary { get; set; }
    public required string Status { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? RejectReason { get; set; }
}
