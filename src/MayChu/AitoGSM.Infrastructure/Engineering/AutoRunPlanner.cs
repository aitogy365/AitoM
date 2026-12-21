namespace AitoGSM.Infrastructure.Engineering;

/// <summary>Công thức ứng viên của lượt AUTO: đầu vào chính (project_id, measurement_id) trong raw_reading.</summary>
public sealed record AutoCandidate(Guid FormulaId, Guid ProjectId, Guid InputMeasurementId);

/// <summary>Kết quả chọn: công thức cần chạy (giữ thứ tự) và nhóm "cũ" (chưa có watermark / watermark trước mốc dưới) phải đọc riêng như trước.</summary>
public sealed record AutoPlan(IReadOnlyList<Guid> Run, IReadOnlySet<Guid> Stale);

/// <summary>
/// QM-09 (quy mô 1000 cảm biến): chọn công thức có số mới cho lượt AUTO – logic thuần, không truy cập CSDL. Lớp gọi hỏi ClickHouse MỘT lần:
/// (dự án, phép đo) → persisted_at lớn nhất trong (mốc dưới, đã lắng]. Với công thức có watermark ≥ mốc dưới: có số chưa xử lý ⇔ số mới nhất &gt; watermark
/// (watermark giữ lại trước số đo đang chờ đầu vào đi kèm / mốc chưa đóng nên công thức đang chờ vẫn được xét lại mỗi lượt). Công thức "cũ" luôn được
/// xét riêng (InputsAfterAsync như trước) nên mốc dưới không cần lùi về watermark cũ nhất – mỗi lượt quét tối đa <see cref="EngineeringService.AutoLookback"/>.
/// </summary>
public static class AutoRunPlanner
{
    /// <summary>Mốc dưới của truy vấn tổng hợp = max(đã lắng − lookback, watermark nhỏ nhất); không vượt "đã lắng".</summary>
    public static DateTimeOffset LowerBound(IEnumerable<DateTimeOffset?> marks, DateTimeOffset settled, TimeSpan lookback)
    {
        var floor = settled - lookback;
        DateTimeOffset? min = null;
        foreach (var m in marks)
        {
            if (m is not { } v) return floor;
            if (min is not { } cur || v < cur) min = v;
        }
        var lo = min is { } x && x > floor ? x : floor;
        return lo > settled ? settled : lo;
    }

    public static AutoPlan Plan(IEnumerable<AutoCandidate> formulas, IReadOnlyDictionary<Guid, DateTimeOffset> marks,
        IReadOnlyDictionary<(Guid Project, Guid Measurement), DateTime> fresh, DateTimeOffset lower)
    {
        var run = new List<Guid>();
        var stale = new HashSet<Guid>();
        foreach (var f in formulas)
        {
            if (!marks.TryGetValue(f.FormulaId, out var wm) || wm < lower) { run.Add(f.FormulaId); stale.Add(f.FormulaId); continue; }
            if (fresh.TryGetValue((f.ProjectId, f.InputMeasurementId), out var last) && last > wm.UtcDateTime) run.Add(f.FormulaId);
        }
        return new AutoPlan(run, stale);
    }
}
