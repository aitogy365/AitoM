namespace AitoGSM.Domain.Drawing;

/// <summary>
/// DH-3 (bộ bản vẽ Đồ họa 16/12/2026 – 7.5 «In»): in PDF CẢ BỘ bản vẽ. Mỗi tờ một trang khổ ngang (A3 mặc định), lề 10 mm,
/// khung bản vẽ + khung tên cao 18 mm ở đáy (tên bản vẽ, mã, dự án · tỷ lệ, loại, số tờ, ngày). Đơn vị mm.
/// </summary>
public static class DrawingPrint
{
    public const double MarginMm = 10, TitleBlockMm = 18;
    public sealed record Box(double X, double Y, double W, double H);
    public sealed record PageLayout(double PageW, double PageH, Box Frame, Box TitleBlock);
    public sealed record Title(IReadOnlyList<string> Left, IReadOnlyList<string> Right);

    private static readonly Dictionary<string, (double W, double H)> Papers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A4"] = (297, 210), ["A3"] = (420, 297), ["A2"] = (594, 420), ["A1"] = (841, 594),
    };

    public static PageLayout Layout(string paper)
    {
        var (w, h) = Papers.TryGetValue(paper ?? "", out var p) ? p : Papers["A3"];
        var frame = new Box(MarginMm, MarginMm, w - 2 * MarginMm, h - 2 * MarginMm - TitleBlockMm);
        return new PageLayout(w, h, frame, new Box(MarginMm, frame.Y + frame.H, frame.W, TitleBlockMm));
    }

    /// <summary>Ảnh giữ tỷ lệ, lớn nhất vừa khung, căn giữa.</summary>
    public static Box FitImage(Box frame, int pxW, int pxH)
    {
        var k = Math.Min(frame.W / Math.Max(1, pxW), frame.H / Math.Max(1, pxH));
        double w = pxW * k, h = pxH * k;
        return new Box(frame.X + (frame.W - w) / 2, frame.Y + (frame.H - h) / 2, w, h);
    }

    public static Title TitleLines(string name, string? code, string project, string? scale, string kind, DateTimeOffset at, int page, int pages) => new(
        [name, string.Join(" · ", new[] { code, project }.Where(s => !string.IsNullOrWhiteSpace(s)))],
        [string.Join(" · ", new[] { string.IsNullOrWhiteSpace(scale) ? null : $"Tỷ lệ {scale}", kind }.Where(s => !string.IsNullOrWhiteSpace(s))), $"Tờ {page}/{pages} · {at:dd/MM/yyyy}"]);
}
