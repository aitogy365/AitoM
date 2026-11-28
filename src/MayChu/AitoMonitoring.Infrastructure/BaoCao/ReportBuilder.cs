using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using AitoMonitoring.Domain.Reporting;
using AitoMonitoring.Infrastructure.Alarms;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.Infrastructure.TimeSeries;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Infrastructure.BaoCao;

/// <summary>
/// Bộ tổng hợp báo cáo (Reporting R01): CHỈ ĐỌC dữ liệu đã lưu, ghim mốc chốt (cutoff) để xem trước và xuất cùng số liệu (ICD-04/05/06, REP-B4-002).
/// Không tính lại công thức, không sửa RAW/cảnh báo (REP-GEN-004). Kết quả kỹ thuật dùng phiên mới nhất đã tính trước cutoff; phép đo không có công thức dùng số đo gốc.
/// Thống kê chỉ trên số đo VALID; thiếu → ô trống, không bao giờ 0 (REP-B5-010). Không tự kết luận an toàn (REP-B3-007).
/// </summary>
public sealed class ReportBuilder(AitoDbContext db, ClickHouseClient ch, AlarmService alarms, TimeProvider clock)
{
    public const string TemplateCode = "TONG_HOP_QUAN_TRAC";
    public const string TemplateTitle = "Báo cáo tổng hợp quan trắc";
    public const int DetailRowsPerSensor = 1000;
    public const int ChartBuckets = 300;
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    private sealed record Meas(Guid Id, string Code, string? PointCode, string? PointName, string Quantity, string Unit, bool Eng);
    private sealed record Sum(
        [property: JsonPropertyName("mid")] Guid Mid, [property: JsonPropertyName("n")] long N, [property: JsonPropertyName("nv")] long Nv,
        [property: JsonPropertyName("nt")] long Nt, [property: JsonPropertyName("vmin")] double? Min, [property: JsonPropertyName("vmax")] double? Max,
        [property: JsonPropertyName("vfirst")] double? First, [property: JsonPropertyName("vlast")] double? Last,
        [property: JsonPropertyName("tmin")] DateTime TMin, [property: JsonPropertyName("tmax")] DateTime TMax,
        [property: JsonPropertyName("tfirst")] DateTime TFirst, [property: JsonPropertyName("tlast")] DateTime TLast);
    private sealed record Bucket([property: JsonPropertyName("mid")] Guid Mid, [property: JsonPropertyName("bt")] DateTime Bt,
        [property: JsonPropertyName("mn")] double Mn, [property: JsonPropertyName("mx")] double Mx,
        [property: JsonPropertyName("tmn")] DateTime TMn, [property: JsonPropertyName("tmx")] DateTime TMx);
    private sealed record DetailRow([property: JsonPropertyName("mid")] Guid Mid, [property: JsonPropertyName("t")] DateTime T,
        [property: JsonPropertyName("v")] double? V, [property: JsonPropertyName("q")] string Q);

    public async Task<ReportDocument> BuildAsync(Guid projectId, ReportRequest r, CancellationToken ct)
    {
        if (r.Template != TemplateCode) throw new PeriodException("Mẫu báo cáo chưa được triển khai.");
        var project = await db.Projects.AsNoTracking().SingleAsync(p => p.ProjectId == projectId, ct);
        var customer = await db.Customers.AsNoTracking().Where(c => c.CustomerId == project.CustomerId).Select(c => c.Name).SingleOrDefaultAsync(ct);
        var now = clock.GetUtcNow();
        // Xuất dùng LẠI mốc chốt của bản xem trước (nếu có, không vượt hiện tại) → cùng số liệu (REP-B4-002, RP-STALE-PREVIEW)
        var pinned = r.Cutoff is { } c0 && c0 <= now ? c0 : now;
        var period = ReportPeriod.Resolve(r.PeriodType, r.Anchor, r.To, project.Timezone, pinned);
        var tz = TimeZoneInfo.FindSystemTimeZoneById(project.Timezone);
        var sections = r.Sections.Distinct().ToList();
        if (!sections.Contains(ReportSections.General)) sections.Insert(0, ReportSections.General);
        if (sections.All(s => s == ReportSections.General)) throw new PeriodException("Chọn ít nhất một nội dung ngoài Thông tin chung.");
        var order = ReportSections.Default.Concat(ReportSections.Optional).ToList();
        sections = sections.Where(order.Contains).OrderBy(order.IndexOf).ToList();

        // Phạm vi: điểm của CHÍNH dự án (không tin danh sách từ trình duyệt – ICD §4)
        var pts = await db.MonitoringPoints.AsNoTracking().Where(p => p.ProjectId == projectId).ToListAsync(ct);
        var selected = r.PointIds is { Count: > 0 } ids ? pts.Where(p => ids.Contains(p.PointId)).Select(p => p.PointId).ToHashSet() : null;
        var roles = await Setup.SensorRoleMap.LoadAsync(db, projectId, ct);
        var engOut = (await db.Formulas.AsNoTracking().Where(f => f.ProjectId == projectId && f.Status == ApprovalStatuses.Approved && f.SupersededAt == null)
            .Select(f => f.OutputMeasurementId).ToListAsync(ct)).ToHashSet();
        var meas = (await (from m in db.Measurements.AsNoTracking()
                           join q in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals q.QuantityId
                           join p in db.MonitoringPoints.AsNoTracking() on m.PointId equals p.PointId into pj
                           from p in pj.DefaultIfEmpty()
                           where m.ProjectId == projectId
                           orderby q.Code, p.Code, m.Code
                           select new { m.MeasurementId, m.Code, m.PointId, PointCode = p.Code, PointName = p.Name, Q = q.Code, q.CanonicalUnit }).ToListAsync(ct))
            .Where(x => selected is null || (x.PointId is { } pid && selected.Contains(pid)))
            .Where(x => roles.Visible(x.MeasurementId)) // theo cảm biến: không in số đọc thô đầu vào của công thức (Hz, mA…)
            .Select(x => new Meas(x.MeasurementId, x.Code, x.PointCode, x.PointName, x.Q, x.CanonicalUnit, engOut.Contains(x.MeasurementId))).ToList();

        var warnings = new List<string>();
        if (!period.Complete) warnings.Add($"Kỳ chưa kết thúc; dữ liệu chốt đến {Fmt(period.CutoffUtc, tz)} ({project.Timezone}).");
        Dictionary<Guid, Sum> sums = [];
        Dictionary<Guid, Sum> prev = [];
        string? dataError = null;
        try
        {
            sums = await SummaryAsync(projectId, meas, period.StartUtc, period.CutoffUtc, pinned, ct);
            if (r.ComparePrevious)
            {
                var len = period.EndUtc - period.StartUtc;
                prev = await SummaryAsync(projectId, meas, period.StartUtc - len, period.StartUtc, pinned, ct);
            }
        }
        catch (Exception e) when (e is ClickHouseException or HttpRequestException or TaskCanceledException)
        {
            dataError = "Không đọc được kho số liệu quan trắc tại thời điểm lập báo cáo."; warnings.Add(dataError);
        }
        var polls = await alarms.PollSecondsAsync(meas.Select(m => m.Id).ToList(), ct);
        var mapStart = (await db.SourceMappingVersions.AsNoTracking().Where(x => x.SupersededAt == null && meas.Select(m => m.Id).Contains(x.MeasurementId))
            .GroupBy(x => x.MeasurementId).Select(g => new { g.Key, From = g.Min(x => x.EffectiveFrom) }).ToListAsync(ct)).ToDictionary(x => x.Key, x => x.From);

        var outSections = new List<ReportSection>();
        foreach (var s in sections)
        {
            var title = ReportSections.Titles[s];
            switch (s)
            {
                case ReportSections.General:
                    outSections.Add(new(s, title, SectionStatus.HasData, [new KeyValueBlock([
                        new("Dự án", $"{project.Code} – {project.Name}"), new("Khách hàng", customer ?? "(chưa có thông tin)"),
                        new("Loại báo cáo", TemplateTitle), new("Kỳ báo cáo", period.Label),
                        new("Khoảng dữ liệu", $"{Fmt(period.StartUtc, tz)} → {Fmt(period.EndUtc, tz)} (cận cuối không bao gồm)"),
                        new("Số liệu đến", $"{Fmt(period.CutoffUtc, tz)}" + (period.Complete ? " (hết kỳ)" : " – kỳ chưa kết thúc")),
                        new("Thời điểm chốt dữ liệu", $"{Fmt(pinned, tz)} ({project.Timezone}) – chỉ dùng số liệu đã lưu trước mốc này"),
                        new("Phạm vi", selected is null ? $"Toàn bộ điểm quan trắc ({pts.Count} điểm, {meas.Count} cảm biến)" : $"{selected.Count} điểm được chọn ({meas.Count} cảm biến)"),
                        new("Mức trình bày", r.Level switch { "BRIEF" => "Ngắn gọn", "FULL" => "Đầy đủ", _ => "Tiêu chuẩn" }),
                        new("Lập lúc", Fmt(now, tz)),
                    ])]));
                    break;
                case ReportSections.Summary:
                {
                    if (dataError is not null) { outSections.Add(new(s, title, SectionStatus.Unavailable, [new ParagraphBlock(dataError, "note")])); break; }
                    var blocks = new List<Block>();
                    foreach (var g in meas.GroupBy(m => (m.Quantity, m.Unit))) // không trộn đại lượng khác đơn vị (REP-B3-006)
                    {
                        var cols = new List<string> { "Điểm", "Cảm biến", "Số đo hợp lệ", "Đầu kỳ", "Cuối kỳ", "Thay đổi", "Nhỏ nhất", "Lớn nhất", "Đầy đủ" };
                        if (r.ComparePrevious) cols.AddRange(["Cuối kỳ trước", "So với kỳ trước"]);
                        var rows = g.Select(m =>
                        {
                            sums.TryGetValue(m.Id, out var x);
                            var ok = x is { Nv: > 0 };
                            var row = new List<object?> { m.PointCode ?? "(chưa gắn điểm)", m.Code, x?.Nv ?? 0, ok ? x!.First : null, ok ? x!.Last : null,
                                ok ? x!.Last - x.First : null, ok ? x!.Min : null, ok ? x!.Max : null, Completeness(m, x, polls, mapStart, period) };
                            if (r.ComparePrevious)
                            {
                                var pl = prev.TryGetValue(m.Id, out var p) && p.Nv > 0 ? p.Last : null;
                                row.Add(pl); row.Add(ok && pl is { } pv ? x!.Last - pv : null);
                            }
                            return row.ToArray();
                        }).ToList();
                        blocks.Add(new TableBlock($"{g.Key.Quantity} ({g.Key.Unit})", cols, rows, [2, 3, 4, 5, 6, 7, .. r.ComparePrevious ? new[] { 9, 10 } : []],
                            "Chỉ tính số đo hợp lệ (VALID). Ô trống = không có số liệu (không phải 0). Đầy đủ theo chu kỳ đọc cấu hình của thiết bị."));
                    }
                    var any = meas.Any(m => sums.TryGetValue(m.Id, out var x) && x.Nv > 0);
                    outSections.Add(new(s, title, meas.Count == 0 || !any ? SectionStatus.NoData : meas.All(m => sums.ContainsKey(m.Id)) ? SectionStatus.HasData : SectionStatus.Partial,
                        meas.Count == 0 ? [new ParagraphBlock("Phạm vi đã chọn chưa có cảm biến.", "note")] : blocks));
                    break;
                }
                case ReportSections.Charts:
                {
                    if (dataError is not null) { outSections.Add(new(s, title, SectionStatus.Unavailable, [new ParagraphBlock(dataError, "note")])); break; }
                    var withData = meas.Where(m => sums.TryGetValue(m.Id, out var x) && x.Nv > 0).ToList();
                    var series = withData.Count == 0 ? [] : await ChartAsync(projectId, withData, period, pinned, polls, ct);
                    var blocks = withData.Select(m => (Block)new ChartBlock($"{m.Code}{(m.PointCode is null ? "" : $" – {m.PointCode}")}", m.Unit, m.Code,
                        series.GetValueOrDefault(m.Id) ?? [], "Rút gọn giữ giá trị nhỏ nhất/lớn nhất mỗi khoảng; đường đứt = khoảng thiếu số liệu.")).ToList();
                    var none = meas.Except(withData).Select(m => m.Code).ToList();
                    if (none.Count > 0) blocks.Add(new ParagraphBlock($"Không có số đo hợp lệ trong kỳ: {string.Join(", ", none)}.", "note"));
                    outSections.Add(new(s, title, withData.Count == 0 ? SectionStatus.NoData : none.Count > 0 ? SectionStatus.Partial : SectionStatus.HasData, blocks));
                    break;
                }
                case ReportSections.Comments:
                {
                    var blocks = new List<Block>();
                    if (dataError is not null) blocks.Add(new ParagraphBlock(dataError, "note"));
                    else foreach (var m in meas)
                    {
                        if (!sums.TryGetValue(m.Id, out var x) || x.Nv == 0) { if (r.Level != "BRIEF") blocks.Add(new ParagraphBlock($"{m.Code}: không có số đo hợp lệ trong kỳ.", "note")); continue; }
                        var t = $"{m.Code}{(m.PointCode is null ? "" : $" ({m.PointCode})")}: biến đổi từ {N(x.First)} đến {N(x.Last)} {m.Unit} (thay đổi {N(x.Last - x.First)} {m.Unit})";
                        if (r.Level != "BRIEF") t += $"; lớn nhất {N(x.Max)} {m.Unit} lúc {Fmt(Utc(x.TMax), tz)}, nhỏ nhất {N(x.Min)} {m.Unit} lúc {Fmt(Utc(x.TMin), tz)}";
                        if (r.Level == "FULL") t += $"; {x.Nv}/{x.N} số đo hợp lệ";
                        blocks.Add(new ParagraphBlock(t + "."));
                    }
                    blocks.Add(new ParagraphBlock("Nhận xét trên chỉ mô tả số liệu đã đo. Đánh giá về an toàn và ứng xử công trình: CẦN CHUYÊN GIA ĐÁNH GIÁ – hệ thống không tự kết luận.", "expert"));
                    outSections.Add(new(s, title, dataError is null ? SectionStatus.HasData : SectionStatus.Unavailable, blocks));
                    break;
                }
                case ReportSections.Alarms:
                    outSections.Add(await AlarmSectionAsync(s, title, projectId, meas, period, pinned, tz, ct));
                    break;
                case ReportSections.Devices:
                    outSections.Add(await DeviceSectionAsync(s, title, projectId, tz, ct));
                    break;
                case ReportSections.Detail:
                {
                    if (dataError is not null) { outSections.Add(new(s, title, SectionStatus.Unavailable, [new ParagraphBlock(dataError, "note")])); break; }
                    var rows = await DetailAsync(projectId, meas, period, pinned, ct);
                    var tblRows = rows.Select(x => { var m = meas.Single(y => y.Id == x.Mid); return new object?[] { m.Code, Fmt(Utc(x.T), tz), x.V, m.Unit, x.Q }; }).ToList();
                    outSections.Add(new(s, title, rows.Count == 0 ? SectionStatus.NoData : SectionStatus.HasData, [new TableBlock(null, ["Cảm biến", "Thời điểm đo", "Giá trị", "Đơn vị", "Chất lượng"],
                        tblRows, [2], $"Tối đa {DetailRowsPerSensor} số đo đầu kỳ mỗi cảm biến; dữ liệu đầy đủ tải ở mục Dữ liệu.")]));
                    break;
                }
                case ReportSections.Appendix:
                    outSections.Add(new(s, title, SectionStatus.HasData, [
                        new ParagraphBlock("Nguồn số liệu: kết quả kỹ thuật phiên mới nhất đã tính trước thời điểm chốt (cảm biến có công thức) hoặc số đo gốc đã chuẩn hóa (cảm biến chưa có công thức). Báo cáo chỉ đọc, không thay đổi số liệu gốc, công thức, hệ số hay lịch sử cảnh báo."),
                        new ParagraphBlock($"Quy ước thời gian: kỳ [đầu kỳ, cuối kỳ) theo múi giờ {project.Timezone}; lưu trữ và truy vấn theo UTC."),
                        new ParagraphBlock("Chất lượng: thống kê chỉ dùng số đo VALID; số đo nghi vấn/không hợp lệ được đếm riêng, không thay bằng 0, không nội suy khoảng thiếu."),
                        new ParagraphBlock("Cảnh báo: theo ngưỡng do dự án cấu hình trong hệ thống tại thời điểm đo; không có ngưỡng thì không kết luận vượt/không vượt."),
                    ]));
                    break;
            }
        }
        return new ReportDocument(r.Template, TemplateTitle, project.Code, project.Name, customer, period, pinned, now, r.Level, outSections, warnings);
    }

    private static object Completeness(Meas m, Sum? x, Dictionary<Guid, int> polls, Dictionary<Guid, DateTimeOffset> mapStart, ResolvedPeriod p)
    {
        if (!polls.TryGetValue(m.Id, out var poll) || poll <= 0) return "Chưa xác định"; // chưa có lịch đo tin cậy (B.5)
        var from = mapStart.TryGetValue(m.Id, out var f) && f > p.StartUtc ? f : p.StartUtc;
        if (p.CutoffUtc <= from) return "Chưa xác định";
        var expected = Math.Floor((p.CutoffUtc - from).TotalSeconds / poll);
        return expected <= 0 ? "Chưa xác định" : $"{Math.Min(100, (x?.Nt ?? 0) * 100.0 / expected).ToString("0.#", Vi)}%";
    }

    private async Task<ReportSection> AlarmSectionAsync(string id, string title, Guid projectId, List<Meas> meas, ResolvedPeriod p, DateTimeOffset asOf, TimeZoneInfo tz, CancellationToken ct)
    {
        try
        {
            var ids = meas.Select(m => m.Id).ToList();
            var rules = await db.ThresholdRules.AsNoTracking().CountAsync(x => x.ProjectId == projectId && ids.Contains(x.MeasurementId) && x.EffectiveFrom < p.CutoffUtc
                && (x.EffectiveTo == null || x.EffectiveTo > p.StartUtc) && x.Status != AlarmRuleStatuses.Revoked, ct);
            var eps = await db.AlarmEpisodes.AsNoTracking().Where(e => e.ProjectId == projectId && ids.Contains(e.MeasurementId) && e.OpenedAt < p.CutoffUtc
                && e.DetectedAt <= asOf && (e.ClearedAt == null || e.ClearedAt >= p.StartUtc)).OrderBy(e => e.OpenedAt).ToListAsync(ct);
            var blocks = new List<Block>();
            if (rules == 0) blocks.Add(new ParagraphBlock("Các cảm biến trong phạm vi chưa cấu hình ngưỡng cảnh báo trong kỳ – không có căn cứ kết luận vượt/không vượt ngưỡng.", "note"));
            else if (eps.Count == 0) blocks.Add(new ParagraphBlock($"Không phát sinh cảnh báo vượt ngưỡng trong kỳ (đã truy vấn đầy đủ {rules} quy tắc ngưỡng)."));
            if (eps.Count > 0)
                blocks.Add(new TableBlock(null, ["Cảm biến", "Mức", "Bắt đầu", "Kết thúc", "Giá trị cuối", "Ngưỡng", "Đơn vị"],
                    eps.Select(e => new object?[] { meas.Single(m => m.Id == e.MeasurementId).Code, e.LevelLabel, Fmt(e.OpenedAt, tz),
                        e.ClearedAt is { } c && c <= p.CutoffUtc ? Fmt(c, tz) : "Còn vượt tại thời điểm chốt", e.LastValue, e.LastLimit, e.Unit }).ToList(), [4, 5]));
            return new(id, title, rules == 0 ? SectionStatus.NoData : SectionStatus.HasData, blocks);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Không đọc được nguồn cảnh báo → KHÔNG nói "không có cảnh báo" (REP-B4-006, RP-SOURCE-ERROR)
            return new(id, title, SectionStatus.Unavailable, [new ParagraphBlock("Chưa đủ dữ liệu cảnh báo: không truy vấn được nguồn cảnh báo.", "note")]);
        }
    }

    private async Task<ReportSection> DeviceSectionAsync(string id, string title, Guid projectId, TimeZoneInfo tz, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var devs = await (from a in db.StationDeviceAssignments.AsNoTracking()
                          join s in db.Stations.AsNoTracking() on a.StationId equals s.StationId
                          join d in db.Dataloggers.AsNoTracking() on a.DeviceId equals d.DataloggerId
                          where s.ProjectId == projectId && a.DeviceKind == "DATALOGGER" && a.SupersededAt == null && a.EffectiveFrom <= now && (a.EffectiveTo == null || a.EffectiveTo > now)
                          select new { d.Manufacturer, d.ModelCode, d.SerialNumber, Station = s.Code }).ToListAsync(ct);
        var hb = await db.CollectorHealth.AsNoTracking().Where(h => h.ProjectId == projectId).Select(h => (DateTimeOffset?)h.ReceivedAt).MaxAsync(ct);
        if (devs.Count == 0) return new(id, title, SectionStatus.NoData, [new ParagraphBlock("Dự án chưa có thiết bị gán trạm.", "note")]);
        return new(id, title, SectionStatus.HasData, [
            new TableBlock(null, ["Thiết bị", "Số serial", "Trạm"], devs.Select(d => new object?[] { $"{d.Manufacturer} {d.ModelCode}", d.SerialNumber, d.Station }).ToList(), []),
            new ParagraphBlock($"Tình trạng tại thời điểm lập báo cáo (không phải lịch sử kỳ). Máy trạm báo về lần cuối: {(hb is { } h ? Fmt(h, tz) : "chưa có")}.", "note"),
        ]);
    }

    // ------------------------------------------------------------------ truy vấn ClickHouse (chỉ đọc)
    private static string T(DateTimeOffset d) => d.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);

    /// <summary>Bảng nguồn hợp nhất: (mid, measured_at, v, q) – kết quả kỹ thuật phiên mới nhất trước cutoff, hoặc số đo gốc.</summary>
    private string Base(bool eng) => eng
        ? $"""
          SELECT measurement_id AS mid, measured_at, value AS v, quality AS q FROM {ch.Database}.engineering_result
          WHERE project_id = {"{p:UUID}"} AND measurement_id IN {"{ids:Array(UUID)}"} AND measured_at >= {"{s:DateTime64(3, 'UTC')}"} AND measured_at < {"{e:DateTime64(3, 'UTC')}"}
            AND computed_at <= {"{c:DateTime64(3, 'UTC')}"}
          ORDER BY measurement_id, measured_at, computed_at DESC LIMIT 1 BY measurement_id, measured_at
          """
        : $"""
          SELECT measurement_id AS mid, measured_at, raw_number AS v, if(quality_source IS NULL AND raw_number IS NOT NULL AND isFinite(raw_number), 'VALID', 'SUSPECT') AS q
          FROM {ch.Database}.raw_reading
          WHERE project_id = {"{p:UUID}"} AND measurement_id IN {"{ids:Array(UUID)}"} AND measured_at >= {"{s:DateTime64(3, 'UTC')}"} AND measured_at < {"{e:DateTime64(3, 'UTC')}"}
            AND persisted_at <= {"{c:DateTime64(3, 'UTC')}"} AND raw_kind = 'number'
          """;

    private static Dictionary<string, string> P(Guid project, IEnumerable<Meas> ms, DateTimeOffset s, DateTimeOffset e, DateTimeOffset c) => new()
    {
        ["param_p"] = project.ToString(), ["param_ids"] = "[" + string.Join(",", ms.Select(m => $"'{m.Id}'")) + "]",
        ["param_s"] = T(s), ["param_e"] = T(e), ["param_c"] = T(c),
    };

    private async Task<List<TRow>> Rows<TRow>(string sql, Dictionary<string, string> p, CancellationToken ct) =>
        (await ch.QueryAsync(sql, p, ct)).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonSerializer.Deserialize<TRow>(l)!).ToList();

    private async Task<Dictionary<Guid, Sum>> SummaryAsync(Guid project, List<Meas> meas, DateTimeOffset s, DateTimeOffset e, DateTimeOffset c, CancellationToken ct)
    {
        var res = new Dictionary<Guid, Sum>();
        foreach (var grp in meas.GroupBy(m => m.Eng))
        {
            const string ok = "q = 'VALID' AND v IS NOT NULL AND isFinite(v)";
            var sql = $"""
                SELECT toString(mid) AS mid, count() AS n, countIf({ok}) AS nv, uniqExactIf(measured_at, {ok}) AS nt,
                       minIf(v, {ok}) AS vmin, maxIf(v, {ok}) AS vmax, argMinIf(v, measured_at, {ok}) AS vfirst, argMaxIf(v, measured_at, {ok}) AS vlast,
                       argMinIf(measured_at, v, {ok}) AS tmin, argMaxIf(measured_at, v, {ok}) AS tmax, minIf(measured_at, {ok}) AS tfirst, maxIf(measured_at, {ok}) AS tlast
                FROM ({Base(grp.Key)}) GROUP BY mid FORMAT JSONEachRow
                """;
            foreach (var x in await Rows<Sum>(sql, P(project, grp, s, e, c), ct)) res[x.Mid] = x;
        }
        return res;
    }

    private async Task<Dictionary<Guid, List<ChartPoint>>> ChartAsync(Guid project, List<Meas> meas, ResolvedPeriod p, DateTimeOffset asOf, Dictionary<Guid, int> polls, CancellationToken ct)
    {
        var span = (p.CutoffUtc - p.StartUtc).TotalSeconds;
        var bucket = (int)Math.Max(60, Math.Ceiling(span / ChartBuckets));
        var res = new Dictionary<Guid, List<ChartPoint>>();
        foreach (var grp in meas.GroupBy(m => m.Eng))
        {
            var sql = $"""
                SELECT toString(mid) AS mid, toStartOfInterval(measured_at, INTERVAL {bucket} SECOND) AS bt, min(v) AS mn, max(v) AS mx,
                       argMin(measured_at, v) AS tmn, argMax(measured_at, v) AS tmx
                FROM ({Base(grp.Key)}) WHERE q = 'VALID' AND v IS NOT NULL AND isFinite(v) GROUP BY mid, bt ORDER BY mid, bt FORMAT JSONEachRow
                """;
            foreach (var g in (await Rows<Bucket>(sql, P(project, grp, p.StartUtc, p.CutoffUtc, asOf), ct)).GroupBy(b => b.Mid))
            {
                var gapAfter = TimeSpan.FromSeconds(Math.Max(2 * bucket, 3 * polls.GetValueOrDefault(g.Key, AlarmService.DefaultPollSeconds)));
                var list = new List<ChartPoint>();
                DateTimeOffset? last = null;
                foreach (var b in g)
                {
                    var t1 = Utc(b.TMn); var t2 = Utc(b.TMx);
                    var first = t1 <= t2 ? (t1, b.Mn) : (t2, b.Mx); var second = t1 <= t2 ? (t2, b.Mx) : (t1, b.Mn);
                    if (last is { } l && first.Item1 - l > gapAfter) list.Add(new(l.AddSeconds(1), null)); // ngắt – không nối qua khoảng thiếu
                    list.Add(new(first.Item1, first.Item2));
                    if (second.Item1 != first.Item1) list.Add(new(second.Item1, second.Item2));
                    last = second.Item1;
                }
                res[g.Key] = list;
            }
        }
        return res;
    }

    private async Task<List<DetailRow>> DetailAsync(Guid project, List<Meas> meas, ResolvedPeriod p, DateTimeOffset asOf, CancellationToken ct)
    {
        var res = new List<DetailRow>();
        foreach (var grp in meas.GroupBy(m => m.Eng))
        {
            var sql = $"SELECT toString(mid) AS mid, measured_at AS t, v, q FROM ({Base(grp.Key)}) ORDER BY mid, t LIMIT {DetailRowsPerSensor} BY mid FORMAT JSONEachRow";
            res.AddRange(await Rows<DetailRow>(sql, P(project, grp, p.StartUtc, p.CutoffUtc, asOf), ct));
        }
        var order = meas.Select((m, i) => (m.Id, i)).ToDictionary(x => x.Id, x => x.i);
        return res.OrderBy(x => order[x.Mid]).ThenBy(x => x.T).ToList();
    }

    public static string Fmt(DateTimeOffset t, TimeZoneInfo tz) => TimeZoneInfo.ConvertTime(t, tz).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
    public static string N(double? v) => v is { } x ? x.ToString("#,##0.000", Num) : "—"; // 3 chữ số thập phân toàn hệ thống (25/11)
    /// <summary>Định dạng số: vi-VN; báo cáo Tools tiếng Anh (Lx.En trong luồng yêu cầu Tools) dùng en-US.</summary>
    public static CultureInfo Num => AitoMonitoring.Domain.Tools.Lx.En ? CultureInfo.GetCultureInfo("en-US") : Vi;
    private static DateTimeOffset Utc(DateTime d) => new(DateTime.SpecifyKind(d, DateTimeKind.Utc));
}
