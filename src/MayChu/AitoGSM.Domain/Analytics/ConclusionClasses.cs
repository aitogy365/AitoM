namespace AitoGSM.Domain.Analytics;

/// <summary>
/// GD-v3 3.3 – quyết định chủ dự án 20/12/2026: kỹ sư BẤM CHỌN TAY 1 trong 4 loại cho kết luận của một phiên phân tích
/// (Lỗi thiết bị / Dao động bình thường / Cần xác minh / Ứng xử thật); hệ thống chỉ đề xuất, lưu người chọn + thời điểm.
/// Khác <see cref="Classifications"/> (kết luận từng nghi vấn tính từ bằng chứng – ALG-15, giữ nguyên làm căn cứ).
/// </summary>
public static class ConclusionClasses
{
    public const string LoiThietBi = "LOI_THIET_BI";
    public const string DaoDongBinhThuong = "DAO_DONG_BINH_THUONG";
    public const string CanXacMinh = "CAN_XAC_MINH";
    public const string UngXuThat = "UNG_XU_THAT";

    /// <summary>Thứ tự đúng như 4 nút trên màn hình.</summary>
    public static readonly string[] All = [LoiThietBi, DaoDongBinhThuong, CanXacMinh, UngXuThat];

    public static bool IsValid(string? code) => code is not null && Array.IndexOf(All, code) >= 0;

    /// <summary>Lời ghi chú kèm (tùy chọn) tối đa 1000 ký tự; khoảng trắng → null.</summary>
    public static string? CleanNote(string? note) => string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(1000, note.Trim().Length)];
}
