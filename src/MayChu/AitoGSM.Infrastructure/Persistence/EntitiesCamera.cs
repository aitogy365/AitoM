using System.Text.Json;

namespace AitoMonitoring.Infrastructure.Persistence;

// =====================================================================================
// AITOCAMERA R04 (schema "cam", migration CAM_001 – chủ dự án duyệt 30/11/2026, Q1–Q8). CHỈ THÊM bảng – không đổi bảng cảm biến/số liệu.
// Camera là thiết bị độc lập: thuộc dự án, có vị trí (tọa độ và/hoặc điểm đo), liên kết 0..n điểm đo (một camera ↔ nhiều cảm biến và ngược lại).
// Site connector = máy thu thập (core.edge_machine) – máy chủ nói ONVIF/RTSP qua ĐƯỜNG HẦM do máy thu thập mở RA; không mở cổng camera ra Internet.
// Bí mật (tài khoản camera, khóa nền tảng đám mây) mã hóa AES-256-GCM (khóa dẫn xuất từ Security:MfaKey) – không bao giờ trả về trình duyệt / nhật ký.
// =====================================================================================

public sealed class Camera
{
    public Guid CameraId { get; set; }
    public Guid ProjectId { get; set; }
    public required string DisplayName { get; set; }
    /// <summary>HIKVISION | DAHUA | KBVISION | IMOU | ONVIF.</summary>
    public required string Brand { get; set; }
    public string? Model { get; set; }
    public string? Firmware { get; set; }
    /// <summary>SHA-256 số serial (định danh thiết bị kiểm chứng – không dùng IP làm định danh).</summary>
    public string? SerialHash { get; set; }
    /// <summary>IP | NVR_CHANNEL | CLOUD.</summary>
    public required string DeviceKind { get; set; }
    /// <summary>Vị trí: điểm đo làm mốc (tùy chọn) và/hoặc tọa độ WGS-84.</summary>
    public Guid? LocationPointId { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    /// <summary>CamCapabilities (JSON).</summary>
    public required JsonDocument Capabilities { get; set; }
    /// <summary>CamStatus.</summary>
    public required string Status { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public string? VerifiedBy { get; set; }
    public DateTimeOffset? LastFrameAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public required string CreatedBy { get; set; }
}

public sealed class CameraConnection
{
    public Guid ConnectionId { get; set; }
    public Guid CameraId { get; set; }
    /// <summary>Đường truyền: FIXED_INTERNET | FIBER | CELLULAR | LAN | CLOUD (tách khỏi nguồn video).</summary>
    public required string TransportKind { get; set; }
    /// <summary>Nguồn video: DIRECT | NVR | CLOUD.</summary>
    public required string SourceKind { get; set; }
    /// <summary>Máy thu thập làm site connector (null với CLOUD).</summary>
    public Guid? MachineId { get; set; }
    /// <summary>ONVIF | RTSP | CLOUD.</summary>
    public required string Protocol { get; set; }
    /// <summary>IP trong LAN công trường (chỉ máy chủ thấy) – thay đổi được, không phải định danh.</summary>
    public string? Host { get; set; }
    public int OnvifPort { get; set; }
    public int RtspPort { get; set; }
    public string? OnvifPath { get; set; }
    public string? ProfileMain { get; set; }
    public string? ProfileSub { get; set; }
    /// <summary>Đường dẫn + truy vấn RTSP (không có tài khoản).</summary>
    public string? RtspMainPath { get; set; }
    public string? RtspSubPath { get; set; }
    public int? ChannelNumber { get; set; }
    /// <summary>Thiết bị trên nền tảng đám mây (IMOU: mã thiết bị) – chỉ khi dùng API chính thức.</summary>
    public string? CloudDeviceId { get; set; }
    /// <summary>Tài khoản camera đã mã hóa (JSON {u,p}); null = camera không cần đăng nhập.</summary>
    public byte[]? CredentialProtected { get; set; }
    public DateTimeOffset? LastSuccessAt { get; set; }
    public int FailCount { get; set; }
    public DateTimeOffset? NextCheckAt { get; set; }
}

/// <summary>Liên kết camera ↔ điểm đo (cảm biến). Xóa liên kết KHÔNG xóa camera (SRS-DEV-04).</summary>
public sealed class CameraSensorLink
{
    public Guid CameraId { get; set; }
    public Guid PointId { get; set; }
    /// <summary>VIEW_OF | NEARBY.</summary>
    public required string RelationKind { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public required string CreatedBy { get; set; }
}

/// <summary>Phiên tự tìm (dữ liệu tạm, hết hạn 30 phút rồi tự dọn).</summary>
public sealed class CameraDiscoverySession
{
    public Guid SessionId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid MachineId { get; set; }
    public required string InitiatedBy { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    /// <summary>DISCOVERING | DONE | FAILED.</summary>
    public required string Status { get; set; }
    public string? ErrorCode { get; set; }
    /// <summary>Mạng con máy thu thập báo (phạm vi được phép cho bước kiểm tra).</summary>
    public JsonDocument? Networks { get; set; }
    /// <summary>Ứng viên đã chuẩn hóa (địa chỉ thật chỉ ở đây; API trả địa chỉ đã che).</summary>
    public JsonDocument? Candidates { get; set; }
}

/// <summary>Lần kiểm tra kết nối (Chọn → Xem thử): POST /cameras chỉ nhận lần kiểm tra thành công, còn hạn, đã xác nhận khung hình.</summary>
public sealed class CameraConnectionTest
{
    public Guid TestId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid? MachineId { get; set; }
    /// <summary>TESTING | AUTH_REQUIRED | FOUND (đã có luồng, chờ khung hình) | VERIFIED | UNSUPPORTED | FAILED.</summary>
    public required string Status { get; set; }
    public string? ErrorCode { get; set; }
    /// <summary>Kết quả (hãng, mẫu, kênh, profile, đường dẫn, codec, khả năng) – không bí mật.</summary>
    public required JsonDocument Result { get; set; }
    public byte[]? CredentialProtected { get; set; }
    public DateTimeOffset? FrameConfirmedAt { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}

/// <summary>Camera ↔ đợt cảnh báo: ảnh chụp tham khảo lúc cảnh báo mở (QĐ Q6) – không dùng để kết luận an toàn.</summary>
public sealed class CameraEventLink
{
    public Guid LinkId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid CameraId { get; set; }
    public Guid EpisodeId { get; set; }
    public DateTimeOffset EventTime { get; set; }
    /// <summary>OK | FAILED.</summary>
    public required string Status { get; set; }
    public string? ErrorCode { get; set; }
    public byte[]? Snapshot { get; set; }
    public string? SnapshotType { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Nhật ký thao tác camera (SRS-SEC-04): ai, lúc nào, camera, thao tác, kết quả – không bí mật.</summary>
public sealed class CameraAudit
{
    public Guid AuditId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid? CameraId { get; set; }
    public required string Actor { get; set; }
    public required string Action { get; set; }
    public required string Result { get; set; }
    public JsonDocument? Detail { get; set; }
    public DateTimeOffset At { get; set; }
}

/// <summary>Tài khoản nền tảng mở chính thức của hãng theo dự án (QĐ Q3) – ví dụ Imou Open Platform appId/appSecret.</summary>
public sealed class CameraCloudAccount
{
    public Guid AccountId { get; set; }
    public Guid ProjectId { get; set; }
    /// <summary>IMOU.</summary>
    public required string Provider { get; set; }
    public required string AppId { get; set; }
    public required byte[] SecretProtected { get; set; }
    /// <summary>Máy chủ API theo vùng (do hãng cấp).</summary>
    public string? Endpoint { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public required string CreatedBy { get; set; }
}
