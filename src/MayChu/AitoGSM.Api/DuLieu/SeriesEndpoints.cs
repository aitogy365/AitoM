using AitoMonitoring.Api.Access;
using AitoMonitoring.Api.KyThuat;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.Infrastructure.TimeSeries;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.Data;

/// <summary>AtMarkSeconds: chu kỳ đo khi cột số đo gốc đang lọc "giá trị tại mốc" (null = mọi số đo).</summary>
public sealed record SeriesColumn(Guid MeasurementId, string Label, string Unit, bool Engineering, int? AtMarkSeconds = null);
public sealed record SeriesCell(double? Avg, double? Min, double? Max, int N, int Bad, string? Quality, IReadOnlyList<RawInputDto>? Inputs);
public sealed record SeriesRowDto(DateTimeOffset T, IReadOnlyList<SeriesCell?> Cells);
public sealed record SeriesPageDto(string Timezone, string Resolution, IReadOnlyList<SeriesColumn> Columns, IReadOnlyList<SeriesRowDto> Rows, DateTimeOffset? NextBefore);
public sealed record SeriesSummaryDto(Guid MeasurementId, string Label, string Unit, bool Engineering, int N, int Bad, double? Min, double? Max, double? Avg,
    double? First, DateTimeOffset? FirstAt, double? Last, DateTimeOffset? LastAt);

/// <summary>
/// Trang Dữ liệu (tái cấu trúc 25/11 – chủ dự án chốt): bảng mới nhất trước, cuộn tự tải tiếp (phân trang theo mốc thời gian);
/// xem theo Từng lần đo / Giờ / Ngày / Tuần (TB, nhỏ nhất, lớn nhất, số mẫu) theo múi giờ dự án; so sánh ≤ 4 cảm biến cột cạnh nhau;
/// khung Tóm tắt (thống kê khoảng). Quyền: mọi người dùng đọc được dự án (khách hàng chỉ dự án được cấp – 404 đồng nhất).
/// </summary>
public static class SeriesEndpoints
{
    /// <summary>Số chuỗi tối đa mỗi lần: 10 cảm biến cùng loại + đại lượng thêm + mực nước hồ (chủ dự án 04/12/2026 – trước 4).</summary>
    public const int MaxSensors = 12;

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
            var n = Math.Clamp(limit ?? 200, 1, 2000);
            var b = before is { } bb && bb < to ? bb : to;
            try
            {
                var pages = new List<(SeriesColumn Col, List<SeriesRow> Rows, bool More)>();
                foreach (var c in ctx!.Columns)
                {
                    var rows = await q.PageAsync(projectId, c.MeasurementId, c.Engineering, r, ctx.Timezone, from, to, b, n + 1, ct, ctx.Marks.GetValueOrDefault(c.MeasurementId));
                    pages.Add((c, rows.Take(n).ToList(), rows.Count > n));
                }
                // nhiều cột: chỉ trả các mốc mà MỌI cột đều đã đủ (≥ mốc cuối của cột còn dữ liệu cũ hơn) → cuộn tiếp không hở/không trùng
                DateTime? cutoff = pages.Where(p => p.More && p.Rows.Count > 0).Select(p => (DateTime?)p.Rows[^1].T).Max();
                var times = pages.SelectMany(p => p.Rows.Select(x => x.T)).Where(t => cutoff is null || t >= cutoff).Distinct().OrderDescending().ToList();
                // số đo gốc (mA, Hz, °C…) của kết quả kỹ thuật – chỉ ở chế độ từng lần đo
                Dictionary<string, RawInputValue> raw = [];
                if (r == DataSeriesQueries.Raw)
                {
                    var sids = pages.Where(p => p.Col.Engineering).SelectMany(p => p.Rows).SelectMany(x => x.InputIds ?? []).Distinct().ToList();
                    if (sids.Count > 0) raw = await eng.RawBySamplesAsync(projectId, sids, from, to, ct);
                }
                var outRows = times.Select(t => new SeriesRowDto(Utc(t), pages.Select(p =>
                {
                    var x = p.Rows.FirstOrDefault(y => y.T == t);
                    if (x is null) return null;
                    IReadOnlyList<RawInputDto>? inputs = x.InputIds is { Length: > 0 } ii
                        ? ii.Where(raw.ContainsKey).Select(i => new RawInputDto(raw[i].RawNumber, raw[i].SourceUnit)).OrderBy(i => i.Unit is "°C" ? 1 : 0).ToList() : null;
                    return new SeriesCell(x.Avg, x.Min, x.Max, x.N, x.Bad, x.Quality, inputs);
                }).ToList())).ToList();
                http.Response.Headers.CacheControl = "no-store";
                return Results.Ok(new SeriesPageDto(ctx.Timezone, r, ctx.Columns, outRows, cutoff is { } cc ? Utc(cc) : null));
            }
            catch (ClickHouseException) { return ApiProblem.Of(http, 503, "TIMESERIES_UNAVAILABLE", "Kho số liệu tạm không đọc được – thử lại sau."); }
        });

        g.MapGet("/projects/{projectId:guid}/data/summary", async (HttpContext http, Guid projectId, string ids, DateTimeOffset from, DateTimeOffset to,
            bool? all, AitoDbContext db, DataSeriesQueries q, CancellationToken ct) =>
        {
            var (ctx, fail) = await PrepareAsync(http, projectId, ids, from, to, db, ct, all == true);
            if (fail is not null) return fail;
            try
            {
                var list = new List<SeriesSummaryDto>();
                foreach (var c in ctx!.Columns)
                {
                    var s = await q.SummaryAsync(projectId, c.MeasurementId, c.Engineering, from, to, ct, ctx.Marks.GetValueOrDefault(c.MeasurementId));
                    list.Add(new(c.MeasurementId, c.Label, c.Unit, c.Engineering, s.N, s.Bad, s.Min, s.Max, s.Avg, s.First,
                        s.FirstAt is { } fa ? Utc(fa) : null, s.Last, s.LastAt is { } la ? Utc(la) : null));
                }
                return Results.Ok(list);
            }
            catch (ClickHouseException) { return ApiProblem.Of(http, 503, "TIMESERIES_UNAVAILABLE", "Kho số liệu tạm không đọc được – thử lại sau."); }
        });
        return app;
    }

    private sealed record Ctx(string Timezone, IReadOnlyList<SeriesColumn> Columns, Dictionary<Guid, MarkSpec> Marks);

    private static async Task<(Ctx? Ctx, IResult? Fail)> PrepareAsync(HttpContext http, Guid projectId, string ids, DateTimeOffset from, DateTimeOffset to,
        AitoDbContext db, CancellationToken ct, bool all = false)
    {
        var scope = await http.ScopeAsync();
        if (scope is null || !scope.CanRead(projectId)) return (null, ApiProblem.NotFound(http));
        var list = (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty).Distinct().ToList();
        if (list.Count is 0 or > MaxSensors || list.Contains(Guid.Empty))
            return (null, ApiProblem.Of(http, 422, "VALIDATION_ERROR", $"Chọn 1–{MaxSensors} cảm biến."));
        if (from >= to || to - from > TimeSpan.FromDays(400))
            return (null, ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Khoảng thời gian không hợp lệ (tối đa 400 ngày)."));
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
        var cols = list.Select(id => meas.Single(m => m.MeasurementId == id))
            .Select(m => new SeriesColumn(m.MeasurementId, m.Point ?? m.Code, m.CanonicalUnit, outputs.Contains(m.MeasurementId),
                marks.TryGetValue(m.MeasurementId, out var mk) ? mk.PeriodSeconds : null)).ToList();
        return (new Ctx(tz, cols, marks), null);
    }

    private static DateTimeOffset Utc(DateTime t) => new(DateTime.SpecifyKind(t, DateTimeKind.Utc));
}
