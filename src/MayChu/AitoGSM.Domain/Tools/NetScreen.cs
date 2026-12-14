namespace AitoMonitoring.Domain.Tools;

// =====================================================================================================================================
// Kiểm tra điều kiện trước bình sai (chủ dự án 03/12/2026): tách phần lưới đủ điều kiện / không đủ điều kiện, chỉ rõ dòng – bảng – điểm cần sửa
// và nguyên nhân có thể (tên gõ khác, thiếu hướng ngắm, điểm gốc không dùng…). Người dùng XÁC NHẬN thì mới bình sai phần đạt; không thì quay lại sửa.
// =====================================================================================================================================

/// <summary>Vị trí trong bảng nhập: Table = angle | dist | az | coord (mặt bằng); obs | bench (độ cao). Row = chỉ số 0 trong mảng đã gửi lên.</summary>
public sealed record NetRef(string Table, int Row);
/// <param name="Kind">extra-fixed (điểm gốc không có trị đo) | open-part (phần lưới không nối / thiếu gốc) | undetermined (điểm không đủ trị đo)</param>
public sealed record NetIssue(string Kind, List<string> Points, List<NetRef> Refs, string Message, string? Hint);
public sealed record NetScreenResult(int ObsTotal, int ObsKept, int PointsTotal, int PointsKept, int FixedTotal, int FixedKept, List<NetIssue> Issues);

/// <summary>Có phần không đủ điều kiện – cần người dùng xác nhận bình sai phần đạt (API trả 409 kèm danh sách vị trí cần sửa).</summary>
public sealed class NetNeedsConfirmException(NetScreenResult screen) : Exception(Lx.T(
    $"Có {screen.Issues.Count} vấn đề làm một phần lưới không đủ điều kiện bình sai ({screen.ObsTotal - screen.ObsKept} trị đo, {screen.PointsTotal - screen.PointsKept} điểm). Bình sai phần đạt ({screen.ObsKept} trị đo, {screen.PointsKept} điểm) hay quay lại sửa?",
    $"{screen.Issues.Count} issues leave part of the network unfit for adjustment ({screen.ObsTotal - screen.ObsKept} observations, {screen.PointsTotal - screen.PointsKept} points). Adjust the valid part ({screen.ObsKept} observations, {screen.PointsKept} points) or go back and fix?"))
{
    public NetScreenResult Screen { get; } = screen;
}

public static partial class NetHints
{
    /// <summary>Khóa so tên "gần giống": bỏ gạch / khoảng trắng / dấu chấm, không phân biệt hoa-thường, O ≡ 0.</summary>
    public static string Key(string s) => new([.. s.ToUpperInvariant().Where(char.IsLetterOrDigit).Select(c => c == 'O' ? '0' : c)]);

    /// <summary>Tên trong <paramref name="pool"/> gần giống <paramref name="name"/> (khác cách gõ) – tối đa 3.</summary>
    public static List<string> Similar(string name, IEnumerable<string> pool)
    {
        var k = Key(name);
        return k.Length == 0 ? [] : [.. pool.Where(x => x != name && Key(x) == k).Take(3)];
    }
}
