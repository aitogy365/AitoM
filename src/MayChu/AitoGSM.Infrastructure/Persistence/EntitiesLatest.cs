namespace AitoGSM.Infrastructure.Persistence;

/// <summary>
/// Tầng ③ «giá trị hiện thời» (Kiến trúc tổng thể R01, 15/12/2026): mỗi phép đo MỘT dòng – giá trị mới nhất, đơn vị, chất lượng, thời điểm.
/// Tổng quan, Bản đồ, Đồ họa, 3D, nhấn F5 đọc bảng nhỏ này thay vì quét kho chuỗi thời gian. Dựng lại được hoàn toàn từ kho gốc
/// (bảng phái sinh – không phải nguồn sự thật). Ghi bằng UPSERT "chỉ khi mới hơn hoặc bằng" nên tính lại / gửi bù không làm lùi giá trị.
/// </summary>
public sealed class LatestValue
{
    public Guid MeasurementId { get; set; }
    public Guid ProjectId { get; set; }
    /// <summary>RAW = số đo gốc (ClickHouse raw_reading), ENG = giá trị kỹ thuật (engineering_result).</summary>
    public required string Source { get; set; }
    public double? Value { get; set; }
    public string? Text { get; set; }
    public string? Unit { get; set; }
    public string? Quality { get; set; }
    public DateTimeOffset MeasuredAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
