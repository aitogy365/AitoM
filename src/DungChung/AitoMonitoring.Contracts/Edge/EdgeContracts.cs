using System.Text.Json;

namespace AitoMonitoring.Contracts.Edge;

// Hợp đồng collector ↔ nền tảng (ICD-R01-03 §8). Dùng chung cho API và ứng dụng Collector.
// JSON camelCase. Không có trường bí mật nào trong các hợp đồng này (ICD-03 §7).

/// <summary>
/// Cấu hình collector được phép thấy: chỉ thiết bị/nguồn đo thuộc các danh tính của máy. Một máy – nhiều dự án (28/11/2026): Projects liệt kê
/// mọi dự án máy phục vụ; thiết bị và nguồn đo mang SourceIdentityId của dự án mình. SourceIdentityId/ProjectId/Timezone cấp trên = dự án chính
/// (máy thu thập bản cũ chỉ hiểu các trường này).
/// </summary>
public sealed record EdgeConfiguration(
    Guid SourceIdentityId,
    Guid ProjectId,
    string ConfigRevision,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<EdgeDevice> Devices,
    IReadOnlyList<EdgeSignal> Signals,
    string? Timezone = null,
    IReadOnlyList<EdgeProject>? Projects = null)
{
    /// <summary>Danh tính gửi số liệu của một nguồn đo (dự án chính nếu máy chủ bản cũ không ghi).</summary>
    public Guid IdentityOfSignal(Guid signalSourceId) =>
        Signals.FirstOrDefault(s => s.SignalSourceId == signalSourceId)?.SourceIdentityId ?? SourceIdentityId;

    /// <summary>Danh tính của thiết bị (theo hãng + số serial).</summary>
    public Guid? IdentityOfDevice(string? manufacturer, string? serial) =>
        serial is null ? null : Devices.FirstOrDefault(d => string.Equals(d.Manufacturer, manufacturer, StringComparison.OrdinalIgnoreCase)
            && string.Equals(d.SerialNumber, serial, StringComparison.Ordinal))?.SourceIdentityId;

    public Guid ProjectOf(Guid identity) => Projects?.FirstOrDefault(p => p.SourceIdentityId == identity)?.ProjectId ?? ProjectId;
}

/// <summary>Một dự án máy thu thập phục vụ: danh tính gửi số liệu + múi giờ dự án (mốc đo).</summary>
public sealed record EdgeProject(Guid SourceIdentityId, Guid ProjectId, string? Code, string? Timezone);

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
    IReadOnlyList<EdgeChannel> Channels,
    Guid? SourceIdentityId = null,
    string? ProjectTimezone = null);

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
    DateTimeOffset? EffectiveTo,
    Guid? SourceIdentityId = null);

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
    string? ParseNote,
    Guid? SourceIdentityId = null);

public sealed record RawArtifactReceipt(Guid ArtifactId, string Sha256, bool Duplicate);

public sealed record HeartbeatRequest(DateTimeOffset ReportedAt, string CollectorVersion, JsonElement Snapshot);

/// <summary>SourceIdentityId: dự án của thiết bị (máy phục vụ nhiều dự án) – trống = dự án chính.</summary>
public sealed record DiagnosticRequest(DateTimeOffset OccurredAt, string Code, string? Manufacturer, string? DeviceSerial, JsonElement? Detail, Guid? SourceIdentityId = null);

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
