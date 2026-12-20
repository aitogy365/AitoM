using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using AitoGSM.Contracts.Ingestion;
using AitoGSM.Domain.Alarms;
using AitoGSM.Domain.Temporal;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Infrastructure.Alarms;

/// <summary>
/// Đánh giá vượt ngưỡng phía máy chủ (ALM-R01). Đọc số đo MỚI ĐƯỢC LƯU (raw_reading.persisted_at / engineering_result.computed_at) của các phép đo
/// có quy tắc, đánh giá theo measuredAt và quy tắc hiệu lực tại thời điểm đó, ghi phiên đánh giá chỉ-ghi-thêm, cập nhật vòng đời sự kiện,
/// tạo thông báo trong ứng dụng trong CÙNG giao dịch. Chạy độc lập với tiếp nhận – lỗi ở đây không chặn thu dữ liệu (ALM-SRS-49).
/// Phép đo là đầu ra công thức → dùng kết quả kỹ thuật (không tính lại Sensor Engine, ALM-SRS-03); còn lại → số đo gốc.
/// </summary>
public sealed class AlarmService(AitoDbContext db, ClickHouseClient ch, TimeProvider clock)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    public const int BatchLimit = 5000;
    /// <summary>Mốc mặc định khi chưa biết chu kỳ đọc (giây).</summary>
    public const int DefaultPollSeconds = 300;
    private const long AdvisoryLock = 0x41_4C_4D_31; // "ALM1" – một tiến trình đánh giá tại một thời điểm (ALM-TC-040)

    public static IReadOnlyList<ThresholdLevel> Levels(ThresholdRule r) => JsonSerializer.Deserialize<List<ThresholdLevel>>(r.Levels.RootElement.GetRawText(), Json)!;

    public sealed record Row(
        [property: JsonPropertyName("k")] string Key,
        [property: JsonPropertyName("mid")] Guid MeasurementId,
        [property: JsonPropertyName("measured_at")] DateTime MeasuredAt,
        [property: JsonPropertyName("v")] double? Value,
        [property: JsonPropertyName("u")] string? Unit,
        [property: JsonPropertyName("q")] string? Quality,
        [property: JsonPropertyName("tq")] string? TimestampQuality,
        [property: JsonPropertyName("cal")] string? Calibration,
        [property: JsonPropertyName("zero")] string? Zero,
        [property: JsonPropertyName("rcv")] DateTime Received,
        [property: JsonPropertyName("ts")] DateTime Ts);

    /// <summary>Một lượt: trả số phiên đánh giá đã ghi.</summary>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        if (!db.Database.IsNpgsql()) return 0;
        await EnsureStatesAsync(ct);
        var states = await db.AlarmStates.AsNoTracking().ToListAsync(ct);
        if (states.Count == 0) return 0;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var got = await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({AdvisoryLock}) AS \"Value\"").SingleAsync(ct);
        if (!got) return 0;

        var engOutputs = (await db.Formulas.AsNoTracking().Where(f => f.Status == ApprovalStatuses.Approved && f.SupersededAt == null)
            .Select(f => f.OutputMeasurementId).ToListAsync(ct)).ToHashSet();
        var now = clock.GetUtcNow();
        var upTo = now.AddSeconds(-2); // chừa độ trễ ghi ClickHouse
        var total = 0;
        foreach (var (src, group) in states.GroupBy(s => engOutputs.Contains(s.MeasurementId) ? "ENG" : "RAW").Select(g => (g.Key, g.ToList())))
        {
            var rows = await FetchAsync(src, group, upTo, ct);
            if (rows.Count == 0) continue;
            var polls = await PollSecondsAsync(group.Select(s => s.MeasurementId).ToList(), ct);
            // QĐ 25/11 – giá trị tại mốc: số đo gốc (phép đo không qua công thức) chỉ đánh giá MỘT số đo mỗi mốc chu kỳ; kết quả kỹ thuật đã chọn tại lõi tính.
            var specs = src == "RAW" ? await MarkSpecs.ForAsync(db, group.Select(s => s.MeasurementId).ToList(), now, ct) : [];
            foreach (var g in rows.GroupBy(r => r.MeasurementId))
            {
                var st = await db.AlarmStates.SingleAsync(s => s.MeasurementId == g.Key, ct);
                var mine = g.Where(r => Utc(r.Ts) > st.Watermark).ToList();
                if (mine.Count == 0) continue;
                DateTime? next = mine.Max(r => Utc(r.Ts));
                var todo = mine;
                if (specs.TryGetValue(g.Key, out var spec))
                {
                    var plan = await PlanMarksAsync(st, spec, mine, upTo, ct);
                    todo = [.. plan.Selected];
                    next = MarkSelection.NextWatermark(mine, r => Utc(r.Ts), plan.HoldFromPersisted);
                }
                if (todo.Count > 0) total += await ProcessAsync(st, src, todo, polls.GetValueOrDefault(g.Key, DefaultPollSeconds), now, ct);
                if (next is not { } nw) continue; // mọi số đo mới thuộc mốc còn chờ → lượt sau xét lại
                st.Watermark = new DateTimeOffset(Utc(nw));
                st.UpdatedAt = now;
                await db.SaveChangesAsync(ct);
            }
        }
        await tx.CommitAsync(ct);
        return total;
    }

    /// <summary>
    /// Mọi phép đo có quy tắc ngưỡng đang hiệu lực phải có trạng thái theo dõi – kể cả quy tắc tạo từ Cài đặt › Thiết lập (lắp cảm biến kèm 3 ngưỡng)
    /// hoặc khôi phục từ Thùng rác (trước 25/11 hai đường này không tạo trạng thái → không bao giờ được đánh giá). Mốc bắt đầu: 15 phút trước,
    /// như khi đặt ngưỡng ở trang Ngưỡng cảnh báo.
    /// </summary>
    private async Task EnsureStatesAsync(CancellationToken ct)
    {
        var missing = await db.ThresholdRules.AsNoTracking()
            .Where(r => r.Status == AlarmRuleStatuses.Active && r.EffectiveTo == null && !db.AlarmStates.Any(s => s.MeasurementId == r.MeasurementId))
            .Select(r => new { r.MeasurementId, r.ProjectId }).Distinct().ToListAsync(ct);
        if (missing.Count == 0) return;
        var now = clock.GetUtcNow();
        foreach (var m in missing)
            db.AlarmStates.Add(new AlarmMeasurementState
            {
                MeasurementId = m.MeasurementId, ProjectId = m.ProjectId, Tracker = JsonSerializer.SerializeToDocument(new EpisodeState(), Json),
                Watermark = now.AddMinutes(-15), UpdatedAt = now,
            });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { db.ChangeTracker.Clear(); } // tạo đồng thời ở nơi khác → lượt sau đọc lại
    }

    private async Task<int> ProcessAsync(AlarmMeasurementState st, string src, List<Row> rows, int pollSeconds, DateTimeOffset now, CancellationToken ct)
    {
        var rules = await db.ThresholdRules.AsNoTracking().Where(r => r.MeasurementId == st.MeasurementId && (r.Status == AlarmRuleStatuses.Active || r.Status == AlarmRuleStatuses.Superseded))
            .OrderBy(r => r.EffectiveFrom).ToListAsync(ct);
        var tracker = JsonSerializer.Deserialize<EpisodeState>(st.Tracker.RootElement.GetRawText(), Json) ?? new EpisodeState();
        var episode = st.OpenEpisodeId is { } eid ? await db.AlarmEpisodes.SingleOrDefaultAsync(e => e.EpisodeId == eid, ct) : null;
        var staleAfter = DataFreshness.MaxAge(pollSeconds);
        var reservoirCache = new Dictionary<Guid, List<(DateTimeOffset T, double V)>>();
        var n = 0;
        foreach (var r in rows.OrderBy(r => r.MeasuredAt).ThenBy(r => r.Ts))
        {
            var measuredAt = new DateTimeOffset(Utc(r.MeasuredAt));
            var rule = rules.LastOrDefault(x => x.EffectiveFrom <= measuredAt && (x.EffectiveTo is null || x.EffectiveTo > measuredAt));
            if (rule is null) continue; // không có quy tắc hiệu lực tại thời điểm đo → NOT_CONFIGURED (không lưu phiên)
            const int version = 1;
            var key = src == "ENG" ? $"{r.Key}|{measuredAt.UtcDateTime:O}" : r.Key;
            if (await db.AlarmEvaluations.AnyAsync(e => e.RuleId == rule.RuleId && e.ReadingKey == key && e.ResultVersion == version, ct)) continue; // gửi lặp (ALM-TC-019)
            var input = new AlarmInput(key, version, measuredAt, new DateTimeOffset(Utc(r.Received)), r.Value, r.Unit,
                src == "ENG" ? (r.Quality ?? "UNKNOWN") : r.Quality is null ? "VALID" : "SUSPECT",
                src == "ENG" || r.TimestampQuality is SourceTimestampQualities.SourceClock or SourceTimestampQualities.EdgeAssigned or SourceTimestampQualities.ManualRecorded,
                Guid.TryParse(r.Calibration, out var cal) ? cal : null, Guid.TryParse(r.Zero, out var zero) ? zero : null);
            var levels = Levels(rule);
            double? baseline = null;
            if (levels.Any(l => l.Kind == ThresholdKinds.BaselineDelta))
                baseline = await db.Baselines.AsNoTracking().Where(b => b.MeasurementId == st.MeasurementId && b.Status == ApprovalStatuses.Approved && b.SupersededAt == null
                        && b.Unit == rule.Unit && b.EffectiveFrom <= measuredAt && (b.EffectiveTo == null || b.EffectiveTo > measuredAt))
                    .Select(b => (double?)b.Value).FirstOrDefaultAsync(ct);
            var prev = st.LastValue is { } lv && st.LastLiveMeasuredAt is { } lt
                ? new AlarmInput("prev", 1, lt, lt, lv, rule.Unit, "VALID", true, st.LastCalibrationId, st.LastZeroId) : null;
            double? reservoir = null;
            if (levels.FirstOrDefault(l => l.Kind == ThresholdKinds.Reservoir) is { } rl)
                reservoir = await ReservoirAtAsync(st.ProjectId, rl.ReservoirMeasurementId, measuredAt, reservoirCache, ct); // GD-v3 4.2
            var verdict = ThresholdEngine.Evaluate(input, rule.Unit, levels, baseline, prev, tracker.Samples, reservoir); // TT1: tốc độ theo cửa sổ

            // Gửi bù: số đo cũ hơn số đo trực tiếp đã xử lý, hoặc đã quá hạn độ mới lúc nhận → chỉ ghi lịch sử (ALM-SRS-21, ALM-TC-025).
            var historical = (st.LastLiveMeasuredAt is { } last && measuredAt <= last) || now - measuredAt > staleAfter;
            db.AlarmEvaluations.Add(new AlarmEvaluation
            {
                EvaluationId = Guid.CreateVersion7(), ProjectId = st.ProjectId, MeasurementId = st.MeasurementId, RuleId = rule.RuleId, RuleRevision = rule.Revision,
                ReadingKey = key, ResultVersion = version, Source = src, MeasuredAt = measuredAt, ReceivedAt = input.ReceivedAt, Value = r.Value, Unit = r.Unit,
                Quality = input.Quality, State = verdict.State, Level = verdict.Level, Compared = verdict.Compared, Limit = verdict.Limit,
                Reason = verdict.Reason, HistoricalOnly = historical, EvaluatedAt = now,
            });
            n++;
            if (historical) continue;

            st.LastLiveMeasuredAt = measuredAt;
            st.LastLiveState = verdict.State;
            if (verdict.State != AlarmStates.InsufficientData && r.Value is { } val) { st.LastValue = val; st.LastCalibrationId = input.CalibrationId; st.LastZeroId = input.ZeroId; }
            if (episode is not null && r.Value is { } cur)
            {
                episode.LastValue = cur; episode.LastMeasuredAt = measuredAt; episode.LastReceivedAt = input.ReceivedAt;
                if (verdict.Limit is { } lim) episode.LastLimit = lim;
                if (episode.PeakValue is null || Math.Abs(cur) > Math.Abs(episode.PeakValue.Value)) episode.PeakValue = cur;
            }
            var t = EpisodeTracker.Step(tracker, verdict, levels, measuredAt); // TT1: N trong M, thời gian tối thiểu
            EpisodeTracker.Remember(tracker, input, levels);
            if (t is null) continue;
            var to = levels.FirstOrDefault(l => l.Rank == t.ToRank);
            var fromL = levels.FirstOrDefault(l => l.Rank == t.FromRank);
            var reopened = false;
            if (episode is null && t.ToRank > 0)
            {
                // GD-v3 4.1: hồ sơ đã hết vượt nhưng CHƯA đóng → vượt lặp lại ghi vào chính hồ sơ đó (không tạo hồ sơ mới)
                var lastEp = await db.AlarmEpisodes.Where(e => e.MeasurementId == st.MeasurementId).OrderByDescending(e => e.OpenedAt).FirstOrDefaultAsync(ct);
                if (lastEp is not null && AlarmHandling.ReopenInsteadOfNew(lastEp.Status, lastEp.ClosedAt))
                {
                    episode = lastEp; reopened = true;
                    episode.Status = "ACTIVE"; episode.ClearedAt = null; episode.ClearedReadingKey = null; episode.RuleId = rule.RuleId;
                    st.OpenEpisodeId = episode.EpisodeId;
                }
            }
            if (episode is null && t.ToRank > 0)
            {
                episode = new AlarmEpisode
                {
                    EpisodeId = Guid.CreateVersion7(), ProjectId = st.ProjectId, MeasurementId = st.MeasurementId, RuleId = rule.RuleId, Status = "ACTIVE",
                    LevelRank = t.ToRank, LevelCode = to!.Code, LevelLabel = to.LabelVi, OpenedAt = measuredAt, OpenedReadingKey = key, DetectedAt = now,
                    LastValue = r.Value, LastLimit = verdict.Limit, Unit = rule.Unit, LastMeasuredAt = measuredAt, LastReceivedAt = input.ReceivedAt, PeakValue = r.Value,
                };
                db.AlarmEpisodes.Add(episode);
                st.OpenEpisodeId = episode.EpisodeId;
            }
            if (episode is null) continue;
            episode.TransitionCount++;
            var tr = new AlarmTransition
            {
                TransitionId = Guid.CreateVersion7(), EpisodeId = episode.EpisodeId, Seq = episode.TransitionCount, FromRank = t.FromRank, ToRank = t.ToRank,
                FromLevel = fromL?.Code, ToLevel = to?.Code, ChangedAt = measuredAt, DetectedAt = now, CauseReadingKey = key, RuleId = rule.RuleId, RuleRevision = rule.Revision,
                Value = r.Value, Limit = verdict.Limit,
            };
            db.AlarmTransitions.Add(tr);
            var prevRank = episode.LevelRank;
            if (t.ToRank > 0) { episode.LevelRank = t.ToRank; episode.LevelCode = to!.Code; episode.LevelLabel = to.LabelVi; }
            if (t.ToRank > t.FromRank)
            {
                // GD-2: mở / LÊN cấp → hạn tiếp nhận tính lại theo cấp mới; hồ sơ đã đóng (có lý do khi chưa hồi phục) mà lại lên cấp → mở lại phần xử lý.
                // GD-v3 4.1: vượt lặp lại không cao hơn cấp cũ → giữ mốc và hạn cũ (hạn không tự lùi).
                (episode.LevelSince, episode.AckDueAt) = AlarmHandling.OnRaise(reopened, prevRank, t.ToRank, episode.LevelSince, episode.AckDueAt, measuredAt, to?.AckMinutes);
                if (episode.ClosedAt is not null) { episode.ClosedAt = null; episode.ClosedBy = null; }
            }
            else { episode.Status = "CLEARED"; episode.ClearedAt = measuredAt; episode.ClearedReadingKey = key; st.OpenEpisodeId = null; }
            // Thông báo trong ứng dụng – chỉ khi mở hoặc LÊN cấp (hạ cấp/hồi phục chỉ ghi lịch sử), cùng giao dịch (ALM-ICD-33)
            if (t.ToRank > t.FromRank)
                db.AlarmNotifications.Add(new AlarmNotification
                {
                    NotificationId = Guid.CreateVersion7(), ProjectId = st.ProjectId, EpisodeId = episode.EpisodeId, TransitionId = tr.TransitionId,
                    Channel = "IN_APP", State = "CREATED", CreatedAt = now,
                });
            if (episode.Status == "CLEARED") episode = null;
        }
        st.Tracker = JsonSerializer.SerializeToDocument(tracker, Json);
        return n;
    }

    /// <summary>
    /// GD-v3 4.2 «Theo mực nước hồ»: mực nước hồ (m) hợp lệ gần nhất TRƯỚC hoặc TẠI thời điểm đo, trong vòng 24 giờ. Phép đo mực nước: theo cấp
    /// (ReservoirMeasurementId) hoặc cảm biến «Mực nước thượng lưu» trong cấu hình đập của dự án. Không có → null (không đủ căn cứ, không kết luận).
    /// Đọc một lần mỗi lượt cho mỗi phép đo mực nước (bộ nhớ đệm theo lượt).
    /// </summary>
    private async Task<double?> ReservoirAtAsync(Guid projectId, Guid? measurementId, DateTimeOffset at, Dictionary<Guid, List<(DateTimeOffset T, double V)>> cache, CancellationToken ct)
    {
        var mid = measurementId;
        if (mid is null)
        {
            var cfgs = await db.DamConfigs.AsNoTracking().Where(c => c.ProjectId == projectId && c.SupersededAt == null).Select(c => c.Config).ToListAsync(ct);
            foreach (var c in cfgs)
            {
                if (!c.RootElement.TryGetProperty("instruments", out var ins) || ins.ValueKind != JsonValueKind.Array) continue;
                foreach (var i in ins.EnumerateArray())
                    if (i.TryGetProperty("role", out var r) && r.GetString() == "RESERVOIR_UP" && i.TryGetProperty("measurementId", out var m) && m.TryGetGuid(out var g)) { mid = g; break; }
                if (mid is not null) break;
            }
        }
        if (mid is not { } id) return null;
        if (!cache.TryGetValue(id, out var series))
        {
            var isEng = await db.Formulas.AsNoTracking().AnyAsync(f => f.OutputMeasurementId == id && f.Status == ApprovalStatuses.Approved && f.SupersededAt == null, ct);
            static string T(DateTimeOffset d) => d.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
            var p = new Dictionary<string, string> { ["param_m"] = id.ToString(), ["param_f"] = T(at.AddDays(-3)), ["param_t"] = T(clock.GetUtcNow()) };
            var sql = isEng
                ? $"SELECT measured_at AS t, value AS v FROM {ch.Database}.engineering_result WHERE measurement_id = {{m:UUID}} AND measured_at >= {{f:DateTime64(3, 'UTC')}} AND measured_at <= {{t:DateTime64(3, 'UTC')}} AND quality = 'VALID' AND isNotNull(value) ORDER BY measured_at LIMIT 20000 FORMAT JSONEachRow"
                : $"SELECT measured_at AS t, raw_number AS v FROM {ch.Database}.raw_reading WHERE measurement_id = {{m:UUID}} AND measured_at >= {{f:DateTime64(3, 'UTC')}} AND measured_at <= {{t:DateTime64(3, 'UTC')}} AND raw_kind = 'number' AND isNull(quality_source) AND isNotNull(raw_number) ORDER BY measured_at LIMIT 20000 FORMAT JSONEachRow";
            try
            {
                var text = await ch.QueryAsync(sql, p, ct);
                series = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonSerializer.Deserialize<ReservoirRow>(l)!)
                    .Where(r => r.V is { } v && double.IsFinite(v)).Select(r => (new DateTimeOffset(Utc(r.T)), r.V!.Value)).ToList();
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { series = []; }
            cache[id] = series;
        }
        return ReservoirLookup.At(series, at, TimeSpan.FromHours(24));
    }

    private sealed record ReservoirRow([property: JsonPropertyName("t")] DateTime T, [property: JsonPropertyName("v")] double? V);

    /// <summary>
    /// Số đo mới của từng phép đo – mỗi phép đo so với MỐC CỦA CHÍNH NÓ. Trước 27/11/2026 lấy từ mốc nhỏ nhất của cả nhóm:
    /// một phép đo không còn số mới giữ mốc cũ → mọi lượt đọc lại đúng {BatchLimit} dòng đầu (đã xử lý) → bộ đánh giá đứng yên khi tồn quá {BatchLimit} dòng
    /// (dự án mẫu nạp 10 tháng bắt được). Lô đầy: bỏ nhóm (thời điểm, phép đo) cuối vì có thể bị LIMIT cắt giữa – lượt sau đọc trọn.
    /// </summary>
    private async Task<List<Row>> FetchAsync(string src, List<AlarmMeasurementState> group, DateTimeOffset upTo, CancellationToken ct)
    {
        static string T(DateTimeOffset d) => d.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        var p = new Dictionary<string, string>
        {
            ["param_ids"] = "[" + string.Join(",", group.Select(s => $"'{s.MeasurementId}'")) + "]",
            ["param_w"] = "[" + string.Join(",", group.Select(s => $"'{T(s.Watermark)}'")) + "]",
            ["param_f"] = T(group.Min(s => s.Watermark)), ["param_t"] = T(upTo),
        };
        const string Mine = "arrayElement({w:Array(DateTime64(3, 'UTC'))}, indexOf({ids:Array(UUID)}, measurement_id))";
        var sql = src == "ENG"
            ? $"""
              SELECT toString(run_id) AS k, toString(measurement_id) AS mid, measured_at, value AS v, unit AS u, quality AS q, '' AS tq,
                     toString(calibration_id) AS cal, toString(zero_id) AS zero, computed_at AS rcv, computed_at AS ts
              FROM {ch.Database}.engineering_result
              WHERE measurement_id IN {"{ids:Array(UUID)}"} AND computed_at > {"{f:DateTime64(3, 'UTC')}"} AND computed_at <= {"{t:DateTime64(3, 'UTC')}"}
                AND computed_at > {Mine}
              ORDER BY computed_at, measurement_id, measured_at LIMIT {BatchLimit} FORMAT JSONEachRow
              """
            : $"""
              SELECT toString(sample_id) AS k, toString(measurement_id) AS mid, measured_at, raw_number AS v, source_unit AS u, quality_source AS q,
                     source_timestamp_quality AS tq, '' AS cal, '' AS zero, server_received_at AS rcv, persisted_at AS ts
              FROM {ch.Database}.raw_reading
              WHERE measurement_id IN {"{ids:Array(UUID)}"} AND persisted_at > {"{f:DateTime64(3, 'UTC')}"} AND persisted_at <= {"{t:DateTime64(3, 'UTC')}"}
                AND persisted_at > {Mine} AND raw_kind = 'number'
              ORDER BY persisted_at, measurement_id, measured_at LIMIT {BatchLimit} FORMAT JSONEachRow
              """;
        var text = await ch.QueryAsync(sql, p, ct);
        var rows = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonSerializer.Deserialize<Row>(l)!).ToList();
        if (rows.Count < BatchLimit) return rows;
        var tail = rows[^1];
        var kept = rows.Where(r => !(r.MeasurementId == tail.MeasurementId && r.Ts == tail.Ts)).ToList();
        return kept.Count > 0 ? kept : rows;
    }

    /// <summary>Chu kỳ xét độ mới của từng phép đo (thiết bị → dự án → 300 s) – dùng chung với Bản đồ/Tổng quan (A1, 16/12/2026).</summary>
    public Task<Dictionary<Guid, int>> PollSecondsAsync(List<Guid> measurements, CancellationToken ct) => MarkSpecs.CycleSecondsAsync(db, measurements, clock.GetUtcNow(), ct);

    /// <summary>Chọn số đo tại mốc: ứng viên = số đo gốc đã lưu trong các khoảng xét; mốc đã có phiên đánh giá thì bỏ qua (số về muộn chỉ lưu gốc).</summary>
    private async Task<MarkPlan<Row>> PlanMarksAsync(AlarmMeasurementState st, MarkSpec spec, List<Row> mine, DateTimeOffset upTo, CancellationToken ct)
    {
        var marks = mine.Select(r => MarkSelection.MarkOf(r.MeasuredAt, spec.PeriodSeconds, spec.Zone)).ToList();
        var lo = MarkSelection.Window(marks.Min(), spec.PeriodSeconds).From;
        var hi = MarkSelection.Window(marks.Max(), spec.PeriodSeconds).To;
        static string T(DateTime d) => d.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        var p = new Dictionary<string, string> { ["param_m"] = st.MeasurementId.ToString(), ["param_f"] = T(lo), ["param_t"] = T(hi), ["param_u"] = T(upTo.UtcDateTime) };
        var text = await ch.QueryAsync($"""
            SELECT toString(sample_id) AS k, toString(measurement_id) AS mid, measured_at, raw_number AS v, source_unit AS u, quality_source AS q,
                   source_timestamp_quality AS tq, '' AS cal, '' AS zero, server_received_at AS rcv, persisted_at AS ts
            FROM {ch.Database}.raw_reading
            WHERE measurement_id = {"{m:UUID}"} AND measured_at >= {"{f:DateTime64(3, 'UTC')}"} AND measured_at < {"{t:DateTime64(3, 'UTC')}"}
              AND persisted_at <= {"{u:DateTime64(3, 'UTC')}"} AND raw_kind = 'number'
            ORDER BY measured_at LIMIT 1 BY k LIMIT 100000 FORMAT JSONEachRow
            """, p, ct);
        var candidates = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonSerializer.Deserialize<Row>(l)!).ToList();
        var lof = new DateTimeOffset(lo, TimeSpan.Zero);
        var hif = new DateTimeOffset(hi, TimeSpan.Zero);
        var done = (await db.AlarmEvaluations.AsNoTracking().Where(e => e.MeasurementId == st.MeasurementId && e.Source == "RAW" && e.MeasuredAt >= lof && e.MeasuredAt < hif)
                .Select(e => e.MeasuredAt).ToListAsync(ct))
            .Select(t => MarkSelection.MarkOf(t.UtcDateTime, spec.PeriodSeconds, spec.Zone)).ToHashSet();
        return MarkSelection.Plan(mine, candidates, done.Contains, r => Utc(r.MeasuredAt), r => Utc(r.Ts), r => r.Key, spec.PeriodSeconds, spec.Zone, upTo.UtcDateTime);
    }

    private static DateTime Utc(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc);
}
