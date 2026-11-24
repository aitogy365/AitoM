using System.Text.Json;

namespace AitoMonitoring.Infrastructure.Persistence;

// =====================================================================================
// GIS-W1 – Nền dữ liệu không gian (QĐ-GIS-01…05, GIS-R01…R04 đã duyệt 23/11/2026). Căn cứ DMD-R01 §12, ICD-R01-07 §5,
// GIS_CORE R01 (GIS-D02/D03/D04), GIS-R03 (Layer/GeometryVersion/ImportBatch là hợp đồng logic).
// Tọa độ NGUỒN bất biến; vị trí WGS84 (EPSG:4326) suy ra bằng PostGIS/PROJ khi đủ căn cứ, kèm ghi chú phép chuyển.
// Cao độ kỹ thuật (theo mốc) ≠ độ cao ellipsoid – lưu kèm loại và mốc. Mọi bản cần duyệt (DRAFT → APPROVED | REJECTED).
// =====================================================================================

/// <summary>Hệ tọa độ địa phương không có mã EPSG (vd. VN-2000 TM-3 theo kinh tuyến trục tỉnh). Chỉ dùng khi ĐÃ DUYỆT.</summary>
public sealed class LocalCrs
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    /// <summary>Định nghĩa PROJ đầy đủ (gồm phép chuyển datum về WGS84) – do kỹ sư trắc địa cung cấp, không do hệ thống tự đặt.</summary>
    public required string ProjDefinition { get; set; }
    public required string SourceDoc { get; set; }
    /// <summary>Kết quả kiểm chứng trên điểm khống chế ĐỘC LẬP (không phải điểm xây tham số).</summary>
    public string? VerificationNote { get; set; }
    public required string Status { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
}

/// <summary>Một phiên bản vị trí của Project / Station / Point (GIS-D02: mỗi đối tượng một neo kỹ thuật hiệu lực).</summary>
public sealed class GeometryVersion
{
    public Guid GeometryId { get; set; }
    public Guid ProjectId { get; set; }
    /// <summary>PROJECT / STATION / POINT.</summary>
    public required string ObjectKind { get; set; }
    public Guid ObjectId { get; set; }
    /// <summary>geometryStatus (GISR01-ICD-008): DESIGN (thiết kế) / AS_BUILT (hoàn công – cần biên bản). Không gộp hai loại.</summary>
    public required string Kind { get; set; }
    /// <summary>"EPSG:6956" hoặc "LOCAL:&lt;mã&gt;".</summary>
    public required string SourceCrs { get; set; }
    /// <summary>Hệ phẳng: Đông (E); hệ địa lý: kinh độ.</summary>
    public double SourceEast { get; set; }
    /// <summary>Hệ phẳng: Bắc (N) – trong hồ sơ trắc địa VN thường ghi là X; hệ địa lý: vĩ độ.</summary>
    public double SourceNorth { get; set; }
    public double? Elevation { get; set; }
    /// <summary>ENGINEERING (cao độ kỹ thuật theo mốc) / ELLIPSOIDAL (độ cao ellipsoid).</summary>
    public string? ElevationType { get; set; }
    public string? VerticalDatum { get; set; }
    public double? AccuracyM { get; set; }
    /// <summary>surveyMethod / sourceType (GISR03-ICD-007): GNSS_RTK, GNSS_STATIC, TOTAL_STATION, DESIGN_DRAWING, …</summary>
    public required string Method { get; set; }
    /// <summary>Tài liệu chứng cứ (evidenceId/sourceDocument).</summary>
    public required string SourceDoc { get; set; }
    public DateTimeOffset? SourceDate { get; set; }
    /// <summary>Datum mặt bằng của CRS nguồn – đọc từ định nghĩa PROJ tại lúc nhập (GISR05-ICD-004).</summary>
    public string? HorizontalDatum { get; set; }
    public double? Wgs84Lon { get; set; }
    public double? Wgs84Lat { get; set; }
    /// <summary>Phép chuyển đã dùng hoặc lý do không chuyển được.</summary>
    public string? TransformNote { get; set; }
    /// <summary>Phiên bản bộ chuyển (PostGIS/PROJ/định nghĩa CRS) – transformRevision (GISR05-ICD-004).</summary>
    public string? TransformRevision { get; set; }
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
    public Guid? ImportBatchId { get; set; }
}

/// <summary>Vị trí đầu đo trong hố khoan (REQ-PNT-009/010): chiều sâu dọc hố (MD), cao độ đầu đo khi có mốc; hố nghiêng không suy Z.</summary>
public sealed class DepthPosition
{
    public Guid DepthId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid PointId { get; set; }
    public Guid SensorId { get; set; }
    public Guid? ElementId { get; set; }
    public double MeasuredDepthM { get; set; }
    public double? TipElevationM { get; set; }
    public string? VerticalDatum { get; set; }
    public bool Inclined { get; set; }
    public required string SourceDoc { get; set; }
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

/// <summary>Lô nhập dữ liệu không gian (GIS-R03 SRS-017…027): lưu tệp gốc → xem trước từng dòng → xác nhận tạo bản NHÁP.</summary>
public sealed class GeoImportBatch
{
    public Guid BatchId { get; set; }
    public Guid ProjectId { get; set; }
    /// <summary>CSV / GEOJSON.</summary>
    public required string Format { get; set; }
    public required string FileName { get; set; }
    public required byte[] Content { get; set; }
    public required string Sha256 { get; set; }
    /// <summary>PREVIEW / CONFIRMED / DISCARDED.</summary>
    public required string Status { get; set; }
    public required JsonDocument Preview { get; set; }
    public int RowCount { get; set; }
    public int ErrorCount { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? ConfirmedBy { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
}
