using System.Text.Json;

namespace AitoMonitoring.Infrastructure.Persistence;

// =====================================================================================
// NỀN PHÂN TÍCH – DỰ BÁO DÙNG CHUNG (schema "fc", migration FC_001 – G1-DOT1/03_THIET-KE-NEN; chủ dự án duyệt 28/11/2026).
// F1 hồ sơ công trình · F2 vai trò chuỗi · F3 nhập định kỳ (qua chuỗi tiếp nhận hiện có) · F4 kỳ đo trắc địa · F5 nhật ký tải – thi công ·
// F6 sổ mô hình / kịch bản / lần dự báo BẤT BIẾN · F7 tác vụ nền. Không lưu số đo ở đây (số đo nằm ở ClickHouse qua lô tiếp nhận).
// Không xóa cứng: Thùng rác (deleted_at). Phiên bản: dòng cũ có superseded_at, không UPDATE nội dung.
// =====================================================================================

public static class StructureKinds
{
    public const string DamGravity = "DAM_GRAVITY", DamRcc = "DAM_RCC", DamArch = "DAM_ARCH", DamEarth = "DAM_EARTH", DamRockfill = "DAM_ROCKFILL", DamCfrd = "DAM_CFRD";
    public const string Excavation = "EXCAVATION", Embankment = "EMBANKMENT_SOFT_GROUND", Building = "BUILDING", Industrial = "INDUSTRIAL",
        EquipmentFoundation = "EQUIPMENT_FOUNDATION", Tank = "TANK", Silo = "SILO";
    public static readonly string[] All = [DamGravity, DamRcc, DamArch, DamEarth, DamRockfill, DamCfrd, Excavation, Embankment, Building, Industrial, EquipmentFoundation, Tank, Silo];
}

/// <summary>Vai trò chuỗi (F2) + thứ nguyên bắt buộc của phép đo.</summary>
public static class SeriesRoles
{
    public static readonly IReadOnlyDictionary<string, string> Dimension = new Dictionary<string, string>
    {
        ["SETTLEMENT"] = "length", ["MARK_ELEVATION"] = "length", ["EMBANKMENT_HEIGHT"] = "length", ["EXCAVATION_DEPTH"] = "length",
        ["LOAD"] = "*", ["RESERVOIR_UP"] = "length", ["RESERVOIR_DOWN"] = "length", ["GROUNDWATER"] = "*", ["PORE_PRESSURE"] = "pressure",
        ["HEAD"] = "length", ["AIR_TEMP"] = "temperature", ["CONCRETE_TEMP"] = "temperature", ["RAIN"] = "length", ["BAROMETRIC"] = "pressure",
        ["DISP_X"] = "length", ["DISP_Y"] = "length", ["DISP_Z"] = "length", ["WALL_DISP"] = "length",
    };
}

public static class LoadEventKinds
{
    public const string Fill = "FILL", Hold = "HOLD", Unload = "UNLOAD", Excavate = "EXCAVATE", Support = "SUPPORT", Dewater = "DEWATER", Load = "LOAD";
    public static readonly string[] All = [Fill, Hold, Unload, Excavate, Support, Dewater, Load];
}

/// <summary>F1 – hồ sơ công trình (một dòng mỗi phiên bản; StructureId ổn định qua các phiên bản).</summary>
public sealed class StructureProfile
{
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid VersionId { get; set; }
    public Guid StructureId { get; set; }
    public Guid ProjectId { get; set; }
    public required string Kind { get; set; }
    public required string Name { get; set; }
    /// <summary>Hệ cao độ (vd. "Hòn Dấu – VN-2000"); bắt buộc khai báo để không trộn datum.</summary>
    public string? VerticalDatum { get; set; }
    /// <summary>Mã hệ tọa độ (EPSG hoặc hệ địa phương của GIS).</summary>
    public string? CrsCode { get; set; }
    public required JsonDocument Params { get; set; }
    public int Revision { get; set; } = 1;
    public DateTimeOffset RecordedAt { get; set; }
    public DateTimeOffset? SupersededAt { get; set; }
    public required string CreatedBy { get; set; }
    public required string ChangeReason { get; set; }
}

/// <summary>F2 – vai trò ngữ nghĩa của một phép đo CÓ SẴN (không sửa số liệu). Sign: +1/−1 so với quy ước Platform (lún + xuống).</summary>
public sealed class SeriesRole
{
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid RoleId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid MeasurementId { get; set; }
    public Guid? StructureId { get; set; }
    public required string Role { get; set; }
    public short Sign { get; set; } = 1;
    /// <summary>Mốc tham chiếu đã duyệt (eng.baseline_version) – bắt buộc khi suy lún từ cao độ.</summary>
    public Guid? BaselineId { get; set; }
    /// <summary>Nhóm mốc / mặt cắt / tầng (SP06, ST02).</summary>
    public string? GroupCode { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveTo { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public DateTimeOffset? SupersededAt { get; set; }
    public required string CreatedBy { get; set; }
    public required string ChangeReason { get; set; }
}

/// <summary>F5 – sự kiện tải / thi công (đắp, giữ tải, dỡ tải, đào, chống, hạ nước, tải trọng).</summary>
public sealed class LoadEvent
{
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid EventId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid? StructureId { get; set; }
    public required string Kind { get; set; }
    /// <summary>Null/rỗng = cả công trình; có giá trị = chỉ các điểm này.</summary>
    public Guid[] PointIds { get; set; } = [];
    public DateTimeOffset StartAt { get; set; }
    public DateTimeOffset? EndAt { get; set; }
    public double? Value { get; set; }
    public string? Unit { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public DateTimeOffset? SupersededAt { get; set; }
    public Guid? SupersededBy { get; set; }
    public required string CreatedBy { get; set; }
    public required string ChangeReason { get; set; }
}

/// <summary>F3 – nguồn nhập tay của dự án (một SourceIdentity không cấp cho máy nào; signal source loại DIRECT cho từng phép đo).</summary>
public sealed class ManualSource
{
    public Guid ProjectId { get; set; }
    public Guid SourceIdentityId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>F3 – sửa số liệu nhập tay (QĐ-G1-03): mẫu mới "#rN" thay mẫu cũ; giá trị cũ vẫn còn trong ClickHouse để truy vết.</summary>
public sealed class ManualCorrection
{
    public Guid CorrectionId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid MeasurementId { get; set; }
    public DateTimeOffset MeasuredAt { get; set; }
    public required string OldSourceSampleId { get; set; }
    public required string NewSourceSampleId { get; set; }
    public required string Reason { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>F4 – kỳ đo trắc địa: siêu dữ liệu bình sai (σ, ổn định mốc, nguồn). Giá trị đo nằm trong lô tiếp nhận BatchId.</summary>
public sealed class SurveyEpoch
{
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid EpochId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid? StructureId { get; set; }
    public DateTimeOffset EpochAt { get; set; }
    public required string Method { get; set; }
    public required string AdjustmentSource { get; set; }
    public string? Software { get; set; }
    public string? ReportSha256 { get; set; }
    public Guid? BatchId { get; set; }
    public required JsonDocument Stats { get; set; }
    public required JsonDocument Points { get; set; }
    public string? Note { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>F6 – phiên bản mô hình BẤT BIẾN (chỉ trường duyệt và deleted_at được cập nhật – trigger).</summary>
public sealed class ModelVersion
{
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid ModelId { get; set; }
    public Guid ProjectId { get; set; }
    public required string Problem { get; set; }
    public required string Algorithm { get; set; }
    public required string AlgorithmVersion { get; set; }
    public Guid MeasurementId { get; set; }
    public DateTimeOffset WindowFrom { get; set; }
    public DateTimeOffset WindowTo { get; set; }
    public Guid? LoadEventId { get; set; }
    public required JsonDocument Params { get; set; }
    public DateTimeOffset DataCutoff { get; set; }
    public required string InputFingerprint { get; set; }
    public required JsonDocument Result { get; set; }
    public JsonDocument? Acceptance { get; set; }
    public required string ValidStatus { get; set; }
    public required string ApprovalStatus { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public string? DecisionNote { get; set; }
}

/// <summary>F6 – kịch bản (bất biến). Đợt 1: HOLD = giữ nguyên tải.</summary>
public sealed class ForecastScenario
{
    public Guid ScenarioId { get; set; }
    public Guid ProjectId { get; set; }
    public required string Kind { get; set; }
    public required JsonDocument Inputs { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>F6 – lần dự báo BẤT BIẾN (chỉ xác nhận U và deleted_at được cập nhật – trigger).</summary>
public sealed class ForecastRun
{
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid RunId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid ModelId { get; set; }
    public Guid? ScenarioId { get; set; }
    public DateTimeOffset OriginAt { get; set; }
    public double HorizonDays { get; set; }
    public required string Status { get; set; }
    public required JsonDocument Series { get; set; }
    public required JsonDocument Outputs { get; set; }
    public required JsonDocument Warnings { get; set; }
    public string? UConfirmedBy { get; set; }
    public DateTimeOffset? UConfirmedAt { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>F7 – tác vụ nền (không chặn giao diện; tiến độ; hủy).</summary>
public sealed class ForecastJob
{
    public Guid JobId { get; set; }
    public Guid ProjectId { get; set; }
    public required string Kind { get; set; }
    public required JsonDocument Payload { get; set; }
    public required string Status { get; set; }
    public double Progress { get; set; }
    public bool CancelRequested { get; set; }
    public DateTimeOffset? LeasedUntil { get; set; }
    public string? Error { get; set; }
    public Guid? ResultId { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
}

/// <summary>
/// Thuộc tính hình học của điểm cho phân tích không gian (FC_002, 28/11/2026): tọa độ phẳng x/y (m, hệ CrsCode), cao độ z (m – cao độ đầu đo / mốc),
/// mặt cắt, khoảng cách tới mép hố đào hoặc trục đập (m, có dấu), lý trình, vùng (thân / nền / vai…). Phiên bản: dòng cũ có superseded_at.
/// </summary>
public sealed class PointAttr
{
    public Guid AttrId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid PointId { get; set; }
    public double? X { get; set; }
    public double? Y { get; set; }
    public double? Z { get; set; }
    public string? CrsCode { get; set; }
    public string? SectionCode { get; set; }
    public double? OffsetM { get; set; }
    public string? Chainage { get; set; }
    public string? Zone { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public DateTimeOffset? SupersededAt { get; set; }
    public required string CreatedBy { get; set; }
    public required string ChangeReason { get; set; }
}
