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

    // ---- DH-1 (bộ bản vẽ Đồ họa 16/12/2026 – trang 23): nhóm, tuyến, thuộc tính mặt cắt, thứ tự trong bộ
    /// <summary>TMB (tổng mặt bằng) · MCD (mặt cắt dọc theo tuyến) · MCN (mặt cắt ngang theo lý trình); null = theo Kind (PLAN → TMB, SECTION → MCN).</summary>
    public string? Group { get; set; }
    /// <summary>Mã bản vẽ trong bộ (vd. TMB-01, MCD-T1, MC-2).</summary>
    public string? Code { get; set; }
    /// <summary>Tuyến quan trắc: MCD gắn 1 tuyến; MCN gắn tuyến + lý trình.</summary>
    public Guid? LineId { get; set; }
    public double? ChainageM { get; set; }
    /// <summary>Khối / đoạn công trình (vd. «Khối B»).</summary>
    public string? Block { get; set; }
    /// <summary>Hướng nhìn: DOWNSTREAM (nhìn về hạ lưu) · UPSTREAM · LEFT · RIGHT.</summary>
    public string? ViewDir { get; set; }
    /// <summary>Tỷ lệ ngang / đứng (mẫu số, vd. 1000 và 500 = phóng đứng 2 lần).</summary>
    public double? ScaleH { get; set; }
    public double? ScaleV { get; set; }
    /// <summary>Gốc trục x của mặt cắt (m – lý trình / khoảng cách tại x = 0).</summary>
    public double? XOriginM { get; set; }
    public int? SortOrder { get; set; }

    // ---- GD-v3 7.4 («Lưu và gửi duyệt»): thuộc tính bản vẽ sửa trên màn hình Đồ họa → bản chờ duyệt, người thứ hai duyệt (TwoPersonRule + ApprovalFlow)
    /// <summary>Thuộc tính đang chờ duyệt (JSON DrawingMetaIn – không gồm nắn ảnh); áp vào bản vẽ khi duyệt. null = không có bản chờ.</summary>
    public string? PendingMeta { get; set; }
    /// <summary>PENDING (chờ duyệt) · APPROVED · REJECTED – theo ApprovalFlow; null = chưa từng gửi duyệt.</summary>
    public string? MetaStatus { get; set; }
    public string? MetaSubmittedBy { get; set; }
    public DateTimeOffset? MetaSubmittedAt { get; set; }
    public string? MetaDecidedBy { get; set; }
    public DateTimeOffset? MetaDecidedAt { get; set; }
    public string? MetaRejectReason { get; set; }
}

/// <summary>
/// DH-1: tuyến quan trắc (mã, tên, mô tả, hình học trên Tổng mặt bằng – tọa độ mét của bản vẽ TMB). Mặt cắt dọc gắn 1 tuyến; mặt cắt ngang gắn
/// tuyến + lý trình → đường cắt trên TMB TỰ SINH (không vẽ tay), đồng bộ khi thêm / xóa mặt cắt.
/// </summary>
public sealed class MonitoringLine
{
    public Guid LineId { get; set; }
    public Guid ProjectId { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    /// <summary>Đa tuyến JSON [[x,y],…] theo tọa độ bản vẽ TMB.</summary>
    public required string Geometry { get; set; }
    /// <summary>Lý trình tại điểm đầu tuyến (m).</summary>
    public double ChainageOrigin { get; set; }
    /// <summary>Nửa bề rộng đường cắt vẽ trên TMB (m).</summary>
    public double SectionHalfWidth { get; set; } = 30;
    public Guid? PlanDrawingId { get; set; }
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
