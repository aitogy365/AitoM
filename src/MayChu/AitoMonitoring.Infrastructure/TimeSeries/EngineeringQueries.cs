using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AitoMonitoring.Infrastructure.TimeSeries;

/// <summary>Giá trị gốc làm đầu vào tính toán.</summary>
public sealed record EngineInputRow(
    [property: JsonPropertyName("sample_id")] Guid SampleId,
    [property: JsonPropertyName("measured_at")] DateTime MeasuredAt,
    [property: JsonPropertyName("raw_kind")] string RawKind,
    [property: JsonPropertyName("raw_number")] double? RawNumber,
    [property: JsonPropertyName("quality_source")] string? QualitySource,
    [property: JsonPropertyName("persisted_at")] DateTime PersistedAt);

/// <summary>Kết quả kỹ thuật hiện hành (bản tính mới nhất) tại một thời điểm đo.</summary>
public sealed record EngineeringRow(
    [property: JsonPropertyName("measured_at")] DateTime MeasuredAt,
    [property: JsonPropertyName("value")] double? Value,
    [property: JsonPropertyName("unit")] string Unit,
    [property: JsonPropertyName("quality")] string Quality,
    [property: JsonPropertyName("reason")] string? Reason,
    [property: JsonPropertyName("run_id")] Guid RunId,
    [property: JsonPropertyName("method")] string Method,
    [property: JsonPropertyName("computed_at")] DateTime ComputedAt,
    [property: JsonPropertyName("versions")] int Versions);

/// <summary>Truy vấn ClickHouse cho lõi tính toán (tham số hóa, readonly). Phạm vi dự án do lớp gọi kiểm.</summary>
public sealed class EngineeringQueries(ClickHouseClient ch)
{
    private static readonly JsonSerializerOptions Json = new();

    /// <summary>Raw mới của một phép đo theo persisted_at (worker AUTO). Chỉ lấy bản đã "lắng" (persisted_at ≤ đến) để không bỏ sót chèn đồng thời.</summary>
    public Task<List<EngineInputRow>> InputsAfterAsync(Guid project, Guid measurement, DateTimeOffset afterPersisted, DateTimeOffset settledBefore, int limit, CancellationToken ct) =>
        Rows<EngineInputRow>($"""
            SELECT toString(sample_id) AS sample_id, measured_at, raw_kind, raw_number, quality_source, persisted_at
            FROM {ch.Database}.raw_reading
            WHERE project_id = {"{p:UUID}"} AND measurement_id = {"{m:UUID}"} AND persisted_at > {"{a:DateTime64(3, 'UTC')}"} AND persisted_at <= {"{b:DateTime64(3, 'UTC')}"}
            ORDER BY persisted_at, sample_id LIMIT 1 BY sample_id LIMIT {"{n:UInt32}"} FORMAT JSONEachRow
            """, P(project, measurement, afterPersisted, settledBefore, limit), ct);

    /// <summary>Raw theo khoảng thời gian đo (tính lại; ghép nhiệt độ cùng thời điểm).</summary>
    public Task<List<EngineInputRow>> InputsByTimeAsync(Guid project, Guid measurement, DateTimeOffset from, DateTimeOffset to, int limit, CancellationToken ct) =>
        Rows<EngineInputRow>($"""
            SELECT toString(sample_id) AS sample_id, measured_at, raw_kind, raw_number, quality_source, persisted_at
            FROM {ch.Database}.raw_reading
            WHERE project_id = {"{p:UUID}"} AND measurement_id = {"{m:UUID}"} AND measured_at >= {"{a:DateTime64(3, 'UTC')}"} AND measured_at <= {"{b:DateTime64(3, 'UTC')}"}
            ORDER BY measured_at, sample_id LIMIT 1 BY sample_id LIMIT {"{n:UInt32}"} FORMAT JSONEachRow
            """, P(project, measurement, from, to, limit), ct);

    /// <summary>
    /// Kết quả hiện hành = bản computed_at mới nhất cho mỗi measured_at. Dùng argMax trên TUPLE: argMax(Nullable) bỏ qua NULL và sẽ
    /// trả nhầm giá trị cũ khi lần tính mới là "không tính được". Bí danh last_computed tránh trùng tên cột (ClickHouse cho bí danh
    /// có hiệu lực ngay trong cùng SELECT → argMax(…, computed_at) sẽ thành tổng hợp lồng).
    /// </summary>
    public Task<List<EngineeringRow>> CurrentAsync(Guid project, Guid measurement, DateTimeOffset from, DateTimeOffset to, int limit, CancellationToken ct) =>
        Rows<EngineeringRow>($"""
            SELECT measured_at, t.1 AS value, t.2 AS unit, t.3 AS quality, t.4 AS reason, t.5 AS run_id, t.6 AS method, last_computed AS computed_at, versions
            FROM (
              SELECT measured_at, argMax(tuple(value, unit, quality, reason, toString(run_id), method), computed_at) AS t,
                     max(computed_at) AS last_computed, toInt32(uniqExact(run_id)) AS versions
              FROM {ch.Database}.engineering_result
              WHERE project_id = {"{p:UUID}"} AND measurement_id = {"{m:UUID}"} AND measured_at >= {"{a:DateTime64(3, 'UTC')}"} AND measured_at < {"{b:DateTime64(3, 'UTC')}"}
              GROUP BY measured_at)
            ORDER BY measured_at DESC LIMIT {"{n:UInt32}"} FORMAT JSONEachRow
            """, P(project, measurement, from, to, limit), ct);

    public Task InsertResultsAsync(IEnumerable<object> rows, string dedupToken, CancellationToken ct) =>
        ch.InsertJsonEachRowAsync("engineering_result", rows, dedupToken, ct);

    private async Task<List<T>> Rows<T>(string sql, Dictionary<string, string> p, CancellationToken ct)
    {
        var text = await ch.QueryAsync(sql, p, ct);
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonSerializer.Deserialize<T>(l, Json)!).ToList();
    }

    private static Dictionary<string, string> P(Guid project, Guid measurement, DateTimeOffset a, DateTimeOffset b, int n) => new()
    {
        ["param_p"] = project.ToString(), ["param_m"] = measurement.ToString(),
        ["param_a"] = a.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
        ["param_b"] = b.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
        ["param_n"] = n.ToString(CultureInfo.InvariantCulture),
    };
}
