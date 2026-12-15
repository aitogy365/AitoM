using System.Text.Json;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Infrastructure.TimeSeries;

/// <summary>
/// Dựng lại bảng giá trị hiện thời (Kiến trúc R01 tầng ③) hoàn toàn từ kho gốc ClickHouse: số đo gốc mới nhất (raw_reading) + giá trị kỹ thuật
/// HIỆN HÀNH mới nhất (engineering_result: thời điểm đo lớn nhất, bản tính mới nhất tại thời điểm đó). Chạy tự động khi bảng trống.
/// </summary>
public sealed class LatestValueRebuild(AitoDbContext db, ClickHouseClient ch, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { PropertyNameCaseInsensitive = true };
    private sealed record R(Guid measurement_id, Guid project_id, double? value, string? text, string? unit, string? quality, DateTime measured_at);

    public async Task<int> RebuildAsync(CancellationToken ct)
    {
        // mỗi (phép đo, thời điểm) lấy bản ghi nhận/tính sau cùng, rồi mỗi phép đo giữ thời điểm mới nhất
        var raw = await Q($"""
            SELECT measurement_id, project_id, t.1 AS value, t.2 AS text, t.3 AS unit, t.4 AS quality, measured_at
            FROM (SELECT measurement_id, any(project_id) AS project_id, measured_at,
                         argMax(tuple(raw_number, raw_text, source_unit, quality_source), server_received_at) AS t
                  FROM {ch.Database}.raw_reading WHERE measured_at > now() - INTERVAL 400 DAY GROUP BY measurement_id, measured_at)
            ORDER BY measured_at DESC LIMIT 1 BY measurement_id FORMAT JSONEachRow
            """, ct);
        var eng = await Q($"""
            SELECT measurement_id, project_id, t.1 AS value, CAST(NULL AS Nullable(String)) AS text, t.2 AS unit, t.3 AS quality, measured_at
            FROM (SELECT measurement_id, any(project_id) AS project_id, measured_at, argMax(tuple(value, unit, quality), computed_at) AS t
                  FROM {ch.Database}.engineering_result WHERE measured_at > now() - INTERVAL 400 DAY GROUP BY measurement_id, measured_at)
            ORDER BY measured_at DESC LIMIT 1 BY measurement_id FORMAT JSONEachRow
            """, ct);
        var pts = raw.Select(r => P(r, "RAW")).Concat(eng.Select(r => P(r, "ENG")));
        return await LatestValueWriter.UpsertAsync(db, pts, clock.GetUtcNow(), ct);
    }

    /// <summary>Bảng trống → dựng (lần đầu sau khi triển khai LV_001).</summary>
    public async Task<int> EnsureAsync(CancellationToken ct) => await db.LatestValues.AnyAsync(ct) ? 0 : await RebuildAsync(ct);

    private static LatestPoint P(R r, string src) =>
        new(r.measurement_id, r.project_id, src, r.value, r.text, r.unit, r.quality, new DateTimeOffset(DateTime.SpecifyKind(r.measured_at, DateTimeKind.Utc)));

    private async Task<List<R>> Q(string sql, CancellationToken ct)
    {
        var text = await ch.QueryAsync(sql, new Dictionary<string, string>(), ct);
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonSerializer.Deserialize<R>(l, Json)!).ToList();
    }
}
