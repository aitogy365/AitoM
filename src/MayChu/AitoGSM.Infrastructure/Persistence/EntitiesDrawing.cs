namespace AitoGSM.Infrastructure.Persistence;

/// <summary>
/// Bản vẽ nền cho màn hình Đồ họa kiểu CAD (giai đoạn D, chủ dự án 15/12/2026). Tệp gốc DWG/DXF đổi sang dữ liệu vector gọn (gzip JSON, đơn vị mét,
/// giữ hệ tọa độ của bản vẽ). CrsId: hệ tọa độ (vd. VN-2000 múi 3° kinh tuyến trục 105°30′) để đặt cảm biến từ kinh độ/vĩ độ – null = chưa định vị.
/// Chỉ AITOGY tải lên / xóa (QĐ 15/12/2026); khách hàng xem.
/// </summary>
public sealed class DrawingSheet
{
    public Guid DrawingId { get; set; }
    public Guid ProjectId { get; set; }
    public required string Name { get; set; }
    /// <summary>PLAN (mặt bằng) – SECTION (mặt cắt) làm ở bước sau.</summary>
    public required string Kind { get; set; }
    public required string FileName { get; set; }
    public required string Sha256 { get; set; }
    public string? CrsId { get; set; }
    public double UnitToMetre { get; set; }
    public double MinX { get; set; }
    public double MinY { get; set; }
    public double MaxX { get; set; }
    public double MaxY { get; set; }
    public int ItemCount { get; set; }
    public required byte[] Vector { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}
