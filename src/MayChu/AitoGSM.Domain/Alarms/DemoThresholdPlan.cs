namespace AitoGSM.Domain.Alarms;

/// <summary>
/// WEB-17 (chủ dự án 21/12/2026: «cài ngưỡng cảnh báo để có nhiều trạng thái khác nhau ở nhiều cảm biến của dự án» giả lập – phục vụ demo
/// và ảnh màn hình trang giới thiệu). Ngưỡng MẪU, KHÔNG phải ngưỡng thiết kế: chỉ dùng cho dự án giả lập (mã bắt đầu «GIALAP»).
/// Mức của mỗi cảm biến chọn ổn định theo mã (chạy lại ra cùng kết quả); giới hạn tính từ khoảng [min, max] thật của cảm biến trong cửa sổ
/// gần đây, nên trạng thái không đổi qua lại dù số liệu giả lập dao động theo chu kỳ nhiệt độ.
/// </summary>
public static class DemoThresholdPlan
{
    public const string Red = "RED", Orange = "ORANGE", Yellow = "YELLOW", Normal = "NORMAL", None = "NONE";

    /// <summary>Chỉ dự án giả lập mới được cài ngưỡng mẫu.</summary>
    public static bool IsSimulatedProject(string projectCode) => projectCode.StartsWith("GIALAP", StringComparison.OrdinalIgnoreCase);

    /// <summary>Mức mẫu của cảm biến theo mã (băm FNV-1a ổn định): ~6 % Đỏ, ~7 % Cam, ~12 % Vàng, ~10 % chưa cài ngưỡng, còn lại bình thường.</summary>
    public static string Category(string measurementCode)
    {
        uint h = 2166136261;
        foreach (var ch in measurementCode) { h ^= ch; h *= 16777619; }
        return (h % 100) switch { < 6 => Red, < 13 => Orange, < 25 => Yellow, < 35 => None, _ => Normal };
    }

    /// <summary>
    /// Ba cấp Vàng / Cam / Đỏ (một phía, «&gt;») sao cho mọi giá trị trong [min, max] rơi đúng vào mức yêu cầu; null với mức «chưa cài ngưỡng».
    /// </summary>
    public static IReadOnlyList<ThresholdLevel>? Levels(string category, double min, double max)
    {
        if (category == None) return null;
        var s = Math.Max(max - min, Math.Max(Math.Max(Math.Abs(min), Math.Abs(max)) * 0.05, 0.01)); // bước an toàn
        var (y, o, r) = category switch
        {
            Red => (min - 3 * s, min - 2 * s, min - s),
            Orange => (min - 2 * s, min - s, max + s),
            Yellow => (min - s, max + s, max + 2 * s),
            Normal => (max + s, max + 2 * s, max + 3 * s),
            _ => throw new ArgumentOutOfRangeException(nameof(category), category, "Mức không hợp lệ"),
        };
        static ThresholdLevel L(string code, int rank, string label, double limit) =>
            new(code, rank, label, ThresholdKinds.Absolute, [new(">", Math.Round(limit, 4))]);
        return [L("YELLOW", 1, "Vàng", y), L("ORANGE", 2, "Cam", o), L("RED", 3, "Đỏ", r)];
    }
}
