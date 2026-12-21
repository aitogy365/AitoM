using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AitoGSM.Domain.Engineering;
using AitoGSM.Domain.Temporal;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AitoGSM.Infrastructure.Engineering;

/// <summary>
/// Engineering Calculation Engine (ICD-R01-05) – nguồn kết quả kỹ thuật DUY NHẤT. Với mỗi công thức ĐÃ DUYỆT: lấy raw tần số (+ nhiệt độ cùng thời điểm),
/// chọn hiệu chuẩn và zero ĐÃ DUYỆT có hiệu lực TẠI measured_at (REQ-ENG-012), tính bằng thư viện phương pháp có nguồn, ghi kết quả bất biến theo lần tính.
/// Không có hiệu chuẩn/zero → kết quả UNAVAILABLE có lý do, không phát hành số (ICD05-T01). Raw không bao giờ bị sửa (REQ-ENG-005).
/// </summary>
public sealed class EngineeringService(AitoDbContext db, EngineeringQueries q, TimeProvider clock, ILogger<EngineeringService> log)
{
    public const string EngineVersion = "G3-1.1.0";
    public const int AutoBatch = 5000;
    public const int MaxRecalcSamples = 100_000;
    /// <summary>QM-09: số dòng engineering_result tối đa của MỘT INSERT trong lượt AUTO (gom nhiều công thức).</summary>
    public const int InsertChunkRows = 20_000;
    public static readonly TimeSpan SettleDelay = TimeSpan.FromSeconds(5);
    /// <summary>GL-SP: chờ đầu vào đi kèm (nhiệt độ, khí áp, dây phụ) về muộn tối đa ngần này kể từ khi số đo chính được lưu.</summary>
    public static readonly TimeSpan CompanionWait = TimeSpan.FromMinutes(10);
    /// <summary>GL-SP: khoảng thời gian đo mà vòng tự chữa xét lại kết quả rỗng vì thiếu đầu vào.</summary>
    public static readonly TimeSpan RepairWindow = TimeSpan.FromDays(2);
    /// <summary>QM-09: truy vấn "phép đo có số mới" quét persisted_at tối đa ngần này; công thức có watermark cũ hơn được đọc riêng như trước.</summary>
    public static readonly TimeSpan AutoLookback = TimeSpan.FromDays(1);
    private static readonly string[] MissingInputReasons = ["INPUT_TEMPERATURE_MISSING", "INPUT_BAROMETER_MISSING", "INPUT_EXTRA_MISSING"];
    public static readonly JsonSerializerOptions ParamJson = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Một lượt AUTO cho mọi công thức đã duyệt. Trả số kết quả đã ghi.
    /// QM-09 (quy mô 1000 cảm biến): MỘT truy vấn ClickHouse chọn công thức có số mới (<see cref="AutoRunPlanner"/>), watermark đọc một lần, đơn vị /
    /// hiệu chuẩn / zero nạp một lần, kết quả nhiều công thức gom thành MỘT INSERT engineering_result (≤ <see cref="InsertChunkRows"/> dòng mỗi lần),
    /// SaveChanges + ChangeTracker.Clear theo khúc. Ngữ nghĩa watermark / giá trị tại mốc / chờ đầu vào đi kèm (GL-SP) giữ nguyên; INSERT lỗi → watermark không tiến.
    /// </summary>
    public async Task<int> RunAutoAsync(CancellationToken ct)
    {
        var formulas = await db.Formulas.AsNoTracking().Where(f => f.Status == ApprovalStatuses.Approved && f.SupersededAt == null).ToListAsync(ct);
        if (formulas.Count == 0) return 0;
        var settled = clock.GetUtcNow() - SettleDelay;
        var ids = formulas.Select(f => f.FormulaId).ToList();
        var marks = await db.FormulaWatermarks.AsNoTracking().Where(w => ids.Contains(w.FormulaId)).ToDictionaryAsync(w => w.FormulaId, w => w.LastPersistedAt, ct);
        var lower = AutoRunPlanner.LowerBound(formulas.Select(f => marks.TryGetValue(f.FormulaId, out var m) ? m : (DateTimeOffset?)null), settled, AutoLookback);
        var fresh = lower < settled ? await q.FreshInputsAsync(lower, settled, ct) : [];
        var plan = AutoRunPlanner.Plan(formulas.Select(f => new AutoCandidate(f.FormulaId, f.ProjectId, f.FrequencyMeasurementId)), marks, fresh, lower);
        if (plan.Run.Count == 0) return 0;

        var byId = formulas.ToDictionary(f => f.FormulaId);
        var todoFormulas = plan.Run.Select(id => byId[id]).ToList();
        var specs = await MarkSpecs.ForAsync(db, todoFormulas.Select(f => f.FrequencyMeasurementId).Distinct().ToList(), settled, ct);
        var cache = await EngineCache.LoadAsync(db, todoFormulas, ct);
        var pending = new List<AutoItem>();
        var pendingRows = 0;
        var total = 0;
        foreach (var f in todoFormulas)
        {
            var had = marks.TryGetValue(f.FormulaId, out var wm);
            var after = had ? wm : DateTimeOffset.UnixEpoch;
            var rows = await q.InputsAfterAsync(f.ProjectId, f.FrequencyMeasurementId, after, settled, AutoBatch, ct);
            if (rows.Count == 0)
            {
                // Công thức "cũ" (chưa có watermark / watermark trước mốc dưới) không có số nào trong (watermark, đã lắng]: đưa watermark tới mốc đã lắng – cùng giả định
                // lắng như nhánh chính (số lưu trước "đã lắng" đã đọc được) – để các lượt sau đi qua truy vấn tổng hợp thay vì hỏi riêng mãi.
                if (plan.Stale.Contains(f.FormulaId) && settled > after) pending.Add(new AutoItem(f, had, settled));
                continue;
            }
            var todo = rows;
            DateTime? next = rows.Max(r => r.PersistedAt);
            if (specs.GetValueOrDefault(f.FrequencyMeasurementId) is { } spec)
            {
                // QĐ 25/11: giá trị tại mốc – mỗi mốc chu kỳ chỉ tính MỘT số đo (gần mốc nhất); số đo khác vẫn lưu làm số gốc.
                var mplan = await PlanMarksAsync(f, spec, rows, settled, ct);
                todo = [.. mplan.Selected];
                next = MarkSelection.NextWatermark(rows, r => r.PersistedAt, mplan.HoldFromPersisted);
            }
            else if (todo.Count > 0)
            {
                // không chia mốc: bỏ số đo đã có kết quả (lượt trước giữ watermark lại vì có số đo chờ đầu vào đi kèm)
                var tmin = new DateTimeOffset(DateTime.SpecifyKind(todo.Min(r => r.MeasuredAt), DateTimeKind.Utc));
                var tmax = new DateTimeOffset(DateTime.SpecifyKind(todo.Max(r => r.MeasuredAt), DateTimeKind.Utc));
                var done = (await q.CurrentAsync(f.ProjectId, f.OutputMeasurementId, tmin, tmax.AddMilliseconds(1), MaxRecalcSamples, ct)).Select(e => e.MeasuredAt).ToHashSet();
                todo = [.. todo.Where(r => !done.Contains(r.MeasuredAt))];
            }
            // GL-SP: chưa đủ đầu vào đi kèm (nhiệt độ về lô sau…) → chờ tối đa CompanionWait; watermark dừng trước số đo đang chờ
            var (ready, hold) = await SplitWaitingAsync(f, todo, ct);
            todo = ready;
            if (hold is { } h)
            {
                var cap = h.AddMilliseconds(-1);
                next = next is { } n0 && n0 < cap ? n0 : cap > after.UtcDateTime ? cap : null;
            }
            // null: mọi số đo mới đều thuộc mốc còn chờ → giữ watermark, lượt sau xét lại
            DateTimeOffset? newMark = next is { } nm ? new DateTimeOffset(DateTime.SpecifyKind(nm, DateTimeKind.Utc)) : null;
            if (todo.Count == 0)
            {
                if (newMark is { } only) pending.Add(new AutoItem(f, had, only));
                continue;
            }
            var item = new AutoItem(f, had, newMark) { Run = NewRun(f, "AUTO", null, null, null, null, todo.Count) };
            try { item.Results = await ComputeAsync(f, todo, item.Run.RunId, cache, ct); }
            catch (JsonException ex)
            {
                // hệ số / tham số hỏng của MỘT công thức: lần tính FAILED, watermark không tiến; các công thức khác vẫn tính (trước: dừng cả lượt)
                item.Run.Status = "FAILED"; item.Run.Error = Trim(ex.Message); item.Run.FinishedAt = clock.GetUtcNow();
                log.LogError(ex, "Tính toán công thức {Formula} thất bại", f.FormulaId);
            }
            pending.Add(item);
            pendingRows += item.Results?.Count ?? 0;
            if (pendingRows >= InsertChunkRows)
            {
                total += await FlushAutoAsync(pending, ct);
                pending.Clear();
                pendingRows = 0;
            }
        }
        total += await FlushAutoAsync(pending, ct);
        return total;
    }

    /// <summary>Một công thức trong khúc chờ ghi: lần tính (null = chỉ tiến watermark), kết quả đã tính, watermark mới (null = giữ).</summary>
    private sealed class AutoItem(FormulaVersion f, bool hadMark, DateTimeOffset? newMark)
    {
        public FormulaVersion F { get; } = f;
        public bool HadMark { get; } = hadMark;
        public DateTimeOffset? NewMark { get; } = newMark;
        public CalculationRun? Run { get; init; }
        public List<Out>? Results { get; set; }
    }

    /// <summary>
    /// Ghi một khúc: lần tính (RUNNING) → MỘT INSERT engineering_result cho mọi công thức của khúc (mã chống trùng theo tập lần tính) → giá trị hiện thời
    /// (một lệnh, một pg_notify mỗi dự án) → DONE + watermark → SaveChanges, ChangeTracker.Clear. INSERT lỗi: các lần tính FAILED, watermark KHÔNG tiến,
    /// ném lỗi (worker thử lại lượt sau).
    /// </summary>
    private async Task<int> FlushAutoAsync(List<AutoItem> items, CancellationToken ct)
    {
        if (items.Count == 0) return 0;
        var withRun = items.Where(i => i.Run is not null).ToList();
        foreach (var i in withRun) db.CalculationRuns.Add(i.Run!);
        if (withRun.Count > 0) await db.SaveChangesAsync(ct);
        var ok = withRun.Where(i => i.Results is not null).ToList();
        var results = ok.SelectMany(i => i.Results!).ToList();
        if (results.Count > 0)
        {
            try { await q.InsertResultsAsync(results.Select(r => r.Row), BatchToken(ok.Select(i => i.Run!.RunId)), ct); }
            catch (ClickHouseException ex)
            {
                foreach (var i in ok) { i.Run!.Status = "FAILED"; i.Run.Error = Trim(ex.Message); i.Run.FinishedAt = clock.GetUtcNow(); }
                await db.SaveChangesAsync(ct);
                db.ChangeTracker.Clear();
                log.LogError(ex, "Tính toán: ghi {N} kết quả của {F} công thức thất bại", results.Count, ok.Count);
                throw;
            }
            // Kiến trúc R01 tầng ③: cập nhật giá trị hiện thời (bảng phái sinh – lỗi chỉ ghi log, dựng lại được từ kho gốc)
            try { await LatestValueWriter.UpsertAsync(db, results.Select(r => r.Latest), clock.GetUtcNow(), ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "Giá trị hiện thời: không cập nhật được ({F} công thức)", ok.Count); }
        }
        var now = clock.GetUtcNow();
        foreach (var i in ok)
        {
            i.Run!.ResultCount = i.Results!.Count(r => r.HasValue);
            i.Run.UnavailableCount = i.Results!.Count(r => !r.HasValue);
            i.Run.Status = "DONE";
            i.Run.FinishedAt = now;
        }
        foreach (var i in items)
        {
            if (i.NewMark is not { } m || (i.Run is not null && i.Results is null)) continue; // lần tính FAILED: watermark giữ nguyên
            var w = new FormulaWatermark { FormulaId = i.F.FormulaId, LastPersistedAt = m };
            if (i.HadMark) db.FormulaWatermarks.Update(w); else db.FormulaWatermarks.Add(w);
        }
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return ok.Sum(i => i.Run!.ResultCount);
    }

    /// <summary>Mã chống trùng chèn của một khúc: băm tập lần tính (gửi lại đúng khúc → ClickHouse bỏ qua bản trùng).</summary>
    private static string BatchToken(IEnumerable<Guid> runs) =>
        "eng:" + System.Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(',', runs))));

    private static string Trim(string m) => m.Length > 1000 ? m[..1000] : m;

    private CalculationRun NewRun(FormulaVersion f, string kind, DateTimeOffset? from, DateTimeOffset? to, string? reason, string? actor, int inputs) => new()
    {
        RunId = Guid.CreateVersion7(), FormulaId = f.FormulaId, ProjectId = f.ProjectId, Kind = kind, FromTime = from, ToTime = to,
        StartedAt = clock.GetUtcNow(), Status = "RUNNING", EngineVersion = EngineVersion, RequestedBy = actor, Reason = reason, InputCount = inputs,
    };

    private async Task<(List<EngineInputRow> Ready, DateTime? HoldFrom)> SplitWaitingAsync(FormulaVersion f, List<EngineInputRow> rows, CancellationToken ct)
    {
        if (rows.Count == 0) return (rows, null);
        var needs = CompanionInputs.Needed(JsonSerializer.Deserialize<FormulaParameters>(f.Parameters.RootElement.GetRawText(), ParamJson)!, f.TemperatureMeasurementId);
        if (needs.Count == 0) return (rows, null);
        var have = await PresentAsync(f.ProjectId, needs, rows, ct);
        return CompanionInputs.Split(rows, have, clock.GetUtcNow() - CompanionWait);
    }

    private async Task<List<HashSet<DateTime>>> PresentAsync(Guid project, List<Guid> measurements, List<EngineInputRow> rows, CancellationToken ct)
    {
        var tmin = new DateTimeOffset(DateTime.SpecifyKind(rows.Min(r => r.MeasuredAt), DateTimeKind.Utc));
        var tmax = new DateTimeOffset(DateTime.SpecifyKind(rows.Max(r => r.MeasuredAt), DateTimeKind.Utc));
        var have = new List<HashSet<DateTime>>();
        foreach (var m in measurements) have.Add((await q.InputsByTimeAsync(project, m, tmin, tmax, MaxRecalcSamples, ct)).Select(x => x.MeasuredAt).ToHashSet());
        return have;
    }

    /// <summary>
    /// GL-SP – tự chữa: kết quả hiện hành UNAVAILABLE vì THIẾU ĐẦU VÀO ĐI KÈM (nhiệt độ / khí áp / dây phụ) mà nay đầu vào đã có → tính lại đúng những thời điểm đó
    /// (lần tính RECALC mới, bản cũ giữ nguyên – REQ-ENG-013). Trả số kết quả có giá trị đã ghi.
    /// </summary>
    public async Task<int> RepairMissingInputsAsync(Guid? projectId, DateTimeOffset from, string reason, string actor, CancellationToken ct)
    {
        var formulas = await db.Formulas.AsNoTracking().Where(f => f.Status == ApprovalStatuses.Approved && f.SupersededAt == null && (projectId == null || f.ProjectId == projectId))
            .ToListAsync(ct);
        var to = clock.GetUtcNow();
        var total = 0;
        EngineCache? cache = null;
        foreach (var f in formulas)
        {
            var needs = CompanionInputs.Needed(JsonSerializer.Deserialize<FormulaParameters>(f.Parameters.RootElement.GetRawText(), ParamJson)!, f.TemperatureMeasurementId);
            if (needs.Count == 0) continue;
            var bad = (await q.CurrentAsync(f.ProjectId, f.OutputMeasurementId, from, to, MaxRecalcSamples, ct))
                .Where(e => e.Quality == ResultQuality.Unavailable && e.Reason is { } r && MissingInputReasons.Any(m => r.StartsWith(m, StringComparison.Ordinal)))
                .Select(e => e.MeasuredAt).ToHashSet();
            if (bad.Count == 0) continue;
            var lo = new DateTimeOffset(DateTime.SpecifyKind(bad.Min(), DateTimeKind.Utc)); var hi = new DateTimeOffset(DateTime.SpecifyKind(bad.Max(), DateTimeKind.Utc));
            var rows = (await q.InputsByTimeAsync(f.ProjectId, f.FrequencyMeasurementId, lo, hi, MaxRecalcSamples, ct))
                .Where(r => bad.Contains(r.MeasuredAt)).GroupBy(r => r.MeasuredAt).Select(g => g.First()).ToList();
            if (rows.Count == 0) continue;
            var have = await PresentAsync(f.ProjectId, needs, rows, ct);
            rows = [.. rows.Where(r => have.All(h => h.Contains(r.MeasuredAt)))];   // chỉ tính lại khi đầu vào đã đủ – không tạo lần tính rỗng lặp lại
            if (rows.Count == 0) continue;
            cache ??= await EngineCache.LoadAsync(db, formulas, ct);
            total += (await ExecuteAsync(f, rows, "RECALC", lo, hi.AddMilliseconds(1), reason, actor, ct, cache)).ResultCount;
        }
        return total;
    }

    /// <summary>Tính lại có lý do (REQ-ENG-013): tạo run mới, kết quả cũ giữ nguyên; bản mới thành hiện hành.</summary>
    public async Task<CalculationRun> RecalculateAsync(Guid formulaId, DateTimeOffset from, DateTimeOffset to, string reason, string actor, CancellationToken ct)
    {
        var f = await db.Formulas.AsNoTracking().SingleAsync(x => x.FormulaId == formulaId, ct);
        var spec = await MarkSpecs.ForAsync(db, f.FrequencyMeasurementId, clock.GetUtcNow(), ct);
        var pad = spec is null ? TimeSpan.Zero : TimeSpan.FromSeconds(spec.PeriodSeconds);
        var rows = await q.InputsByTimeAsync(f.ProjectId, f.FrequencyMeasurementId, from - pad, to + pad, MaxRecalcSamples + 1, ct);
        if (rows.Count > MaxRecalcSamples) throw new InvalidOperationException($"Khoảng tính lại vượt {MaxRecalcSamples} mẫu – thu hẹp khoảng thời gian.");
        if (spec is not null)
        {
            // Tính lại đúng các thời điểm đã có kết quả (không đổi số đo đã chọn trước đây); mốc chưa có kết quả → số đo gần mốc nhất.
            var existing = (await q.CurrentAsync(f.ProjectId, f.OutputMeasurementId, from - pad, to + pad, MaxRecalcSamples, ct)).Select(e => e.MeasuredAt).ToHashSet();
            var keep = rows.Where(r => existing.Contains(r.MeasuredAt)).ToList();
            var doneMarks = keep.Select(r => MarkSelection.MarkOf(r.MeasuredAt, spec.PeriodSeconds, spec.Zone)).ToHashSet();
            var fill = MarkSelection.Nearest(rows.Where(r => !doneMarks.Contains(MarkSelection.MarkOf(r.MeasuredAt, spec.PeriodSeconds, spec.Zone))),
                r => r.MeasuredAt, r => r.SampleId.ToString(), spec.PeriodSeconds, spec.Zone).Values;
            rows = [.. keep.Concat(fill).OrderBy(r => r.MeasuredAt)];
        }
        return await ExecuteAsync(f, rows.Where(r => r.MeasuredAt >= from.UtcDateTime && r.MeasuredAt < to.UtcDateTime).ToList(), "RECALC", from, to, reason, actor, ct);
    }

    /// <summary>Chọn số đo tại mốc cho lượt AUTO: ứng viên = mọi số đo đã lắng trong khoảng xét; mốc đã có kết quả kỹ thuật thì bỏ qua.</summary>
    private async Task<MarkPlan<EngineInputRow>> PlanMarksAsync(FormulaVersion f, MarkSpec spec, List<EngineInputRow> rows, DateTimeOffset settled, CancellationToken ct)
    {
        var marks = rows.Select(r => MarkSelection.MarkOf(r.MeasuredAt, spec.PeriodSeconds, spec.Zone)).ToList();
        var lo = MarkSelection.Window(marks.Min(), spec.PeriodSeconds).From;
        var hi = MarkSelection.Window(marks.Max(), spec.PeriodSeconds).To;
        var lof = new DateTimeOffset(lo, TimeSpan.Zero);
        var hif = new DateTimeOffset(hi, TimeSpan.Zero);
        var candidates = (await q.InputsByTimeAsync(f.ProjectId, f.FrequencyMeasurementId, lof, hif, MaxRecalcSamples, ct))
            .Where(r => r.MeasuredAt < hi && r.PersistedAt <= settled.UtcDateTime).ToList();
        var done = (await q.CurrentAsync(f.ProjectId, f.OutputMeasurementId, lof, hif, MaxRecalcSamples, ct))
            .Select(e => MarkSelection.MarkOf(e.MeasuredAt, spec.PeriodSeconds, spec.Zone)).ToHashSet();
        return MarkSelection.Plan(rows, candidates, done.Contains, r => r.MeasuredAt, r => r.PersistedAt, r => r.SampleId.ToString(),
            spec.PeriodSeconds, spec.Zone, settled.UtcDateTime);
    }

    private async Task<CalculationRun> ExecuteAsync(FormulaVersion f, List<EngineInputRow> rows, string kind, DateTimeOffset? from, DateTimeOffset? to,
        string? reason, string? actor, CancellationToken ct, EngineCache? cache = null)
    {
        var run = NewRun(f, kind, from, to, reason, actor, rows.Count);
        db.CalculationRuns.Add(run);
        await db.SaveChangesAsync(ct);
        try
        {
            var results = await ComputeAsync(f, rows, run.RunId, cache ?? await EngineCache.LoadAsync(db, [f], ct), ct);
            if (results.Count > 0)
            {
                await q.InsertResultsAsync(results.Select(r => r.Row), $"eng:{run.RunId}", ct);
                // Kiến trúc R01 tầng ③: cập nhật giá trị hiện thời (bảng phái sinh – lỗi chỉ ghi log, dựng lại được từ kho gốc)
                try { await LatestValueWriter.UpsertAsync(db, results.Select(r => r.Latest), clock.GetUtcNow(), ct); }
                catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "Giá trị hiện thời: không cập nhật được (công thức {Formula})", f.FormulaId); }
            }
            run.ResultCount = results.Count(r => r.HasValue);
            run.UnavailableCount = results.Count(r => !r.HasValue);
            run.Status = "DONE";
        }
        catch (Exception ex) when (ex is ClickHouseException or JsonException)
        {
            run.Status = "FAILED"; run.Error = Trim(ex.Message);
            log.LogError(ex, "Tính toán công thức {Formula} thất bại", f.FormulaId);
        }
        run.FinishedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        if (run.Status == "FAILED") throw new ClickHouseException(run.Error ?? "Tính toán thất bại");
        return run;
    }

    private sealed record Out(object Row, bool HasValue, LatestPoint Latest);

    private async Task<List<Out>> ComputeAsync(FormulaVersion f, List<EngineInputRow> rows, Guid runId, EngineCache cache, CancellationToken ct)
    {
        var cals = cache.Calibrations(f.SensorId).Where(c => c.ElementId == f.ElementId).ToList();
        var zeros = cache.Zeros(f.SensorId).Where(z => z.ElementId == f.ElementId).ToList();
        var units = cache.Units;
        Task<string> UnitOf(Guid measurementId) => cache.UnitOfAsync(db, measurementId, ct);
        var outUnit = await UnitOf(f.OutputMeasurementId);
        var p = JsonSerializer.Deserialize<FormulaParameters>(f.Parameters.RootElement.GetRawText(), ParamJson)!;
        var info = EngineeringMethods.Find(f.Method);

        // Đầu vào chính: quy từ đơn vị chuẩn của phép đo về đơn vị gốc của phương pháp (Hz, mA, V, Ω) bằng danh mục đơn vị (SE-SRS-011/031).
        var inUnit = await UnitOf(f.FrequencyMeasurementId);
        var baseUnit = info?.InputKind switch { InputKinds.Current => "mA", InputKinds.Voltage => "V", InputKinds.Resistance => "Ω", InputKinds.Temperature => "°C", _ => "Hz" };
        double? inFactor = inUnit == baseUnit ? 1.0
            : units.TryGetValue(inUnit, out var iu) && units.TryGetValue(baseUnit, out var bu) && iu.Dimension == bu.Dimension && iu.ToSiOffset == 0 && bu.ToSiOffset == 0
                ? iu.ToSiFactor / bu.ToSiFactor : null;

        var tmin = rows.Count > 0 ? new DateTimeOffset(DateTime.SpecifyKind(rows.Min(r => r.MeasuredAt), DateTimeKind.Utc)) : DateTimeOffset.MinValue;
        var tmax = rows.Count > 0 ? new DateTimeOffset(DateTime.SpecifyKind(rows.Max(r => r.MeasuredAt), DateTimeKind.Utc)) : DateTimeOffset.MinValue;
        async Task<Dictionary<DateTime, EngineInputRow>> SameTime(Guid? measurement)
        {
            var d = new Dictionary<DateTime, EngineInputRow>();
            if (measurement is { } mid && rows.Count > 0)
                foreach (var t in await q.InputsByTimeAsync(f.ProjectId, mid, tmin, tmax, MaxRecalcSamples, ct)) d.TryAdd(t.MeasuredAt, t);
            return d;
        }
        var temps = await SameTime(f.TemperatureMeasurementId);
        var baros = await SameTime(p.BarometerMeasurementId);   // QĐ-SE-03: khí áp cùng thời điểm đo, không nội suy
        var baroUnit = p.BarometerMeasurementId is { } bmid ? await UnitOf(bmid) : null;

        // Đầu vào phụ (Load Cell nhiều dây, Settlement có cảm biến chuẩn, Inclinometer cộng dồn): số đọc cùng thời điểm + hệ số/zero theo phần tử đo.
        var extrasDef = p.Extras ?? [];
        var extraFreq = new List<Dictionary<DateTime, EngineInputRow>>();
        var extraTemp = new List<Dictionary<DateTime, EngineInputRow>>();
        foreach (var e in extrasDef) { extraFreq.Add(await SameTime(e.FrequencyMeasurementId)); extraTemp.Add(await SameTime(e.TemperatureMeasurementId)); }
        var extraElems = extrasDef.Select(e => e.ElementId).ToList();
        var extraCals = extrasDef.Count == 0 ? [] : cache.Calibrations(f.SensorId).Where(x => extraElems.Contains(x.ElementId)).ToList();
        var extraZeros = extrasDef.Count == 0 ? [] : cache.Zeros(f.SensorId).Where(x => extraElems.Contains(x.ElementId)).ToList();

        // QĐ-SE-05: cao độ đầu đo từ vị trí chiều sâu ĐÃ DUYỆT của cảm biến (có mốc cao độ)
        var depths = p.Output == OutputKinds.WaterLevel && p.ElevationSource == ElevationSources.DepthPosition
            ? cache.Depths(f.SensorId).ToList()
            : [];

        var now = clock.GetUtcNow();
        var outList = new List<Out>(rows.Count);
        foreach (var r in rows)
        {
            var at = new DateTimeOffset(DateTime.SpecifyKind(r.MeasuredAt, DateTimeKind.Utc));
            if (at < f.EffectiveFrom || (f.EffectiveTo is { } fe && at >= fe)) continue; // ngoài hiệu lực công thức
            var cal = cals.FirstOrDefault(c => c.EffectiveFrom <= at && (c.EffectiveTo is null || at < c.EffectiveTo));
            var zero = zeros.FirstOrDefault(z => z.EffectiveFrom <= at && (z.EffectiveTo is null || at < z.EffectiveTo));
            temps.TryGetValue(r.MeasuredAt, out var tr);
            baros.TryGetValue(r.MeasuredAt, out var br);
            List<ExtraInput>? extraInputs = null;
            var extraIds = new List<Guid>();
            if (extrasDef.Count > 0)
            {
                extraInputs = [];
                for (var i = 0; i < extrasDef.Count; i++)
                {
                    var e = extrasDef[i];
                    extraFreq[i].TryGetValue(r.MeasuredAt, out var ef);
                    extraTemp[i].TryGetValue(r.MeasuredAt, out var et);
                    if (ef is not null) extraIds.Add(ef.SampleId);
                    if (et is not null) extraIds.Add(et.SampleId);
                    var ec = extraCals.FirstOrDefault(x => x.ElementId == e.ElementId && x.EffectiveFrom <= at && (x.EffectiveTo is null || at < x.EffectiveTo));
                    var ez = extraZeros.FirstOrDefault(x => x.ElementId == e.ElementId && x.EffectiveFrom <= at && (x.EffectiveTo is null || at < x.EffectiveTo));
                    extraInputs.Add(new ExtraInput(e.Code, ef is { RawKind: "number" } ? ef.RawNumber * inFactor : null, et is { RawKind: "number" } ? et.RawNumber : null,
                        ec?.Coefficients.Deserialize<Dictionary<string, double>>(), ez is null ? null : new ZeroReading(ez.R0Digit, ez.T0Celsius, ez.BarometerAtZero, ez.ZeroKind),
                        ef?.QualitySource));
                }
            }
            var inputIds = new[] { r.SampleId }.Concat(tr is null ? [] : [tr.SampleId]).Concat(br is null ? [] : [br.SampleId]).Concat(extraIds).ToArray();
            var needZero = info?.RequiresZero ?? true;

            MethodResult res;
            string? fingerprint = null;
            if (info is null) res = new(null, outUnit, ResultQuality.Unavailable, "METHOD_NOT_IN_REGISTRY");
            else if (cal is null) res = new(null, outUnit, ResultQuality.Unavailable, "NO_APPROVED_CALIBRATION");
            else if (needZero && zero is null) res = new(null, outUnit, ResultQuality.Unavailable, "NO_APPROVED_ZERO");
            else if (inFactor is null) res = new(null, outUnit, ResultQuality.Invalid, $"INPUT_UNIT_INCOMPATIBLE {inUnit}->{baseUnit}"); // SE-SRS-046
            else if (p.BarometricMode == BarometricModes.UnventedDelta && zero?.BarometerUnit != baroUnit)
                res = new(null, outUnit, ResultQuality.Invalid, $"BAROMETER_UNIT_MISMATCH S0={zero?.BarometerUnit} S1={baroUnit}");
            else
            {
                var calibration = new Calibration(cal.Coefficients.Deserialize<Dictionary<string, double>>()!, cal.OutputUnit);
                var zr = zero is null ? null : new ZeroReading(zero.R0Digit, zero.T0Celsius, zero.BarometerAtZero, zero.ZeroKind);
                var errs = EngineeringMethods.Validate(f.Method, calibration, zr, p);
                if (errs.Count > 0) res = new(null, outUnit, ResultQuality.Unavailable, "CONFIG_INVALID: " + string.Join("; ", errs));
                else
                {
                    double? toKpa = units.TryGetValue(cal.OutputUnit, out var cu) && cu.Dimension == "pressure" && units.TryGetValue("kPa", out var kpa)
                        ? cu.ToSiFactor / kpa.ToSiFactor : null;
                    var tip = depths.Where(x => x.EffectiveFrom <= at && (x.EffectiveTo is null || at < x.EffectiveTo)).OrderByDescending(x => x.EffectiveFrom).FirstOrDefault()?.TipElevationM;
                    var input = new MethodInput(r.RawKind == "number" ? r.RawNumber * inFactor : null,
                        tr is { RawKind: "number" } ? tr.RawNumber : null, r.QualitySource, tr?.QualitySource,
                        br is { RawKind: "number" } ? br.RawNumber : null, br?.QualitySource, extraInputs);
                    res = Convert(EngineeringMethods.Compute(f.Method, calibration, zr, p, input, toKpa, tip), outUnit, units);
                    // SE-SRS-037: dấu vân tay đầu vào + hệ số + zero + tham số + phiên bản → tái lập được
                    fingerprint = Fingerprint(f, calibration, zr, input, tip);
                }
            }
            outList.Add(new Out(new
            {
                project_id = f.ProjectId, measurement_id = f.OutputMeasurementId, measured_at = Ts(at), run_id = runId, formula_id = f.FormulaId,
                calibration_id = cal?.CalibrationId, zero_id = zero?.ZeroId, method = f.Method, value = res.Value, unit = res.Unit,
                quality = res.Quality, reason = res.Reason, qa_rule_version = EngineeringMethods.QaRuleVersion, input_sample_ids = inputIds,
                engine_version = EngineVersion, computed_at = Ts(now),
                intermediate = res.Intermediate is { Count: > 0 } mid ? JsonSerializer.Serialize(mid) : null, input_fingerprint = fingerprint,
            }, res.Value is not null, new LatestPoint(f.OutputMeasurementId, f.ProjectId, "ENG", res.Value, null, res.Unit, res.Quality, at)));
        }
        return outList;
    }

    /// <summary>Đổi sang đơn vị của phép đo đầu ra bằng danh mục đơn vị – chỉ cùng thứ nguyên, không có offset (REQ-ENG-002; ICD05-T08).</summary>
    private static MethodResult Convert(MethodResult r, string outUnit, Dictionary<string, Unit> units)
    {
        if (r.Value is null || r.Unit == outUnit) return r with { Unit = r.Value is null ? outUnit : r.Unit };
        if (!units.TryGetValue(r.Unit, out var from) || !units.TryGetValue(outUnit, out var to))
            return new(null, outUnit, ResultQuality.Unavailable, $"UNIT_NOT_REGISTERED {r.Unit}->{outUnit}");
        if (from.Dimension != to.Dimension) return new(null, outUnit, ResultQuality.Unavailable, $"UNIT_DIMENSION_MISMATCH {r.Unit}->{outUnit}");
        if (from.ToSiOffset != 0 || to.ToSiOffset != 0) return new(null, outUnit, ResultQuality.Unavailable, "UNIT_CONVERSION_UNSUPPORTED");
        return r with { Value = r.Value.Value * from.ToSiFactor / to.ToSiFactor, Unit = outUnit };
    }

    private static string Fingerprint(FormulaVersion f, Calibration cal, ZeroReading? zero, MethodInput input, double? tip)
    {
        var doc = JsonSerializer.Serialize(new
        {
            f.Method, version = EngineeringMethods.Find(f.Method)?.Version, coef = cal.Coefficients.OrderBy(k => k.Key, StringComparer.Ordinal).ToArray(), cal.OutputUnit,
            zero, prm = f.Parameters.RootElement.GetRawText(), input.Primary, input.TemperatureC, input.Barometer, tip, EngineVersion,
            extras = input.Extras?.Select(e => new { e.Code, e.FrequencyHz, e.TemperatureC, e.Coefficients, e.Zero }),
        });
        return System.Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(doc)));
    }

    private static string Ts(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
}
