using System.Globalization;

namespace AitoGSM.Infrastructure.TimeSeries;

/// <summary>
/// QM-04 (21/12/2026, quy mô 1000 cảm biến): đọc số đo theo THỜI ĐIỂM LƯU (raw_reading.persisted_at / engineering_result.computed_at) mà không quét toàn lịch sử.
/// Hai bảng phân vùng theo tháng của measured_at và sắp theo (project_id, measurement_id, measured_at…) – lọc riêng persisted_at/computed_at thì ClickHouse
/// phải đọc mọi phân vùng. Ngoài chỉ mục minmax (co-so-du-lieu/clickhouse/005, 006), truy vấn thêm cận dưới measured_at để cắt phân vùng:
/// <list type="bullet">
/// <item>cận = (mốc «đến») − <see cref="Window"/> (35 ngày – dài hơn một tháng phân vùng, đủ cho trễ truyền/gom lô thông thường);</item>
/// <item>số đo GỬI BÙ / TÍNH LẠI có measured_at cũ hơn cửa sổ KHÔNG bị bỏ sót: cận lùi về measured_at nhỏ nhất của các số đo «về muộn» đó, lấy bằng một truy vấn con
/// vô hướng cùng điều kiện thời điểm lưu (ClickHouse tính truy vấn con trước, dùng kết quả như hằng số để cắt phân vùng). Truy vấn con chỉ đọc phân vùng cũ
/// hơn cửa sổ và nhờ chỉ mục minmax chỉ đọc các khối có số đo mới lưu – bình thường không có dòng nào → cận giữ 35 ngày.</item>
/// </list>
/// Kết quả luôn ĐÚNG BẰNG truy vấn không cận (tập số đo theo thời điểm lưu không đổi), chỉ khác lượng dữ liệu phải đọc.
/// </summary>
public static class ArrivalWindow
{
    public static readonly TimeSpan Window = TimeSpan.FromDays(35);

    /// <summary>Tham số {lo}: mốc «đến» − 35 ngày.</summary>
    public static string Lo(DateTimeOffset upTo) => (upTo.UtcDateTime - Window).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);

    /// <summary>
    /// Điều kiện cận dưới measured_at cho truy vấn đọc <paramref name="table"/> theo <paramref name="arrivalFilter"/> (điều kiện thời điểm lưu + phép đo,
    /// KHÔNG chứa cận measured_at). Tham số <c>{lo:DateTime64(3, 'UTC')}</c> do lớp gọi truyền (<see cref="Lo"/>).
    /// </summary>
    public static string Bound(string table, string arrivalFilter) =>
        $"measured_at >= (SELECT ifNull(minOrNull(measured_at), {{lo:DateTime64(3, 'UTC')}}) FROM {table} WHERE {arrivalFilter} AND measured_at < {{lo:DateTime64(3, 'UTC')}})";
}
