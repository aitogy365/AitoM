using System.Text.Json;

namespace AitoMonitoring.Infrastructure.Persistence;

// =====================================================================================
// G3 – Lõi tính toán kỹ thuật (QĐ-G3-01…05, chủ dự án duyệt 23/11/2026). Căn cứ ICD-R01-05 §2, SRS Ch.06–07, SENSOR_ENGINE_R01.
// Calibration, Zero, Baseline, Formula là đối tượng ĐỘC LẬP, có hiệu lực theo thời gian + recorded time, trạng thái phê duyệt.
// Trạng thái: DRAFT → APPROVED | REJECTED. Chỉ bản APPROVED chưa bị thay (superseded_at null) được engine dùng.
// =====================================================================================

public static class ApprovalStatuses
{
    public const string Draft = "DRAFT";
    public const string Approved = "APPROVED";
    public const string Rejected = "REJECTED";
}

/// <summary>Hồ sơ model cảm biến có tài liệu nguồn (Menu 06). Mức xác minh 1–4 theo SENSOR_ENGINE §10.</summary>
public sealed class SensorProfile
{
    public required string Code { get; set; }
    public required string Manufacturer { get; set; }
    public required string ModelCode { get; set; }
    public required string SensorGroup { get; set; }
    public required string[] AllowedMethods { get; set; }
    public required string SourceDoc { get; set; }
    public int VerificationLevel { get; set; }
    public required string Status { get; set; }
    public string? Notes { get; set; }
}

/// <summary>Hiệu chuẩn theo SERIAL từ chứng chỉ (REQ-ENG-004). Hệ số không mặc định theo model.</summary>
public sealed class CalibrationVersion
{
    /// <summary>Tín hiệu của cảm biến nhiều tín hiệu (MeasurementElement: trục A/B, điểm P1…) – null = cảm biến một tín hiệu.</summary>
    public Guid? ElementId { get; set; }
    public Guid CalibrationId { get; set; }
    public Guid SensorId { get; set; }
    public required string CertificateNo { get; set; }
    public required JsonDocument Coefficients { get; set; }
    /// <summary>Đơn vị đầu ra trên mỗi digit theo chứng chỉ (kPa, MPa, mm…).</summary>
    public required string OutputUnit { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveTo { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public DateTimeOffset? SupersededAt { get; set; }
    public required string Status { get; set; }
    public required string CreatedBy { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public string? Note { get; set; }
    public byte[]? CertificateFile { get; set; }
    public string? CertificateFileName { get; set; }
    public string? CertificateSha256 { get; set; }
    /// <summary>QĐ-SE-02 / SE-SRS-019: đơn vị từng hệ số, vd. {"G":"kPa/digit","K":"kPa/°C"} (tùy chọn, ghi để truy vết).</summary>
    public JsonDocument? CoefficientUnits { get; set; }
}

/// <summary>Số đọc zero/ban đầu (REQ-ENG-006) – có thời điểm, phương pháp, người duyệt; không tự lấy mẫu đầu tiên.</summary>
public sealed class ZeroReadingVersion
{
    /// <summary>Tín hiệu của cảm biến nhiều tín hiệu (MeasurementElement: trục A/B, điểm P1…) – null = cảm biến một tín hiệu.</summary>
    public Guid? ElementId { get; set; }
    public Guid ZeroId { get; set; }
    public Guid SensorId { get; set; }
    public double R0Digit { get; set; }
    public double? T0Celsius { get; set; }
    /// <summary>SE-ICD-005: FACTORY (số đọc nhà máy) hoặc FIELD (zero hiện trường sau lắp đặt).</summary>
    public string ZeroKind { get; set; } = "FIELD";
    /// <summary>QĐ-SE-03: khí áp S0 tại thời điểm lấy zero (đơn vị BarometerUnit) – cần cho chế độ UNVENTED_DELTA.</summary>
    public double? BarometerAtZero { get; set; }
    public string? BarometerUnit { get; set; }
    public DateTimeOffset ReadAt { get; set; }
    public required string Method { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveTo { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public DateTimeOffset? SupersededAt { get; set; }
    public required string Status { get; set; }
    public required string CreatedBy { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public string? Note { get; set; }
}

/// <summary>Baseline của phép đo (REQ-ENG-007) – KHÁC zero và calibration; đợt 1 chỉ lưu/duyệt, chưa dùng trong tính toán.</summary>
public sealed class BaselineVersion
{
    public Guid BaselineId { get; set; }
    public Guid MeasurementId { get; set; }
    public double Value { get; set; }
    public required string Unit { get; set; }
    public DateTimeOffset PeriodFrom { get; set; }
    public DateTimeOffset PeriodTo { get; set; }
    public required string Method { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveTo { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public DateTimeOffset? SupersededAt { get; set; }
    public required string Status { get; set; }
    public required string CreatedBy { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public string? Note { get; set; }
}

/// <summary>Công thức cho MỘT phép đo đầu ra: phương pháp trong thư viện + cảm biến (lấy hiệu chuẩn/zero) + phép đo đầu vào + tham số có nguồn.</summary>
public sealed class FormulaVersion
{
    /// <summary>Tín hiệu của cảm biến nhiều tín hiệu (MeasurementElement: trục A/B, điểm P1…) – null = cảm biến một tín hiệu.</summary>
    public Guid? ElementId { get; set; }
    public Guid FormulaId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid OutputMeasurementId { get; set; }
    public Guid SensorId { get; set; }
    public required string Method { get; set; }
    public Guid FrequencyMeasurementId { get; set; }
    public Guid? TemperatureMeasurementId { get; set; }
    public required JsonDocument Parameters { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveTo { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public DateTimeOffset? SupersededAt { get; set; }
    public int Revision { get; set; } = 1;
    public required string Status { get; set; }
    public required string CreatedBy { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public string? Note { get; set; }
}

/// <summary>Một lần tính (ICD-05 §7): AUTO (mẫu mới) hoặc RECALC (tính lại có lý do). Kết quả cũ không bị ghi đè.</summary>
public sealed class CalculationRun
{
    public Guid RunId { get; set; }
    public Guid FormulaId { get; set; }
    public Guid ProjectId { get; set; }
    public required string Kind { get; set; }
    public DateTimeOffset? FromTime { get; set; }
    public DateTimeOffset? ToTime { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public required string Status { get; set; }
    public int InputCount { get; set; }
    public int ResultCount { get; set; }
    public int UnavailableCount { get; set; }
    public required string EngineVersion { get; set; }
    public string? RequestedBy { get; set; }
    public string? Reason { get; set; }
    public string? Error { get; set; }
}

/// <summary>Mốc persisted_at đã xử lý của raw đầu vào cho mỗi công thức (worker AUTO).</summary>
public sealed class FormulaWatermark
{
    public Guid FormulaId { get; set; }
    public DateTimeOffset LastPersistedAt { get; set; }
}
