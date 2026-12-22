using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AitoGSM.Infrastructure.TimeSeries;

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
    [property: JsonPropertyName("versions")] int Versions,
    [property: JsonPropertyName("input_ids")] string[]? InputIds = null);

/// <summary>GL-HN: số mẫu thô đã lưu và thời điểm đo mới nhất của một phép đo.</summary>
public sealed record RawCountRow(
    [property: JsonPropertyName("mid")] Guid MeasurementId,
    [property: JsonPropertyName("n")] long Count,
    [property: JsonPropertyName("last")] DateTime Last);

/// <summary>QM-09: phép đo có số thô mới – persisted_at lớn nhất trong khoảng hỏi.</summary>
public sealed record FreshInputRow(
    [property: JsonPropertyName("p")] Guid ProjectId,
    [property: JsonPropertyName("m")] Guid MeasurementId,
    [property: JsonPropertyName("last")] DateTime LastPersistedAt);

/// <summary>Số đo gốc (mA, Hz, °C…) làm đầu vào của kết quả kỹ thuật – để bảng số liệu hiện kèm.</summary>
public sealed record RawInputValue(
    [property: JsonPropertyName("sid")] string SampleId,
    [property: JsonPropertyName("raw_number")] double? RawNumber,
    [property: JsonPropertyName("source_unit")] string SourceUnit);

/// <summary>Truy vấn ClickHouse cho lõi tính toán (tham số hóa, readonly). Phạm vi dự án do lớp gọi kiểm.</summary>
public sealed class EngineeringQueries(ClickHouseClient ch, TimeProvider? clock = null)
{
    private static readonly JsonSerializerOptions Json = new();

    /// <summary>
    /// Raw mới của một phép đo theo persisted_at (worker AUTO). Chỉ lấy bản đã "lắng" (persisted_at ≤ đến) để không bỏ sót chèn đồng thời.
    /// QM-04: cận dưới measured_at theo <see cref="ArrivalWindow"/> (35 ngày trước «đến», lùi về số đo gửi bù cũ hơn nếu có) → cắt phân vùng, kết quả không đổi.
    /// </summary>
    public Task<List<EngineInputRow>> InputsAfterAsync(Guid project, Guid measurement, DateTimeOffset afterPersisted, DateTimeOffset settledBefore, int limit, CancellationToken ct)
    {
        var table = $"{ch.Database}.raw_reading";
        var arrival = $"project_id = {"{p:UUID}"} AND measurement_id = {"{m:UUID}"} AND persisted_at > {"{a:DateTime64(3, 'UTC')}"} AND persisted_at <= {"{b:DateTime64(3, 'UTC')}"}";
        var p = P(project, measurement, afterPersisted, settledBefore, limit);
        p["param_lo"] = ArrivalWindow.Lo(settledBefore);
        // RS-08: KHÔNG cắt giữa một nhóm cùng persisted_at (một INSERT – QM-08 gom tới 50 000 dòng – có chung persisted_at). Trước: LIMIT n cắt giữa nhóm,
        // lớp gọi đặt watermark = persisted_at lớn nhất của lô → phần dư của nhóm không bao giờ được đọc. Nay lấy các nhóm (theo thứ tự) có vị trí BẮT ĐẦU < n:
        // nhóm đầu luôn đọc trọn (kể cả > n dòng), lô dừng ở ranh giới nhóm.
        var bound = ArrivalWindow.Bound(table, arrival);
        return Rows<EngineInputRow>($"""
            SELECT toString(sample_id) AS sample_id, measured_at, raw_kind, raw_number, quality_source, persisted_at
            FROM {table}
            WHERE {arrival}
              AND {bound}
              AND persisted_at <= (
                SELECT max(t) FROM (
                  SELECT persisted_at AS t, count() AS c, sum(count()) OVER (ORDER BY persisted_at ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS cum
                  FROM {table} WHERE {arrival} AND {bound} GROUP BY persisted_at)
                WHERE cum - c < {"{n:UInt32}"})
            ORDER BY persisted_at, sample_id LIMIT 1 BY sample_id FORMAT JSONEachRow
            """, p, ct);
    }

    /// <summary>
    /// QM-09 (quy mô 1000 cảm biến): MỘT truy vấn cho cả lượt AUTO – các (dự án, phép đo) có số thô lưu trong (afterPersisted, settledBefore] kèm persisted_at
    /// lớn nhất, thay cho mỗi công thức một lượt hỏi InputsAfterAsync. Lọc theo persisted_at (chỉ mục phụ minmax ix_persisted_at – schema 005).
    /// </summary>
    public async Task<Dictionary<(Guid Project, Guid Measurement), DateTime>> FreshInputsAsync(DateTimeOffset afterPersisted, DateTimeOffset settledBefore, CancellationToken ct)
    {
        var rows = await Rows<FreshInputRow>($"""
            SELECT toString(project_id) AS p, toString(measurement_id) AS m, max(persisted_at) AS last
            FROM {ch.Database}.raw_reading
            WHERE persisted_at > {"{a:DateTime64(3, 'UTC')}"} AND persisted_at <= {"{b:DateTime64(3, 'UTC')}"}
            GROUP BY project_id, measurement_id FORMAT JSONEachRow
            """, P(Guid.Empty, Guid.Empty, afterPersisted, settledBefore, 0), ct);
        return rows.ToDictionary(r => (r.ProjectId, r.MeasurementId), r => DateTime.SpecifyKind(r.LastPersistedAt, DateTimeKind.Utc));
    }

    /// <summary>
    /// GL-HN: số mẫu thô đã lưu + thời điểm đo mới nhất theo phép đo của một dự án – đọc theo khóa sắp xếp (project_id, measurement_id, measured_at), không quét
    /// sổ mẫu PostgreSQL (0,6 s / 2,7 triệu dòng mỗi lần mở trang Dữ liệu, 20/12/2026).
    /// QM-16 (quy mô 1000 cảm biến, ~100 triệu dòng/năm): con số là TỔNG lịch sử nên vẫn phải đọc mọi dòng của dự án → đệm 60 s theo (CSDL ClickHouse, dự án);
    /// nhiều người / nhiều tab / tự tải lại trong 60 s dùng chung MỘT lần đếm (kể cả đang chạy dở). Lỗi không đệm – lần sau hỏi lại (lớp gọi rơi về PostgreSQL).
    /// </summary>
    public Task<List<RawCountRow>> RawCountsAsync(Guid project, CancellationToken ct)
    {
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        var key = (ch.Database, project);
        if (RawCountCache.TryGetValue(key, out var hit) && hit.Expires > now && !hit.Task.IsFaulted && !hit.Task.IsCanceled)
            return hit.Task.WaitAsync(ct);
        foreach (var old in RawCountCache.Where(x => x.Value.Expires <= now).ToList()) RawCountCache.TryRemove(old); // dọn mục hết hạn – bộ đệm không phình
        // Đếm KHÔNG gắn ct của người gọi đầu: một người đóng trang không làm hỏng lần đếm người khác đang chờ (giới hạn bởi max_execution_time 20 s).
        var entry = new RawCountEntry(RawCountsUncachedAsync(project, null, null, CancellationToken.None), now + RawCountTtl);
        entry = RawCountCache.AddOrUpdate(key, entry, (_, cur) => cur.Expires > now && !cur.Task.IsFaulted && !cur.Task.IsCanceled ? cur : entry);
        _ = entry.Task.ContinueWith(t => RawCountCache.TryRemove(new KeyValuePair<(string, Guid), RawCountEntry>(key, entry)),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return entry.Task.WaitAsync(ct);
    }

    /// <summary>
    /// QM-16: số mẫu thô theo phép đo trong [from, to) theo thời điểm đo (Tổng quan – 24 giờ qua). Lọc measured_at → chỉ đọc phân vùng tháng liên quan
    /// (PARTITION BY toYYYYMM(measured_at)) và các granule của dự án; không đệm (khoảng trượt theo giờ hiện tại).
    /// </summary>
    public Task<List<RawCountRow>> RawCountsAsync(Guid project, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
        RawCountsUncachedAsync(project, from, to, ct);

    /// <summary>
    /// QM-16: bỏ số đếm đệm của các dự án vừa có raw mới (RawPersistenceService gọi sau khi chèn lô, CÙNG tiến trình). Tiến trình API tách riêng
    /// (thu-nhan chạy riêng) không nhận được → con số trễ tối đa 60 s.
    /// </summary>
    public static void ForgetRawCounts(string database, IEnumerable<Guid> projects)
    {
        foreach (var p in projects.Distinct()) RawCountCache.TryRemove((database, p), out _);
    }

    private static readonly TimeSpan RawCountTtl = TimeSpan.FromSeconds(60);
    private sealed record RawCountEntry(Task<List<RawCountRow>> Task, DateTimeOffset Expires);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Db, Guid Project), RawCountEntry> RawCountCache = new();

    private Task<List<RawCountRow>> RawCountsUncachedAsync(Guid project, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct)
    {
        var p = new Dictionary<string, string> { ["param_p"] = project.ToString() };
        var range = "";
        if (from is { } a && to is { } b)
        {
            range = $" AND measured_at >= {"{a:DateTime64(3, 'UTC')}"} AND measured_at < {"{b:DateTime64(3, 'UTC')}"}";
            p["param_a"] = a.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
            p["param_b"] = b.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        }
        return Rows<RawCountRow>($"""
            SELECT toString(measurement_id) AS mid, count() AS n, max(measured_at) AS last
            FROM {ch.Database}.raw_reading WHERE project_id = {"{p:UUID}"}{range} GROUP BY measurement_id FORMAT JSONEachRow
            """, p, ct);
    }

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
            SELECT measured_at, t.1 AS value, t.2 AS unit, t.3 AS quality, t.4 AS reason, t.5 AS run_id, t.6 AS method, last_computed AS computed_at, versions,
                   t.7 AS input_ids
            FROM (
              SELECT measured_at, argMax(tuple(value, unit, quality, reason, toString(run_id), method, arrayMap(x -> toString(x), input_sample_ids)), computed_at) AS t,
                     max(computed_at) AS last_computed, toInt32(uniqExact(run_id)) AS versions
              FROM {ch.Database}.engineering_result
              WHERE project_id = {"{p:UUID}"} AND measurement_id = {"{m:UUID}"} AND measured_at >= {"{a:DateTime64(3, 'UTC')}"} AND measured_at < {"{b:DateTime64(3, 'UTC')}"}
              GROUP BY measured_at)
            ORDER BY measured_at DESC LIMIT {"{n:UInt32}"} FORMAT JSONEachRow
            """, P(project, measurement, from, to, limit), ct);

    /// <summary>
    /// Kết quả kỹ thuật hiện hành của các thời điểm đo được TÍNH LẦN ĐẦU trong [from, to) – dùng cho truyền dữ liệu: số đo về muộn (gửi bù) vẫn được
    /// gửi đúng một lần; tính lại (sửa hệ số) không gửi lại. Quét thời điểm đo trong 31 ngày trước mốc để giới hạn khối lượng.
    /// </summary>
    public Task<List<EngineeringRow>> FirstComputedAsync(Guid project, Guid measurement, DateTimeOffset from, DateTimeOffset to, int limit, CancellationToken ct)
    {
        var p = P(project, measurement, from, to, limit);
        p["param_c"] = from.AddDays(-31).UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        return Rows<EngineeringRow>($"""
            SELECT measured_at, t.1 AS value, t.2 AS unit, t.3 AS quality, t.4 AS reason, t.5 AS run_id, t.6 AS method, first_computed AS computed_at, versions
            FROM (
              SELECT measured_at, argMax(tuple(value, unit, quality, reason, toString(run_id), method), computed_at) AS t,
                     min(computed_at) AS first_computed, toInt32(uniqExact(run_id)) AS versions
              FROM {ch.Database}.engineering_result
              WHERE project_id = {"{p:UUID}"} AND measurement_id = {"{m:UUID}"} AND measured_at >= {"{c:DateTime64(3, 'UTC')}"}
              GROUP BY measured_at
              HAVING first_computed >= {"{a:DateTime64(3, 'UTC')}"} AND first_computed < {"{b:DateTime64(3, 'UTC')}"})
            ORDER BY measured_at LIMIT {"{n:UInt32}"} FORMAT JSONEachRow
            """, p, ct);
    }

    /// <summary>
    /// Số đo gốc theo mã mẫu (đầu vào của các kết quả kỹ thuật) trong khoảng thời gian đo – một dòng mỗi mẫu.
    /// QM-12: biết phép đo đầu vào (<paramref name="inputMeasurements"/> – <see cref="Engineering.FormulaInputs"/>) → MỘT truy vấn theo khóa sắp xếp
    /// (project_id, measurement_id, measured_at), đọc theo luồng, giữ lại các mẫu được hỏi. Trước đây lọc sample_id (cột thứ 4 của khóa) theo nhóm 300 mã
    /// → ~1 300 truy vấn mỗi cảm biến khi xuất 200 000 dòng, mỗi truy vấn quét cả dự án trong khoảng. Danh sách phép đo rỗng → cách cũ (dự phòng).
    /// </summary>
    public async Task<Dictionary<string, RawInputValue>> RawBySamplesAsync(Guid project, IReadOnlyCollection<Guid> inputMeasurements, IReadOnlyCollection<string> sampleIds,
        DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var result = new Dictionary<string, RawInputValue>();
        if (inputMeasurements.Count > 0)
        {
            var wanted = sampleIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var pm = P(project, Guid.Empty, from.AddMinutes(-10), to.AddMinutes(10), 0);
            pm["param_ms"] = "[" + string.Join(",", inputMeasurements.Distinct().Select(m => $"'{m}'")) + "]";
            await foreach (var r in ch.QueryRowsAsync<RawInputValue>($"""
                SELECT toString(sample_id) AS sid, raw_number, source_unit
                FROM {ch.Database}.raw_reading
                WHERE project_id = {"{p:UUID}"} AND measurement_id IN {"{ms:Array(UUID)}"}
                  AND measured_at >= {"{a:DateTime64(3, 'UTC')}"} AND measured_at <= {"{b:DateTime64(3, 'UTC')}"}
                FORMAT JSONEachRow
                """, pm, ct, Json))
                if (wanted.Contains(r.SampleId)) result.TryAdd(r.SampleId, r);
            return result;
        }
        // Tham số ClickHouse đi trên URL → chia nhóm 300 mã (~12 KB) mỗi lần.
        foreach (var chunk in sampleIds.Chunk(300))
        {
        var p = P(project, Guid.Empty, from.AddMinutes(-10), to.AddMinutes(10), 0);
        p["param_ids"] = "[" + string.Join(",", chunk.Select(i => $"'{Guid.Parse(i)}'")) + "]";
        var rows = await Rows<RawInputValue>($"""
            SELECT toString(sample_id) AS sid, raw_number, source_unit
            FROM {ch.Database}.raw_reading
            WHERE project_id = {"{p:UUID}"} AND measured_at >= {"{a:DateTime64(3, 'UTC')}"} AND measured_at <= {"{b:DateTime64(3, 'UTC')}"}
              AND sample_id IN {"{ids:Array(UUID)}"}
            LIMIT 1 BY sample_id FORMAT JSONEachRow
            """, p, ct);
        foreach (var r in rows) result[r.SampleId] = r;
        }
        return result;
    }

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
