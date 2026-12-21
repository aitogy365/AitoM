using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Infrastructure.Alarms;

/// <summary>Lần đánh giá ngưỡng gần nhất (measuredAt ≤ at, hòa thì evaluatedAt muộn hơn) của một phép đo.</summary>
public sealed record LastEvaluation(Guid MeasurementId, DateTimeOffset MeasuredAt, string Quality);

/// <summary>Truy vấn đọc alm.evaluation cho Bản đồ (trục «Chất lượng»).</summary>
public static class LastEvaluationQueries
{
    /// <summary>
    /// QM-05 (quy mô 1000 cảm biến): mỗi phép đo một CROSS JOIN LATERAL (… WHERE measurement_id = m AND measured_at ≤ at
    /// ORDER BY measured_at DESC, evaluated_at DESC LIMIT 1) – quét ngược ix_evaluation_measurement_id_measured_at, dừng ở dòng đầu.
    /// Trước đây GroupBy(MeasurementId).First() → ROW_NUMBER() OVER (PARTITION BY …) trên MỌI phiên đánh giá của các phép đo (WindowAgg),
    /// chạy mỗi lần tải /map/features; bảng alm.evaluation tăng hàng trăm triệu dòng/năm. SQL thô vì EF 10 tự «gỡ tương quan» cả dạng
    /// Select(m => …FirstOrDefault()) thành ROW_NUMBER (đã kiểm bằng EXPLAIN). Giữ nguyên ngữ nghĩa «≤ at» (xem lại quá khứ) và thứ tự chọn khi hòa.
    /// </summary>
    public static IQueryable<LastEvaluation> LastQuery(AitoDbContext db, IReadOnlyCollection<Guid> mids, DateTimeOffset at)
    {
        var ids = mids.Distinct().ToArray();
        return db.Database.SqlQuery<LastEvaluation>($"""
            SELECT l.measurement_id, l.measured_at, l.quality
            FROM unnest({ids}::uuid[]) AS m(id)
            CROSS JOIN LATERAL (
                SELECT e.measurement_id, e.measured_at, e.quality
                FROM alm.evaluation e
                WHERE e.measurement_id = m.id AND e.measured_at <= {at}
                ORDER BY e.measured_at DESC, e.evaluated_at DESC
                LIMIT 1) l
            """);
    }

    public static async Task<List<LastEvaluation>> LastAsync(AitoDbContext db, IReadOnlyCollection<Guid> mids, DateTimeOffset at, CancellationToken ct) =>
        mids.Count == 0 ? [] : await LastQuery(db, mids, at).ToListAsync(ct);
}
