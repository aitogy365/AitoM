using System.Text.Json;

namespace AitoMonitoring.Infrastructure.Persistence;

// =====================================================================================
// AITODAM SAFETY (schema "ds", migration DS_001 – chủ dự án duyệt 30/11/2026, R09 + Q-01..Q-12). CHỈ THÊM bảng.
// Đập = hồ sơ công trình fc.structure_profile loại DAM_* (StructureId). Cấu hình đập có phiên bản (nhập theo từng dự án, từng đập – Q9).
// Lần phân tích BẤT BIẾN (trigger). Sự kiện an toàn: vòng đời xử lý TÁCH khỏi điều kiện cảnh báo (alm.episode) – đóng sự kiện không xóa điều kiện.
// Thao tác trên sự kiện: bất biến + khóa chống lặp. Thông báo: Email + Telegram (Q6), kênh chính / dự phòng, nhật ký giao nhận.
// =====================================================================================

public static class DsModules
{
    public const string Hst = "HST", Seepage = "SEEPAGE", Thermal = "THERMAL", Joint = "JOINT", Stability = "STABILITY", SectionFem = "SECTION_FEM",
        Arch3D = "ARCH3D", Wedge = "WEDGE", Evidence = "EVIDENCE", Drain = "DRAIN", Flow = "FLOW", Uplift = "UPLIFT", Erosion = "EROSION";
    public static readonly string[] All = [Hst, Seepage, Thermal, Joint, Stability, SectionFem, Arch3D, Wedge, Evidence, Drain, Flow, Uplift, Erosion];
}

/// <summary>Cấu hình an toàn của MỘT đập – một dòng mỗi phiên bản (dòng cũ có superseded_at).</summary>
public sealed class DamConfig
{
    public Guid ConfigId { get; set; }
    public Guid ProjectId { get; set; }
    /// <summary>= fc.structure_profile.structure_id (loại DAM_*).</summary>
    public Guid DamId { get; set; }
    public int Revision { get; set; }
    /// <summary>JSON DamSafeConfig (Infrastructure/DamSafe/DamSafeConfig.cs).</summary>
    public required JsonDocument Config { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public DateTimeOffset? SupersededAt { get; set; }
    public required string CreatedBy { get; set; }
    public required string ChangeReason { get; set; }
}

/// <summary>Lần phân tích BẤT BIẾN – truy nguyên: cấu hình (revision), dữ liệu (fingerprint + khoảng), thuật toán (phiên bản).</summary>
public sealed class DsAnalysisRun
{
    public Guid RunId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid DamId { get; set; }
    public required string Module { get; set; }
    /// <summary>Đối tượng: mã điểm / mã mặt cắt / tổ hợp tải.</summary>
    public required string Subject { get; set; }
    public required string Status { get; set; }
    public required string AlgorithmVersion { get; set; }
    public int ConfigRevision { get; set; }
    public required string InputFingerprint { get; set; }
    public DateTimeOffset? DataFrom { get; set; }
    public DateTimeOffset? DataTo { get; set; }
    public DateTimeOffset CalculatedAt { get; set; }
    public required JsonDocument Result { get; set; }
    public required string CreatedBy { get; set; }
}

/// <summary>Sự kiện an toàn (R07.5 SafetyEvent; R07.6 OC-03). Cấp cảnh báo do quy tắc đã duyệt; trạng thái xử lý riêng.</summary>
public sealed class SafetyEvent
{
    public Guid EventId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid DamId { get; set; }
    /// <summary>Khóa chống lặp: cùng nguồn + cùng đối tượng → một hồ sơ (R07.5 TC-09).</summary>
    public required string DedupKey { get; set; }
    public required string Source { get; set; }            // ALARM | ANALYSIS | FIELD | DATA_LOSS
    public required string Mechanism { get; set; }
    public required string Location { get; set; }
    public Guid? PointId { get; set; }
    public Guid? AlarmEpisodeId { get; set; }
    public Guid? RuleId { get; set; }
    public int? RuleRevision { get; set; }
    public int LevelRank { get; set; }
    public string? LevelCode { get; set; }
    public string? LevelLabel { get; set; }
    public required string Status { get; set; }
    public required string DataQuality { get; set; }
    public required string Assessment { get; set; }
    /// <summary>Điều kiện cảnh báo còn tồn tại (đợt alm đang ACTIVE) – đóng sự kiện không đổi giá trị này (R07.6 T08).</summary>
    public bool ConditionActive { get; set; }
    public required string TitleVi { get; set; }
    /// <summary>Thông báo công nhân: hiện tượng – vị trí – thời điểm – mức độ – việc cần làm – người nhận (mẫu đã duyệt, không do AI sinh).</summary>
    public required string MessageVi { get; set; }
    public string? ActionVi { get; set; }
    public string? Responsible { get; set; }
    public required JsonDocument Evidence { get; set; }
    public DateTimeOffset ObservedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    /// <summary>Hạn xử lý – quá hạn chưa tiếp nhận → chuyển cấp thông báo (R07.5 TC-12).</summary>
    public DateTimeOffset? DueAt { get; set; }
    public int EscalationLevel { get; set; }
    public Guid? DuplicateOf { get; set; }
}

/// <summary>Thao tác trên sự kiện – BẤT BIẾN, khóa chống lặp (R07.6 T11).</summary>
public sealed class SafetyEventAction
{
    public Guid ActionId { get; set; }
    public Guid EventId { get; set; }
    public Guid ProjectId { get; set; }
    public required string IdempotencyKey { get; set; }
    public required string ActionType { get; set; }        // CREATE | ACKNOWLEDGE | STATUS | NOTE | FIELD_CHECK | ESCALATE | NOTIFY | CONDITION
    public required string Actor { get; set; }
    public string? FromStatus { get; set; }
    public string? ToStatus { get; set; }
    public string? Note { get; set; }
    public JsonDocument? Data { get; set; }
    public DateTimeOffset At { get; set; }
}

public sealed class NotifyChannel
{
    public Guid ChannelId { get; set; }
    public Guid ProjectId { get; set; }
    public required string Kind { get; set; }              // EMAIL | TELEGRAM
    public required string Target { get; set; }            // địa chỉ email / chat id
    public required string Label { get; set; }
    /// <summary>Gửi khi cấp ≥ MinRank.</summary>
    public int MinRank { get; set; } = 1;
    /// <summary>Kênh dự phòng: chỉ dùng khi kênh chính thất bại (R07.5 TC-14).</summary>
    public bool IsBackup { get; set; }
    public bool Enabled { get; set; } = true;
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}

public sealed class NotifyDelivery
{
    public Guid DeliveryId { get; set; }
    public Guid EventId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid? ChannelId { get; set; }
    public required string Kind { get; set; }
    public required string Reason { get; set; }            // NEW | ESCALATE | TEST
    public int Attempt { get; set; }
    public required string Status { get; set; }            // SENT | FAILED | SKIPPED
    public string? Error { get; set; }
    public DateTimeOffset At { get; set; }
}

/// <summary>Báo cáo ca / ngày / tháng / sự kiện có phiên bản (R07.6 OC-05, T09, T16).</summary>
public sealed class DsReport
{
    public Guid ReportId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid DamId { get; set; }
    public required string Scope { get; set; }             // SHIFT | DAY | MONTH | EVENT
    public DateTimeOffset PeriodStart { get; set; }
    public DateTimeOffset PeriodEnd { get; set; }
    public Guid? EventId { get; set; }
    public int Version { get; set; }
    public required string Layer { get; set; }             // WORKER | ENGINEER | MANAGER
    public required string Format { get; set; }            // PDF | DOCX
    public required JsonDocument SourceRevisions { get; set; }
    public required byte[] Content { get; set; }
    public required string Sha256 { get; set; }
    public DateTimeOffset GeneratedAt { get; set; }
    public required string GeneratedBy { get; set; }
}

/// <summary>Nhật ký ca trực + kiểm tra hiện trường (R07.6 trang công nhân).</summary>
public sealed class FieldLog
{
    public Guid EntryId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid DamId { get; set; }
    public Guid? EventId { get; set; }
    public required string Kind { get; set; }              // SHIFT | FIELD_CHECK
    public required string Author { get; set; }
    public required string Text { get; set; }
    /// <summary>Phiếu kiểm tra hiện trường (danh mục đã duyệt): {mục: kết quả}.</summary>
    public JsonDocument? Checklist { get; set; }
    public bool TurbidOrMaterial { get; set; }
    public bool SinkholeOrWetSpot { get; set; }
    public DateTimeOffset At { get; set; }
}

public sealed class DsAttachment
{
    public Guid AttachmentId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid? EventId { get; set; }
    public Guid? EntryId { get; set; }
    public required string FileName { get; set; }
    public required string ContentType { get; set; }
    public required byte[] Bytes { get; set; }
    public required string Sha256 { get; set; }
    public required string UploadedBy { get; set; }
    public DateTimeOffset At { get; set; }
}
