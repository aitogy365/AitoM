using System.Globalization;
using System.Text.RegularExpressions;

namespace AitoGSM.Domain.Drawing;

/// <summary>
/// DH-1 (bộ bản vẽ Đồ họa 16/12/2026 – trang 23): một dự án = một bộ bản vẽ gồm Tổng mặt bằng (TMB) · Mặt cắt dọc theo tuyến quan trắc (MCD) ·
/// Mặt cắt ngang theo lý trình (MCN). Lý trình viết «0+072» (km + mét). Đường cắt trên TMB TỰ SINH từ tuyến + lý trình (không vẽ tay).
/// </summary>
public static partial class DrawingSet
{
    public const string Plan = "TMB", Longitudinal = "MCD", Cross = "MCN";
    public static bool IsGroup(string? g) => g is Plan or Longitudinal or Cross;
    private static int GroupOrder(string g) => g switch { Plan => 0, Longitudinal => 1, _ => 2 };

    [GeneratedRegex(@"^\s*(?:km)?\s*(\d+)\s*\+\s*(\d+(?:[.,]\d+)?)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex ChainageRx();

    /// <summary>«0+072» → 72 m; «1+250.5» → 1 250,5 m; sai dạng → null.</summary>
    public static double? ParseChainage(string? s)
    {
        if (s is null) return null;
        var m = ChainageRx().Match(s);
        if (!m.Success) return null;
        return int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 1000
            + double.Parse(m.Groups[2].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
    }

    /// <summary>72 → «0+072»; 1 250,5 → «1+250.5».</summary>
    public static string FormatChainage(double m)
    {
        var km = (int)Math.Floor(m / 1000);
        var rest = m - km * 1000;
        var r = Math.Round(rest, 3);
        var whole = Math.Abs(r - Math.Round(r)) < 1e-9;
        return $"{km}+{(whole ? ((int)Math.Round(r)).ToString("000", CultureInfo.InvariantCulture) : r.ToString("000.###", CultureInfo.InvariantCulture))}";
    }

    public record SheetKey(string Code, string Group, double? ChainageM, int? SortOrder);

    /// <summary>Thứ tự cây: nhóm (TMB → MCD → MCN), rồi lý trình, rồi thứ tự tay, rồi mã.</summary>
    public static IEnumerable<T> Order<T>(IEnumerable<T> sheets) where T : SheetKey =>
        sheets.OrderBy(s => GroupOrder(s.Group)).ThenBy(s => s.ChainageM ?? double.MaxValue).ThenBy(s => s.SortOrder ?? int.MaxValue)
              .ThenBy(s => s.Code, StringComparer.OrdinalIgnoreCase);

    public readonly record struct Pt(double X, double Y);
    public readonly record struct Section(Pt A, Pt B, Pt Center);

    /// <summary>
    /// Đường cắt tại <paramref name="chainage"/> trên tuyến (đa tuyến tọa độ TMB, lý trình đầu tuyến = <paramref name="origin"/>): đoạn vuông góc với tuyến
    /// tại điểm đó, dài 2 × <paramref name="halfWidth"/>. Ngoài phạm vi tuyến → null.
    /// </summary>
    public static Section? SectionLine(IReadOnlyList<(double X, double Y)> line, double origin, double chainage, double halfWidth)
    {
        var d = chainage - origin;
        if (line.Count < 2 || d < 0) return null;
        for (var i = 1; i < line.Count; i++)
        {
            var (x0, y0) = line[i - 1]; var (x1, y1) = line[i];
            var len = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
            if (len <= 0) continue;
            if (d <= len + 1e-9)
            {
                var t = d / len;
                var c = new Pt(x0 + t * (x1 - x0), y0 + t * (y1 - y0));
                var (nx, ny) = (-(y1 - y0) / len, (x1 - x0) / len); // pháp tuyến trái
                return new Section(new Pt(c.X + nx * halfWidth, c.Y + ny * halfWidth), new Pt(c.X - nx * halfWidth, c.Y - ny * halfWidth), c);
            }
            d -= len;
        }
        return null;
    }

    // ---- GD-v3 7.1 (hồ sơ Đồ họa 16/12/2026): cảm biến trên bản vẽ + số cảnh báo theo bản vẽ (cây «Chỉ bản vẽ có cảnh báo», huy hiệu Đỏ n / Vàng n)
    /// <summary>Vị trí theo hồ sơ tọa độ đã duyệt của một điểm: hệ tọa độ gốc + có kinh/vĩ độ WGS-84 (để đổi sang hệ của bản vẽ).</summary>
    public readonly record struct SurveyPos(Guid PointId, string? SourceCrs, bool HasWgs84);

    /// <summary>
    /// Cảm biến hiện trên bản vẽ (trùng quy tắc GET …/sensors): vị trí đặt tay ∪ (mặt bằng có hệ tọa độ: điểm có hồ sơ tọa độ cùng hệ, hoặc có WGS-84 để đổi hệ).
    /// Mặt cắt / mặt bằng chưa khai báo hệ: chỉ vị trí đặt tay.
    /// </summary>
    public static HashSet<Guid> PointsOnSheet(string kind, string? crsId, IEnumerable<Guid> placed, IEnumerable<SurveyPos> survey)
    {
        var set = new HashSet<Guid>(placed);
        if (kind != "PLAN" || string.IsNullOrWhiteSpace(crsId)) return set;
        foreach (var s in survey)
            if (string.Equals(s.SourceCrs, crsId, StringComparison.OrdinalIgnoreCase) || s.HasWgs84) set.Add(s.PointId);
        return set;
    }

    public readonly record struct AlarmTally(int Red, int Orange, int Yellow);

    /// <summary>Đếm cảm biến đang vượt ngưỡng theo cấp cao nhất của mỗi cảm biến (3 Đỏ · 2 Cam · 1 Vàng) – mỗi cảm biến đếm một lần.</summary>
    public static AlarmTally Tally(IEnumerable<Guid> points, IReadOnlyDictionary<Guid, int> rankByPoint)
    {
        int r = 0, o = 0, y = 0;
        foreach (var p in points.Distinct())
        {
            if (!rankByPoint.TryGetValue(p, out var k)) continue;
            if (k >= 3) r++; else if (k == 2) o++; else if (k == 1) y++;
        }
        return new AlarmTally(r, o, y);
    }

    /// <summary>Nhóm suy ra loại bản vẽ: TMB → PLAN (mặt bằng); MCD / MCN → SECTION (mặt cắt).</summary>
    public static string KindOfGroup(string group) => group == Plan ? "PLAN" : "SECTION";
}
