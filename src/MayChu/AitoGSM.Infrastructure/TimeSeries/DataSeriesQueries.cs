using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AitoGSM.Infrastructure.TimeSeries;

/// <summary>Một dòng chuỗi: từng lần đo (Avg = Min = Max = giá trị, N = 1) hoặc một khoảng gộp giờ/ngày/tuần.</summary>
public sealed record SeriesRow(
    [property: JsonPropertyName("t")] DateTime T,
    [property: JsonPropertyName("avg")] double? Avg,
    [property: JsonPropertyName("min")] double? Min,
    [property: JsonPropertyName("max")] double? Max,
    [property: JsonPropertyName("n")] int N,
    [property: JsonPropertyName("bad")] int Bad,
    [property: JsonPropertyName("quality")] string? Quality,
    [property: JsonPropertyName("ids")] string[]? InputIds,
    /// <summary>GD-v3 3.2: lý do nghi vấn (số đo gốc: quality_source; kết quả kỹ thuật: reason) – chỉ ở chế độ từng lần đo.</summary>
    [property: JsonPropertyName("reason")] string? Reason = null);

/// <summary>GD-5 (3.2) «Xem xét từng số»: mốc thời gian (UTC) các lần đo bị Loại / được Chấp nhận – áp lên chất lượng khi đọc, số gốc giữ nguyên.</summary>
public sealed record ReviewOverlay(IReadOnlyCollection<DateTimeOffset> Rejected, IReadOnlyCollection<DateTimeOffset> Accepted)
{
    public static readonly ReviewOverlay None = new([], []);
    public bool IsEmpty => Rejected.Count == 0 && Accepted.Count == 0;
}

/// <summary>Thống kê một cảm biến trong khoảng (khung Tóm tắt).</summary>
public sealed record SeriesSummary(
    [property: JsonPropertyName("n")] int N,
    [property: JsonPropertyName("bad")] int Bad,
    [property: JsonPropertyName("min")] double? Min,
    [property: JsonPropertyName("max")] double? Max,
    [property: JsonPropertyName("avg")] double? Avg,
    [property: JsonPropertyName("first")] double? First,
    [property: JsonPropertyName("first_at")] DateTime? FirstAt,
    [property: JsonPropertyName("last")] double? Last,
    [property: JsonPropertyName("last_at")] DateTime? LastAt,
    /// <summary>GD-v3 3.1: số đo nghi vấn (không vào thống kê, không tính là hỏng).</summary>
    [property: JsonPropertyName("suspect")] int Suspect = 0);

/// <summary>QM-12: thống kê trước khi xuất – xem <see cref="DataSeriesQueries.ExportStatsAsync"/>.</summary>
public sealed record ExportStats(
    [property: JsonPropertyName("n")] int N,
    [property: JsonPropertyName("kept")] int Kept,
    [property: JsonPropertyName("start")] DateTime Start);

/// <summary>QM-12: chia khoảng [Start, To) thành các cửa sổ thời gian liên tiếp ~<c>perWindow</c> dòng – mỗi cửa sổ một truy vấn nhỏ, ghi xong mới đọc tiếp.</summary>
public static class ExportWindows
{
    public static IReadOnlyList<(DateTimeOffset From, DateTimeOffset To)> Split(DateTimeOffset start, DateTimeOffset to, int rows, int perWindow)
    {
        var k = rows <= perWindow || perWindow <= 0 ? 1 : (rows + perWindow - 1) / perWindow;
        var a = start.ToUniversalTime(); var b = to.ToUniversalTime();
        var stepMs = Math.Max(1L, (long)Math.Ceiling((b - a).TotalMilliseconds / k));
        var list = new List<(DateTimeOffset, DateTimeOffset)>();
        var cur = a;
        while (cur < b)
        {
            // biên cửa sổ tròn mili giây (độ phân giải measured_at), cửa sổ cuối luôn kết thúc đúng tại «to»
            var next = new DateTimeOffset((cur.AddMilliseconds(stepMs).UtcTicks / TimeSpan.TicksPerMillisecond) * TimeSpan.TicksPerMillisecond, TimeSpan.Zero);
            if (next >= b || list.Count == k - 1) next = b;
            list.Add((cur, next));
            cur = next;
        }
        if (list.Count == 0) list.Add((a, b));
        return list;
    }
}

/// <summary>GD-v3 3.2 (mục 42): bản hiệu chuẩn / zero mà lõi tính đã dùng cho một kết quả kỹ thuật.</summary>
public sealed record CalibrationRef(
    [property: JsonPropertyName("t")] DateTime T,
    [property: JsonPropertyName("cal")] string? CalibrationId,
    [property: JsonPropertyName("zero")] string? ZeroId);

/// <summary>
/// Chuỗi số liệu cho trang Dữ liệu (tái cấu trúc 25/11, chủ dự án chốt): mới nhất trước, phân trang theo mốc thời gian,
/// gộp Giờ/Ngày/Tuần (TB, nhỏ nhất, lớn nhất, số mẫu) tính trong ClickHouse theo múi giờ dự án – không tải điểm thô của khoảng dài
/// (SANFR NFR-PERF-02/03, AC-08; G5-GAP-06). Cảm biến có công thức → giá trị kỹ thuật hiện hành; không có → số đo.
/// Số đo INVALID và số bị Loại khi xem xét (REJECTED) không vào TB/min/max nhưng được đếm (Bad).
/// </summary>
public sealed class DataSeriesQueries(ClickHouseClient ch, LongRangeOptions? longRange = null)
{
    public const string Raw = "RAW", Hour = "HOUR", Day = "DAY", Week = "WEEK";
    public static readonly string[] Resolutions = [Raw, Hour, Day, Week];
    private static readonly JsonSerializerOptions Json = new();

    /// <summary>
    /// Nguồn (measured_at, value, quality, ids) đã khử trùng: kết quả kỹ thuật bản tính mới nhất, hoặc số đo thô mỗi mẫu một dòng.
    /// QM-11: <paramref name="current"/> = đọc bảng phụ engineering_current FINAL (một dòng mỗi thời điểm đo, bản tính mới nhất) thay vì argMax GROUP BY
    /// trên engineering_result – cùng ngữ nghĩa «hiện hành», ít dòng/cột hơn và không cần bảng băm cho hàng triệu thời điểm đo.
    /// </summary>
    private string Source(bool engineering, MarkSpec? mark = null, bool current = false) => engineering && current
        ? $"""
          SELECT measured_at, value, quality, CAST([], 'Array(String)') AS ids, CAST(NULL, 'Nullable(String)') AS reason
          FROM {ch.Database}.engineering_current FINAL
          WHERE project_id = {"{p:UUID}"} AND measurement_id = {"{m:UUID}"} AND measured_at >= {"{a:DateTime64(3, 'UTC')}"} AND measured_at < {"{b:DateTime64(3, 'UTC')}"}
          """
        : engineering
        ? $"""
          SELECT measured_at, r.1 AS value, r.2 AS quality, r.3 AS ids, r.4 AS reason FROM (
            SELECT measured_at, argMax(tuple(value, quality, arrayMap(x -> toString(x), input_sample_ids), reason), computed_at) AS r
            FROM {ch.Database}.engineering_result
            WHERE project_id = {"{p:UUID}"} AND measurement_id = {"{m:UUID}"} AND measured_at >= {"{a:DateTime64(3, 'UTC')}"} AND measured_at < {"{b:DateTime64(3, 'UTC')}"}
            GROUP BY measured_at)
          """
        : $"""
          SELECT measured_at, value, quality, ids, reason FROM (
            SELECT measured_at, raw_number AS value, if(quality_source IS NULL, 'VALID', 'SUSPECT') AS quality, CAST([], 'Array(String)') AS ids,
                   CAST(quality_source, 'Nullable(String)') AS reason,
                   server_received_at AS rcv, {Analytics.AnalyticsService.ManualKey} AS mk
            FROM {ch.Database}.raw_reading
            WHERE project_id = {"{p:UUID}"} AND measurement_id = {"{m:UUID}"} AND measured_at >= {"{a:DateTime64(3, 'UTC')}"} AND measured_at < {"{b:DateTime64(3, 'UTC')}"}
              AND raw_kind = 'number'
            ORDER BY rcv DESC LIMIT 1 BY mk)
          """ is var raw && mark is null ? raw
        // QĐ 25/11 – giá trị tại mốc: mỗi mốc chu kỳ (giờ dự án) một số đo gần mốc nhất; bằng nhau → số sớm hơn. Số đo gốc vẫn xem được (all=true).
        : $"""
          SELECT r.1 AS measured_at, r.2 AS value, r.3 AS quality, CAST([], 'Array(String)') AS ids, r.4 AS reason FROM (
            SELECT intDiv(toUnixTimestamp64Milli(measured_at) + {"{off:Int64}"} + intDiv({"{pm:Int64}"}, 2), {"{pm:Int64}"}) AS mk,
                   argMin(tuple(measured_at, value, quality, reason), tuple(abs(toUnixTimestamp64Milli(measured_at) + {"{off:Int64}"} - mk * {"{pm:Int64}"}), measured_at)) AS r
            FROM ({raw}) GROUP BY mk)
          """;

    /// <summary>Áp quyết định xem xét: Loại → REJECTED; Chấp nhận số nghi vấn → VALID (cùng quy tắc ReadingReviewRules.Apply).</summary>
    private string Reviewed(bool engineering, MarkSpec? mark, ReviewOverlay? rv, bool current = false) => rv is null || rv.IsEmpty ? Source(engineering, mark, current) : $"""
        SELECT measured_at, value,
               multiIf(has({"{rj:Array(DateTime64(3, 'UTC'))}"}, measured_at), 'REJECTED',
                       quality = 'SUSPECT' AND has({"{ac:Array(DateTime64(3, 'UTC'))}"}, measured_at), 'VALID', quality) AS quality, ids, reason
        FROM ({Source(engineering, mark, current)})
        """;

    /// <summary>QM-11: FINAL chỉ gộp trong từng phân vùng tháng – đúng vì khóa (…, measured_at) luôn nằm trọn trong một phân vùng toYYYYMM(measured_at).</summary>
    private static void AddCurrent(Dictionary<string, string> p, bool current)
    {
        if (current) p["do_not_merge_across_partitions_select_final"] = "1";
    }

    private static void AddReview(Dictionary<string, string> p, ReviewOverlay? rv)
    {
        if (rv is null || rv.IsEmpty) return;
        static string Arr(IEnumerable<DateTimeOffset> ts) => "[" + string.Join(",", ts.Select(t => $"'{T(t)}'")) + "]";
        p["param_rj"] = Arr(rv.Rejected); p["param_ac"] = Arr(rv.Accepted);
    }

    private static void AddMark(Dictionary<string, string> p, MarkSpec? mark)
    {
        if (mark is null) return;
        p["param_off"] = mark.OffsetMs(DateTimeOffset.UtcNow).ToString(CultureInfo.InvariantCulture);
        p["param_pm"] = (mark.PeriodSeconds * 1000L).ToString(CultureInfo.InvariantCulture);
    }

    private static string Bucket(string res) => res switch
    {
        Hour => "toStartOfHour(measured_at, {z:String})",
        Day => "toStartOfDay(measured_at, {z:String})",
        Week => "toDateTime(toMonday(measured_at, {z:String}), {z:String})", // tuần bắt đầu thứ Hai (ISO)
        _ => throw new ArgumentException(res),
    };

    /// <summary>Các dòng có mốc &lt; <paramref name="before"/>, mới nhất trước, tối đa <paramref name="limit"/>.</summary>
    public Task<List<SeriesRow>> PageAsync(Guid project, Guid measurement, bool engineering, string res, string tz, DateTimeOffset from, DateTimeOffset to,
        DateTimeOffset before, int limit, CancellationToken ct, MarkSpec? mark = null, ReviewOverlay? review = null)
    {
        var p = P(project, measurement, from, to, tz);
        var current = SeriesSource.UseCurrent(longRange, engineering, res, from, to);
        AddMark(p, mark); AddReview(p, review); AddCurrent(p, current);
        p["param_c"] = T(before); p["param_n"] = limit.ToString(CultureInfo.InvariantCulture);
        var sql = res == Raw
            ? $"""
              SELECT measured_at AS t, value AS avg, value AS min, value AS max, toInt32(1) AS n, toInt32(quality IN ('INVALID', 'REJECTED')) AS bad, quality, ids, reason
              FROM ({Reviewed(engineering, mark, review)})
              WHERE measured_at < {"{c:DateTime64(3, 'UTC')}"}
              ORDER BY measured_at DESC LIMIT {"{n:UInt32}"} FORMAT JSONEachRow
              """
            : $"""
              SELECT bucket AS t, avgIf(value, ok) AS avg, minIf(value, ok) AS min, maxIf(value, ok) AS max,
                     toInt32(countIf(ok)) AS n, toInt32(countIf(NOT ok AND NOT susp)) AS bad, CAST(NULL, 'Nullable(String)') AS quality, CAST([], 'Array(String)') AS ids,
                     CAST(NULL, 'Nullable(String)') AS reason
              FROM (SELECT {Bucket(res)} AS bucket, value, quality = 'SUSPECT' AS susp,
                           (value IS NOT NULL AND quality NOT IN ('INVALID', 'REJECTED', 'SUSPECT')) AS ok FROM ({Reviewed(engineering, mark, review, current)}))
              WHERE bucket < {"{c:DateTime64(3, 'UTC')}"}
              GROUP BY bucket ORDER BY bucket DESC LIMIT {"{n:UInt32}"} FORMAT JSONEachRow
              """;
        return Rows<SeriesRow>(sql, p, ct);
    }

    public async Task<SeriesSummary> SummaryAsync(Guid project, Guid measurement, bool engineering, DateTimeOffset from, DateTimeOffset to, CancellationToken ct,
        MarkSpec? mark = null, ReviewOverlay? review = null)
    {
        var current = SeriesSource.UseCurrent(longRange, engineering, null, from, to); // QM-11: tóm tắt chỉ cần value/quality
        var sql = $"""
            SELECT toInt32(countIf(ok)) AS n, toInt32(countIf(NOT ok AND NOT susp)) AS bad, toInt32(countIf(susp)) AS suspect,
                   minIf(value, ok) AS min, maxIf(value, ok) AS max, avgIf(value, ok) AS avg,
                   argMinIf(value, measured_at, ok) AS first, if(countIf(ok) = 0, NULL, minIf(measured_at, ok)) AS first_at,
                   argMaxIf(value, measured_at, ok) AS last, if(countIf(ok) = 0, NULL, maxIf(measured_at, ok)) AS last_at
            FROM (SELECT measured_at, value, quality = 'SUSPECT' AS susp,
                         (value IS NOT NULL AND quality NOT IN ('INVALID', 'REJECTED', 'SUSPECT')) AS ok FROM ({Reviewed(engineering, mark, review, current)}))
            FORMAT JSONEachRow
            """;
        var p = P(project, measurement, from, to, "UTC");
        AddMark(p, mark); AddReview(p, review); AddCurrent(p, current);
        return (await Rows<SeriesSummary>(sql, p, ct)).Single();
    }

    /// <summary>
    /// QM-12 (xuất theo luồng): trước khi ghi tệp cần biết số dòng (dòng đầu tệp ghi «n dòng», nhật ký ghi số dòng) mà không dựng hết trong bộ nhớ.
    /// Trong <paramref name="max"/> dòng MỚI NHẤT (như phân trang cũ): N = số dòng, Kept = số dòng không bị Loại/không hợp lệ, Start = mốc cũ nhất được lấy.
    /// </summary>
    public async Task<ExportStats> ExportStatsAsync(Guid project, Guid measurement, bool engineering, string res, string tz, DateTimeOffset from, DateTimeOffset to,
        int max, CancellationToken ct, ReviewOverlay? review = null)
    {
        var p = P(project, measurement, from, to, tz);
        var current = SeriesSource.UseCurrent(longRange, engineering, res, from, to);
        AddReview(p, review); AddCurrent(p, current);
        p["param_n"] = max.ToString(CultureInfo.InvariantCulture);
        // TR-05: max ≤ 0 → đếm TOÀN BỘ (không sắp xếp/LIMIT – không trần dòng xuất)
        var lim = max > 0 ? $" ORDER BY t DESC LIMIT {"{n:UInt32}"}" : "";
        var inner = res == Raw
            ? $"SELECT measured_at AS t, quality FROM ({Reviewed(engineering, null, review)}){lim}"
            : $"""
              SELECT bucket AS t, CAST(NULL, 'Nullable(String)') AS quality FROM (SELECT {Bucket(res)} AS bucket FROM ({Reviewed(engineering, null, review, current)}))
              GROUP BY bucket{lim}
              """;
        var sql = $"""
            SELECT toInt32(count()) AS n, toInt32(countIf(ifNull(quality, '') NOT IN ('REJECTED', 'INVALID'))) AS kept, min(t) AS start
            FROM ({inner}) FORMAT JSONEachRow
            """;
        return (await Rows<ExportStats>(sql, p, ct)).Single();
    }

    /// <summary>GD-v3 3.2 (mục 42): bản hiệu chuẩn / zero của từng kết quả kỹ thuật (bản tính mới nhất mỗi mốc) – để xuất «hệ số hiệu chuẩn tại thời điểm đo».</summary>
    public Task<List<CalibrationRef>> CalibrationRefsAsync(Guid project, Guid measurement, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var sql = $"""
            SELECT measured_at AS t, toString(r.1) AS cal, toString(r.2) AS zero FROM (
              SELECT measured_at, argMax(tuple(calibration_id, zero_id), computed_at) AS r
              FROM {ch.Database}.engineering_result
              WHERE project_id = {"{p:UUID}"} AND measurement_id = {"{m:UUID}"} AND measured_at >= {"{a:DateTime64(3, 'UTC')}"} AND measured_at < {"{b:DateTime64(3, 'UTC')}"}
              GROUP BY measured_at)
            FORMAT JSONEachRow
            """;
        return Rows<CalibrationRef>(sql, P(project, measurement, from, to, "UTC"), ct);
    }

    /// <summary>QM-12: giải mã từng dòng khi đọc luồng – không giữ thêm cả chuỗi phản hồi.</summary>
    private async Task<List<R>> Rows<R>(string sql, Dictionary<string, string> p, CancellationToken ct)
    {
        var list = new List<R>();
        await foreach (var r in ch.QueryRowsAsync<R>(sql, p, ct, Json)) list.Add(r);
        return list;
    }

    private static string T(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
    private static Dictionary<string, string> P(Guid project, Guid measurement, DateTimeOffset a, DateTimeOffset b, string tz) => new()
    {
        ["param_p"] = project.ToString(), ["param_m"] = measurement.ToString(), ["param_a"] = T(a), ["param_b"] = T(b), ["param_z"] = tz,
    };
}
