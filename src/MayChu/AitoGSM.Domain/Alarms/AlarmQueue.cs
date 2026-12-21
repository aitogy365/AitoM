namespace AitoGSM.Domain.Alarms;

/// <summary>
/// Con trỏ hàng đợi đánh giá của một phép đo: mọi số đo có (thời điểm lưu, thời điểm đo) ≤ (<see cref="Ts"/>, <see cref="MeasuredAt"/>) đã xử lý.
/// <see cref="MeasuredAt"/> = null → cả nhóm cùng thời điểm lưu <see cref="Ts"/> đã xử lý.
/// </summary>
public readonly record struct QueueCursor(DateTime Ts, DateTime? MeasuredAt);

/// <summary>Kết quả xếp lô của một phép đo: các số đo xử lý lượt này và con trỏ mới (null = giữ nguyên).</summary>
public sealed record BacklogPlan<T>(IReadOnlyList<T> Process, QueueCursor? Next);

/// <summary>
/// QM-02 (21/12/2026) – chính sách đọc hàng đợi của bộ đánh giá ngưỡng để TÍNH LẠI (RECALC) / gửi bù khối lớn không làm trễ cảnh báo số đo mới.
/// <list type="number">
/// <item>Luồng SỐ ĐO MỚI (ưu tiên, giai đoạn 1 mỗi lượt): chỉ những số đo có thể làm đổi trạng thái hiện hành – mới hơn số đo trực tiếp đã xử lý
/// và còn trong hạn độ mới (<see cref="IsLive"/>, đúng điều kiện «không chỉ ghi lịch sử» của ALM-SRS-21). Không dời mốc.</item>
/// <item>Luồng HÀNG ĐỢI (giai đoạn 2): mọi số đo sau con trỏ theo (thời điểm lưu, thời điểm đo), hạn mức <see cref="BacklogPerMeasurement"/> mỗi phép đo
/// và <see cref="BacklogTotal"/> mỗi lượt, chia vòng tròn giữa các phép đo (một phép đo tồn hàng triệu dòng không chiếm cả lượt). Dời mốc + con trỏ.</item>
/// </list>
/// Số đo đã có phiên đánh giá (khóa ReadingKey) bị bỏ qua theo lô → đọc lặp giữa hai luồng không đánh giá hai lần (ALM-TC-019).
/// </summary>
public static class AlarmQueue
{
    public const int LivePerMeasurement = 500;
    public const int LiveTotal = 20_000;
    public const int BacklogPerMeasurement = 5_000;
    public const int BacklogTotal = 20_000;

    /// <summary>Giá trị thay cho «không có con trỏ trong nhóm» khi truyền tham số mảng sang ClickHouse (so measured_at &gt; giá trị này luôn sai).</summary>
    public static readonly DateTime NoCursor = new(2200, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Số đo được xử lý như số đo TRỰC TIẾP (đổi trạng thái/hồ sơ/thông báo): mới hơn số đo trực tiếp cuối và còn trong hạn độ mới.</summary>
    public static bool IsLive(DateTime measuredAt, DateTime? lastLive, DateTime now, TimeSpan staleAfter) =>
        !(lastLive is { } l && measuredAt <= l) && now - measuredAt <= staleAfter;

    /// <summary>
    /// Cận dưới (loại trừ) của measured_at cho luồng số đo mới: mọi số đo thỏa <see cref="IsLive"/> đều có measured_at &gt; giá trị này
    /// (độ phân giải mili giây như ClickHouse; có thể lấy dư số đo sát mép hạn – bộ xử lý tự xếp vào lịch sử).
    /// </summary>
    public static DateTime LiveAfter(DateTime? lastLive, DateTime now, TimeSpan staleAfter)
    {
        var edge = now - staleAfter;
        var fresh = new DateTime(edge.Ticks - edge.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc).AddMilliseconds(-1);
        return lastLive is { } l && l > fresh ? l : fresh;
    }

    /// <summary>Số đo nằm SAU mốc + con trỏ (điều kiện lọc của luồng hàng đợi).</summary>
    public static bool After(DateTime ts, DateTime measuredAt, DateTime watermark, DateTime? cursorMeasuredAt) =>
        ts > watermark || (ts == watermark && cursorMeasuredAt is { } c && measuredAt > c);

    /// <summary>
    /// Điều kiện lọc thô chung (cắt khoảng đọc) theo mốc NHỎ NHẤT của nhóm phép đo. Phải là «≥»: phép đo có con trỏ trong nhóm cùng mốc còn dòng
    /// computed_at = mốc chưa xử lý (lỗi CI 21/12/2026: «&gt;» loại mất cả nhóm → tính lại &gt; 5000 dòng dừng ở lô đầu).
    /// </summary>
    public static bool InPrefilter(DateTime ts, DateTime minWatermark) => ts >= minWatermark;

    /// <summary>Con trỏ lưu kèm trạng thái chỉ có hiệu lực khi cùng mốc hiện tại; khác mốc (hoặc đã xong cả nhóm) → null.</summary>
    public static QueueCursor? CursorFor(DateTime watermark, QueueCursor? stored) =>
        stored is { MeasuredAt: not null } c && c.Ts == watermark ? c : null;

    /// <summary>
    /// Lô của một phép đo có thể bị hạn mức cắt: chạm hạn mức phép đo, hoặc tổng chạm hạn mức lượt và phép đo này có thể còn dòng ở thứ hạng
    /// bị cắt (xếp vòng tròn: mọi thứ hạng &lt; <paramref name="maxCount"/> đã lấy đủ ở mọi phép đo).
    /// </summary>
    public static bool Truncated(int count, int maxCount, int total, int perLimit, int totalLimit) =>
        count >= perLimit || (total >= totalLimit && count >= maxCount - 1);

    /// <summary>
    /// Xếp lô hàng đợi của MỘT phép đo. Lô không bị cắt → xử lý hết, con trỏ qua hết nhóm cuối. Lô bị cắt → bỏ nhóm (thời điểm lưu, thời điểm đo)
    /// cuối (có thể bị LIMIT cắt giữa), con trỏ dừng ở số đo cuối giữ lại – nhóm cùng thời điểm lưu lớn hơn lô (một lần tính lại ghi cùng computed_at)
    /// đi tiếp ở lượt sau thay vì bị bỏ qua.
    /// </summary>
    public static BacklogPlan<T> PlanBacklog<T>(IReadOnlyList<T> rows, Func<T, DateTime> ts, Func<T, DateTime> measuredAt, bool truncated)
    {
        if (rows.Count == 0) return new([], null);
        var ordered = rows.OrderBy(ts).ThenBy(measuredAt).ToList();
        var last = ordered[^1];
        if (!truncated) return new(ordered, new QueueCursor(ts(last), null));
        var (lt, lm) = (ts(last), measuredAt(last));
        var kept = ordered.Where(r => !(ts(r) == lt && measuredAt(r) == lm)).ToList();
        if (kept.Count == 0) return new(ordered, new QueueCursor(lt, lm)); // cả lô cùng một khóa – không thể xảy ra với hạn mức hiện tại
        return new(kept, new QueueCursor(ts(kept[^1]), measuredAt(kept[^1])));
    }

    /// <summary>
    /// Số đo gốc (giữ ngữ nghĩa mốc theo persisted_at + chọn tại mốc): lô bị cắt → bỏ nhóm cùng thời điểm lưu cuối; nếu cả lô một nhóm thì giữ cả lô.
    /// </summary>
    public static IReadOnlyList<T> DropCutGroup<T>(IReadOnlyList<T> rows, Func<T, DateTime> ts, bool truncated)
    {
        if (!truncated || rows.Count == 0) return rows;
        var lt = rows.Max(ts);
        var kept = rows.Where(r => ts(r) != lt).ToList();
        return kept.Count > 0 ? kept : rows;
    }
}
