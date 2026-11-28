using System.Text.Json;

namespace AitoMonitoring.Infrastructure.Persistence;

// =====================================================================================
// G2-1 – Nền tảng thiết bị & collector (QĐ-G2-01…06, chủ dự án duyệt 23/11/2026).
// Căn cứ: ICD-R01-03 §2–8 (Device Profile, edge API, health), đặc tả DAQ Seneca R02 / Huasi R02 / Geositer R03
// (lưu bản tin gốc bất biến có SHA-256, cách ly thiết bị chưa đăng ký, tách sức khỏe collector – logger).
// =====================================================================================

/// <summary>
/// Hồ sơ thiết bị theo hãng/model (ICD-03 §3). Chỉ chứa thông tin CÓ TÀI LIỆU NGUỒN; trạng thái phê duyệt quyết định
/// collector có được chạy adapter ở chế độ nhận thật hay không (BLOCKED = khóa, chờ tài liệu hãng).
/// </summary>
public sealed class DeviceProfile
{
    public required string Code { get; set; }
    public required string Manufacturer { get; set; }
    public required string ModelCode { get; set; }
    /// <summary>MODBUS_RTU / MODBUS_TCP / TCP_PUSH / SFTP_FILE / HTTP_PUSH / MQTT.</summary>
    public required string InterfaceType { get; set; }
    public required string SpecVersion { get; set; }
    /// <summary>SOURCE_CLOCK (thiết bị có đồng hồ mẫu) / EDGE_ASSIGNED (collector gắn giờ).</summary>
    public required string ClockPolicy { get; set; }
    /// <summary>Chu kỳ lấy mẫu nhỏ nhất đã có căn cứ (giây); null = theo cấu hình hãng.</summary>
    public int? MinCycleSeconds { get; set; }
    /// <summary>APPROVED / BLOCKED_VENDOR_SPEC / DRAFT.</summary>
    public required string ApprovalStatus { get; set; }
    public required string SourceDoc { get; set; }
    public string? Notes { get; set; }
}

/// <summary>Bản tin/tệp gốc từ thiết bị, bất biến, định danh bằng SHA-256 (truy nguyên dữ liệu nguồn).</summary>
public sealed class RawArtifact
{
    public Guid ArtifactId { get; set; }
    public Guid SourceIdentityId { get; set; }
    public Guid ProjectId { get; set; }
    public required string Sha256 { get; set; }
    public int SizeBytes { get; set; }
    public required string ContentType { get; set; }
    public required byte[] Content { get; set; }
    /// <summary>Mã adapter + phiên bản parser tạo ra mẫu từ bản tin này.</summary>
    public required string Adapter { get; set; }
    public required string ParserVersion { get; set; }
    public string? DeviceSerial { get; set; }
    /// <summary>Lúc collector nhận bản tin (giờ collector, UTC).</summary>
    public DateTimeOffset CapturedAt { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    /// <summary>PARSED / QUARANTINED / REJECTED / PENDING_PROFILE.</summary>
    public required string ParseStatus { get; set; }
    public string? ParseNote { get; set; }
}

/// <summary>Ảnh chụp sức khỏe mới nhất của một collector (ICD-03 §7: tách collector online với logger/cảm biến đo).</summary>
public sealed class CollectorHealth
{
    public Guid SourceIdentityId { get; set; }
    public Guid ProjectId { get; set; }
    public DateTimeOffset ReportedAt { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public string? CollectorVersion { get; set; }
    public required JsonDocument Snapshot { get; set; }
}

/// <summary>Chẩn đoán từ collector (lỗi nguồn, khung hỏng, thiết bị chưa đăng ký…) – không chứa bí mật.</summary>
public sealed class EdgeDiagnostic
{
    public Guid DiagnosticId { get; set; }
    public Guid SourceIdentityId { get; set; }
    public Guid ProjectId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public required string Code { get; set; }
    public string? DeviceSerial { get; set; }
    public JsonDocument? Detail { get; set; }
}

/// <summary>Thiết bị gửi dữ liệu nhưng chưa được đăng ký – dữ liệu KHÔNG ghi vào dự án (cách ly).</summary>
public sealed class UnregisteredDevice
{
    public Guid Id { get; set; }
    public Guid SourceIdentityId { get; set; }
    public Guid ProjectId { get; set; }
    public required string Manufacturer { get; set; }
    public required string SerialNumber { get; set; }
    public DateTimeOffset FirstSeenAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public long SeenCount { get; set; }
    public Guid? LastArtifactId { get; set; }
}

/// <summary>
/// Máy thu thập tự đăng ký (QĐ 25/11: bỏ "mã kết nối", quản lý theo serial thiết bị). Collector tự sinh khóa máy ngầm ở lần chạy đầu;
/// máy chủ chỉ lưu bản băm. Chưa gán (SourceIdentityId null) → chỉ được báo sức khỏe + thiết bị dò thấy, KHÔNG gửi được số liệu.
/// AITOGY bấm "Gán"/"Thêm" trên website → máy nhận danh tính của dự án (source_identity) và bắt đầu đọc.
/// </summary>
public sealed class EdgeMachine
{
    public Guid MachineId { get; set; }
    public required string SecretHash { get; set; }
    public required string Hostname { get; set; }
    public string? CollectorVersion { get; set; }
    public DateTimeOffset FirstSeenAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public JsonDocument? Snapshot { get; set; }
    /// <summary>Danh tính CHÍNH (dự án gán đầu tiên) – null = máy chưa gán. Một máy phục vụ được NHIỀU dự án: xem <see cref="EdgeMachineIdentity"/>.</summary>
    public Guid? SourceIdentityId { get; set; }
}

/// <summary>
/// Một máy thu thập – nhiều dự án (chủ dự án 28/11/2026): mỗi dự án máy phục vụ là một danh tính (source_identity) liên kết với máy.
/// Máy xác thực bằng khóa máy; số liệu gửi kèm sourceIdentityId của dự án → máy chủ chỉ nhận nếu danh tính đó liên kết với máy.
/// Một danh tính chỉ thuộc một máy (chỉ mục duy nhất).
/// </summary>
public sealed class EdgeMachineIdentity
{
    public Guid MachineId { get; set; }
    public Guid SourceIdentityId { get; set; }
    public DateTimeOffset LinkedAt { get; set; }
}

