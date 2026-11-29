using System.Text.Json;

namespace AitoMonitoring.Infrastructure.Persistence;

// =====================================================================================
// G1-3 – Thực thể thiết bị, điểm quan trắc, lắp đặt và danh mục đơn vị.
// Căn cứ: ICD-R01-01 §2–5 (canonical entities, hai nhánh quan hệ, bất biến), SRS-R01 Ch.04–06, DMD-R01 §7–8.
// Các bảng có hiệu lực theo thời gian dùng 4 cột: effective_from, effective_to, recorded_at, superseded_at (QA-06).
// Hình học (PostGIS geometry) của Point/Station để lại phần GIS (G4) – cần chốt thư viện NetTopologySuite.
// =====================================================================================

/// <summary>Đơn vị đo có thứ nguyên – không dùng chuỗi đơn vị tự do (SANFR §20; ICD-01 §5).</summary>
public sealed class Unit
{
    /// <summary>Ký hiệu chuẩn, phân biệt hoa/thường (vd. Hz, kPa, °C).</summary>
    public required string Code { get; set; }
    public required string Dimension { get; set; }
    public required string NameVi { get; set; }
    public required string NameEn { get; set; }
    /// <summary>Giá trị SI = giá trị × factor + offset (truy nguyên chuyển đổi – PDP §10).</summary>
    public double ToSiFactor { get; set; } = 1;
    public double ToSiOffset { get; set; }
}

/// <summary>Điểm quan trắc thuộc Project, độc lập Station (QĐ-ICD-01; MIA-R02-A1). ID giữ nguyên khi thay cảm biến.</summary>
public sealed class MonitoringPoint
{
    /// <summary>Thùng rác (QĐ 24/11/2026): khác null = đã xóa – ẩn khỏi mọi truy vấn (bộ lọc toàn cục), khôi phục được trong 30 ngày.</summary>
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid PointId { get; set; }
    public Guid ProjectId { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public required string PointType { get; set; }
    public string? StructureElement { get; set; }
    public string Status { get; set; } = "active";
    /// <summary>Thuật ngữ đại lượng đã duyệt (QuantityTerms – tn.xlsx, 29/11/2026); null = chưa chọn (tự gán theo loại nếu xác định được).</summary>
    public string? QuantityTerm { get; set; }
}

/// <summary>Trạm – đơn vị tổ chức thu thập, không sở hữu Point (REQ-ORG-004).</summary>
public sealed class Station
{
    public Guid StationId { get; set; }
    public Guid ProjectId { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string Status { get; set; } = "active";
}

/// <summary>Datalogger vật lý (REQ-STA-003). Danh tính = (hãng, model, serial).</summary>
public sealed class Datalogger
{
    /// <summary>Thùng rác (QĐ 24/11/2026): khác null = đã xóa – ẩn khỏi mọi truy vấn (bộ lọc toàn cục), khôi phục được trong 30 ngày.</summary>
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid DataloggerId { get; set; }
    public required string Manufacturer { get; set; }
    public required string ModelCode { get; set; }
    public required string SerialNumber { get; set; }
    public string? FirmwareVersion { get; set; }
    public string Status { get; set; } = "active";
    /// <summary>G2: hồ sơ thiết bị (DeviceProfile.Code) – null khi chưa chọn.</summary>
    public string? ProfileCode { get; set; }
    /// <summary>G2: tuyến truyền RS485 / MODBUS_TCP / TCP_PUSH / SFTP_FILE / HTTP_PUSH / MQTT.</summary>
    public string? Transport { get; set; }
    /// <summary>G2: tham số kết nối KHÔNG bí mật (slave id, host:port, baud…) – chỉ giá trị đã xác minh tại hiện trường.</summary>
    public JsonDocument? ConnectionConfig { get; set; }
    /// <summary>G2: múi giờ IANA của đồng hồ thiết bị khi đã xác minh; null = chưa xác minh → collector KHÔNG gửi mẫu dùng đồng hồ nguồn.</summary>
    public string? ClockTimezone { get; set; }
}

/// <summary>Collector/gateway – edge node, gắn danh tính máy riêng (REQ-STA-004; ICD-03).</summary>
public sealed class Collector
{
    public Guid CollectorId { get; set; }
    public Guid SourceIdentityId { get; set; }
    public required string Code { get; set; }
    public string? SoftwareVersion { get; set; }
    public string Status { get; set; } = "active";
}

/// <summary>Thiết bị (datalogger/collector) thuộc trạm theo thời gian (ICD-01 §5: chuyển trạm phải có assignment mới).</summary>
public sealed class StationDeviceAssignment
{
    public Guid AssignmentId { get; set; }
    public Guid StationId { get; set; }
    /// <summary>DATALOGGER / COLLECTOR.</summary>
    public required string DeviceKind { get; set; }
    public Guid DeviceId { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveTo { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public DateTimeOffset? SupersededAt { get; set; }
    public int Revision { get; set; } = 1;
    public required string ChangeReason { get; set; }
    public required string ChangedBy { get; set; }
}

/// <summary>Kênh phần cứng – chỉ tồn tại khi thiết bị thật có kênh (REQ-STA-005).</summary>
public sealed class PhysicalChannel
{
    public Guid ChannelId { get; set; }
    public Guid DataloggerId { get; set; }
    public required string ChannelCode { get; set; }
    public string? SignalKind { get; set; }
}

/// <summary>Cảm biến vật lý (REQ-PNT-003). sensor_id KHÔNG tái sử dụng cho serial mới (ICD-01 §5).</summary>
public sealed class PhysicalSensor
{
    /// <summary>Thùng rác (QĐ 24/11/2026): khác null = đã xóa – ẩn khỏi mọi truy vấn (bộ lọc toàn cục), khôi phục được trong 30 ngày.</summary>
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid SensorId { get; set; }
    public required string Manufacturer { get; set; }
    public required string ModelCode { get; set; }
    public required string SerialNumber { get; set; }
    public string Status { get; set; } = "registered";
    /// <summary>G3: hồ sơ model cảm biến (eng.sensor_profile) – null khi chưa chọn.</summary>
    public string? SensorProfileCode { get; set; }
    /// <summary>Thiết lập theo cảm biến (24/11/2026): loại cảm biến trong thư viện lập sẵn (Domain.Setup.SetupLibrary) – null với cảm biến khai cũ.</summary>
    public string? SensorTypeCode { get; set; }
    /// <summary>Dải đo của cảm biến (bắt buộc khi khai theo thư viện) và đơn vị kỹ thuật.</summary>
    public double? RangeMin { get; set; }
    public double? RangeMax { get; set; }
    public string? RangeUnit { get; set; }
}

/// <summary>Phần tử đo của cảm biến (đầu đo theo chiều sâu…) – REQ-PNT-004.</summary>
public sealed class MeasurementElement
{
    public Guid ElementId { get; set; }
    public Guid SensorId { get; set; }
    public required string ElementCode { get; set; }
}

/// <summary>Lắp đặt cảm biến/phần tử tại điểm theo thời gian (REQ-PNT-006; ICD01-T01).</summary>
public sealed class InstallationVersion
{
    public Guid InstallationVersionId { get; set; }
    public Guid PointId { get; set; }
    public Guid SensorId { get; set; }
    public Guid? ElementId { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveTo { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public DateTimeOffset? SupersededAt { get; set; }
    public int Revision { get; set; } = 1;
    public required string ChangeReason { get; set; }
    public required string ChangedBy { get; set; }
    public Guid? SourceDocId { get; set; }
}
