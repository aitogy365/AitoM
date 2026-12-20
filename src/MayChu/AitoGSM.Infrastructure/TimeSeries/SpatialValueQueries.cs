using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AitoGSM.Infrastructure.TimeSeries;

/// <summary>Số đo gốc gần nhất (measured_at ≤ asOf) của một phép đo.</summary>
public sealed record LatestRaw(
    [property: JsonPropertyName("mid")] Guid MeasurementId,
    [property: JsonPropertyName("measured_at")] DateTime MeasuredAt,
    [property: JsonPropertyName("sid")] Guid SampleId,
    [property: JsonPropertyName("raw_kind")] string RawKind,
    [property: JsonPropertyName("raw_number")] double? RawNumber,
    [property: JsonPropertyName("source_unit")] string SourceUnit,
    [property: JsonPropertyName("quality_source")] string? QualitySource,
    [property: JsonPropertyName("timestamp_quality")] string TimestampQuality,
    [property: JsonPropertyName("server_received_at")] DateTime ServerReceivedAt);

/// <summary>Kết quả kỹ thuật hiện hành gần nhất (measured_at ≤ asOf; bản tính mới nhất tại thời điểm đó).</summary>
public sealed record LatestEngineering(
    [property: JsonPropertyName("mid")] Guid MeasurementId,
    [property: JsonPropertyName("measured_at")] DateTime MeasuredAt,
    [property: JsonPropertyName("value")] double? Value,
    [property: JsonPropertyName("unit")] string Unit,
    [property: JsonPropertyName("quality")] string Quality,
    [property: JsonPropertyName("reason")] string? Reason,
    [property: JsonPropertyName("run_id")] Guid RunId,
    [property: JsonPropertyName("method")] string Method,
    [property: JsonPropertyName("calibration_id")] Guid? CalibrationId,
    [property: JsonPropertyName("computed_at")] DateTime ComputedAt);

/// <summary>
/// GIS-R04 A03 – chọn số đo thật gần nhất TRƯỚC mốc asOf theo measured_at (không theo thời điểm nhận), cho nhiều phép đo một lượt.
/// Chỉ đọc bản đã có ở máy chủ trước dataCutoff (persisted/computed ≤ cutoff) để ảnh chụp tái lập được.
/// Không nội suy, không điền thiếu: phép đo không có số → không có dòng (lớp gọi ghi NO_DATA). Phạm vi dự án do lớp gọi kiểm.
/// </summary>
public sealed class SpatialValueQueries(ClickHouseClient ch)
{
    /// <summary>Cửa sổ tìm ngược tối đa (giới hạn quét phân vùng). Không phải ngưỡng độ mới – độ mới chờ QĐ-GIS04-08.</summary>
    public static readonly TimeSpan Lookback = TimeSpan.FromDays(400);
    private const int MaxIds = 5000;
    private static readonly JsonSerializerOptions Json = new();

    // Hai bước: mốc mới nhất từng phép đo (chỉ đọc khóa sắp xếp) rồi mới lấy chi tiết tại mốc đó – kết quả như quét cả cửa sổ,
    // nhưng không gom/sắp toàn bộ 400 ngày (dự án mẫu 27/11/2026: 105 phép đo × 10 tháng → 7,2 s còn 0,15 s).
    private const string Scope = "project_id = {p:UUID} AND measurement_id IN {ids:Array(UUID)} AND measured_at <= {a:DateTime64(3, 'UTC')} AND measured_at >= {f:DateTime64(3, 'UTC')}";
    private const string RawRange = Scope + " AND persisted_at <= {c:DateTime64(3, 'UTC')}";
    private const string EngRange = Scope + " AND computed_at <= {c:DateTime64(3, 'UTC')}";

    /// <summary>
    /// GL-HN (20/12/2026 – website đơ ở dự án 1,35 triệu kết quả): thử cửa sổ gần (<see cref="RecentWindow"/>) trước; chỉ phép đo chưa có số trong đó mới quét đủ
    /// <see cref="Lookback"/>. Kết quả như quét cả cửa sổ (mốc mới nhất ≤ asOf), nhưng đọc ~1/100 số dòng khi số liệu đang về đều.
    /// </summary>
    public static readonly TimeSpan RecentWindow = TimeSpan.FromDays(3);

    public async Task<List<LatestRaw>> LatestRawAsync(Guid project, IReadOnlyCollection<Guid> measurements, DateTimeOffset asOf, DateTimeOffset cutoff, CancellationToken ct)
    {
        if (measurements.Count == 0) return [];
        var near = await LatestRawWindowAsync(project, measurements, asOf, cutoff, RecentWindow, ct);
        var missing = measurements.Except(near.Select(r => r.MeasurementId)).ToList();
        return missing.Count == 0 ? near : [.. near, .. await LatestRawWindowAsync(project, missing, asOf, cutoff, Lookback, ct)];
    }

    public async Task<List<LatestEngineering>> LatestEngineeringAsync(Guid project, IReadOnlyCollection<Guid> measurements, DateTimeOffset asOf, DateTimeOffset cutoff, CancellationToken ct)
    {
        if (measurements.Count == 0) return [];
        var near = await LatestEngineeringWindowAsync(project, measurements, asOf, cutoff, RecentWindow, ct);
        var missing = measurements.Except(near.Select(r => r.MeasurementId)).ToList();
        return missing.Count == 0 ? near : [.. near, .. await LatestEngineeringWindowAsync(project, missing, asOf, cutoff, Lookback, ct)];
    }

    private async Task<List<LatestRaw>> LatestRawWindowAsync(Guid project, IReadOnlyCollection<Guid> measurements, DateTimeOffset asOf, DateTimeOffset cutoff, TimeSpan window, CancellationToken ct)
    {
        var rows = await Rows<LatestRaw>($"""
            SELECT toString(measurement_id) AS mid, measured_at, toString(sample_id) AS sid, raw_kind, raw_number, source_unit,
                   quality_source, source_timestamp_quality AS timestamp_quality, server_received_at
            FROM {ch.Database}.raw_reading
            WHERE {RawRange}
              AND (measurement_id, measured_at) IN (SELECT measurement_id, max(measured_at) FROM {ch.Database}.raw_reading WHERE {RawRange} GROUP BY measurement_id)
            ORDER BY measurement_id, measured_at DESC, server_received_at DESC, sample_id
            LIMIT 1 BY measurement_id
            FORMAT JSONEachRow
            """, P(project, measurements, asOf, cutoff, window), ct);
        return rows.Select(r => r with { MeasuredAt = Utc(r.MeasuredAt), ServerReceivedAt = Utc(r.ServerReceivedAt) }).ToList();
    }

    private async Task<List<LatestEngineering>> LatestEngineeringWindowAsync(Guid project, IReadOnlyCollection<Guid> measurements, DateTimeOffset asOf, DateTimeOffset cutoff, TimeSpan window,
        CancellationToken ct)
    {
        // argMax trên TUPLE (xem EngineeringQueries.CurrentAsync – argMax(Nullable) bỏ qua NULL).
        // Bí danh 'mid' KHÁC tên cột: ClickHouse cho bí danh có hiệu lực ở WHERE → 'AS measurement_id' làm điều kiện IN so chuỗi với UUID.
        var rows = await Rows<LatestEngineering>($"""
            SELECT mid, measured_at, t.1 AS value, t.2 AS unit, t.3 AS quality, t.4 AS reason, t.5 AS run_id, t.6 AS method, t.7 AS calibration_id,
                   last_computed AS computed_at
            FROM (
              SELECT toString(measurement_id) AS mid, measured_at,
                     argMax(tuple(value, unit, quality, reason, toString(run_id), method, toString(calibration_id)), computed_at) AS t, max(computed_at) AS last_computed
              FROM {ch.Database}.engineering_result
              WHERE {EngRange}
                AND (measurement_id, measured_at) IN (SELECT measurement_id, max(measured_at) FROM {ch.Database}.engineering_result WHERE {EngRange} GROUP BY measurement_id)
              GROUP BY mid, measured_at)
            ORDER BY mid, measured_at DESC
            LIMIT 1 BY mid
            FORMAT JSONEachRow
            """, P(project, measurements, asOf, cutoff, window), ct);
        return rows.Select(r => r with { MeasuredAt = Utc(r.MeasuredAt), ComputedAt = Utc(r.ComputedAt) }).ToList();
    }

    private static DateTime Utc(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc);

    private static Dictionary<string, string> P(Guid project, IReadOnlyCollection<Guid> ids, DateTimeOffset asOf, DateTimeOffset cutoff, TimeSpan window)
    {
        if (ids.Count > MaxIds) throw new ArgumentException($"Tối đa {MaxIds} phép đo mỗi truy vấn.", nameof(ids));
        static string T(DateTimeOffset d) => d.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        return new()
        {
            ["param_p"] = project.ToString(),
            ["param_ids"] = "[" + string.Join(",", ids.Select(i => $"'{i}'")) + "]",
            ["param_a"] = T(asOf),
            ["param_f"] = T(asOf - window),
            ["param_c"] = T(cutoff),
        };
    }

    private async Task<List<T>> Rows<T>(string sql, Dictionary<string, string> p, CancellationToken ct)
    {
        var text = await ch.QueryAsync(sql, p, ct);
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonSerializer.Deserialize<T>(l, Json)!).ToList();
    }
}
