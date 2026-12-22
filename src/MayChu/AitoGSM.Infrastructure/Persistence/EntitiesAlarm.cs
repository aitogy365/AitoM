using System.Text.Json;

namespace AitoGSM.Infrastructure.Persistence;

// =====================================================================================
// CẢNH BÁO VƯỢT NGƯỠNG R01 – schema "alm". Không có bảng TARP/phân công/thời hạn xử lý (ALM-SRS-54).
// Quy tắc có revision + hiệu lực; AITOGY nhập là có hiệu lực ngay (QĐ đơn giản hóa 24/11/2026).
// Phiên đánh giá, chuyển cấp, đã xem: chỉ ghi thêm (ALM-SRS-48).
// =====================================================================================

public static class AlarmRuleStatuses
{
    public const string Active = "ACTIVE";
    /// <summary>GD-4 (hồ sơ v3 – 4.2): bản nháp – chưa có hiệu lực, sửa / gửi duyệt được.</summary>
    public const string Draft = "DRAFT";
    /// <summary>GD-4: đã gửi phê duyệt – chờ người duyệt (khác người lập khi có ≥ 2 quản trị).</summary>
    public const string Pending = "PENDING";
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
    /// <summary>GD-v3 4.2 «Leo thang khi quá hạn» (EscalationPolicy – Domain.Alarms) dạng JSON; null = mặc định (3 bậc, nhắc 24 giờ, tối đa 7 lần).</summary>
    public JsonDocument? Escalation { get; set; }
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

    // ---- GD-2 (hồ sơ giao diện v3 – 2.1, 4.1): xử lý hồ sơ – không đổi cấp kỹ thuật
    /// <summary>Lúc lên cấp hiện tại (mốc tính hạn tiếp nhận).</summary>
    public DateTimeOffset? LevelSince { get; set; }
    /// <summary>Hạn tiếp nhận của cấp hiện tại (null = cấp không đặt hạn).</summary>
    public DateTimeOffset? AckDueAt { get; set; }
    public DateTimeOffset? AckedAt { get; set; }
    public Guid? AckedBy { get; set; }
    /// <summary>Cấp đã được tiếp nhận – lên cấp cao hơn thì phải tiếp nhận lại.</summary>
    public int? AckedRank { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public Guid? ClosedBy { get; set; }
    public string? CloseResult { get; set; }
    public string? CloseCause { get; set; }
    /// <summary>Lý do đóng khi số liệu chưa hồi phục.</summary>
    public string? CloseOverride { get; set; }
}

/// <summary>GD-2 (4.1 – «Ghi kiểm tra hiện trường»): số đọc cầm tay + ghi chú, lưu vào diễn biến hồ sơ. Chỉ ghi thêm.</summary>
public sealed class AlarmFieldCheck
{
    public Guid CheckId { get; set; }
    public Guid EpisodeId { get; set; }
    public Guid ProjectId { get; set; }
    public DateTimeOffset CheckedAt { get; set; }
    public double? HandheldValue { get; set; }
    public string? Unit { get; set; }
    public required string Note { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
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
    /// <summary>CREATED (trong ứng dụng); kênh ngoài (RS-26 leo thang): SENT / FAILED / SKIPPED (chưa có địa chỉ nhận) / UNSUPPORTED (CALL, SMS chưa có nhà cung cấp).</summary>
    public required string State { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    /// <summary>RS-26: bậc leo thang 1–3 (0 = thông báo trong ứng dụng khi mở / lên cấp).</summary>
    public int Tier { get; set; }
    /// <summary>RS-26: lần nhắc lại sau bậc 3 (0 = lượt chính).</summary>
    public int Reminder { get; set; }
    /// <summary>RS-26: địa chỉ nhận (email / mã chat Telegram); rỗng với IN_APP và lượt không gửi được.</summary>
    public string Target { get; set; } = "";
    public int Attempts { get; set; }
    public DateTimeOffset? LastAttemptAt { get; set; }
    public string? Error { get; set; }
}

// =====================================================================================
// ANALYTICS & QA R01 – schema "ana". Phiên phân tích BẤT BIẾN (ANA-ICD-014): cùng đầu vào + tham số + phiên bản → cùng fingerprint;
// tính lại tạo phiên mới. Nghi vấn mặc định CAN_XAC_MINH; kết luận của kỹ sư ghi thêm (append-only), không sửa phiên.
// =====================================================================================

public sealed class AnalysisRun
{
    /// <summary>Thùng rác (QĐ 24/11/2026): khác null = đã xóa – ẩn khỏi mọi truy vấn (bộ lọc toàn cục), khôi phục được trong 30 ngày.</summary>
    public DateTimeOffset? DeletedAt { get; set; }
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

/// <summary>
/// GD-v3 3.3 (QĐ chủ dự án 20/12/2026): phân loại kết luận của MỘT phiên phân tích do kỹ sư bấm chọn tay 1/4 (<see cref="AitoGSM.Domain.Analytics.ConclusionClasses"/>).
/// Ghi thêm (append-only) – bản mới nhất theo ChosenAt là kết luận hiện hành; lưu người chọn + thời điểm + kết luận đề xuất hệ thống sinh lúc chọn (căn cứ).
/// </summary>
public sealed class AnalysisConclusion
{
    public Guid ConclusionId { get; set; }
    public Guid RunId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid MeasurementId { get; set; }
    public required string Classification { get; set; }
    /// <summary>Kết luận đề xuất (chưa duyệt) đang hiện khi kỹ sư bấm chọn – lưu làm căn cứ.</summary>
    public string? SuggestedText { get; set; }
    public string? Note { get; set; }
    public required string ChosenBy { get; set; }
    public DateTimeOffset ChosenAt { get; set; }
}

// =====================================================================================
// MENU 13 – BẢO TRÌ R01 – schema "mnt". Phiếu dùng ID nội bộ của đối tượng (cảm biến/bộ ghi/trạm), serial chỉ là thuộc tính (ICD §2).
// Không ghi cấu hình phần cứng, mapping, hệ số, zero/baseline hay trạng thái cảnh báo (REQ-MNT-036). Không xóa cứng (REQ-MNT-034).
// Nhật ký trước/sau dùng ops.audit_event chung (REQ-MNT-030).
// =====================================================================================

public static class WorkOrderStatuses
{
    public const string Todo = "CAN_THUC_HIEN", Doing = "DANG_THUC_HIEN", Done = "HOAN_THANH", Cancelled = "DA_HUY";
    public static readonly string[] All = [Todo, Doing, Done, Cancelled];
}

public sealed class MaintenancePlan
{
    /// <summary>Thùng rác (QĐ 24/11/2026): khác null = đã xóa – ẩn khỏi mọi truy vấn (bộ lọc toàn cục), khôi phục được trong 30 ngày.</summary>
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid PlanId { get; set; }
    public Guid ProjectId { get; set; }
    public required string TargetKind { get; set; }
    public Guid? TargetId { get; set; }
    public required string TargetLabel { get; set; }
    public required string Category { get; set; }
    public int IntervalDays { get; set; }
    /// <summary>Nguồn của chu kỳ (hướng dẫn hãng, tiêu chuẩn, yêu cầu dự án…) – bắt buộc, không mặc định 6 tháng (REQ-MNT-006).</summary>
    public required string IntervalSource { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly? LastCompleted { get; set; }
    public string? Assignee { get; set; }
    public bool Enabled { get; set; } = true;
    public int Version { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class WorkOrder
{
    /// <summary>Thùng rác (QĐ 24/11/2026): khác null = đã xóa – ẩn khỏi mọi truy vấn (bộ lọc toàn cục), khôi phục được trong 30 ngày.</summary>
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid WorkOrderId { get; set; }
    public Guid ProjectId { get; set; }
    public required string Code { get; set; }
    public required string TargetKind { get; set; }
    public Guid? TargetId { get; set; }
    public required string TargetLabel { get; set; }
    public string? TargetSerial { get; set; }
    public Guid? PointId { get; set; }
    public string? SourceKind { get; set; }
    public Guid? SourceId { get; set; }
    public Guid? PlanId { get; set; }
    public required string IdempotencyKey { get; set; }
    public required string Category { get; set; }
    public required string Priority { get; set; }
    public required string Reason { get; set; }
    public DateTimeOffset? DueAt { get; set; }
    public DateTimeOffset? ActualFrom { get; set; }
    public DateTimeOffset? ActualTo { get; set; }
    public required string Status { get; set; }
    public string? Assignee { get; set; }
    public string? Actions { get; set; }
    public string? Result { get; set; }
    public string? CancelReason { get; set; }
    /// <summary>Đo/kiểm tra trước–sau, checklist, đánh giá ảnh hưởng, trở lại vận hành, firmware – JSON có cấu trúc (xem MaintenanceModels).</summary>
    public JsonDocument? Before { get; set; }
    public JsonDocument? After { get; set; }
    public JsonDocument? Checklist { get; set; }
    public JsonDocument? Impact { get; set; }
    public JsonDocument? ReturnToService { get; set; }
    public string? FirmwareBefore { get; set; }
    public string? FirmwareAfter { get; set; }
    public int Version { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class MaintenanceEvidence
{
    public Guid EvidenceId { get; set; }
    public Guid WorkOrderId { get; set; }
    public Guid ProjectId { get; set; }
    public required string Kind { get; set; }
    public required string FileName { get; set; }
    public required string ContentType { get; set; }
    public long Size { get; set; }
    public required string Sha256 { get; set; }
    public required byte[] Content { get; set; }
    public DateTimeOffset? CapturedAt { get; set; }
    public DateTimeOffset UploadedAt { get; set; }
    public required string UploadedBy { get; set; }
    public string? Note { get; set; }
}
