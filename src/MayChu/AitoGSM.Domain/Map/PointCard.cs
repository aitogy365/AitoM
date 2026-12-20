using AitoGSM.Domain.Alarms;

namespace AitoGSM.Domain.Map;

/// <summary>Một phép đo của điểm – ứng viên làm «giá trị chính» của ngăn chi tiết điểm trên Bản đồ.</summary>
/// <param name="OpenRank">Cấp (rank) của hồ sơ cảnh báo đang mở; null = không có hồ sơ mở.</param>
/// <param name="HasRule">Có quy tắc ngưỡng đang hiệu lực.</param>
/// <param name="IsOutput">Là đầu ra công thức (giá trị kỹ thuật, vd. áp lực kPa) – ưu tiên hơn số đọc đầu vào.</param>
public sealed record CardCandidate(Guid MeasurementId, string Code, int? OpenRank, bool HasRule, bool IsOutput);

/// <summary>Một vạch trên thang ngưỡng (chỉ ngưỡng tuyệt đối – cùng đơn vị với giá trị).</summary>
public sealed record ScaleMark(string Code, int Rank, string Label, string Comparator, double Limit);

/// <summary>Một mẫu của đồ thị nhỏ.</summary>
public sealed record CardSample(DateTimeOffset T, double V);

/// <summary>
/// GD-v3 2.2 (hồ sơ giao diện v3 trang 21–23) – logic thuần của ngăn chi tiết điểm trên Bản đồ:
/// chọn phép đo chính, rút vạch thang ngưỡng, rút gọn chuỗi 7 ngày cho đồ thị nhỏ.
/// </summary>
public static class PointCard
{
    /// <summary>
    /// Phép đo chính của điểm: (1) có hồ sơ cảnh báo đang mở, cấp cao nhất; (2) có quy tắc ngưỡng; (3) mã trùng mã điểm;
    /// (4) đầu ra công thức; (5) theo mã. Rỗng → null.
    /// </summary>
    public static CardCandidate? PickMain(IReadOnlyList<CardCandidate> list, string pointCode) =>
        list.OrderByDescending(c => c.OpenRank ?? 0)
            .ThenByDescending(c => c.HasRule)
            .ThenByDescending(c => string.Equals(c.Code, pointCode, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(c => c.IsOutput)
            .ThenBy(c => c.Code, StringComparer.Ordinal)
            .FirstOrDefault();

    /// <summary>
    /// Vạch thang ngưỡng từ các cấp của quy tắc: chỉ cấp loại ABSOLUTE (BASELINE_DELTA / RATE không cùng thang với giá trị nên không vẽ).
    /// Mỗi điều kiện một vạch (ngưỡng hai phía → hai vạch). Sắp theo giá trị ngưỡng tăng dần.
    /// </summary>
    public static List<ScaleMark> Marks(IEnumerable<ThresholdLevel> levels) =>
        levels.Where(l => l.Kind == ThresholdKinds.Absolute)
            .SelectMany(l => l.Conditions.Where(c => double.IsFinite(c.Limit)).Select(c => new ScaleMark(l.Code, l.Rank, l.LabelVi, c.Comparator, c.Limit)))
            .OrderBy(m => m.Limit).ThenBy(m => m.Rank)
            .ToList();

    /// <summary>
    /// Rút gọn chuỗi cho đồ thị nhỏ: chia đều theo thời gian thành tối đa <paramref name="max"/>/2 khoảng, mỗi khoảng giữ điểm nhỏ nhất và lớn nhất
    /// (giữ đỉnh/đáy – không làm mất gai). Bỏ giá trị không hữu hạn. Ít điểm hơn giới hạn → giữ nguyên.
    /// </summary>
    public static List<CardSample> Downsample(IEnumerable<CardSample> points, int max = 240)
    {
        var pts = points.Where(p => double.IsFinite(p.V)).OrderBy(p => p.T).ToList();
        if (max < 2 || pts.Count <= max) return pts;
        var buckets = max / 2;
        var t0 = pts[0].T; var span = (pts[^1].T - t0).Ticks;
        if (span <= 0) return [pts[0], pts[^1]];
        var res = new List<CardSample>(max);
        foreach (var g in pts.GroupBy(p => Math.Min(buckets - 1, (int)((p.T - t0).Ticks * (double)buckets / span))).OrderBy(g => g.Key))
        {
            var lo = g.MinBy(p => p.V)!; var hi = g.MaxBy(p => p.V)!;
            if (lo == hi) res.Add(lo);
            else if (lo.T <= hi.T) { res.Add(lo); res.Add(hi); }
            else { res.Add(hi); res.Add(lo); }
        }
        return res;
    }
}
