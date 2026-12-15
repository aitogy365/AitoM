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
    /// <summary>PLAN (mặt bằng – X Đông, Y Bắc) – SECTION (mặt cắt đập / lỗ khoan – X lý trình, Y cao độ, mét).</summary>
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
    /// <summary>CAD (vector gzip JSON từ DWG/DXF) – IMAGE (ảnh PNG/JPG nền, nắn bằng 2 điểm).</summary>
    public string SourceType { get; set; } = "CAD";
    /// <summary>Kiểu ảnh (image/png, image/jpeg…) khi SourceType = IMAGE.</summary>
    public string? ImageMime { get; set; }
    /// <summary>Nắn ảnh 2 điểm (JSON {px1,py1,x1,y1,px2,py2,x2,y2}: điểm ảnh → tọa độ mét) – ảnh: bắt buộc (mặc định 1 px = 1 m).</summary>
    public string? Georef { get; set; }
    /// <summary>Vẽ thêm trên web (JSON danh sách đường / vùng / chữ, tọa độ mét) – chỉ AITOGY sửa.</summary>
    public string? Markup { get; set; }
    /// <summary>CAD: vector gzip JSON; IMAGE: nguyên byte ảnh.</summary>
    public required byte[] Vector { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>
/// Vị trí cảm biến (điểm đo) đặt bằng kéo thả trên MỘT bản vẽ – ưu tiên hơn vị trí tính từ hồ sơ tọa độ. Bắt buộc cho mặt cắt (lý trình, cao độ)
/// và bản vẽ chưa có hệ tọa độ. Xóa bản vẽ / điểm thì xóa theo.
/// </summary>
public sealed class DrawingPlacement
{
    public Guid DrawingId { get; set; }
    public Guid PointId { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public required string UpdatedBy { get; set; }
}
