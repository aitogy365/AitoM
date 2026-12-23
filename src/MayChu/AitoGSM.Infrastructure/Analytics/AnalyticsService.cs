using Microsoft.Extensions.Configuration;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AitoGSM.Contracts.Ingestion;
using AitoGSM.Domain.Analytics;
using AitoGSM.Infrastructure.Alarms;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Infrastructure.Analytics;

public sealed record AnalysisParams(int HampelWindow = 7, double HampelK = 3.0, int StuckMinRun = 0, bool IncludeSuspect = false, int? ExpectedSeconds = null,
    double Repeatability = 0);

/// <summary>Một điểm chuỗi kèm cờ QA (không sửa giá trị nguồn).</summary>
public sealed record SeriesPoint(string Key, DateTimeOffset MeasuredAt, DateTimeOffset ReceivedAt, double? Value, string? Unit, string Quality, string Segment,
    List<string> Flags, bool Included);

/// <summary>
/// Dịch vụ phân tích chính thức duy nhất (ANA-SRS-001). Đọc EngineeringResult (phép đo là đầu ra công thức) hoặc số đo gốc, ghim mốc dữ liệu
/// (data cutoff), chạy Cổng QA → phân đoạn → thống kê bền vững → Theil–Sen/Mann–Kendall → Hampel/bước nhảy/kẹt số/khoảng thiếu, lưu phiên BẤT BIẾN.
/// Chạy theo yêu cầu, không chặn tiếp nhận (ANA-SRS-008). Giới hạn 20.000 điểm/phiên.
/// </summary>
public sealed class AnalyticsService(AitoDbContext db, ClickHouseClient ch, AlarmService alarms, TimeProvider clock, IConfiguration config)
{
    public const string MethodVersion = "ANA-R01-1.0.0";

    /// <summary>
    /// Khóa khử trùng số đo (QĐ-G1-03, 28/11/2026): mẫu nhập tay (mã "M|…") có thể được SỬA bằng mẫu mới cùng thời điểm → chỉ lấy bản ghi nhận sau cùng
    /// tại mỗi thời điểm; mẫu khác (logger, cổng thu) giữ nguyên mỗi sample_id một dòng như trước.
    /// </summary>
    public const string ManualKey = "if(startsWith(source_sample_id, 'M|'), concat('M|', toString(measured_at)), toString(sample_id))";
    /// <summary>TR-01: trần an toàn bộ nhớ MẶC ĐỊNH cho màn hình Phân tích (Analytics:MaxPoints, cấu hình được; 0 = không giới hạn). Khi vượt: giữ phần MỚI NHẤT
    /// và báo «truncated». Các tiến trình nội bộ (An toàn đập, Dự báo, Bài toán) đọc TOÀN BỘ chuỗi (maxPoints = null).</summary>
    public const int DefaultScreenMaxPoints = 200_000;
    /// <summary>Trần an toàn bộ nhớ của màn hình Phân tích (null = không giới hạn).</summary>
    public int? ScreenMaxPoints => config.GetValue("Analytics:MaxPoints", DefaultScreenMaxPoints) is > 0 and var n ? n : null;
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };

    private sealed record Row(
        [property: JsonPropertyName("k")] string Key, [property: JsonPropertyName("measured_at")] DateTime MeasuredAt,
        [property: JsonPropertyName("v")] double? Value, [property: JsonPropertyName("u")] string? Unit, [property: JsonPropertyName("q")] string? Quality,
        [property: JsonPropertyName("tq")] string? TimestampQuality, [property: JsonPropertyName("seg")] string? Segment, [property: JsonPropertyName("rcv")] DateTime Received);

    /// <summary>
    /// TR-01: câu truy vấn chuỗi. <paramref name="limit"/> = null → toàn bộ chuỗi (không LIMIT số dòng); có giới hạn → chọn limit+1 điểm MỚI NHẤT rồi xếp lại
    /// tăng dần (trước đây chọn phần SỚM NHẤT nên mất số liệu mới).
    /// </summary>
    public static string SeriesSql(bool eng, string database, int? limit)
    {
        var inner = eng
            ? $"""
              SELECT toString(run_id) AS k, measured_at, value AS v, unit AS u, quality AS q, '' AS tq,
                     concat(toString(ifNull(calibration_id, toUUID('00000000-0000-0000-0000-000000000000'))), '|', toString(ifNull(zero_id, toUUID('00000000-0000-0000-0000-000000000000')))) AS seg,
                     computed_at AS rcv
              FROM {database}.engineering_result
              WHERE project_id = {"{p:UUID}"} AND measurement_id = {"{m:UUID}"} AND measured_at >= {"{f:DateTime64(3, 'UTC')}"} AND measured_at <= {"{t:DateTime64(3, 'UTC')}"}
                AND computed_at <= {"{c:DateTime64(3, 'UTC')}"}
              ORDER BY measured_at, computed_at DESC LIMIT 1 BY measured_at
              """
            : $"""
              SELECT toString(sample_id) AS k, measured_at, raw_number AS v, source_unit AS u, quality_source AS q, source_timestamp_quality AS tq,
                     toString(ifNull(mapping_revision, 0)) AS seg, server_received_at AS rcv, {ManualKey} AS mk
              FROM {database}.raw_reading
              WHERE project_id = {"{p:UUID}"} AND measurement_id = {"{m:UUID}"} AND measured_at >= {"{f:DateTime64(3, 'UTC')}"} AND measured_at <= {"{t:DateTime64(3, 'UTC')}"}
                AND persisted_at <= {"{c:DateTime64(3, 'UTC')}"}
              ORDER BY rcv DESC LIMIT 1 BY mk
              """;
        const string cols = "k, measured_at, v, u, q, tq, seg, rcv";
        return limit is { } n
            ? $"SELECT {cols} FROM (SELECT {cols} FROM ({inner}) ORDER BY measured_at DESC, k DESC LIMIT {n + 1})\nORDER BY measured_at, k\nFORMAT JSONEachRow"
            : $"SELECT {cols} FROM ({inner})\nORDER BY measured_at, k\nFORMAT JSONEachRow";
    }

    /// <summary>Đọc chuỗi + Cổng QA (ALG-01…06). Không ghi gì.</summary>
    public async Task<(List<SeriesPoint> Points, string Unit, string Source, int ExpectedSeconds, bool Truncated)> SeriesAsync(Guid projectId, Guid measurementId,
        DateTimeOffset from, DateTimeOffset to, DateTimeOffset cutoff, AnalysisParams p, CancellationToken ct, int? maxPoints = null)
    {
        var unit = await (from m in db.Measurements.AsNoTracking() join q in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals q.QuantityId
                          where m.MeasurementId == measurementId select q.CanonicalUnit).SingleAsync(ct);
        var eng = await db.Formulas.AsNoTracking().AnyAsync(f => f.OutputMeasurementId == measurementId && f.Status == ApprovalStatuses.Approved && f.SupersededAt == null, ct);
        var expected = p.ExpectedSeconds ?? (await alarms.PollSecondsAsync([measurementId], ct)).GetValueOrDefault(measurementId, AlarmService.DefaultPollSeconds);
        static string T(DateTimeOffset d) => d.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        var prm = new Dictionary<string, string> { ["param_p"] = projectId.ToString(), ["param_m"] = measurementId.ToString(), ["param_f"] = T(from), ["param_t"] = T(to), ["param_c"] = T(cutoff) };
        var limit = maxPoints is > 0 ? maxPoints : null;
        var sql = SeriesSql(eng, ch.Database, limit);
        var text = await ch.QueryAsync(sql, prm, ct);
        var rows = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonSerializer.Deserialize<Row>(l)!).ToList();
        var truncated = limit is { } lim && rows.Count > lim;
        if (truncated) rows.RemoveAt(0); // dòng thừa là dòng CŨ nhất (giữ phần mới nhất)

        var pts = new List<SeriesPoint>(rows.Count);
        foreach (var g in rows.GroupBy(r => r.MeasuredAt))
        {
            var list = g.ToList();
            for (var i = 0; i < list.Count; i++)
            {
                var r = list[i];
                var flags = new List<string>();
                var quality = eng ? r.Quality ?? "UNAVAILABLE" : r.Quality is null ? "VALID" : "SUSPECT";
                if (!eng && r.Quality is not null) flags.Add("SOURCE_FLAG:" + r.Quality);
                if (r.Value is not { } v || !double.IsFinite(v)) { flags.Add("MISSING_VALUE"); quality = "UNAVAILABLE"; }
                if (!string.Equals(r.Unit, unit, StringComparison.Ordinal)) { flags.Add("UNIT_MISMATCH"); quality = "INVALID"; } // ANA-SRS-020
                if (!eng && r.TimestampQuality == SourceTimestampQualities.Unknown) flags.Add("CLOCK_UNTRUSTED"); // ANA-SRS-022
                var mAt = new DateTimeOffset(DateTime.SpecifyKind(r.MeasuredAt, DateTimeKind.Utc)); var rAt = new DateTimeOffset(DateTime.SpecifyKind(r.Received, DateTimeKind.Utc));
                if (mAt > rAt.AddMinutes(5)) flags.Add("FUTURE_TIMESTAMP");
                if (rAt - mAt > TimeSpan.FromSeconds(3 * Math.Max(expected, 60))) flags.Add("LATE_ARRIVAL"); // gửi bù – giữ measuredAt gốc (ANA-SRS-011/024)
                if (list.Count > 1) flags.Add(list.All(x => x.Value == list[0].Value) ? (i == 0 ? "DUPLICATE_KEPT" : "DUPLICATE") : "CONFLICT"); // ANA-SRS-013/014
                var included = flags.All(f => f is not ("DUPLICATE" or "CONFLICT" or "CLOCK_UNTRUSTED" or "FUTURE_TIMESTAMP"))
                    && (quality == "VALID" || (p.IncludeSuspect && quality == "SUSPECT")); // INVALID không vào xu thế (ANA-SRS-026)
                pts.Add(new SeriesPoint(r.Key, mAt, rAt, r.Value, r.Unit, quality, r.Segment ?? "", flags, included));
            }
        }
        return (pts, unit, eng ? "ENGINEERING" : "RAW", expected, truncated);
    }

    public async Task<AnalysisRun> RunAsync(Guid projectId, Guid measurementId, DateTimeOffset from, DateTimeOffset to, AnalysisParams p, string actor, CancellationToken ct)
    {
        if (p.HampelWindow < 3 || p.HampelWindow % 2 == 0 || p.HampelWindow > 101) throw new AnalyticsException("WINDOW_ODD_REQUIRED");
        if (!(p.HampelK > 0) || p.HampelK > 20) throw new AnalyticsException("K_INVALID");
        if (to <= from) throw new AnalyticsException("RANGE_INVALID"); // TR-01: bỏ trần 400 ngày
        var cutoff = clock.GetUtcNow();
        var (pts, unit, source, expected, truncated) = await SeriesAsync(projectId, measurementId, from, to, cutoff, p, ct, ScreenMaxPoints);

        // Dấu vân tay đầu vào (ALG-17): phạm vi + tham số + phiên bản + (khóa, giá trị) đã sắp xếp. Mốc cutoff không vào fingerprint để cùng dữ liệu → cùng phiên.
        var fp = Fingerprint(projectId, measurementId, from, to, p, pts);
        var existing = await db.AnalysisRuns.AsNoTracking().SingleOrDefaultAsync(r => r.ProjectId == projectId && r.InputFingerprint == fp, ct);
        if (existing is not null) return existing;

        var segments = new List<object>();
        var cases = new List<AnomalyCase>();
        var runId = Guid.CreateVersion7();
        var outlierMarks = new List<object>();
        foreach (var seg in Segments(pts))
        {
            var inc = seg.Where(x => x.Included).ToList();
            var vals = inc.Select(x => x.Value!.Value).ToList();
            object? stats = null, trend = null, mk = null;
            if (vals.Count > 0) { var s = AnalyticsMath.Stats(vals); stats = new { s.N, s.Median, s.Mad, s.Q1, s.Q3, s.Iqr, s.Min, s.Max, quantileMethod = "Hyndman-Fan type 7" }; }
            if (inc.Select(x => x.MeasuredAt).Distinct().Count() >= 3)
            {
                try
                {
                    var (slope, pairs) = AnalyticsMath.TheilSen(inc.Select(x => (x.MeasuredAt, x.Value!.Value)).ToList());
                    var span = (inc[^1].MeasuredAt - inc[0].MeasuredAt).TotalDays;
                    var significant = p.Repeatability <= 0 ? (bool?)null : Math.Abs(slope * span) > p.Repeatability; // ANA-SRS-038
                    trend = new { slopePerDay = slope, unit = $"{unit}/ngày", pairs, spanDays = span, exceedsRepeatability = significant,
                        label = span < 30 ? "TẠM THỜI – chuỗi ngắn, chưa bao phủ chu kỳ mùa/vận hành" : null }; // ANA-SRS-048
                }
                catch (AnalyticsException e) { trend = new { error = e.Code }; }
                var m = AnalyticsMath.MannKendallTest(vals);
                mk = new { m.Status, m.S, m.Z, m.PValue, m.Reason };
            }
            // Hampel – gắn cờ trên các điểm được đưa vào phân tích, trong phân đoạn
            var flags = AnalyticsMath.Hampel(inc.Select(x => x.Value).ToList(), p.HampelWindow, p.HampelK);
            for (var i = 0; i < inc.Count; i++)
                if (flags[i] is Flags.OutlierCandidate or Flags.ZeroDispersionReview)
                {
                    inc[i].Flags.Add(flags[i]);
                    outlierMarks.Add(new { t = inc[i].MeasuredAt, v = inc[i].Value, flag = flags[i] });
                    if (flags[i] == Flags.OutlierCandidate && cases.Count < 200)
                        cases.Add(Case(runId, projectId, measurementId, "OUTLIER", inc[i].MeasuredAt, null, inc[i].Value, $"Hampel w={p.HampelWindow} k={p.HampelK}", "LOW",
                            new { readingKey = inc[i].Key, value = inc[i].Value }));
                }
            foreach (var c in AnalyticsMath.ChangeCandidates(vals, Math.Max(3, p.HampelWindow), p.HampelK, p.Repeatability).Take(50))
                cases.Add(Case(runId, projectId, measurementId, "CHANGE", inc[c.Index].MeasuredAt, null, c.Delta, "Chênh median hai cửa sổ cân bằng", "LOW",
                    new { before = c.Before, after = c.After, delta = c.Delta, window = Math.Max(3, p.HampelWindow) }));
            if (p.StuckMinRun >= 2)
                foreach (var (start, len, v) in AnalyticsMath.StuckRuns(vals, p.StuckMinRun).Take(50))
                    cases.Add(Case(runId, projectId, measurementId, "STUCK", inc[start].MeasuredAt, inc[start + len - 1].MeasuredAt, v, $"≥{p.StuckMinRun} giá trị bằng nhau liên tiếp", "LOW",
                        new { count = len, value = v, note = "Chỉ nghi vấn – xét độ phân giải, DAQ, vận hành" }));
            segments.Add(new
            {
                segmentId = seg[0].Segment, startUtc = seg[0].MeasuredAt, endUtc = seg[^1].MeasuredAt, count = seg.Count, included = inc.Count,
                excluded = seg.Count - inc.Count, stats, trend, mannKendall = mk,
            });
        }

        // Khoảng thiếu theo lịch hiệu lực (thực tế: khoảng cách liên tiếp > 1,5 chu kỳ) – entity riêng, không phải mẫu 0
        var times = pts.Where(x => !x.Flags.Contains("DUPLICATE")).Select(x => x.MeasuredAt).Distinct().Order().ToList();
        var gaps = AnalyticsMath.GapIntervals(times, Math.Max(expected, 60));
        foreach (var g in gaps.Take(100))
            cases.Add(Case(runId, projectId, measurementId, "GAP", g.From, g.To, g.Missing, $"Khoảng cách > 1,5 × {expected} s", "HIGH", new { missing = g.Missing }));
        var expectedCount = times.Count < 2 ? times.Count : (int)Math.Floor((times[^1] - times[0]).TotalSeconds / Math.Max(expected, 60)) + 1;

        var counts = pts.SelectMany(x => x.Flags).GroupBy(f => f.Split(':')[0]).ToDictionary(g => g.Key, g => g.Count());
        var result = new
        {
            source, unit, truncated, expectedSeconds = expected, pointCount = pts.Count, includedCount = pts.Count(x => x.Included),
            completeness = expectedCount == 0 ? (double?)null : Math.Min(1.0, (double)times.Count / expectedCount), expectedCount,
            qualityCounts = pts.GroupBy(x => x.Quality).ToDictionary(g => g.Key, g => g.Count()), flagCounts = counts,
            segments, gaps = gaps.Select(g => new { from = g.From, to = g.To, missing = g.Missing }), outliers = outlierMarks.Take(500),
            caseCount = cases.Count, note = "Kết quả thống kê là chứng cứ tham khảo; không phải cảnh báo an toàn (cảnh báo do Alarm Engine theo ngưỡng đã duyệt).",
        };
        var run = new AnalysisRun
        {
            RunId = runId, ProjectId = projectId, MeasurementId = measurementId, From = from, To = to, DataCutoff = cutoff, MethodVersion = MethodVersion,
            Params = JsonSerializer.SerializeToDocument(p, Json), InputFingerprint = fp, Status = "COMPLETED", CreatedBy = actor, CreatedAt = cutoff,
            Result = JsonSerializer.SerializeToDocument(result, Json),
        };
        db.AnalysisRuns.Add(run);
        db.AnomalyCases.AddRange(cases);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) // phiên trùng do gửi đồng thời → trả phiên đã có
        {
            db.ChangeTracker.Clear();
            return await db.AnalysisRuns.AsNoTracking().SingleAsync(r => r.ProjectId == projectId && r.InputFingerprint == fp, ct);
        }
        return run;
    }

    /// <summary>Tách phân đoạn tại thay đổi hiệu chuẩn/zero (kết quả kỹ thuật) hoặc phiên bản ánh xạ (số đo gốc) – không nối xu thế xuyên mốc (ALG-06).</summary>
    public static List<List<SeriesPoint>> Segments(List<SeriesPoint> pts)
    {
        var res = new List<List<SeriesPoint>>();
        foreach (var x in pts.OrderBy(x => x.MeasuredAt))
        {
            if (res.Count == 0 || res[^1][^1].Segment != x.Segment) res.Add([]);
            res[^1].Add(x);
        }
        return res;
    }

    private static AnomalyCase Case(Guid runId, Guid projectId, Guid measurementId, string kind, DateTimeOffset onset, DateTimeOffset? end, double? mag, string method,
        string confidence, object detail) => new()
    {
        CaseId = Guid.CreateVersion7(), RunId = runId, ProjectId = projectId, MeasurementId = measurementId, Kind = kind, OnsetAt = onset, EndAt = end, Magnitude = mag,
        Method = method, Confidence = confidence, Detail = JsonSerializer.SerializeToDocument(detail, Json),
    };

    private static string Fingerprint(Guid project, Guid measurement, DateTimeOffset from, DateTimeOffset to, AnalysisParams p, List<SeriesPoint> pts)
    {
        var sb = new StringBuilder();
        sb.Append(project).Append('|').Append(measurement).Append('|').Append(from.UtcTicks).Append('|').Append(to.UtcTicks).Append('|')
          .Append(JsonSerializer.Serialize(p, Json)).Append('|').Append(MethodVersion).Append('\n');
        foreach (var x in pts) sb.Append(x.Key).Append(';').Append(x.MeasuredAt.UtcTicks).Append(';').Append(x.Value?.ToString("R", CultureInfo.InvariantCulture)).Append(';').Append(x.Quality).Append('\n');
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }
}
