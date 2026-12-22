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
    /// <summary>Hạn mức hàng đợi mỗi phép đo mỗi lượt (QM-02: <see cref="AlarmQueue.BacklogPerMeasurement"/>; tổng mỗi lượt <see cref="AlarmQueue.BacklogTotal"/>).</summary>
    public const int BatchLimit = AlarmQueue.BacklogPerMeasurement;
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

    /// <summary>
    /// Một lượt: trả số phiên đánh giá đã ghi. QM-02 (21/12/2026): hai giai đoạn, mỗi giai đoạn một giao dịch giữ khóa tư vấn –
    /// ① SỐ ĐO MỚI của các phép đo qua công thức (chỉ số đo có thể đổi trạng thái hiện hành, <see cref="AlarmQueue.IsLive"/>) được đánh giá
    /// và ghi NGAY, không đứng sau hàng đợi tính lại; ② HÀNG ĐỢI (gửi bù, tính lại lịch sử, số đo gốc) có hạn mức mỗi phép đo / mỗi lượt,
    /// chia vòng tròn giữa các phép đo, dời mốc + con trỏ. Mỗi phép đo ghi xong thì xả bộ theo dõi EF (không tích lũy cả lượt).
    /// </summary>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        if (!db.Database.IsNpgsql()) return 0;
        await EnsureStatesAsync(ct);
        var states = await db.AlarmStates.AsNoTracking().ToListAsync(ct);
        if (states.Count == 0) return 0;

        var engOutputs = (await db.Formulas.AsNoTracking().Where(f => f.Status == ApprovalStatuses.Approved && f.SupersededAt == null)
            .Select(f => f.OutputMeasurementId).ToListAsync(ct)).ToHashSet();
        var now = clock.GetUtcNow();
        var upTo = now.AddSeconds(-2); // chừa độ trễ ghi ClickHouse
        var polls = await PollSecondsAsync(states.Select(s => s.MeasurementId).ToList(), ct);
        var eng = states.Where(s => engOutputs.Contains(s.MeasurementId)).ToList();
        var raw = states.Where(s => !engOutputs.Contains(s.MeasurementId)).ToList();

        var live = 0;
        if (eng.Count > 0)
        {
            if (await LivePhaseAsync(eng, polls, now, upTo, ct) is not { } n) return 0; // tiến trình khác đang đánh giá
            live = n;
        }
        return live + await BacklogPhaseAsync(eng, raw, polls, now, upTo, ct);
    }

    private async Task<bool> LockAsync(CancellationToken ct) =>
        await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({AdvisoryLock}) AS \"Value\"").SingleAsync(ct);

    /// <summary>Giai đoạn ①: số đo mới (kết quả kỹ thuật) – không dời mốc; hàng đợi đọc lại sau sẽ bỏ qua theo khóa đã đánh giá.</summary>
    private async Task<int?> LivePhaseAsync(List<AlarmMeasurementState> eng, Dictionary<Guid, int> polls, DateTimeOffset now, DateTimeOffset upTo, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await LockAsync(ct)) return null;
        var rows = await FetchLiveAsync(eng, polls, now, upTo, ct);
        var total = 0;
        foreach (var g in rows.GroupBy(r => r.MeasurementId))
        {
            var st = await db.AlarmStates.SingleAsync(s => s.MeasurementId == g.Key, ct);
            total += await ProcessAsync(st, "ENG", [.. g], polls.GetValueOrDefault(g.Key, DefaultPollSeconds), now, ct);
            st.UpdatedAt = now;
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
        await tx.CommitAsync(ct);
        return total;
    }

    /// <summary>Giai đoạn ②: hàng đợi theo mốc (persisted_at / computed_at) – hạn mức, vòng tròn, con trỏ trong nhóm cùng mốc (ENG).</summary>
    private async Task<int> BacklogPhaseAsync(List<AlarmMeasurementState> eng, List<AlarmMeasurementState> raw, Dictionary<Guid, int> polls,
        DateTimeOffset now, DateTimeOffset upTo, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await LockAsync(ct)) return 0;
        var total = 0;
        foreach (var (src, group) in new[] { ("ENG", eng), ("RAW", raw) })
        {
            if (group.Count == 0) continue;
            var rows = await FetchBacklogAsync(src, group, upTo, ct);
            if (rows.Count == 0) continue;
            var counts = rows.GroupBy(r => r.MeasurementId).ToDictionary(g => g.Key, g => g.Count());
            var max = counts.Values.Max();
            // QĐ 25/11 – giá trị tại mốc: số đo gốc (phép đo không qua công thức) chỉ đánh giá MỘT số đo mỗi mốc chu kỳ; kết quả kỹ thuật đã chọn tại lõi tính.
            var specs = src == "RAW" ? await MarkSpecs.ForAsync(db, group.Select(s => s.MeasurementId).ToList(), now, ct) : [];
            foreach (var g in rows.GroupBy(r => r.MeasurementId))
            {
                var cut = AlarmQueue.Truncated(counts[g.Key], max, rows.Count, AlarmQueue.BacklogPerMeasurement, AlarmQueue.BacklogTotal);
                var poll = polls.GetValueOrDefault(g.Key, DefaultPollSeconds);
                var st = await db.AlarmStates.SingleAsync(s => s.MeasurementId == g.Key, ct);
                if (src == "ENG")
                {
                    var plan = AlarmQueue.PlanBacklog(g.ToList(), r => Utc(r.Ts), r => Utc(r.MeasuredAt), cut);
                    if (plan.Process.Count > 0) total += await ProcessAsync(st, src, [.. plan.Process], poll, now, ct);
                    if (plan.Next is { } nx) SetCursor(st, nx);
                }
                else
                {
                    // RS-08: như nhánh ENG – lô bị cắt bỏ nhóm (thời điểm lưu, thời điểm đo) cuối, con trỏ dừng ở số đo cuối giữ lại; một INSERT gửi bù
                    // lớn hơn lô (cùng persisted_at) đi tiếp ở lượt sau. Trước: «cả lô một nhóm thì giữ cả lô» rồi dời mốc qua nhóm → phần dư bị bỏ.
                    var cur = CursorOf(st);
                    var plan = AlarmQueue.PlanBacklog(g.Where(r => AlarmQueue.After(Utc(r.Ts), Utc(r.MeasuredAt), st.Watermark.UtcDateTime, cur)).ToList(),
                        r => Utc(r.Ts), r => Utc(r.MeasuredAt), cut);
                    var mine = plan.Process.ToList();
                    if (mine.Count == 0) { db.ChangeTracker.Clear(); continue; }
                    var todo = mine;
                    QueueCursor? next = plan.Next;
                    if (specs.TryGetValue(g.Key, out var spec))
                    {
                        var mp = await PlanMarksAsync(st, spec, mine, upTo, ct);
                        todo = [.. mp.Selected];
                        // mốc còn chờ (giá trị tại mốc): dừng ngay trước số đo đầu tiên phải chờ, bỏ con trỏ; không chờ → con trỏ như trên
                        if (mp.HoldFromPersisted is not null)
                            next = MarkSelection.NextWatermark(mine, r => Utc(r.Ts), mp.HoldFromPersisted) is { } nw ? new QueueCursor(nw, null) : null;
                    }
                    if (todo.Count > 0) total += await ProcessAsync(st, src, todo, poll, now, ct);
                    if (next is { } nx) SetCursor(st, nx); // null: mọi số đo mới thuộc mốc còn chờ → lượt sau xét lại
                }
                st.UpdatedAt = now;
                await db.SaveChangesAsync(ct);
                db.ChangeTracker.Clear();
            }
        }
        await tx.CommitAsync(ct);
        return total;
    }

    private static EpisodeState TrackerOf(AlarmMeasurementState st) => JsonSerializer.Deserialize<EpisodeState>(st.Tracker.RootElement.GetRawText(), Json) ?? new EpisodeState();

    /// <summary>Con trỏ trong nhóm mốc hiện tại của trạng thái (ENG) – null khi cả nhóm mốc đã xong.</summary>
    private static DateTime? CursorOf(AlarmMeasurementState st)
    {
        var t = TrackerOf(st);
        return AlarmQueue.CursorFor(st.Watermark.UtcDateTime, t.QueueTs is { } q ? new QueueCursor(Utc(q), t.QueueMeasuredAt is { } m ? Utc(m) : null) : null)?.MeasuredAt;
    }

    private static void SetCursor(AlarmMeasurementState st, QueueCursor c)
    {
        st.Watermark = new DateTimeOffset(Utc(c.Ts));
        var t = TrackerOf(st);
        t.QueueTs = c.MeasuredAt is null ? null : Utc(c.Ts);
        t.QueueMeasuredAt = c.MeasuredAt;
        st.Tracker = JsonSerializer.SerializeToDocument(t, Json);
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
        const int version = 1;
        static string KeyOf(string src, Row r) => src == "ENG" ? $"{r.Key}|{Utc(r.MeasuredAt):O}" : r.Key;
        // QM-02: kiểm gửi lặp / đọc lặp giữa hai luồng theo LÔ – một truy vấn cho cả lô thay vì một truy vấn mỗi số đo (ALM-TC-019)
        var ruleIds = rules.Select(x => x.RuleId).ToList();
        var keys = rows.Select(r => KeyOf(src, r)).Distinct().ToList();
        var seen = ruleIds.Count == 0 ? [] : (await db.AlarmEvaluations.AsNoTracking()
                .Where(e => ruleIds.Contains(e.RuleId) && keys.Contains(e.ReadingKey) && e.ResultVersion == version)
                .Select(e => new { e.RuleId, e.ReadingKey }).ToListAsync(ct))
            .Select(e => (e.RuleId, e.ReadingKey)).ToHashSet();
        foreach (var r in rows.OrderBy(r => r.MeasuredAt).ThenBy(r => r.Ts))
        {
            var measuredAt = new DateTimeOffset(Utc(r.MeasuredAt));
            var rule = rules.LastOrDefault(x => x.EffectiveFrom <= measuredAt && (x.EffectiveTo is null || x.EffectiveTo > measuredAt));
            var key = KeyOf(src, r);
            if (rule is null)
            {
                // RS-02: quy tắc đã thu hồi / hết hiệu lực mà hồ sơ còn mở → số đo trực tiếp đầu tiên sau đó kết thúc hồ sơ (hết vượt, chờ đóng như thường);
                // trước đây hồ sơ giữ ACTIVE mãi vì không còn quy tắc nào để hồi phục.
                if (episode is not null && tracker.OpenRank > 0 && AlarmQueue.IsLive(measuredAt.UtcDateTime, st.LastLiveMeasuredAt?.UtcDateTime, now.UtcDateTime, staleAfter)
                    && !rules.Any(x => x.EffectiveTo is null || x.EffectiveTo > measuredAt))
                {
                    var revision = await db.ThresholdRules.AsNoTracking().Where(x => x.RuleId == episode.RuleId).Select(x => x.Revision).FirstOrDefaultAsync(ct);
                    episode.TransitionCount++;
                    db.AlarmTransitions.Add(new AlarmTransition
                    {
                        TransitionId = Guid.CreateVersion7(), EpisodeId = episode.EpisodeId, Seq = episode.TransitionCount, FromRank = tracker.OpenRank, ToRank = 0,
                        FromLevel = episode.LevelCode, ToLevel = null, ChangedAt = measuredAt, DetectedAt = now, CauseReadingKey = "RULE_REMOVED|" + key,
                        RuleId = episode.RuleId, RuleRevision = revision, Value = r.Value, Limit = null,
                    });
                    episode.Status = "CLEARED"; episode.ClearedAt = measuredAt; episode.ClearedReadingKey = key;
                    st.OpenEpisodeId = null; st.LastLiveMeasuredAt = measuredAt;
                    tracker = new EpisodeState();
                    episode = null;
                }
                continue; // không có quy tắc hiệu lực tại thời điểm đo → NOT_CONFIGURED (không lưu phiên)
            }
            if (!seen.Add((rule.RuleId, key))) continue; // gửi lặp / đã đánh giá ở luồng kia (ALM-TC-019)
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
            var historical = !AlarmQueue.IsLive(measuredAt.UtcDateTime, st.LastLiveMeasuredAt?.UtcDateTime, now.UtcDateTime, staleAfter);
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
            else if (AlarmHandling.ClearsEpisode(t.FromRank, t.ToRank)) { episode.Status = "CLEARED"; episode.ClearedAt = measuredAt; episode.ClearedReadingKey = key; st.OpenEpisodeId = null; }
            // RS-01: hạ cấp mà vẫn vượt (vd. Đỏ → Cam) → chỉ đổi cấp hiện tại (đã gán ở trên), hồ sơ giữ ACTIVE; hạn tiếp nhận giữ nguyên (không tự lùi)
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

    private static string T(DateTimeOffset d) => d.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
    private static string T(DateTime d) => d.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
    private static string Arr(IEnumerable<string> xs) => "[" + string.Join(",", xs.Select(x => $"'{x}'")) + "]";
    /// <summary>Giá trị riêng của phép đo trong tham số mảng (theo vị trí của measurement_id trong {ids}).</summary>
    private static string Of(string param) => $"arrayElement({{{param}:Array(DateTime64(3, 'UTC'))}}, indexOf({{ids:Array(UUID)}}, measurement_id))";

    private static List<Row> Parse(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonSerializer.Deserialize<Row>(l)!).ToList();

    private const string EngCols = """
        toString(run_id) AS k, toString(measurement_id) AS mid, measured_at, value AS v, unit AS u, quality AS q, '' AS tq,
        toString(calibration_id) AS cal, toString(zero_id) AS zero, computed_at AS rcv, computed_at AS ts
        """;
    private const string RawCols = """
        toString(sample_id) AS k, toString(measurement_id) AS mid, measured_at, raw_number AS v, source_unit AS u, quality_source AS q,
        source_timestamp_quality AS tq, '' AS cal, '' AS zero, server_received_at AS rcv, persisted_at AS ts
        """;

    /// <summary>
    /// Luồng SỐ ĐO MỚI (QM-02): kết quả kỹ thuật sau mốc + con trỏ của phép đo và có measured_at sau cận <see cref="AlarmQueue.LiveAfter"/>
    /// (mới hơn số đo trực tiếp cuối, còn trong hạn độ mới) – hàng triệu dòng tính lại lịch sử không lọt vào đây.
    /// QM-04: thêm cận hằng số {lvmin} = cận nhỏ nhất của nhóm để ClickHouse cắt phân vùng (cận theo từng phép đo là biểu thức mảng, không cắt được).
    /// </summary>
    public static string LiveSql(string database) => $"""
        SELECT {EngCols}
        FROM {database}.engineering_result
        WHERE measurement_id IN {"{ids:Array(UUID)}"} AND computed_at >= {"{f:DateTime64(3, 'UTC')}"} AND computed_at <= {"{t:DateTime64(3, 'UTC')}"}
          AND (computed_at > {Of("w")} OR (computed_at = {Of("w")} AND measured_at > {Of("c")}))
          AND measured_at > {"{lvmin:DateTime64(3, 'UTC')}"} AND measured_at > {Of("lv")}
        ORDER BY measurement_id, measured_at, computed_at LIMIT {AlarmQueue.LivePerMeasurement} BY mid LIMIT {AlarmQueue.LiveTotal} FORMAT JSONEachRow
        """;

    private async Task<List<Row>> FetchLiveAsync(List<AlarmMeasurementState> group, Dictionary<Guid, int> polls, DateTimeOffset now, DateTimeOffset upTo, CancellationToken ct)
    {
        var lv = group.Select(s => AlarmQueue.LiveAfter(s.LastLiveMeasuredAt?.UtcDateTime, now.UtcDateTime,
            DataFreshness.MaxAge(polls.GetValueOrDefault(s.MeasurementId, DefaultPollSeconds)))).ToList();
        var p = new Dictionary<string, string>
        {
            ["param_ids"] = Arr(group.Select(s => s.MeasurementId.ToString())),
            ["param_w"] = Arr(group.Select(s => T(s.Watermark))),
            ["param_c"] = Arr(group.Select(s => T(CursorOf(s) ?? AlarmQueue.NoCursor))),
            ["param_lv"] = Arr(lv.Select(T)), ["param_lvmin"] = T(lv.Min()),
            ["param_f"] = T(group.Min(s => s.Watermark)), ["param_t"] = T(upTo),
        };
        return Parse(await ch.QueryAsync(LiveSql(ch.Database), p, ct));
    }

    /// <summary>
    /// Luồng HÀNG ĐỢI – số đo mới được lưu của từng phép đo, so với MỐC CỦA CHÍNH NÓ (lỗi 27/11/2026: mốc chung nhỏ nhất làm bộ đánh giá đứng yên).
    /// QM-02: tối đa <see cref="AlarmQueue.BacklogPerMeasurement"/> dòng mỗi phép đo (LIMIT … BY), rồi xếp VÒNG TRÒN theo thứ hạng trong phép đo,
    /// tối đa <see cref="AlarmQueue.BacklogTotal"/> dòng mỗi lượt – phép đo tồn hàng triệu dòng (tính lại) không chiếm cả lượt của phép đo khác.
    /// Kết quả kỹ thuật lọc thêm con trỏ trong nhóm cùng computed_at (một lần tính lại ghi cùng computed_at, có thể lớn hơn lô).
    /// QM-04: cận dưới measured_at theo <see cref="ArrivalWindow"/> (35 ngày, lùi về số đo gửi bù/tính lại cũ hơn nếu có) – không quét toàn lịch sử.
    /// </summary>
    public static string BacklogSql(string src, string database)
    {
        string table, arrival, cols, order;
        if (src == "ENG")
        {
            (table, cols) = ($"{database}.engineering_result", EngCols);
            arrival = $"""
                measurement_id IN {"{ids:Array(UUID)}"} AND computed_at >= {"{f:DateTime64(3, 'UTC')}"} AND computed_at <= {"{t:DateTime64(3, 'UTC')}"}
                  AND (computed_at > {Of("w")} OR (computed_at = {Of("w")} AND measured_at > {Of("c")}))
                """;
            order = "measurement_id, computed_at, measured_at";
        }
        else
        {
            (table, cols) = ($"{database}.raw_reading", RawCols);
            arrival = $"""
                measurement_id IN {"{ids:Array(UUID)}"} AND persisted_at >= {"{f:DateTime64(3, 'UTC')}"} AND persisted_at <= {"{t:DateTime64(3, 'UTC')}"}
                  AND (persisted_at > {Of("w")} OR (persisted_at = {Of("w")} AND measured_at > {Of("c")})) AND raw_kind = 'number'
                """; // RS-08: con trỏ trong nhóm cùng persisted_at như nhánh ENG
            order = "measurement_id, persisted_at, measured_at";
        }
        return $"""
            SELECT k, mid, measured_at, v, u, q, tq, cal, zero, rcv, ts
            FROM (SELECT *, row_number() OVER (PARTITION BY mid ORDER BY ts, measured_at) AS rn FROM (
                SELECT {cols}
                FROM {table}
                WHERE {arrival}
                  AND {ArrivalWindow.Bound(table, arrival)}
                ORDER BY {order} LIMIT {AlarmQueue.BacklogPerMeasurement} BY mid))
            ORDER BY rn, ts, mid LIMIT {AlarmQueue.BacklogTotal} FORMAT JSONEachRow
            """;
    }

    private async Task<List<Row>> FetchBacklogAsync(string src, List<AlarmMeasurementState> group, DateTimeOffset upTo, CancellationToken ct)
    {
        var p = new Dictionary<string, string>
        {
            ["param_ids"] = Arr(group.Select(s => s.MeasurementId.ToString())),
            ["param_w"] = Arr(group.Select(s => T(s.Watermark))),
            ["param_f"] = T(group.Min(s => s.Watermark)), ["param_t"] = T(upTo), ["param_lo"] = ArrivalWindow.Lo(upTo),
        };
        p["param_c"] = Arr(group.Select(s => T(CursorOf(s) ?? AlarmQueue.NoCursor))); // RS-08: cả RAW
        return Parse(await ch.QueryAsync(BacklogSql(src, ch.Database), p, ct));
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
