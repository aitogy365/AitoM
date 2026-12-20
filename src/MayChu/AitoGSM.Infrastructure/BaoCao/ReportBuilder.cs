using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using AitoGSM.Domain.Reporting;
using AitoGSM.Infrastructure.Alarms;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Infrastructure.BaoCao;

/// <summary>
/// Bộ tổng hợp báo cáo (Reporting R01): CHỈ ĐỌC dữ liệu đã lưu, ghim mốc chốt (cutoff) để xem trước và xuất cùng số liệu (ICD-04/05/06, REP-B4-002).
/// Không tính lại công thức, không sửa RAW/cảnh báo (REP-GEN-004). Kết quả kỹ thuật dùng phiên mới nhất đã tính trước cutoff; phép đo không có công thức dùng số đo gốc.
/// Thống kê chỉ trên số đo VALID; thiếu → ô trống, không bao giờ 0 (REP-B5-010). Không tự kết luận an toàn (REP-B3-007).
/// </summary>
public sealed class ReportBuilder(AitoDbContext db, ClickHouseClient ch, AlarmService alarms, TimeProvider clock)
{
    public const string TemplateCode = "TONG_HOP_QUAN_TRAC";
    public const string TemplateTitle = "Báo cáo tổng hợp quan trắc";
    public const string TemplateTitleEn = "Monitoring summary report";
    /// <summary>Số chuỗi tối đa trên một biểu đồ nhóm (mẫu v3 – «Biểu đồ theo nhóm»); nhiều hơn thì tách thành nhiều biểu đồ cùng nhóm.</summary>
    public const int GroupChartMax = 6;
    public const int DetailRowsPerSensor = 1000;
    public const int ChartBuckets = 300;
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    /// <summary>GD-5 (3.3): ngôn ngữ của báo cáo đang dựng (VI | EN | BI) – theo luồng gọi.</summary>
    private static readonly AsyncLocal<string> Lang = new();
    private static string L(string vi, string en) => ReportLanguage.T(Lang.Value ?? ReportLanguage.Vi, vi, en);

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
        var tpl = ReportTemplates.Find(r.Template) ?? throw new PeriodException("Mẫu báo cáo chưa được triển khai.");
        var v3 = ReportTemplates.IsV3(tpl.Code);
        var project = await db.Projects.AsNoTracking().SingleAsync(p => p.ProjectId == projectId, ct);
        var customer = await db.Customers.AsNoTracking().Where(c => c.CustomerId == project.CustomerId).Select(c => c.Name).SingleOrDefaultAsync(ct);
        var now = clock.GetUtcNow();
        // Xuất dùng LẠI mốc chốt của bản xem trước (nếu có, không vượt hiện tại) → cùng số liệu (REP-B4-002, RP-STALE-PREVIEW)
        var pinned = r.Cutoff is { } c0 && c0 <= now ? c0 : now;
        Lang.Value = ReportLanguage.Normalize(r.Language);
        var title = L(tpl.TitleVi, tpl.TitleEn);
        var period = ReportPeriod.Resolve(r.PeriodType, r.Anchor, r.To, project.Timezone, pinned);
        period = period with { Label = L(period.Label, ReportLanguage.PeriodLabelEn(period.Type, period.StartLocal, period.EndLocalExclusive)) };
        var tz = TimeZoneInfo.FindSystemTimeZoneById(project.Timezone);
        var sections = r.Sections.Distinct().ToList();
        if (!sections.Contains(ReportSections.General)) sections.Insert(0, ReportSections.General);
        if (sections.All(s => s == ReportSections.General)) throw new PeriodException("Chọn ít nhất một nội dung ngoài Thông tin chung.");
        var order = ReportSections.Order.ToList(); // GD-v3 3.3: thứ tự theo 5 mục của hồ sơ v3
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
        if (!period.Complete) warnings.Add(L($"Kỳ chưa kết thúc; dữ liệu chốt đến {Fmt(period.CutoffUtc, tz)} ({project.Timezone}).", $"Period not yet ended; data frozen at {Fmt(period.CutoffUtc, tz)} ({project.Timezone})."));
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
            dataError = L("Không đọc được kho số liệu quan trắc tại thời điểm lập báo cáo.", "The monitoring data store could not be read when the report was generated."); warnings.Add(dataError);
        }
        var polls = await alarms.PollSecondsAsync(meas.Select(m => m.Id).ToList(), ct);
        var mapStart = (await db.SourceMappingVersions.AsNoTracking().Where(x => x.SupersededAt == null && meas.Select(m => m.Id).Contains(x.MeasurementId))
            .GroupBy(x => x.MeasurementId).Select(g => new { g.Key, From = g.Min(x => x.EffectiveFrom) }).ToListAsync(ct)).ToDictionary(x => x.Key, x => x.From);

        var outSections = new List<ReportSection>();
        foreach (var s in sections)
        {
            var stitle = L(ReportSections.Titles[s], ReportSections.TitlesEn[s]);
            switch (s)
            {
                case ReportSections.General:
                    outSections.Add(new(s, stitle, SectionStatus.HasData, [new KeyValueBlock([
                        new(L("Dự án", "Project"), $"{project.Code} – {project.Name}"), new(L("Khách hàng", "Client"), customer ?? L("(chưa có thông tin)", "(not provided)")),
                        new(L("Loại báo cáo", "Report type"), title), new(L("Kỳ báo cáo", "Reporting period"), period.Label),
                        new(L("Khoảng dữ liệu", "Data range"), $"{Fmt(period.StartUtc, tz)} → {Fmt(period.EndUtc, tz)} " + L("(cận cuối không bao gồm)", "(end exclusive)")),
                        new(L("Số liệu đến", "Data up to"), $"{Fmt(period.CutoffUtc, tz)}" + (period.Complete ? L(" (hết kỳ)", " (period ended)") : L(" – kỳ chưa kết thúc", " – period not ended"))),
                        new(L("Thời điểm chốt dữ liệu", "Data cut-off"), $"{Fmt(pinned, tz)} ({project.Timezone}) – " + L("chỉ dùng số liệu đã lưu trước mốc này", "only data stored before this time is used")),
                        new(L("Phạm vi", "Scope"), selected is null ? L($"Toàn bộ điểm quan trắc ({pts.Count} điểm, {meas.Count} cảm biến)", $"All monitoring points ({pts.Count} points, {meas.Count} sensors)")
                            : L($"{selected.Count} điểm được chọn ({meas.Count} cảm biến)", $"{selected.Count} selected points ({meas.Count} sensors)")),
                        new(L("Mức trình bày", "Detail level"), r.Level switch { "BRIEF" => L("Ngắn gọn", "Brief"), "FULL" => L("Đầy đủ", "Full"), _ => L("Tiêu chuẩn", "Standard") }),
                        new(L("Lập lúc", "Generated"), Fmt(now, tz)),
                    ])]));
                    break;
                case ReportSections.Summary:
                {
                    if (dataError is not null) { outSections.Add(new(s, stitle, SectionStatus.Unavailable, [new ParagraphBlock(dataError, "note")])); break; }
                    var blocks = new List<Block>();
                    foreach (var g in meas.GroupBy(m => (m.Quantity, m.Unit))) // không trộn đại lượng khác đơn vị (REP-B3-006)
                    {
                        var cols = new List<string> { L("Điểm", "Point"), L("Cảm biến", "Sensor"), L("Số đo hợp lệ", "Valid readings"), L("Đầu kỳ", "Start"), L("Cuối kỳ", "End"),
                            L("Thay đổi", "Change"), L("Nhỏ nhất", "Min"), L("Lớn nhất", "Max"), L("Đầy đủ", "Completeness") };
                        if (r.ComparePrevious) cols.AddRange([L("Cuối kỳ trước", "Previous end"), L("So với kỳ trước", "vs previous")]);
                        var rows = g.Select(m =>
                        {
                            sums.TryGetValue(m.Id, out var x);
                            var ok = x is { Nv: > 0 };
                            var row = new List<object?> { m.PointCode ?? L("(chưa gắn điểm)", "(no point)"), m.Code, x?.Nv ?? 0, ok ? x!.First : null, ok ? x!.Last : null,
                                ok ? x!.Last - x.First : null, ok ? x!.Min : null, ok ? x!.Max : null, Completeness(m, x, polls, mapStart, period) };
                            if (r.ComparePrevious)
                            {
                                var pl = prev.TryGetValue(m.Id, out var p) && p.Nv > 0 ? p.Last : null;
                                row.Add(pl); row.Add(ok && pl is { } pv ? x!.Last - pv : null);
                            }
                            return row.ToArray();
                        }).ToList();
                        blocks.Add(new TableBlock($"{g.Key.Quantity} ({g.Key.Unit})", cols, rows, [2, 3, 4, 5, 6, 7, .. r.ComparePrevious ? new[] { 9, 10 } : []],
                            L("Chỉ tính số đo hợp lệ (VALID). Ô trống = không có số liệu (không phải 0). Đầy đủ theo chu kỳ đọc cấu hình của thiết bị.",
                              "Only VALID readings are counted. Empty cell = no data (not zero). Completeness is based on the configured reading interval.")));
                    }
                    var any = meas.Any(m => sums.TryGetValue(m.Id, out var x) && x.Nv > 0);
                    outSections.Add(new(s, stitle, meas.Count == 0 || !any ? SectionStatus.NoData : meas.All(m => sums.ContainsKey(m.Id)) ? SectionStatus.HasData : SectionStatus.Partial,
                        meas.Count == 0 ? [new ParagraphBlock(L("Phạm vi đã chọn chưa có cảm biến.", "The selected scope has no sensors."), "note")] : blocks));
                    break;
                }
                case ReportSections.Charts:
                {
                    if (dataError is not null) { outSections.Add(new(s, stitle, SectionStatus.Unavailable, [new ParagraphBlock(dataError, "note")])); break; }
                    var withData = meas.Where(m => sums.TryGetValue(m.Id, out var x) && x.Nv > 0).ToList();
                    var series = withData.Count == 0 ? [] : await ChartAsync(projectId, withData, period, pinned, polls, ct);
                    var chartNote = L("Rút gọn giữ giá trị nhỏ nhất/lớn nhất mỗi khoảng; đường đứt = khoảng thiếu số liệu.", "Downsampled keeping min/max per interval; dashed line = data gap.");
                    var blocks = v3 ? GroupCharts(withData, series, chartNote)
                        : withData.Select(m => (Block)new ChartBlock($"{m.Code}{(m.PointCode is null ? "" : $" – {m.PointCode}")}", m.Unit, m.Code,
                            series.GetValueOrDefault(m.Id) ?? [], chartNote)).ToList();
                    var none = meas.Except(withData).Select(m => m.Code).ToList();
                    if (none.Count > 0) blocks.Add(new ParagraphBlock(L($"Không có số đo hợp lệ trong kỳ: {string.Join(", ", none)}.", $"No valid readings in the period: {string.Join(", ", none)}."), "note"));
                    outSections.Add(new(s, stitle, withData.Count == 0 ? SectionStatus.NoData : none.Count > 0 ? SectionStatus.Partial : SectionStatus.HasData, blocks));
                    break;
                }
                case ReportSections.Comments:
                {
                    var blocks = new List<Block>();
                    if (v3 && dataError is null) blocks.Add(new ParagraphBlock(Lead(meas, sums, period, tz))); // GD-v3 3.3: tóm tắt một câu trước nhận xét từng cảm biến
                    if (dataError is not null) blocks.Add(new ParagraphBlock(dataError, "note"));
                    else foreach (var m in meas)
                    {
                        if (!sums.TryGetValue(m.Id, out var x) || x.Nv == 0) { if (r.Level != "BRIEF") blocks.Add(new ParagraphBlock(L($"{m.Code}: không có số đo hợp lệ trong kỳ.", $"{m.Code}: no valid readings in the period."), "note")); continue; }
                        var head = $"{m.Code}{(m.PointCode is null ? "" : $" ({m.PointCode})")}: ";
                        var t = head + L($"biến đổi từ {N(x.First)} đến {N(x.Last)} {m.Unit} (thay đổi {N(x.Last - x.First)} {m.Unit})",
                            $"changed from {N(x.First)} to {N(x.Last)} {m.Unit} (change {N(x.Last - x.First)} {m.Unit})");
                        if (r.Level != "BRIEF") t += L($"; lớn nhất {N(x.Max)} {m.Unit} lúc {Fmt(Utc(x.TMax), tz)}, nhỏ nhất {N(x.Min)} {m.Unit} lúc {Fmt(Utc(x.TMin), tz)}",
                            $"; max {N(x.Max)} {m.Unit} at {Fmt(Utc(x.TMax), tz)}, min {N(x.Min)} {m.Unit} at {Fmt(Utc(x.TMin), tz)}");
                        if (r.Level == "FULL") t += L($"; {x.Nv}/{x.N} số đo hợp lệ", $"; {x.Nv}/{x.N} valid readings");
                        blocks.Add(new ParagraphBlock(t + "."));
                    }
                    blocks.Add(new ParagraphBlock(L("Nhận xét trên chỉ mô tả số liệu đã đo. Đánh giá về an toàn và ứng xử công trình: CẦN CHUYÊN GIA ĐÁNH GIÁ – hệ thống không tự kết luận.",
                        "The comments above only describe measured data. Safety and structural behaviour: EXPERT ASSESSMENT REQUIRED – the system draws no conclusions."), "expert"));
                    outSections.Add(new(s, stitle, dataError is null ? SectionStatus.HasData : SectionStatus.Unavailable, blocks));
                    break;
                }
                case ReportSections.Alarms:
                    outSections.Add(await AlarmSectionAsync(s, stitle, projectId, meas, period, pinned, tz, ct));
                    break;
                case ReportSections.Devices:
                    outSections.Add(await DeviceSectionAsync(s, stitle, projectId, tz, ct));
                    break;
                case ReportSections.Detail:
                {
                    if (dataError is not null) { outSections.Add(new(s, stitle, SectionStatus.Unavailable, [new ParagraphBlock(dataError, "note")])); break; }
                    var rows = await DetailAsync(projectId, meas, period, pinned, ct);
                    var tblRows = rows.Select(x => { var m = meas.Single(y => y.Id == x.Mid); return new object?[] { m.Code, Fmt(Utc(x.T), tz), x.V, m.Unit, x.Q }; }).ToList();
                    outSections.Add(new(s, stitle, rows.Count == 0 ? SectionStatus.NoData : SectionStatus.HasData, [new TableBlock(null, [L("Cảm biến", "Sensor"), L("Thời điểm đo", "Measured at"), L("Giá trị", "Value"), L("Đơn vị", "Unit"), L("Chất lượng", "Quality")],
                        tblRows, [2], L($"Tối đa {DetailRowsPerSensor} số đo đầu kỳ mỗi cảm biến; dữ liệu đầy đủ tải ở mục Dữ liệu.", $"Up to {DetailRowsPerSensor} readings from the start of the period per sensor; download the full data from the Data page."))]));
                    break;
                }
                case ReportSections.Appendix:
                    outSections.Add(new(s, stitle, SectionStatus.HasData, [
                        new ParagraphBlock(L("Nguồn số liệu: kết quả kỹ thuật phiên mới nhất đã tính trước thời điểm chốt (cảm biến có công thức) hoặc số đo gốc đã chuẩn hóa (cảm biến chưa có công thức). Báo cáo chỉ đọc, không thay đổi số liệu gốc, công thức, hệ số hay lịch sử cảnh báo.",
                            "Data source: the latest engineering results computed before the cut-off (sensors with a formula) or normalised raw readings (sensors without a formula). The report is read-only and never changes raw data, formulas, coefficients or alarm history.")),
                        new ParagraphBlock(L($"Quy ước thời gian: kỳ [đầu kỳ, cuối kỳ) theo múi giờ {project.Timezone}; lưu trữ và truy vấn theo UTC.", $"Time convention: period [start, end) in time zone {project.Timezone}; stored and queried in UTC.")),
                        new ParagraphBlock(L("Chất lượng: thống kê chỉ dùng số đo VALID; số đo nghi vấn/không hợp lệ được đếm riêng, không thay bằng 0, không nội suy khoảng thiếu.",
                            "Quality: statistics use VALID readings only; suspect/invalid readings are counted separately, never replaced by zero, and gaps are not interpolated.")),
                        new ParagraphBlock(L("Cảnh báo: theo ngưỡng do dự án cấu hình trong hệ thống tại thời điểm đo; không có ngưỡng thì không kết luận vượt/không vượt.",
                            "Alarms: based on thresholds configured for the project at measurement time; without thresholds no exceedance conclusion is drawn.")),
                    ]));
                    break;
            }
        }
        var en = Lang.Value == ReportLanguage.En; var bi = Lang.Value == ReportLanguage.Bilingual;
        return new ReportDocument(r.Template, title, project.Code, project.Name, customer, period, pinned, now, r.Level, outSections, warnings)
        {
            En = en, Bilingual = bi,
            // GD-v3 3.3: khối ký theo trình tự Lập › Kiểm tra › Phê duyệt (mẫu v3); mẫu tổng hợp giữ khối ký 2 bên như cũ
            Signers = tpl.SignersVi is null ? null : bi ? tpl.SignersVi.Zip(tpl.SignersEn!, (v, e) => $"{v} / {e}").ToArray() : en ? tpl.SignersEn : tpl.SignersVi,
        };
    }

    private static object Completeness(Meas m, Sum? x, Dictionary<Guid, int> polls, Dictionary<Guid, DateTimeOffset> mapStart, ResolvedPeriod p)
    {
        var unknown = L("Chưa xác định", "Undetermined");
        if (!polls.TryGetValue(m.Id, out var poll) || poll <= 0) return unknown; // chưa có lịch đo tin cậy (B.5)
        var from = mapStart.TryGetValue(m.Id, out var f) && f > p.StartUtc ? f : p.StartUtc;
        if (p.CutoffUtc <= from) return unknown;
        var expected = Math.Floor((p.CutoffUtc - from).TotalSeconds / poll);
        return expected <= 0 ? unknown : $"{Math.Min(100, (x?.Nt ?? 0) * 100.0 / expected).ToString("0.#", Vi)}%";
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
            if (rules == 0) blocks.Add(new ParagraphBlock(L("Các cảm biến trong phạm vi chưa cấu hình ngưỡng cảnh báo trong kỳ – không có căn cứ kết luận vượt/không vượt ngưỡng.",
                "No alarm thresholds were configured for the sensors in scope during the period – no basis for an exceedance conclusion."), "note"));
            else if (eps.Count == 0) blocks.Add(new ParagraphBlock(L($"Không phát sinh cảnh báo vượt ngưỡng trong kỳ (đã truy vấn đầy đủ {rules} quy tắc ngưỡng).", $"No threshold alarms occurred in the period ({rules} threshold rules fully queried).")));
            if (eps.Count > 0)
                blocks.Add(new TableBlock(null, [L("Cảm biến", "Sensor"), L("Mức", "Level"), L("Bắt đầu", "Start"), L("Kết thúc", "End"), L("Giá trị cuối", "Last value"), L("Ngưỡng", "Threshold"), L("Đơn vị", "Unit"),
                        L("Xử lý", "Handling")],
                    eps.Select(e => new object?[] { meas.Single(m => m.Id == e.MeasurementId).Code, e.LevelLabel, Fmt(e.OpenedAt, tz),
                        e.ClearedAt is { } c && c <= p.CutoffUtc ? Fmt(c, tz) : L("Còn vượt tại thời điểm chốt", "Still exceeding at cut-off"), e.LastValue, e.LastLimit, e.Unit,
                        Handling(e.AckedAt, e.ClosedAt, e.CloseResult, asOf, tz) }).ToList(), [4, 5]));
            return new(id, title, rules == 0 ? SectionStatus.NoData : SectionStatus.HasData, blocks);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Không đọc được nguồn cảnh báo → KHÔNG nói "không có cảnh báo" (REP-B4-006, RP-SOURCE-ERROR)
            return new(id, title, SectionStatus.Unavailable, [new ParagraphBlock(L("Chưa đủ dữ liệu cảnh báo: không truy vấn được nguồn cảnh báo.", "Insufficient alarm data: the alarm source could not be queried."), "note")]);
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
        if (devs.Count == 0) return new(id, title, SectionStatus.NoData, [new ParagraphBlock(L("Dự án chưa có thiết bị gán trạm.", "The project has no devices assigned to a station."), "note")]);
        return new(id, title, SectionStatus.HasData, [
            new TableBlock(null, [L("Thiết bị", "Device"), L("Số serial", "Serial no."), L("Trạm", "Station")], devs.Select(d => new object?[] { $"{d.Manufacturer} {d.ModelCode}", d.SerialNumber, d.Station }).ToList(), []),
            new ParagraphBlock(L($"Tình trạng tại thời điểm lập báo cáo (không phải lịch sử kỳ). Máy trạm báo về lần cuối: {(hb is { } h ? Fmt(h, tz) : "chưa có")}.",
                $"Status at report time (not period history). Station computer last reported: {(hb is { } h2 ? Fmt(h2, tz) : "never")}."), "note"),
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

    /// <summary>GD-v3 3.3 «Sự kiện vượt ngưỡng và xử lý»: tình trạng xử lý của hồ sơ cảnh báo tại thời điểm chốt (chỉ mốc đã xảy ra trước mốc chốt).</summary>
    public static string Handling(DateTimeOffset? ackedAt, DateTimeOffset? closedAt, string? closeResult, DateTimeOffset asOf, TimeZoneInfo tz) =>
        closedAt is { } c && c <= asOf ? L($"Đã đóng {Fmt(c, tz)}", $"Closed {Fmt(c, tz)}") + (string.IsNullOrWhiteSpace(closeResult) ? "" : $" – {closeResult}")
        : ackedAt is { } a && a <= asOf ? L($"Đã tiếp nhận {Fmt(a, tz)}", $"Acknowledged {Fmt(a, tz)}")
        : L("Chưa tiếp nhận", "Not acknowledged");

    /// <summary>GD-v3 3.3 «Biểu đồ theo nhóm»: mỗi nhóm đại lượng + đơn vị một biểu đồ (≤ <see cref="GroupChartMax"/> chuỗi; nhiều hơn tách thành nhiều biểu đồ), không trộn đơn vị.</summary>
    private static List<Block> GroupCharts(List<Meas> withData, Dictionary<Guid, List<ChartPoint>> series, string note)
    {
        var res = new List<Block>();
        foreach (var g in withData.GroupBy(m => (m.Quantity, m.Unit)))
        {
            var chunks = g.Chunk(GroupChartMax).ToList();
            for (var i = 0; i < chunks.Count; i++)
            {
                var c = chunks[i];
                var head = $"{g.Key.Quantity} ({g.Key.Unit})" + (chunks.Count > 1 ? $" – {i + 1}/{chunks.Count}" : "");
                res.Add(new ChartBlock(head, g.Key.Unit, Label(c[0]), series.GetValueOrDefault(c[0].Id) ?? [], note)
                    { Extra = c.Skip(1).Select(m => new ChartExtraSeries(Label(m), series.GetValueOrDefault(m.Id) ?? [])).ToList() });
            }
        }
        return res;
        static string Label(Meas m) => m.PointCode is null ? m.Code : $"{m.PointCode} · {m.Code}";
    }

    /// <summary>Câu tóm tắt đầu mục «Tóm tắt và kết luận» (mẫu v3): số cảm biến, số có số đo hợp lệ, kỳ. Chỉ mô tả – không kết luận an toàn.</summary>
    private static string Lead(List<Meas> meas, Dictionary<Guid, Sum> sums, ResolvedPeriod p, TimeZoneInfo tz)
    {
        var ok = meas.Count(m => sums.TryGetValue(m.Id, out var x) && x.Nv > 0);
        return L($"Kỳ {p.Label} ({Fmt(p.StartUtc, tz)} → {Fmt(p.CutoffUtc, tz)}): {meas.Count} cảm biến trong phạm vi, {ok} cảm biến có số đo hợp lệ, {meas.Count - ok} cảm biến không có số đo hợp lệ.",
            $"Period {p.Label} ({Fmt(p.StartUtc, tz)} → {Fmt(p.CutoffUtc, tz)}): {meas.Count} sensors in scope, {ok} with valid readings, {meas.Count - ok} without valid readings.");
    }

    public static string Fmt(DateTimeOffset t, TimeZoneInfo tz) => TimeZoneInfo.ConvertTime(t, tz).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
    public static string N(double? v) => v is { } x ? x.ToString("#,##0.000", Num) : "—"; // 3 chữ số thập phân toàn hệ thống (25/11)
    /// <summary>Định dạng số: vi-VN; báo cáo Tools tiếng Anh (Lx.En trong luồng yêu cầu Tools) dùng en-US.</summary>
    public static CultureInfo Num => AitoGSM.Domain.Tools.Lx.En ? CultureInfo.GetCultureInfo("en-US") : Vi;
    private static DateTimeOffset Utc(DateTime d) => new(DateTime.SpecifyKind(d, DateTimeKind.Utc));
}
