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

    /// <summary>
    /// Khung tên. GD-v3 7.5 (hộp In, «Khung tên ghi giờ số đo»): có <paramref name="measuredAt"/> → dòng phải thứ hai ghi «số đo hh:mm dd/MM/yyyy · in hh:mm»
    /// để bản in có giá trị hồ sơ (biết số liệu thuộc thời điểm nào).
    /// </summary>
    public static Title TitleLines(string name, string? code, string project, string? scale, string kind, DateTimeOffset at, int page, int pages, DateTimeOffset? measuredAt = null) => new(
        [name, string.Join(" · ", new[] { code, project }.Where(s => !string.IsNullOrWhiteSpace(s)))],
        [string.Join(" · ", new[] { string.IsNullOrWhiteSpace(scale) ? null : $"Tỷ lệ {scale}", kind }.Where(s => !string.IsNullOrWhiteSpace(s))),
            measuredAt is { } m ? $"Tờ {page}/{pages} · số đo {m.ToOffset(at.Offset):HH:mm dd/MM/yyyy} · in {at:HH:mm}" : $"Tờ {page}/{pages} · {at:dd/MM/yyyy}"]);

    public const double TableRowMm = 4.5, TableHeadMm = 6;
    /// <summary>Bảng cảm biến cuối trang: khung bản vẽ thu lại phía trên, bảng nhiều cột phía dưới (tối đa 35 % chiều cao khung).</summary>
    public sealed record TableLayout(Box Drawing, Box Table, int Cols, int RowsPerCol, int Shown);

    /// <summary>
    /// GD-v3 7.5 (ô «Bảng cảm biến cuối trang»): chia khung thành phần bản vẽ + bảng <paramref name="count"/> dòng. Số cột theo bề rộng khung
    /// (≥ 380 mm: 4 · ≥ 260 mm: 3 · còn lại 2). Không đủ chỗ → hiện <c>Shown</c> dòng đầu (phần còn lại ghi «… và n cảm biến khác»).
    /// </summary>
    public static TableLayout SensorTable(Box frame, int count)
    {
        var cols = frame.W >= 380 ? 4 : frame.W >= 260 ? 3 : 2;
        if (count <= 0) return new TableLayout(frame, new Box(frame.X, frame.Y + frame.H, frame.W, 0), cols, 0, 0);
        var maxRows = Math.Max(1, (int)Math.Floor((frame.H * 0.35 - TableHeadMm) / TableRowMm));
        var rows = Math.Min((int)Math.Ceiling(count / (double)cols), maxRows);
        var shown = Math.Min(count, rows * cols);
        if (shown < count && rows * cols == shown) shown = Math.Max(0, shown - 1); // chừa một ô cho «… và n khác»
        var h = TableHeadMm + rows * TableRowMm;
        return new TableLayout(new Box(frame.X, frame.Y, frame.W, frame.H - h), new Box(frame.X, frame.Y + frame.H - h, frame.W, h), cols, rows, shown);
    }
}
