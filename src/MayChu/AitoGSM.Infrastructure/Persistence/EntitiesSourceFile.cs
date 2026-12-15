namespace AitoGSM.Infrastructure.Persistence;

/// <summary>
/// Kho tệp gốc – Kiến trúc R01 tầng ① (15/12/2026): mọi tệp người dùng đưa vào (CSV / TOA5 / số đo tay, bản vẽ DWG/DXF, ảnh nền) giữ NGUYÊN BẢN theo SHA-256
/// để truy nguồn / dựng lại. Byte nằm trên đĩa (nén gzip, {kho}/{sha[0..2]}/{sha}.gz – không làm phình CSDL); bảng này chỉ giữ thông tin mô tả.
/// </summary>
public sealed class SourceFile
{
    public Guid ProjectId { get; set; }
    public required string Sha256 { get; set; }
    /// <summary>CSV | DRAWING | IMAGE.</summary>
    public required string Kind { get; set; }
    public required string FileName { get; set; }
    public string? Mime { get; set; }
    public long SizeBytes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public required string CreatedBy { get; set; }
}
