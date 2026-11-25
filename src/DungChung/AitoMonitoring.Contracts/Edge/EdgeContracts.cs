using System.Text.Json;

namespace AitoMonitoring.Contracts.Edge;

// Hợp đồng collector ↔ nền tảng (ICD-R01-03 §8). Dùng chung cho API và ứng dụng Collector.
// JSON camelCase. Không có trường bí mật nào trong các hợp đồng này (ICD-03 §7).

/// <summary>Cấu hình collector được phép thấy: chỉ thiết bị/nguồn đo thuộc danh tính máy và dự án của nó.</summary>
public sealed record EdgeConfiguration(
    Guid SourceIdentityId,
    Guid ProjectId,
    string ConfigRevision,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<EdgeDevice> Devices,
    IReadOnlyList<EdgeSignal> Signals,
    string? Timezone = null);

public sealed record EdgeDevice(
    Guid DataloggerId,
    string Manufacturer,
    string ModelCode,
    string SerialNumber,
    string Status,
    string? ProfileCode,
    string? ProfileApproval,
    string? ClockPolicy,
    int? MinCycleSeconds,
    string? Transport,
    JsonElement? ConnectionConfig,
    string? ClockTimezone,
    IReadOnlyList<EdgeChannel> Channels);

public sealed record EdgeChannel(Guid ChannelId, string ChannelCode, string? SignalKind);

/// <summary>Ánh xạ nguồn tín hiệu → đại lượng đo theo thời gian hiệu lực (collector chọn bản đúng tại measuredAt).</summary>
public sealed record EdgeSignal(
    Guid SignalSourceId,
    string Kind,
    Guid MeasurementId,
    string MeasurementCode,
    string QuantityCode,
    string Dimension,
    string CanonicalUnit,
    Guid? ChannelId,
    Guid? DataloggerId,
    int MappingRevision,
    DateTimeOffset EffectiveFrom,
    DateTimeOffset? EffectiveTo);

/// <summary>Bản tin/tệp gốc. Nội dung base64; máy chủ tự tính lại SHA-256 và từ chối nếu không khớp.</summary>
public sealed record RawArtifactUpload(
    string Sha256,
    string ContentBase64,
    string ContentType,
    string Adapter,
    string ParserVersion,
    string? DeviceSerial,
    DateTimeOffset CapturedAt,
    string ParseStatus,
    string? ParseNote);

public sealed record RawArtifactReceipt(Guid ArtifactId, string Sha256, bool Duplicate);

public sealed record HeartbeatRequest(DateTimeOffset ReportedAt, string CollectorVersion, JsonElement Snapshot);

public sealed record DiagnosticRequest(DateTimeOffset OccurredAt, string Code, string? Manufacturer, string? DeviceSerial, JsonElement? Detail);

public static class RawParseStatuses
{
    public const string Parsed = "PARSED";
    public const string Quarantined = "QUARANTINED";
    public const string Rejected = "REJECTED";
    public const string PendingProfile = "PENDING_PROFILE";
    public static readonly string[] All = [Parsed, Quarantined, Rejected, PendingProfile];
}

/// <summary>Mã chẩn đoán chuẩn từ collector.</summary>
public static class EdgeDiagnosticCodes
{
    public const string UnregisteredDevice = "UNREGISTERED_DEVICE";
    public const string FrameInvalid = "FRAME_INVALID";
    public const string ClockTimezoneUnverified = "CLOCK_TIMEZONE_UNVERIFIED";
    public const string UnmappedChannel = "UNMAPPED_CHANNEL";
    public const string ProfileBlocked = "PROFILE_BLOCKED";
    public const string DeviceTimeout = "DEVICE_TIMEOUT";
    public const string DeviceException = "DEVICE_EXCEPTION";
    public const string SpoolFull = "SPOOL_FULL";
    public const string ConfigInvalid = "CONFIG_INVALID";
    /// <summary>Cùng định danh mẫu nhưng giá trị khác – không ghi đè (ICD-04 §3).</summary>
    public const string SampleConflict = "SAMPLE_CONFLICT";
    public const string AmbiguousMapping = "AMBIGUOUS_MAPPING";
    /// <summary>Lô bị máy chủ từ chối vĩnh viễn (422/409/413) – cần người xem.</summary>
    public const string BatchRejected = "BATCH_REJECTED";
    /// <summary>Đồng hồ máy tính bộ thu lệch &gt; 2 s so với máy chủ (đã tự hiệu chỉnh giờ số liệu – cần chỉnh đồng hồ máy).</summary>
    public const string ClockSkew = "CLOCK_SKEW";
    /// <summary>Lệnh đã gửi xuống datalogger (chỉ CHỈNH GIỜ / ĐẶT CHU KỲ – QĐ 25/11) hoặc phản hồi của thiết bị cho lệnh đó.</summary>
    public const string DeviceCommand = "DEVICE_COMMAND";
    public static readonly string[] All =
        [UnregisteredDevice, FrameInvalid, ClockTimezoneUnverified, UnmappedChannel, ProfileBlocked, DeviceTimeout, DeviceException, SpoolFull,
         ConfigInvalid, SampleConflict, AmbiguousMapping, BatchRejected, ClockSkew, DeviceCommand];
}

public static class Transports
{
    public const string Rs485 = "RS485";
    public const string ModbusTcp = "MODBUS_TCP";
    public const string TcpPush = "TCP_PUSH";
    public const string SftpFile = "SFTP_FILE";
    public const string HttpPush = "HTTP_PUSH";
    public const string Mqtt = "MQTT";
    public static readonly string[] All = [Rs485, ModbusTcp, TcpPush, SftpFile, HttpPush, Mqtt];
}
