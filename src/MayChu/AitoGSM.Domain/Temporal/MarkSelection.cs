namespace AitoMonitoring.Domain.Temporal;

/// <summary>Kết quả lập kế hoạch một lượt: các mục được chọn (mỗi mốc ≤ 1) + mốc thời gian lưu (persisted) đầu tiên còn phải chờ.</summary>
public sealed record MarkPlan<T>(IReadOnlyList<T> Selected, DateTime? HoldFromPersisted, int OpenMarks);

/// <summary>
/// "Giá trị tại mốc" (QĐ 25/11/2026 – chủ dự án duyệt): GIỮ ĐỦ số đo gốc; tính kỹ thuật, cảnh báo, hiển thị mặc định và truyền dữ liệu chỉ dùng
/// MỘT số đo cho mỗi mốc chu kỳ đo.
/// · Mốc = bội số của chu kỳ tính theo giờ địa phương của dự án (như bộ thu đo đúng mốc – MarkSchedule).
/// · Khoảng xét của mốc M: [M − P/2, M + P/2). Chọn số đo GẦN MỐC NHẤT; bằng nhau → số sớm hơn, rồi theo mã mẫu (tất định).
/// · Không có số đo nào trong khoảng → mốc để trống (không nội suy).
/// · Chốt mốc khi: đã có số đo lệch ≤ 5 % chu kỳ (sát mốc – chốt ngay), hoặc đã qua hết khoảng xét + thời gian chờ số về muộn.
///   Mốc đã chốt không chọn lại khi có số về muộn (số đó vẫn lưu làm số gốc).
/// </summary>
public static class MarkSelection
{
    public const double EarlyLockFraction = 0.05;

    /// <summary>Mốc (UTC) mà thời điểm đo <paramref name="utc"/> thuộc về.</summary>
    public static DateTime MarkOf(DateTime utc, int periodSeconds, TimeZoneInfo zone)
    {
        if (periodSeconds < 1) throw new ArgumentOutOfRangeException(nameof(periodSeconds));
        var u = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        var off = zone.GetUtcOffset(u).Ticks;
        var p = TimeSpan.TicksPerSecond * (long)periodSeconds;
        var local = u.Ticks + off;
        var mark = (local + p / 2) / p * p;
        return new DateTime(mark - off, DateTimeKind.Utc);
    }

    public static (DateTime From, DateTime To) Window(DateTime markUtc, int periodSeconds)
    {
        var half = TimeSpan.FromTicks(TimeSpan.TicksPerSecond * (long)periodSeconds / 2);
        return (markUtc - half, markUtc + TimeSpan.FromSeconds(periodSeconds) - half);
    }

    /// <summary>Thời gian chờ số đo về muộn sau khi hết khoảng xét: nửa chu kỳ, trong [5 s, 60 s].</summary>
    public static TimeSpan Grace(int periodSeconds) => TimeSpan.FromSeconds(Math.Clamp(periodSeconds / 2.0, 5, 60));

    public static bool IsNear(DateTime at, DateTime markUtc, int periodSeconds) =>
        (at - markUtc).Duration().TotalSeconds <= periodSeconds * EarlyLockFraction;

    /// <summary>Số đo gần mốc nhất cho từng mốc (không xét chốt) – dùng khi tính lại / hiển thị trên dữ liệu đã đủ.</summary>
    public static Dictionary<DateTime, T> Nearest<T>(IEnumerable<T> items, Func<T, DateTime> at, Func<T, string> id, int periodSeconds, TimeZoneInfo zone)
    {
        var best = new Dictionary<DateTime, T>();
        foreach (var x in items)
        {
            var t = DateTime.SpecifyKind(at(x), DateTimeKind.Utc);
            var m = MarkOf(t, periodSeconds, zone);
            if (!best.TryGetValue(m, out var cur) || Better(t, id(x), DateTime.SpecifyKind(at(cur), DateTimeKind.Utc), id(cur), m)) best[m] = x;
        }
        return best;
    }

    private static bool Better(DateTime t, string id, DateTime curT, string curId, DateTime mark)
    {
        var d = (t - mark).Duration();
        var dc = (curT - mark).Duration();
        if (d != dc) return d < dc;
        if (t != curT) return t < curT;
        return string.CompareOrdinal(id, curId) < 0;
    }

    /// <summary>
    /// Một lượt xử lý tăng dần: <paramref name="fresh"/> = số đo mới lưu (theo persisted), <paramref name="candidates"/> = mọi số đo đã lưu trong các khoảng xét
    /// liên quan, <paramref name="markDone"/> = mốc đã có kết quả/đánh giá trước đó. Trả mục được chọn của các mốc chốt được, và persisted nhỏ nhất của
    /// số đo mới thuộc mốc còn chờ (bên gọi giữ mốc đọc trước thời điểm đó để lượt sau xét lại).
    /// </summary>
    public static MarkPlan<T> Plan<T>(IReadOnlyCollection<T> fresh, IEnumerable<T> candidates, Func<DateTime, bool> markDone,
        Func<T, DateTime> at, Func<T, DateTime> persisted, Func<T, string> id, int periodSeconds, TimeZoneInfo zone, DateTime nowUtc)
    {
        var marks = fresh.Select(x => MarkOf(at(x), periodSeconds, zone)).Where(m => !markDone(m)).ToHashSet();
        var pool = candidates.Concat(fresh).GroupBy(id).Select(g => g.First()).Where(x => marks.Contains(MarkOf(at(x), periodSeconds, zone)));
        var best = Nearest(pool, at, id, periodSeconds, zone);
        var grace = Grace(periodSeconds);
        var selected = new List<T>();
        var open = new HashSet<DateTime>();
        foreach (var (m, x) in best.OrderBy(k => k.Key))
        {
            var closed = IsNear(DateTime.SpecifyKind(at(x), DateTimeKind.Utc), m, periodSeconds) || nowUtc >= Window(m, periodSeconds).To + grace;
            if (closed) selected.Add(x); else open.Add(m);
        }
        DateTime? hold = null;
        foreach (var x in fresh)
            if (open.Contains(MarkOf(at(x), periodSeconds, zone)) && (hold is null || persisted(x) < hold)) hold = persisted(x);
        return new MarkPlan<T>(selected, hold, open.Count);
    }

    /// <summary>Mốc đọc mới sau một lượt: hết số đo mới nếu không mốc nào phải chờ; nếu có, dừng ngay trước số đo đầu tiên phải chờ.</summary>
    public static DateTime? NextWatermark<T>(IEnumerable<T> fresh, Func<T, DateTime> persisted, DateTime? hold)
    {
        var ps = fresh.Select(persisted);
        if (hold is { } h) ps = ps.Where(p => p < h);
        var list = ps.ToList();
        return list.Count == 0 ? null : list.Max();
    }
}
