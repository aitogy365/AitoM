using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace AitoGSM.Infrastructure.TimeSeries;

/// <summary>Một giá trị mới cho bảng giá trị hiện thời (Kiến trúc R01 tầng ③).</summary>
public sealed record LatestPoint(Guid MeasurementId, Guid ProjectId, string Source, double? Value, string? Text, string? Unit, string? Quality, DateTimeOffset MeasuredAt);

/// <summary>
/// Ghi core.latest_value bằng UPSERT "chỉ khi mới hơn hoặc bằng": gửi bù số cũ / tính lại khoảng cũ không làm lùi giá trị hiện thời; tính lại đúng
/// thời điểm mới nhất thì thay giá trị. Mỗi phép đo chỉ gửi dòng mới nhất của lô.
/// </summary>
public static class LatestValueWriter
{
    public static IReadOnlyList<LatestPoint> Newest(IEnumerable<LatestPoint> points) =>
        points.GroupBy(p => p.MeasurementId).Select(g => g.OrderByDescending(p => p.MeasuredAt).First()).ToList();

    public static async Task<int> UpsertAsync(AitoDbContext db, IEnumerable<LatestPoint> points, DateTimeOffset now, CancellationToken ct)
    {
        var list = Newest(points);
        if (list.Count == 0 || !db.Database.IsNpgsql()) return 0;
        const string sql = """
            INSERT INTO core.latest_value (measurement_id, project_id, source, value, text, unit, quality, measured_at, updated_at)
            SELECT x.* FROM unnest(@m, @p, @s, @v, @t, @u, @q, @a, @n) AS x(m, p, s, v, t, u, q, a, n)
            WHERE EXISTS (SELECT 1 FROM core.measurement WHERE measurement_id = x.m)   -- phép đo đã xóa vĩnh viễn: bỏ qua
            ON CONFLICT (measurement_id) DO UPDATE SET
              project_id = EXCLUDED.project_id, source = EXCLUDED.source, value = EXCLUDED.value, text = EXCLUDED.text,
              unit = EXCLUDED.unit, quality = EXCLUDED.quality, measured_at = EXCLUDED.measured_at, updated_at = EXCLUDED.updated_at
            WHERE core.latest_value.measured_at <= EXCLUDED.measured_at
            """;
        NpgsqlParameter Arr<T>(string name, NpgsqlDbType t, IEnumerable<T> v) => new(name, NpgsqlDbType.Array | t) { Value = v.ToArray() };
        var n = await db.Database.ExecuteSqlRawAsync(sql, [
            Arr("m", NpgsqlDbType.Uuid, list.Select(x => x.MeasurementId)),
            Arr("p", NpgsqlDbType.Uuid, list.Select(x => x.ProjectId)),
            Arr("s", NpgsqlDbType.Text, list.Select(x => x.Source)),
            Arr("v", NpgsqlDbType.Double, list.Select(x => x.Value)),
            Arr("t", NpgsqlDbType.Text, list.Select(x => x.Text)),
            Arr("u", NpgsqlDbType.Text, list.Select(x => x.Unit)),
            Arr("q", NpgsqlDbType.Text, list.Select(x => x.Quality)),
            Arr("a", NpgsqlDbType.TimestampTz, list.Select(x => x.MeasuredAt.ToUniversalTime())),
            Arr("n", NpgsqlDbType.TimestampTz, list.Select(_ => now.ToUniversalTime())),
        ], ct);
        // Kiến trúc R01 tầng ④: báo trang web đang mở của các dự án liên quan (SSE) – "có số mới"
        if (n > 0)
            await db.Database.ExecuteSqlRawAsync("SELECT pg_notify('aito_value', x::text) FROM unnest(@p) AS x",
                [Arr("p", NpgsqlDbType.Uuid, list.Select(x => x.ProjectId).Distinct())], ct);
        return n;
    }
}
