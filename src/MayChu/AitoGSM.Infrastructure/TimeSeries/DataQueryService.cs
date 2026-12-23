using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AitoGSM.Infrastructure.TimeSeries;

/// <summary>Một giá trị gốc đọc từ ClickHouse (lớp RAW – REQ-DAT-001). Giữ nguyên biểu diễn nguồn, không quy đổi.</summary>
public sealed record RawReadingRow(
    [property: JsonPropertyName("sample_id")] Guid SampleId,
    [property: JsonPropertyName("source_sample_id")] string SourceSampleId,
    [property: JsonPropertyName("measured_at")] DateTime MeasuredAt,
    [property: JsonPropertyName("raw_kind")] string RawKind,
    [property: JsonPropertyName("raw_number")] double? RawNumber,
    [property: JsonPropertyName("raw_text")] string? RawText,
    [property: JsonPropertyName("raw_bool")] bool? RawBool,
    [property: JsonPropertyName("source_unit")] string SourceUnit,
    [property: JsonPropertyName("source_timestamp_quality")] string SourceTimestampQuality,
    [property: JsonPropertyName("quality_source")] string? QualitySource,
    [property: JsonPropertyName("server_received_at")] DateTime ServerReceivedAt,
    [property: JsonPropertyName("mapping_revision")] int? MappingRevision);

/// <summary>
/// Truy vấn số liệu Menu 07 (SRS Ch.08). Mọi tham số truyền bằng query parameter của ClickHouse ({name:Type}) – không ghép chuỗi SQL.
/// MergeTree không bảo đảm duy nhất → LIMIT 1 BY sample_id. Phạm vi dự án do API kiểm trước khi gọi.
/// </summary>
public sealed class DataQueryService(ClickHouseClient ch)
{
    public const int MaxRows = 5000;
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = false };

    public async Task<(IReadOnlyList<RawReadingRow> Rows, long Total)> ReadingsAsync(Guid projectId, Guid measurementId, DateTimeOffset from, DateTimeOffset to, int limit, CancellationToken ct)
    {
        var p = Params(projectId, measurementId, from, to);
        p["param_n"] = Math.Clamp(limit, 1, MaxRows).ToString(CultureInfo.InvariantCulture);
        var text = await ch.QueryAsync($"""
            SELECT toString(sample_id) AS sample_id, source_sample_id, measured_at, raw_kind, raw_number, raw_text, raw_bool, source_unit,
                   source_timestamp_quality, quality_source, server_received_at, mapping_revision
            FROM {ch.Database}.raw_reading
            WHERE project_id = {"{p:UUID}"} AND measurement_id = {"{m:UUID}"} AND measured_at >= {"{f:DateTime64(3, 'UTC')}"} AND measured_at < {"{t:DateTime64(3, 'UTC')}"}
            ORDER BY measured_at DESC, sample_id
            LIMIT 1 BY sample_id
            LIMIT {"{n:UInt32}"}
            FORMAT JSONEachRow
            """, p, ct);
        var rows = text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => JsonSerializer.Deserialize<RawReadingRow>(l, Json)!)
            .Select(r => r with { MeasuredAt = DateTime.SpecifyKind(r.MeasuredAt, DateTimeKind.Utc), ServerReceivedAt = DateTime.SpecifyKind(r.ServerReceivedAt, DateTimeKind.Utc) })
            .ToList();
        var total = rows.Count < limit ? rows.Count : await CountAsync(projectId, measurementId, from, to, ct);
        return (rows, total);
    }

    /// <summary>TR-05: số dòng tối đa đọc trong MỘT cửa sổ khi tải toàn bộ (bảo vệ bộ nhớ) – chạm mức thì chia đôi cửa sổ.</summary>
    public const int WindowSafetyRows = 200_000;

    /// <summary>
    /// TR-05: TOÀN BỘ số đo gốc của khoảng, cũ → mới, theo từng lô (cửa sổ thời gian ~<paramref name="perWindow"/> dòng) – để ghi tệp theo luồng,
    /// không giữ cả chuỗi trong bộ nhớ và không cắt (trước: chỉ 5 000 dòng mới nhất).
    /// </summary>
    public async IAsyncEnumerable<List<RawReadingRow>> ReadingsAllAsync(Guid projectId, Guid measurementId, DateTimeOffset from, DateTimeOffset to, int perWindow,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var total = await CountAsync(projectId, measurementId, from, to, ct);
        if (total == 0) yield break;
        foreach (var (a, b) in ExportWindows.Split(from, to, (int)Math.Min(total, int.MaxValue), perWindow))
        {
            var rows = await WindowAsync(projectId, measurementId, a, b, ct);
            if (rows.Count > 0) yield return rows;
        }
    }

    private async Task<List<RawReadingRow>> WindowAsync(Guid projectId, Guid measurementId, DateTimeOffset a, DateTimeOffset b, CancellationToken ct)
    {
        var p = Params(projectId, measurementId, a, b);
        p["param_n"] = WindowSafetyRows.ToString(CultureInfo.InvariantCulture);
        var text = await ch.QueryAsync($"""
            SELECT toString(sample_id) AS sample_id, source_sample_id, measured_at, raw_kind, raw_number, raw_text, raw_bool, source_unit,
                   source_timestamp_quality, quality_source, server_received_at, mapping_revision
            FROM {ch.Database}.raw_reading
            WHERE project_id = {"{p:UUID}"} AND measurement_id = {"{m:UUID}"} AND measured_at >= {"{f:DateTime64(3, 'UTC')}"} AND measured_at < {"{t:DateTime64(3, 'UTC')}"}
            ORDER BY measured_at, sample_id
            LIMIT 1 BY sample_id
            LIMIT {"{n:UInt32}"}
            FORMAT JSONEachRow
            """, p, ct);
        var rows = text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => JsonSerializer.Deserialize<RawReadingRow>(l, Json)!)
            .Select(r => r with { MeasuredAt = DateTime.SpecifyKind(r.MeasuredAt, DateTimeKind.Utc), ServerReceivedAt = DateTime.SpecifyKind(r.ServerReceivedAt, DateTimeKind.Utc) })
            .ToList();
        if (rows.Count < WindowSafetyRows || (b - a).TotalMilliseconds < 2) return rows;
        // đoạn đo dày bất thường: chia đôi cửa sổ (biên tròn mili giây), cũ trước
        var mid = new DateTimeOffset((a.UtcTicks + (b.UtcTicks - a.UtcTicks) / 2) / TimeSpan.TicksPerMillisecond * TimeSpan.TicksPerMillisecond, TimeSpan.Zero);
        if (mid <= a) mid = a.AddMilliseconds(1);
        var older = await WindowAsync(projectId, measurementId, a, mid, ct);
        older.AddRange(await WindowAsync(projectId, measurementId, mid, b, ct));
        return older;
    }

    public async Task<long> CountAsync(Guid projectId, Guid? measurementId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var p = Params(projectId, measurementId ?? Guid.Empty, from, to);
        var filter = measurementId is null ? "" : $" AND measurement_id = {"{m:UUID}"}";
        var text = await ch.QueryAsync($"""
            SELECT uniqExact(sample_id) FROM {ch.Database}.raw_reading
            WHERE project_id = {"{p:UUID}"}{filter} AND measured_at >= {"{f:DateTime64(3, 'UTC')}"} AND measured_at < {"{t:DateTime64(3, 'UTC')}"}
            """, p, ct);
        return long.Parse(text.Trim(), CultureInfo.InvariantCulture);
    }

    private static Dictionary<string, string> Params(Guid projectId, Guid measurementId, DateTimeOffset from, DateTimeOffset to) => new()
    {
        ["param_p"] = projectId.ToString(),
        ["param_m"] = measurementId.ToString(),
        ["param_f"] = from.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
        ["param_t"] = to.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
    };
}
