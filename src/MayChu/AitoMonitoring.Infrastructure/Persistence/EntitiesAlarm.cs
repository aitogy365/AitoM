using System.Text.Json;

namespace AitoMonitoring.Infrastructure.Persistence;

// =====================================================================================
// CẢNH BÁO VƯỢT NGƯỠNG R01 – schema "alm". Không có bảng TARP/phân công/thời hạn xử lý (ALM-SRS-54).
// Quy tắc có revision + hiệu lực; AITOGY nhập là có hiệu lực ngay (QĐ đơn giản hóa 24/11/2026).
// Phiên đánh giá, chuyển cấp, đã xem: chỉ ghi thêm (ALM-SRS-48).
// =====================================================================================

public static class AlarmRuleStatuses
{
    public const string Active = "ACTIVE";
    public const string Revoked = "REVOKED";
    /// <summary>Bị thay bởi revision mới (đóng hiệu lực tại thời điểm bản mới bắt đầu).</summary>
    public const string Superseded = "SUPERSEDED";
}

public sealed class ThresholdRule
{
    public Guid RuleId { get; set; }
    /// <summary>Định danh nhóm các revision của cùng một quy tắc.</summary>
    public Guid RuleKey { get; set; }
    public int Revision { get; set; }
    public Guid ProjectId { get; set; }
    public Guid MeasurementId { get; set; }
    public required string Unit { get; set; }
    public string? Phase { get; set; }
    /// <summary>Danh sách ThresholdLevel (Domain.Alarms) dạng JSON.</summary>
    public required JsonDocument Levels { get; set; }
    public string? SourceDocument { get; set; }
    public required string Status { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveTo { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public string? Note { get; set; }
    public string? RevokedReason { get; set; }
}

/// <summary>Trạng thái theo dõi bền theo phép đo: cấp mở, bộ đếm, số đo hợp lệ trước (tính tốc độ), mốc đã xử lý.</summary>
public sealed class AlarmMeasurementState
{
    public Guid MeasurementId { get; set; }
    public Guid ProjectId { get; set; }
    public required JsonDocument Tracker { get; set; }
    public Guid? OpenEpisodeId { get; set; }
    public DateTimeOffset? LastLiveMeasuredAt { get; set; }
    public string? LastLiveState { get; set; }
    public double? LastValue { get; set; }
    public Guid? LastCalibrationId { get; set; }
    public Guid? LastZeroId { get; set; }
    /// <summary>Mốc persisted_at (RAW) hoặc computed_at (ENG) đã xử lý.</summary>
    public DateTimeOffset Watermark { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class AlarmEvaluation
{
    public Guid EvaluationId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid MeasurementId { get; set; }
    public Guid RuleId { get; set; }
    public int RuleRevision { get; set; }
    /// <summary>RAW: sample_id; ENG: run_id|measured_at.</summary>
    public required string ReadingKey { get; set; }
    public int ResultVersion { get; set; }
    public required string Source { get; set; }
    public DateTimeOffset MeasuredAt { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public double? Value { get; set; }
    public string? Unit { get; set; }
    public required string Quality { get; set; }
    public required string State { get; set; }
    public string? Level { get; set; }
    public double? Compared { get; set; }
    public double? Limit { get; set; }
    public required string Reason { get; set; }
    public bool HistoricalOnly { get; set; }
    public DateTimeOffset EvaluatedAt { get; set; }
}

public sealed class AlarmEpisode
{
    public Guid EpisodeId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid MeasurementId { get; set; }
    public Guid RuleId { get; set; }
    /// <summary>ACTIVE | CLEARED.</summary>
    public required string Status { get; set; }
    public int LevelRank { get; set; }
    public required string LevelCode { get; set; }
    public required string LevelLabel { get; set; }
    public DateTimeOffset OpenedAt { get; set; }
    public required string OpenedReadingKey { get; set; }
    public DateTimeOffset DetectedAt { get; set; }
    public double? LastValue { get; set; }
    public double? LastLimit { get; set; }
    public required string Unit { get; set; }
    public DateTimeOffset LastMeasuredAt { get; set; }
    public DateTimeOffset LastReceivedAt { get; set; }
    public double? PeakValue { get; set; }
    public DateTimeOffset? ClearedAt { get; set; }
    public string? ClearedReadingKey { get; set; }
    public int TransitionCount { get; set; }
}

public sealed class AlarmTransition
{
    public Guid TransitionId { get; set; }
    public Guid EpisodeId { get; set; }
    public int Seq { get; set; }
    public int FromRank { get; set; }
    public int ToRank { get; set; }
    public string? FromLevel { get; set; }
    public string? ToLevel { get; set; }
    public DateTimeOffset ChangedAt { get; set; }
    public DateTimeOffset DetectedAt { get; set; }
    public required string CauseReadingKey { get; set; }
    public Guid RuleId { get; set; }
    public int RuleRevision { get; set; }
    public double? Value { get; set; }
    public double? Limit { get; set; }
}

public sealed class AlarmReadReceipt
{
    public Guid EpisodeId { get; set; }
    public Guid AccountId { get; set; }
    public DateTimeOffset ReadAt { get; set; }
}

/// <summary>Hàng thông báo bền (outbox) – ghi cùng giao dịch với chuyển cấp (ALM-ICD-33). R01 chỉ kênh trong ứng dụng.</summary>
public sealed class AlarmNotification
{
    public Guid NotificationId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid EpisodeId { get; set; }
    public Guid TransitionId { get; set; }
    public required string Channel { get; set; }
    /// <summary>CREATED (trong ứng dụng); kênh ngoài khi cấu hình: SENT/FAILED.</summary>
    public required string State { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

// =====================================================================================
// ANALYTICS & QA R01 – schema "ana". Phiên phân tích BẤT BIẾN (ANA-ICD-014): cùng đầu vào + tham số + phiên bản → cùng fingerprint;
// tính lại tạo phiên mới. Nghi vấn mặc định CAN_XAC_MINH; kết luận của kỹ sư ghi thêm (append-only), không sửa phiên.
// =====================================================================================

public sealed class AnalysisRun
{
    public Guid RunId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid MeasurementId { get; set; }
    public DateTimeOffset From { get; set; }
    public DateTimeOffset To { get; set; }
    public DateTimeOffset DataCutoff { get; set; }
    public required string MethodVersion { get; set; }
    public required JsonDocument Params { get; set; }
    public required string InputFingerprint { get; set; }
    public required string Status { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public required JsonDocument Result { get; set; }
}

public sealed class AnomalyCase
{
    public Guid CaseId { get; set; }
    public Guid RunId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid MeasurementId { get; set; }
    /// <summary>OUTLIER / CHANGE / STUCK / GAP.</summary>
    public required string Kind { get; set; }
    public DateTimeOffset OnsetAt { get; set; }
    public DateTimeOffset? EndAt { get; set; }
    public double? Magnitude { get; set; }
    public required string Method { get; set; }
    public required string Confidence { get; set; }
    public required JsonDocument Detail { get; set; }
}

public sealed class AnomalyReview
{
    public Guid ReviewId { get; set; }
    public Guid CaseId { get; set; }
    public required string Classification { get; set; }
    public required JsonDocument Evidence { get; set; }
    public required string Reason { get; set; }
    public required string ReviewedBy { get; set; }
    public DateTimeOffset ReviewedAt { get; set; }
}
