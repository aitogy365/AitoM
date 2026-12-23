using System.Globalization;
using System.Text;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Access;
using AitoGSM.Domain.DataReview;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.BaoCao;
using AitoGSM.Infrastructure.Engineering;
using AitoGSM.Api.KyThuat;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.Data;

/// <summary>AtMarkSeconds: chu kỳ đo khi cột số đo gốc đang lọc "giá trị tại mốc" (null = mọi số đo).</summary>
/// <summary>GD-v3 3.2: CycleSeconds = chu kỳ đo theo lịch (thiết bị đang nối → tần suất dự án → 300 s) – giao diện sinh dòng «Thiếu số liệu»;
/// Source = «model thiết bị · kênh» đang nối (cột Nguồn).</summary>
public sealed record SeriesColumn(Guid MeasurementId, string Label, string Unit, bool Engineering, int? AtMarkSeconds = null, int? CycleSeconds = null, string? Source = null);
public sealed record SeriesCell(double? Avg, double? Min, double? Max, int N, int Bad, string? Quality, IReadOnlyList<RawInputDto>? Inputs,
    string? Review = null, string? ReviewNote = null, string? Reason = null);
/// <summary>GD-5 (3.2) «Xem xét từng số» – Chấp nhận / Loại / Ghi chú một lần đo.</summary>
public sealed record ReadingReviewRequest(Guid MeasurementId, DateTimeOffset MeasuredAt, string Decision, string? Note);
public sealed record ReadingReviewDto(Guid MeasurementId, DateTimeOffset MeasuredAt, string Decision, string? Note, Guid ReviewedBy, string? ReviewedByName, DateTimeOffset ReviewedAt);
public sealed record SeriesRowDto(DateTimeOffset T, IReadOnlyList<SeriesCell?> Cells);
public sealed record SeriesPageDto(string Timezone, string Resolution, IReadOnlyList<SeriesColumn> Columns, IReadOnlyList<SeriesRowDto> Rows, DateTimeOffset? NextBefore);
/// <summary>GD-v3 3.1: N = số hợp lệ (không gồm nghi vấn); Suspect = nghi vấn; Expected = số mốc theo lịch đo; Missing = mốc không có số đo.</summary>
public sealed record SeriesSummaryDto(Guid MeasurementId, string Label, string Unit, bool Engineering, int N, int Bad, double? Min, double? Max, double? Avg,
    double? First, DateTimeOffset? FirstAt, double? Last, DateTimeOffset? LastAt, int Suspect = 0, int Expected = 0, int Missing = 0, int? CycleSeconds = null);

/// <summary>
/// Trang Dữ liệu (tái cấu trúc 25/11 – chủ dự án chốt): bảng mới nhất trước, cuộn tự tải tiếp (phân trang theo mốc thời gian);
/// xem theo Từng lần đo / Giờ / Ngày / Tuần (TB, nhỏ nhất, lớn nhất, số mẫu) theo múi giờ dự án; so sánh ≤ 4 cảm biến cột cạnh nhau;
/// khung Tóm tắt (thống kê khoảng). Quyền: mọi người dùng đọc được dự án (khách hàng chỉ dự án được cấp – 404 đồng nhất).
/// </summary>
public static class SeriesEndpoints
{
    /// <summary>Số chuỗi tối đa mỗi lần: 10 cảm biến cùng loại + đại lượng thêm + mực nước hồ (chủ dự án 04/12/2026 – trước 4).</summary>


    public static IEndpointRouteBuilder MapSeriesEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization();

        g.MapGet("/projects/{projectId:guid}/data/series", async (HttpContext http, Guid projectId, string ids, DateTimeOffset from, DateTimeOffset to, string? res,
            DateTimeOffset? before, int? limit, bool? all, AitoDbContext db, DataSeriesQueries q, EngineeringQueries eng, CancellationToken ct) =>
        {
            var (ctx, fail) = await PrepareAsync(http, projectId, ids, from, to, db, ct, all == true);
            if (fail is not null) return fail;
            var r = (res ?? DataSeriesQueries.Raw).ToUpperInvariant();
            if (!DataSeriesQueries.Resolutions.Contains(r)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Xem theo: RAW, HOUR, DAY hoặc WEEK.");
            var n = Math.Clamp(limit ?? 200, 1, MaxPage); // GD-v3 3.1: biểu đồ 30 ngày từng lần đo cần > 2 000 mốc
            var b = before is { } bb && bb < to ? bb : to;
            try
            {
                var pages = new List<(SeriesColumn Col, List<SeriesRow> Rows, bool More)>();
                var reviews = await LoadReviewsAsync(db, projectId, ctx!.Columns.Select(c => c.MeasurementId).ToList(), from, to, ct);
                foreach (var c in ctx!.Columns)
                {
                    var rows = await q.PageAsync(projectId, c.MeasurementId, c.Engineering, r, ctx.Timezone, from, to, b, n + 1, ct, ctx.Marks.GetValueOrDefault(c.MeasurementId),
                        Overlay(reviews, c.MeasurementId));
                    pages.Add((c, rows.Take(n).ToList(), rows.Count > n));
                }
                // nhiều cột: chỉ trả các mốc mà MỌI cột đều đã đủ (≥ mốc cuối của cột còn dữ liệu cũ hơn) → cuộn tiếp không hở/không trùng
                DateTime? cutoff = pages.Where(p => p.More && p.Rows.Count > 0).Select(p => (DateTime?)p.Rows[^1].T).Max();
                var times = pages.SelectMany(p => p.Rows.Select(x => x.T)).Where(t => cutoff is null || t >= cutoff).Distinct().OrderDescending().ToList();
                // số đo gốc (mA, Hz, °C…) của kết quả kỹ thuật – chỉ ở chế độ từng lần đo
                Dictionary<string, RawInputValue> raw = [];
                if (r == DataSeriesQueries.Raw)
                {
                    var engRows = pages.Where(p => p.Col.Engineering).SelectMany(p => p.Rows).ToList();
                    var sids = engRows.SelectMany(x => x.InputIds ?? []).Distinct().ToList();
                    // GL-HN: chỉ quét khoảng thời gian của TRANG đang xem (vd. 100 mốc), không cả khoảng đã chọn (30 ngày → 2 triệu dòng mỗi lần cuộn)
                    if (sids.Count > 0)
                    {
                        // QM-12: đọc theo phép đo đầu vào (khóa sắp xếp ClickHouse), không lọc mã mẫu quét cả dự án
                        var inputs = new HashSet<Guid>();
                        foreach (var pg in pages.Where(p => p.Col.Engineering && p.Rows.Count > 0))
                            inputs.UnionWith(await FormulaInputs.MeasurementsAsync(db, pg.Col.MeasurementId, ct));
                        raw = await eng.RawBySamplesAsync(projectId, inputs, sids, Utc(engRows.Min(x => x.T)), Utc(engRows.Max(x => x.T)), ct);
                    }
                }
                var outRows = times.Select(t => new SeriesRowDto(Utc(t), pages.Select(p =>
                {
                    var x = p.Rows.FirstOrDefault(y => y.T == t);
                    if (x is null) return null;
                    IReadOnlyList<RawInputDto>? inputs = x.InputIds is { Length: > 0 } ii
                        ? ii.Where(raw.ContainsKey).Select(i => new RawInputDto(raw[i].RawNumber, raw[i].SourceUnit)).OrderBy(i => i.Unit is "°C" ? 1 : 0).ToList() : null;
                    var rv = r == DataSeriesQueries.Raw ? reviews.GetValueOrDefault((p.Col.MeasurementId, Utc(x.T))) : null;
                    return new SeriesCell(x.Avg, x.Min, x.Max, x.N, x.Bad, x.Quality, inputs, rv?.Decision, rv?.Note, r == DataSeriesQueries.Raw ? x.Reason : null);
                }).ToList())).ToList();
                http.Response.Headers.CacheControl = "no-store";
                return Results.Ok(new SeriesPageDto(ctx.Timezone, r, ctx.Columns, outRows, cutoff is { } cc ? Utc(cc) : null));
            }
            catch (ClickHouseException) { return ApiProblem.Of(http, 503, "TIMESERIES_UNAVAILABLE", "Kho số liệu tạm không đọc được – thử lại sau."); }
        });

        // GD-5 (hồ sơ giao diện v3 – 3.2, 37–47): ngăn Xuất dữ liệu. Excel – mỗi cảm biến một trang; CSV – dấu chấm thập phân cho phần mềm khác.
        // Giá trị kỹ thuật luôn có; tùy chọn: số đọc gốc (Hz, °C), cột chất lượng, gồm số bị loại; múi giờ ghi rõ ở đầu tệp. Ghi nhật ký người xuất.
        g.MapGet("/projects/{projectId:guid}/data/export", async (HttpContext http, Guid projectId, string ids, DateTimeOffset from, DateTimeOffset to, string? res,
            string? format, bool? raw, bool? quality, bool? rejected, string? tz, AitoDbContext db, DataSeriesQueries q, EngineeringQueries eng, AccessService svc,
            TimeProvider clock, IConfiguration config, CancellationToken ct) =>
        {
            var (ctx, fail) = await PrepareAsync(http, projectId, ids, from, to, db, ct, all: true);
            if (fail is not null) return fail;
            var scope = (await http.ScopeAsync())!;
            if (!scope.Has(projectId, Capabilities.DataDownload)) return ApiProblem.Forbidden(http);
            var r = (res ?? DataSeriesQueries.Raw).ToUpperInvariant();
            if (!DataSeriesQueries.Resolutions.Contains(r)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Xem theo: RAW, HOUR, DAY hoặc WEEK.");
            var fmt = (format ?? "xlsx").ToLowerInvariant();
            if (fmt is not ("xlsx" or "csv")) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Định dạng: xlsx hoặc csv.");
            var zoneId = string.IsNullOrWhiteSpace(tz) ? ctx!.Timezone : tz.Trim();
            if (!TimeZoneInfo.TryFindSystemTimeZoneById(zoneId, out var zone)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Múi giờ không hợp lệ.");
            bool withRaw = raw ?? true, withQ = quality ?? true, withRejected = rejected ?? false;
            var project = await db.Projects.AsNoTracking().SingleAsync(x => x.ProjectId == projectId, ct);
            // QM-12: XUẤT THEO LUỒNG. Bước 1 – mỗi cảm biến một truy vấn đếm (toàn bộ – TR-05) để dòng đầu tệp và nhật ký có số dòng;
            // bước 2 – ghi nhật ký; bước 3 – ghi tệp dần ra phản hồi theo từng cửa sổ thời gian ~ExportWindowRows dòng (mỗi cửa sổ một truy vấn nhỏ,
            // số đo gốc đọc theo phép đo đầu vào). Không dựng 12 × 200 000 dòng trong bộ nhớ (API mem_limit 512m); nội dung tệp giữ y hệt.
            var plans = new List<(SeriesColumn C, ExportStats S, bool Truncated, IReadOnlyCollection<Guid> Inputs)>();
            var total = 0; var truncated = false;
            Dictionary<(Guid, DateTimeOffset), ReadingReview> reviews;
            var tzProject = ctx!.Timezone;
            try
            {
                reviews = await LoadReviewsAsync(db, projectId, ctx!.Columns.Select(c => c.MeasurementId).ToList(), from, to, ct);
                foreach (var c in ctx!.Columns)
                {
                    // TR-05: đếm toàn bộ – không còn trần 200 000 dòng/cảm biến (Excel tự sang trang tiếp khi vượt 1 048 576 dòng)
                    var s = await q.ExportStatsAsync(projectId, c.MeasurementId, c.Engineering, r, ctx.Timezone, from, to, 0, ct, Overlay(reviews, c.MeasurementId));
                    total += withRejected ? s.N : s.Kept;
                    var inputs = withRaw && r == DataSeriesQueries.Raw && c.Engineering ? await FormulaInputs.MeasurementsAsync(db, c.MeasurementId, ct) : [];
                    plans.Add((c, s, truncated, inputs));
                }
            }
            catch (ClickHouseException) { return ApiProblem.Of(http, 503, "TIMESERIES_UNAVAILABLE", "Kho số liệu tạm không đọc được – thử lại sau."); }
            svc.Audit(scope.AccountId.ToString(), "data.export", "project", projectId, projectId,
                new { format = fmt, res = r, measurements = ctx.Columns.Select(c => c.MeasurementId), from, to, tz = zoneId, raw = withRaw, quality = withQ, rejected = withRejected, rows = total, truncated },
                http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            var exportedAt = clock.GetUtcNow();
            var windowRows = Math.Max(1, config.GetValue("TimeSeries:ExportWindowRows", ExportWindowRows));

            // TR-05: một cửa sổ (mới → cũ). Cửa sổ chia theo giả định số liệu đều; đoạn đo dày bất thường chạm WindowSafetyRows → chia đôi tiếp
            // (trước: cắt lặng lẽ ở 200 000 dòng).
            async Task<List<SeriesRow>> ReadWindow(SeriesColumn c, DateTimeOffset a, DateTimeOffset b)
            {
                var rows = await q.PageAsync(projectId, c.MeasurementId, c.Engineering, r, tzProject, a, b, b, WindowSafetyRows, ct, review: Overlay(reviews, c.MeasurementId));
                if (rows.Count < WindowSafetyRows || (b - a).TotalMilliseconds < 2 || r != DataSeriesQueries.Raw) return rows;
                var mid = new DateTimeOffset((a.UtcTicks + (b.UtcTicks - a.UtcTicks) / 2) / TimeSpan.TicksPerMillisecond * TimeSpan.TicksPerMillisecond, TimeSpan.Zero);
                if (mid <= a) mid = a.AddMilliseconds(1);
                var newer = await ReadWindow(c, mid, b);
                newer.AddRange(await ReadWindow(c, a, mid));
                return newer;
            }

            // Các dòng (đã định dạng ô) của một cảm biến, cũ → mới, theo từng cửa sổ; trả từng lô để ghi ngay.
            async IAsyncEnumerable<List<object?[]>> Batches((SeriesColumn C, ExportStats S, bool Truncated, IReadOnlyCollection<Guid> Inputs) pl)
            {
                var c = pl.C;
                IReadOnlyList<(DateTimeOffset From, DateTimeOffset To)> windows = r == DataSeriesQueries.Raw && pl.S.N > 0
                    ? ExportWindows.Split(Utc(pl.S.Start), to, pl.S.N, windowRows)
                    : [(from, to)]; // Giờ/Ngày/Tuần: ít dòng (≤ 87 600 giờ / 10 năm) – một truy vấn, không cắt ngang ô gộp
                foreach (var (a, b) in windows)
                {
                    var rows = await ReadWindow(c, a, b);
                    rows.Reverse();
                    if (!withRejected) rows = rows.Where(x => x.Quality is not ("REJECTED" or "INVALID")).ToList();
                    if (rows.Count == 0) continue;
                    Dictionary<string, RawInputValue> rawIn = [];
                    Dictionary<DateTime, string> calAt = [];
                    if (withRaw && r == DataSeriesQueries.Raw && c.Engineering)
                    {
                        var sids = rows.SelectMany(x => x.InputIds ?? []).Distinct().ToList();
                        if (sids.Count > 0) rawIn = await eng.RawBySamplesAsync(projectId, pl.Inputs, sids, Utc(rows[0].T), Utc(rows[^1].T), ct);
                        calAt = await CalibrationTextsAsync(db, q, projectId, c.MeasurementId, a, b, ct);
                    }
                    double? Input(SeriesRow x, bool temp) => (x.InputIds ?? []).Where(rawIn.ContainsKey).Select(i => rawIn[i])
                        .FirstOrDefault(v => (v.SourceUnit is "°C" or "C") == temp)?.RawNumber;
                    yield return rows.Select(x =>
                    {
                        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(x.T, DateTimeKind.Utc), zone);
                        var cells = new List<object?> { local, x.Avg };
                        if (r != DataSeriesQueries.Raw) cells.AddRange([x.Min, x.Max, (double)x.N]);
                        if (withRaw && r == DataSeriesQueries.Raw && c.Engineering) cells.AddRange([Input(x, false), Input(x, true), calAt.GetValueOrDefault(x.T)]);
                        if (withQ) cells.Add(x.Quality ?? (x.Bad > 0 ? $"{x.Bad} không hợp lệ" : "Hợp lệ"));
                        return cells.ToArray();
                    }).ToList();
                }
            }
            (List<string> Header, List<string> Info) Head((SeriesColumn C, ExportStats S, bool Truncated, IReadOnlyCollection<Guid> Inputs) pl)
            {
                var c = pl.C;
                var header = new List<string> { $"Thời điểm ({zoneId})", r == DataSeriesQueries.Raw ? $"Giá trị ({c.Unit})" : $"Trung bình ({c.Unit})" };
                if (r != DataSeriesQueries.Raw) header.AddRange(["Nhỏ nhất", "Lớn nhất", "Số mẫu"]);
                if (withRaw && r == DataSeriesQueries.Raw && c.Engineering) header.AddRange(["Số đọc gốc", "Nhiệt độ (°C)", "Hệ số hiệu chuẩn tại thời điểm đo"]);
                if (withQ) header.Add("Chất lượng");
                var count = withRejected ? pl.S.N : pl.S.Kept;
                var info = new List<string>
                {
                    $"AitoGSM – dự án {project.Code} · cảm biến {c.Label} ({c.Unit}) · {(c.Engineering ? "giá trị kỹ thuật" : "số đo gốc")}",
                    $"Khoảng: {TimeZoneInfo.ConvertTime(from, zone):yyyy-MM-dd HH:mm} – {TimeZoneInfo.ConvertTime(to, zone):yyyy-MM-dd HH:mm} · múi giờ {zoneId} · xem theo {r}",
                    $"Xuất lúc {TimeZoneInfo.ConvertTime(exportedAt, zone):yyyy-MM-dd HH:mm} bởi tài khoản {scope.AccountId} · {count} dòng{(withRejected ? " (gồm số bị loại)" : "")}",
                };
                return (header, info);
            }

            // GD-v3 3.2: tên tệp theo giờ của múi giờ chọn (mặc định giờ dự án), không theo UTC
            var name = $"{project.Code}_{TimeZoneInfo.ConvertTime(from, zone):yyyyMMdd-HHmm}_{TimeZoneInfo.ConvertTime(to, zone):yyyyMMdd-HHmm}.{fmt}".Replace(' ', '_');
            if (fmt == "csv")
                return Results.Stream(async body =>
                {
                    await body.WriteAsync(Encoding.UTF8.GetPreamble(), ct);
                    await using var w = new StreamWriter(body, new UTF8Encoding(false), 64 * 1024, leaveOpen: true);
                    foreach (var pl in plans)
                    {
                        var (header, info) = Head(pl);
                        foreach (var line in info) await w.WriteLineAsync(DataExportFile.CsvInfo(line));
                        await w.WriteLineAsync(DataExportFile.CsvHeader(header));
                        await foreach (var batch in Batches(pl))
                        {
                            foreach (var row in batch) await w.WriteLineAsync(DataExportFile.CsvRow(pl.C.Label, row));
                            await w.FlushAsync(ct);
                        }
                    }
                }, "text/csv; charset=utf-8", name);
            // Excel: zip ghi tuần tự vào tệp tạm (OpenXML ghi đồng bộ – Kestrel cấm ghi đồng bộ vào phản hồi), rồi chép luồng ra phản hồi; tệp tự xóa khi đóng.
            return Results.Stream(async body =>
            {
                await using var tmp = new FileStream(Path.Combine(Path.GetTempPath(), $"aito-xuat-{Guid.NewGuid():N}.xlsx"), FileMode.CreateNew, FileAccess.ReadWrite,
                    FileShare.None, 64 * 1024, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
                using (var x = new DataWorkbookWriter(tmp, plans.Count))
                    foreach (var pl in plans)
                    {
                        var (header, info) = Head(pl);
                        x.BeginSheet(pl.C.Label, info, header);
                        await foreach (var batch in Batches(pl))
                            foreach (var row in batch) x.WriteRow(row);
                    }
                tmp.Position = 0;
                await tmp.CopyToAsync(body, ct);
            }, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name);
        });

        g.MapGet("/projects/{projectId:guid}/data/summary", async (HttpContext http, Guid projectId, string ids, DateTimeOffset from, DateTimeOffset to,
            bool? all, AitoDbContext db, DataSeriesQueries q, TimeProvider clock, CancellationToken ct) =>
        {
            var (ctx, fail) = await PrepareAsync(http, projectId, ids, from, to, db, ct, all == true);
            if (fail is not null) return fail;
            try
            {
                var list = new List<SeriesSummaryDto>();
                var reviews = await LoadReviewsAsync(db, projectId, ctx!.Columns.Select(c => c.MeasurementId).ToList(), from, to, ct);
                foreach (var c in ctx!.Columns)
                {
                    var s = await q.SummaryAsync(projectId, c.MeasurementId, c.Engineering, from, to, ct, ctx.Marks.GetValueOrDefault(c.MeasurementId), Overlay(reviews, c.MeasurementId));
                    // GD-v3 3.1: «Mẫu hợp lệ x / y – n thiếu · n nghi vấn» – y theo lịch đo (chu kỳ đo), tính từ lúc cảm biến được nối
                    var expected = SeriesSchedule.Expected(from, to, c.CycleSeconds ?? 0, clock.GetUtcNow(), ctx.ActiveFrom.TryGetValue(c.MeasurementId, out var af) ? af : null);
                    var missing = SeriesSchedule.Missing(expected, s.N + s.Bad + s.Suspect);
                    list.Add(new(c.MeasurementId, c.Label, c.Unit, c.Engineering, s.N, s.Bad, s.Min, s.Max, s.Avg, s.First,
                        s.FirstAt is { } fa ? Utc(fa) : null, s.Last, s.LastAt is { } la ? Utc(la) : null, s.Suspect, expected, missing, c.CycleSeconds));
                }
                return Results.Ok(list);
            }
            catch (ClickHouseException) { return ApiProblem.Of(http, 503, "TIMESERIES_UNAVAILABLE", "Kho số liệu tạm không đọc được – thử lại sau."); }
        });
        return app;
    }

    /// <summary>TR-05: số dòng tối đa đọc một lần trong MỘT cửa sổ xuất (bảo vệ bộ nhớ) – chạm mức này thì chia đôi cửa sổ; tổng số dòng xuất không giới hạn.</summary>
    public const int WindowSafetyRows = 200_000;
    /// <summary>QM-12: số dòng mỗi cửa sổ khi xuất theo luồng (cấu hình TimeSeries:ExportWindowRows).</summary>
    public const int ExportWindowRows = 5_000;
    /// <summary>Số mốc tối đa mỗi trang chuỗi (GD-v3 3.1: 30 ngày × chu kỳ 5 phút = 8 640 mốc vẽ trọn).</summary>
    public const int MaxPage = 10_000;

    /// <summary>GD-v3 3.2 (mục 42): mốc → chuỗi hệ số hiệu chuẩn + zero mà lõi tính đã dùng (theo calibration_id / zero_id của kết quả kỹ thuật).</summary>
    private static async Task<Dictionary<DateTime, string>> CalibrationTextsAsync(AitoDbContext db, DataSeriesQueries q, Guid projectId, Guid measurementId,
        DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var refs = await q.CalibrationRefsAsync(projectId, measurementId, from, to, ct);
        static Guid? G(string? s) => Guid.TryParse(s, out var g) && g != Guid.Empty ? g : null;
        var calIds = refs.Select(x => G(x.CalibrationId)).OfType<Guid>().Distinct().ToList();
        var zeroIds = refs.Select(x => G(x.ZeroId)).OfType<Guid>().Distinct().ToList();
        if (calIds.Count == 0 && zeroIds.Count == 0) return [];
        var cals = await db.CalibrationVersions.AsNoTracking().Where(x => calIds.Contains(x.CalibrationId))
            .Select(x => new { x.CalibrationId, x.CertificateNo, x.Coefficients }).ToListAsync(ct);
        var zeros = await db.ZeroReadings.AsNoTracking().Where(x => zeroIds.Contains(x.ZeroId))
            .Select(x => new { x.ZeroId, x.R0Digit, x.T0Celsius }).ToListAsync(ct);
        static IEnumerable<KeyValuePair<string, double>> Coef(System.Text.Json.JsonDocument d) =>
            d.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object ? []
            : d.RootElement.EnumerateObject().Where(p => p.Value.ValueKind == System.Text.Json.JsonValueKind.Number)
                .Select(p => new KeyValuePair<string, double>(p.Name, p.Value.GetDouble())).ToList();
        var text = new Dictionary<(Guid?, Guid?), string>();
        var res = new Dictionary<DateTime, string>();
        foreach (var x in refs)
        {
            var key = (G(x.CalibrationId), G(x.ZeroId));
            if (!text.TryGetValue(key, out var t))
            {
                var cal = cals.FirstOrDefault(c => c.CalibrationId == key.Item1);
                var zero = zeros.FirstOrDefault(z => z.ZeroId == key.Item2);
                text[key] = t = SeriesSchedule.CalibrationText(cal?.CertificateNo, cal is null ? [] : Coef(cal.Coefficients), zero?.R0Digit, zero?.T0Celsius);
            }
            if (t.Length > 0) res[x.T] = t;
        }
        return res;
    }

    private sealed record Ctx(string Timezone, IReadOnlyList<SeriesColumn> Columns, Dictionary<Guid, MarkSpec> Marks, Dictionary<Guid, DateTimeOffset> ActiveFrom);

    private static async Task<(Ctx? Ctx, IResult? Fail)> PrepareAsync(HttpContext http, Guid projectId, string ids, DateTimeOffset from, DateTimeOffset to,
        AitoDbContext db, CancellationToken ct, bool all = false)
    {
        var scope = await http.ScopeAsync();
        if (scope is null || !scope.CanRead(projectId)) return (null, ApiProblem.NotFound(http));
        var list = (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty).Distinct().ToList();
        // TR-05 (23/12/2026): bỏ trần 12 cảm biến và 10 năm – số liệu đọc/ghi theo lô (xuất theo luồng, trang theo con trỏ)
        if (list.Count == 0 || list.Contains(Guid.Empty))
            return (null, ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chọn ít nhất 1 cảm biến."));
        if (from >= to)
            return (null, ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Khoảng thời gian không hợp lệ."));
        var meas = await (from m in db.Measurements.AsNoTracking()
                          join qd in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals qd.QuantityId
                          join p in db.MonitoringPoints.AsNoTracking() on m.PointId equals p.PointId into pj
                          from p in pj.DefaultIfEmpty()
                          where list.Contains(m.MeasurementId) && m.ProjectId == projectId
                          select new { m.MeasurementId, m.Code, Point = p == null ? null : p.Code, qd.CanonicalUnit }).ToListAsync(ct);
        if (meas.Count != list.Count) return (null, ApiProblem.NotFound(http)); // cảm biến không thuộc dự án → 404 đồng nhất
        var outputs = (await db.Formulas.AsNoTracking().Where(f => list.Contains(f.OutputMeasurementId) && f.Status == ApprovalStatuses.Approved)
            .Select(f => f.OutputMeasurementId).Distinct().ToListAsync(ct)).ToHashSet();
        var tz = await db.Projects.AsNoTracking().Where(p => p.ProjectId == projectId).Select(p => p.Timezone).SingleAsync(ct);
        // Kết quả kỹ thuật đã là giá trị tại mốc (lõi tính chọn); số đo gốc lọc tại mốc khi thiết bị có chu kỳ đo, trừ khi xem "cả số đo gốc".
        var marks = all ? [] : await MarkSpecs.ForAsync(db, list.Where(id => !outputs.Contains(id)).ToList(), DateTimeOffset.UtcNow, ct);
        // GD-v3 3.2: chu kỳ đo + nguồn (thiết bị · kênh) theo phép đo nối kênh – kết quả kỹ thuật lấy theo số đọc đầu vào chính
        var roles = await AitoGSM.Infrastructure.Setup.SensorRoleMap.LoadAsync(db, projectId, ct);
        Guid LinkOf(Guid id) => roles.PrimaryOf.TryGetValue(id, out var prim) ? prim : id;
        var linkIds = list.Select(LinkOf).Distinct().ToList();
        var now = DateTimeOffset.UtcNow;
        var cycles = await MarkSpecs.CycleSecondsAsync(db, linkIds, now, ct);
        var links = await (from mv in db.SourceMappingVersions.AsNoTracking()
                           join c in db.PhysicalChannels.AsNoTracking() on mv.ChannelId equals c.ChannelId
                           join d in db.Dataloggers.AsNoTracking() on c.DataloggerId equals d.DataloggerId
                           where linkIds.Contains(mv.MeasurementId) && mv.SupersededAt == null
                           select new { mv.MeasurementId, mv.EffectiveFrom, mv.EffectiveTo, c.ChannelCode, d.ModelCode, d.SerialNumber }).ToListAsync(ct);
        string? SourceOf(Guid id)
        {
            var l = links.Where(x => x.MeasurementId == LinkOf(id) && (x.EffectiveTo == null || x.EffectiveTo > now)).OrderByDescending(x => x.EffectiveFrom).FirstOrDefault();
            return l is null ? null : $"{(string.IsNullOrWhiteSpace(l.ModelCode) ? l.SerialNumber : l.ModelCode)} · {l.ChannelCode}";
        }
        var active = new Dictionary<Guid, DateTimeOffset>();
        foreach (var id in list)
        {
            var mine = links.Where(x => x.MeasurementId == LinkOf(id)).ToList();
            if (mine.Count > 0) active[id] = mine.Min(x => x.EffectiveFrom);
        }
        var cols = list.Select(id => meas.Single(m => m.MeasurementId == id))
            .Select(m => new SeriesColumn(m.MeasurementId, m.Point ?? m.Code, m.CanonicalUnit, outputs.Contains(m.MeasurementId),
                marks.TryGetValue(m.MeasurementId, out var mk) ? mk.PeriodSeconds : null,
                cycles.TryGetValue(LinkOf(m.MeasurementId), out var cy) ? cy : null, SourceOf(m.MeasurementId))).ToList();
        return (new Ctx(tz, cols, marks, active), null);
    }

    private static DateTimeOffset Utc(DateTime t) => new(DateTime.SpecifyKind(t, DateTimeKind.Utc));

    /// <summary>Quyết định xem xét trong khoảng, khóa (cảm biến, mốc UTC).</summary>
    private static async Task<Dictionary<(Guid, DateTimeOffset), ReadingReview>> LoadReviewsAsync(AitoDbContext db, Guid projectId, List<Guid> ids,
        DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
        (await db.ReadingReviews.AsNoTracking()
            .Where(x => x.ProjectId == projectId && ids.Contains(x.MeasurementId) && x.MeasuredAt >= from && x.MeasuredAt < to).ToListAsync(ct))
        .ToDictionary(x => (x.MeasurementId, x.MeasuredAt.ToUniversalTime()));

    private static ReviewOverlay Overlay(Dictionary<(Guid, DateTimeOffset), ReadingReview> all, Guid id)
    {
        var mine = all.Values.Where(x => x.MeasurementId == id).ToList();
        return mine.Count == 0 ? ReviewOverlay.None : new(
            mine.Where(x => x.Decision == ReadingReviewRules.Rejected).Select(x => x.MeasuredAt).ToList(),
            mine.Where(x => x.Decision == ReadingReviewRules.Accepted).Select(x => x.MeasuredAt).ToList());
    }

    /// <summary>GD-5 (3.2) «Xem xét từng số»: đọc (mọi người xem được dự án) · ghi / bỏ (AITOGY). Số gốc giữ nguyên (C1); mỗi thay đổi ghi nhật ký «data.review».</summary>
    public static IEndpointRouteBuilder MapReadingReviewEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization();

        g.MapGet("/projects/{projectId:guid}/data/reviews", async (HttpContext http, Guid projectId, string ids, DateTimeOffset from, DateTimeOffset to,
            AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            var list = (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => Guid.TryParse(s, out var x) ? x : Guid.Empty).Where(x => x != Guid.Empty).Distinct().ToList();
            var rows = await db.ReadingReviews.AsNoTracking()
                .Where(v => v.ProjectId == projectId && list.Contains(v.MeasurementId) && v.MeasuredAt >= from && v.MeasuredAt < to)
                .OrderByDescending(v => v.MeasuredAt) // TR-05: đủ mọi quyết định xem xét (trước 5 000 mới nhất, không báo)
                .Select(v => new ReadingReviewDto(v.MeasurementId, v.MeasuredAt, v.Decision, v.Note, v.ReviewedBy, null, v.ReviewedAt)).ToListAsync(ct);
            return Results.Ok(rows);
        });

        g.MapPut("/projects/{projectId:guid}/data/reviews", async (HttpContext http, Guid projectId, ReadingReviewRequest r, AitoDbContext db, AccessService svc,
            TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            if (!scope.Has(projectId, Capabilities.ConfigWrite)) return ApiProblem.Forbidden(http);
            var decision = (r.Decision ?? "").Trim().ToUpperInvariant();
            var note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim();
            if (ReadingReviewRules.Validate(decision, note) is { } err) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", err);
            if (!await db.Measurements.AnyAsync(m => m.MeasurementId == r.MeasurementId && m.ProjectId == projectId, ct)) return ApiProblem.NotFound(http);
            var at = r.MeasuredAt.ToUniversalTime();
            var now = clock.GetUtcNow();
            var v = await db.ReadingReviews.SingleOrDefaultAsync(x => x.MeasurementId == r.MeasurementId && x.MeasuredAt == at, ct);
            var before = v is null ? null : new { v.Decision, v.Note };
            if (v is null) db.ReadingReviews.Add(v = new ReadingReview { ReviewId = Guid.CreateVersion7(), ProjectId = projectId, MeasurementId = r.MeasurementId, MeasuredAt = at, Decision = decision });
            v.Decision = decision; v.Note = note; v.ReviewedBy = scope.AccountId; v.ReviewedAt = now;
            svc.Audit(scope.AccountId.ToString(), "data.review", "measurement", r.MeasurementId, projectId, new { measuredAt = at, decision, note, before }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new ReadingReviewDto(v.MeasurementId, v.MeasuredAt, v.Decision, v.Note, v.ReviewedBy, null, v.ReviewedAt));
        });

        g.MapDelete("/projects/{projectId:guid}/data/reviews", async (HttpContext http, Guid projectId, Guid measurementId, DateTimeOffset measuredAt,
            AitoDbContext db, AccessService svc, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            if (!scope.Has(projectId, Capabilities.ConfigWrite)) return ApiProblem.Forbidden(http);
            var at = measuredAt.ToUniversalTime();
            var v = await db.ReadingReviews.SingleOrDefaultAsync(x => x.ProjectId == projectId && x.MeasurementId == measurementId && x.MeasuredAt == at, ct);
            if (v is null) return ApiProblem.NotFound(http);
            db.ReadingReviews.Remove(v);
            svc.Audit(scope.AccountId.ToString(), "data.review_clear", "measurement", measurementId, projectId, new { measuredAt = at, v.Decision, v.Note }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        return app;
    }
}
