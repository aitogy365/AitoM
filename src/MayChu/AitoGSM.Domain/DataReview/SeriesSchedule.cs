using System.Globalization;

namespace AitoGSM.Domain.DataReview;

/// <summary>
/// GD-v3 3.1 / 3.2 (hồ sơ giao diện v3): số mốc theo LỊCH ĐO của một cảm biến trong khoảng xem.
/// «Mẫu hợp lệ 718 / 720 – 1 thiếu · 1 nghi vấn»: 720 = số mốc theo chu kỳ đo (30 ngày × 24 giờ), thiếu = mốc không có số đo,
/// nghi vấn = số đo đánh dấu nghi vấn (không vào thống kê). Logic thuần để test đơn vị.
/// </summary>
public static class SeriesSchedule
{
    /// <summary>Khoảng tối đa của một lần xem / xuất (hồ sơ v3 – 3.1, mục 41: «tối đa 10 năm»).</summary>
    public static readonly TimeSpan MaxRange = TimeSpan.FromDays(3653);

    /// <summary>
    /// Số mốc đo dự kiến trong [from, to): chỉ tính đến <paramref name="now"/> (mốc tương lai chưa đến hạn) và từ lúc cảm biến bắt đầu được nối
    /// (<paramref name="activeFrom"/>, null = không rõ → tính từ đầu khoảng). Chu kỳ ≤ 0 → 0.
    /// </summary>
    public static int Expected(DateTimeOffset from, DateTimeOffset to, int cycleSeconds, DateTimeOffset now, DateTimeOffset? activeFrom = null)
    {
        if (cycleSeconds <= 0) return 0;
        var a = activeFrom is { } af && af > from ? af : from;
        var b = to < now ? to : now;
        if (b <= a) return 0;
        var n = Math.Floor((b - a).TotalSeconds / cycleSeconds);
        return n >= int.MaxValue ? int.MaxValue : (int)n;
    }

    /// <summary>Mốc thiếu = dự kiến − số đo đã nhận (mọi chất lượng); không âm (thiết bị đo dày hơn lịch thì không thiếu).</summary>
    public static int Missing(int expected, int received) => Math.Max(0, expected - received);

    /// <summary>
    /// «Số đọc gốc và hệ số hiệu chuẩn» (3.2 – 42): chuỗi hệ số dùng tại thời điểm đo, vd. «CAL-0915: G=-0.1956; K=0.0012 · R0=2556.3 digit · T0=19.4 °C».
    /// Số ghi dấu chấm thập phân (tệp cho phần mềm khác đọc được), giữ thứ tự hệ số như chứng chỉ.
    /// </summary>
    public static string CalibrationText(string? certificateNo, IEnumerable<KeyValuePair<string, double>> coefficients, double? r0Digit, double? t0Celsius)
    {
        static string N(double v) => v.ToString("0.##########", CultureInfo.InvariantCulture);
        var parts = new List<string>();
        var k = string.Join("; ", coefficients.Select(c => $"{c.Key}={N(c.Value)}"));
        if (!string.IsNullOrWhiteSpace(certificateNo) || k.Length > 0)
            parts.Add(string.IsNullOrWhiteSpace(certificateNo) ? k : k.Length > 0 ? $"{certificateNo.Trim()}: {k}" : certificateNo.Trim());
        if (r0Digit is { } r0) parts.Add($"R0={N(r0)} digit");
        if (t0Celsius is { } t0) parts.Add($"T0={N(t0)} °C");
        return string.Join(" · ", parts);
    }
}
