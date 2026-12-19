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
}
