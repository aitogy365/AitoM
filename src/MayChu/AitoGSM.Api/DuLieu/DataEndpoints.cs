using System.Globalization;
using System.Text;
using AitoGSM.Api.Access;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Domain.Access;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.Data;

public sealed record DataMeasurementDto(Guid MeasurementId, string Code, string QuantityCode, string Dimension, string CanonicalUnit,
    Guid? PointId, string? PointCode, string? PointName, long AcceptedSamples, long QuarantinedSamples, DateTimeOffset? LastMeasuredAt, string Role = "RAW", string? QuantityTerm = null, string? QuantityTermVi = null, string? QuantityTermEn = null);
public sealed record ReadingDto(Guid SampleId, string SourceSampleId, DateTimeOffset MeasuredAt, DateTimeOffset ServerReceivedAt, string Kind,
    double? Number, string? Text, bool? Boolean, string Unit, string TimestampQuality, string? QualitySource, int? MappingRevision);
public sealed record ReadingsDto(Guid MeasurementId, string Timezone, string Resolution, DateTimeOffset From, DateTimeOffset To, long Total, bool Truncated,
    IReadOnlyList<ReadingDto> Rows);
public sealed record BatchLogDto(Guid BatchId, string SourceName, DateTimeOffset AcceptedAt, int SampleCount, string Status);
public sealed record QuarantineDto(DateTimeOffset MeasuredAt, DateTimeOffset ServerReceivedAt, string MeasurementCode, string SourceSampleId, string? ReasonCode);
public sealed record ArtifactLogDto(Guid ArtifactId, DateTimeOffset ReceivedAt, string Adapter, string? DeviceSerial, int SizeBytes, string ParseStatus, string? ParseNote);
public sealed record DataLogDto(DateTimeOffset From, DateTimeOffset To, long PostgresAccepted, long? ClickHouseRows, string? ClickHouseError,
    IReadOnlyList<BatchLogDto> Batches, IReadOnlyList<QuarantineDto> Quarantined, IReadOnlyList<ArtifactLogDto> Artifacts);

/// <summary>
/// Menu 07 – Dữ liệu (SRS Ch.08). Tab Quan trắc: mọi người dùng có quyền đọc dự án (Viewer chỉ dự án được cấp – 404 đồng nhất).
/// Xuất CSV cần data:download, kiểm ở server (REQ-DAT-012). Tab Chất lượng &amp; Nhật ký + bản tin gốc: chỉ AITOGY.
/// ClickHouse lỗi → 503, không trả rỗng giả (REQ-DAT-013).
/// </summary>
public static class DataEndpoints
{
    public static IEndpointRouteBuilder MapDataEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization().RequireCsrfHeaderOnWrites();

        g.MapGet("/projects/{projectId:guid}/data/measurements", async (HttpContext http, Guid projectId, AitoDbContext db, EngineeringQueries eq, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            // lọc theo phép đo của dự án → dùng chỉ mục ix_sample_ledger_measurement (đọc riêng chỉ mục), không quét bảng 782 MB (website chậm 04/12/2026)
            var pmids = await db.Measurements.AsNoTracking().Where(m => m.ProjectId == projectId).Select(m => m.MeasurementId).ToListAsync(ct);
            // GL-HN (20/12/2026): số mẫu ĐÃ NHẬN đếm trên ClickHouse theo khóa sắp xếp (vài chục ms) – quét sổ mẫu PostgreSQL mất 0,6 s / 2,7 triệu dòng và tăng theo
            // thời gian; mẫu CÁCH LY đếm trên PostgreSQL theo chỉ mục (measurement_id, status) – ít. Không có ClickHouse → cách cũ.
            List<(Guid MeasurementId, string Status, long N, DateTimeOffset Last)> counts;
            try
            {
                var raw = await eq.RawCountsAsync(projectId, ct);
                var qua = await db.IngestSamples.AsNoTracking().Where(s => pmids.Contains(s.MeasurementId) && s.Status == "QUARANTINED")
                    .GroupBy(s => s.MeasurementId).Select(x => new { MeasurementId = x.Key, N = x.LongCount(), Last = x.Max(s => s.MeasuredAt) }).ToListAsync(ct);
                counts = [.. raw.Select(r => (r.MeasurementId, "ACCEPTED", r.Count, new DateTimeOffset(DateTime.SpecifyKind(r.Last, DateTimeKind.Utc)))),
                          .. qua.Select(x => (x.MeasurementId, "QUARANTINED", x.N, x.Last))];
            }
            catch (Exception ex) when (ex is ClickHouseException or InvalidOperationException or HttpRequestException)
            {
                counts = [.. (await db.IngestSamples.AsNoTracking().Where(s => pmids.Contains(s.MeasurementId))
                    .GroupBy(s => new { s.MeasurementId, s.Status })
                    .Select(x => new { x.Key.MeasurementId, x.Key.Status, N = x.LongCount(), Last = x.Max(s => s.MeasuredAt) })
                    .ToListAsync(ct)).Select(x => (x.MeasurementId, x.Status, x.N, x.Last))];
            }
            var stats = counts.GroupBy(c => c.MeasurementId).ToDictionary(g => g.Key, g => new
            {
                Acc = g.Where(c => c.Status == "ACCEPTED").Sum(c => c.N),
                Qua = g.Where(c => c.Status == "QUARANTINED").Sum(c => c.N),
                Last = g.Where(c => c.Status == "ACCEPTED").Select(c => (DateTimeOffset?)c.Last).Max(),
            });
            var list = await (from m in db.Measurements.AsNoTracking()
                              join q in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals q.QuantityId
                              join p in db.MonitoringPoints.AsNoTracking() on m.PointId equals p.PointId into pj
                              from p in pj.DefaultIfEmpty()
                              where m.ProjectId == projectId
                              orderby p.Code, m.Code
                              select new { m, q, p }).ToListAsync(ct);
            var roles = await AitoGSM.Infrastructure.Setup.SensorRoleMap.LoadAsync(db, projectId, ct);
            return Results.Ok(list.Select(x =>
            {
                // Đại lượng theo bảng thuật ngữ (29/11/2026): đã chọn, hoặc tự gán theo loại cảm biến khi xác định được – null = nhóm theo thứ nguyên như cũ
                var term = AitoGSM.Domain.Setup.QuantityTerms.Find(AitoGSM.Domain.Setup.QuantityTerms.Effective(x.p?.QuantityTerm, x.p?.PointType));
                // Giá trị kỹ thuật không có mẫu tiếp nhận riêng → thống kê theo số đọc thô đầu vào của công thức.
                var sid = roles.PrimaryOf.TryGetValue(x.m.MeasurementId, out var prim) ? prim : x.m.MeasurementId;
                stats.TryGetValue(sid, out var s);
                return new DataMeasurementDto(x.m.MeasurementId, x.m.Code, x.q.Code, x.q.Dimension, x.q.CanonicalUnit, x.m.PointId, x.p?.Code, x.p?.Name,
                    s?.Acc ?? 0, s?.Qua ?? 0, s?.Last, roles.RoleOf(x.m.MeasurementId), term?.Code, term?.Vi, term?.En);
            }));
        });

        g.MapGet("/projects/{projectId:guid}/data/readings", async (HttpContext http, Guid projectId, Guid measurementId, DateTimeOffset? from, DateTimeOffset? to, int? limit,
            AitoDbContext db, DataQueryService data, TimeProvider clock, CancellationToken ct) =>
        {
            var (err, project, f, t) = await Validate(http, db, clock, projectId, measurementId, from, to, ct);
            if (err is not null) return err;
            IReadOnlyList<RawReadingRow> rows; long total;
            try { (rows, total) = await data.ReadingsAsync(projectId, measurementId, f, t, limit ?? 1000, ct); }
            catch (ClickHouseException) { return Unavailable(http); }
            return Results.Ok(new ReadingsDto(measurementId, project!.Timezone, "RAW", f, t, total, total > rows.Count, rows.Select(ToDto).ToList()));
        });

        g.MapGet("/projects/{projectId:guid}/data/readings.csv", async (HttpContext http, Guid projectId, Guid measurementId, DateTimeOffset? from, DateTimeOffset? to,
            AitoDbContext db, DataQueryService data, AccessService svc, TimeProvider clock, CancellationToken ct) =>
        {
            var (err, project, f, t) = await Validate(http, db, clock, projectId, measurementId, from, to, ct);
            if (err is not null) return err;
            var scope = (await http.ScopeAsync())!;
            if (!scope.Has(projectId, Capabilities.DataDownload)) return ApiProblem.Forbidden(http);
            var m = await db.Measurements.AsNoTracking().SingleAsync(x => x.MeasurementId == measurementId, ct);
            // TR-05: TOÀN BỘ số đo gốc của khoảng, ghi theo luồng từng lô (trước: chỉ 5 000 dòng mới nhất, «BI CAT»)
            long total;
            try { total = await data.CountAsync(projectId, measurementId, f, t, ct); }
            catch (ClickHouseException) { return Unavailable(http); }
            var tz = TimeZoneInfo.FindSystemTimeZoneById(project!.Timezone);
            // GD-5 (3.2 – 47): ghi nhật ký người xuất
            svc.Audit(scope.AccountId.ToString(), "data.export", "measurement", measurementId, projectId, new { format = "csv-raw", from = f, to = t, rows = total, total }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            var name = $"{project.Code}_{m.Code}_{f:yyyyMMdd}-{t:yyyyMMdd}.csv".Replace(' ', '_');
            var exportedAt = clock.GetUtcNow();
            return Results.Stream(async body =>
            {
                await body.WriteAsync(Encoding.UTF8.GetPreamble(), ct);
                await using var w = new StreamWriter(body, new UTF8Encoding(false), 64 * 1024, leaveOpen: true);
                // Đầu tệp nêu rõ phạm vi, múi giờ, lớp dữ liệu (REQ-DAT-012).
                await w.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"# AitoGSM – du lieu goc (RAW), phep do {m.Code}, du an {project.Code}"));
                await w.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"# Khoang (UTC): {f:yyyy-MM-ddTHH:mm:ssZ} – {t:yyyy-MM-ddTHH:mm:ssZ}; mui gio hien thi: {project.Timezone}; so dong: {total}"));
                await w.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"# Xuat luc {exportedAt:yyyy-MM-ddTHH:mm:ssZ}; gia tri chua qua tinh toan ky thuat (G3)"));
                await w.WriteLineAsync("measured_at_utc,measured_at_local,value,text_value,unit,timestamp_quality,quality_note,server_received_at_utc,source_sample_id,mapping_revision");
                var sb = new StringBuilder();
                await foreach (var rows in data.ReadingsAllAsync(projectId, measurementId, f, t, DataQueryService.MaxRows, ct))
                {
                    sb.Clear();
                    foreach (var r in rows)
                    {
                        var local = TimeZoneInfo.ConvertTime(new DateTimeOffset(r.MeasuredAt, TimeSpan.Zero), tz);
                        sb.Append(CultureInfo.InvariantCulture, $"{r.MeasuredAt:yyyy-MM-ddTHH:mm:ss.fffZ},{local:yyyy-MM-ddTHH:mm:ss.fffzzz},")
                          .Append(r.RawNumber?.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(Csv(r.RawText ?? r.RawBool?.ToString())).Append(',')
                          .Append(Csv(r.SourceUnit)).Append(',').Append(r.SourceTimestampQuality).Append(',').Append(Csv(r.QualitySource)).Append(',')
                          .Append(CultureInfo.InvariantCulture, $"{r.ServerReceivedAt:yyyy-MM-ddTHH:mm:ss.fffZ},").Append(Csv(r.SourceSampleId)).Append(',')
                          .Append(r.MappingRevision?.ToString(CultureInfo.InvariantCulture)).Append('\n');
                    }
                    await w.WriteAsync(sb, ct);
                    await w.FlushAsync(ct);
                }
            }, "text/csv; charset=utf-8", name);
        });

        g.MapGet("/projects/{projectId:guid}/data/log", async (HttpContext http, Guid projectId, DateTimeOffset? from, DateTimeOffset? to,
            AitoDbContext db, DataQueryService data, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            var t = to ?? clock.GetUtcNow(); var f = from ?? t.AddDays(-7);
            if (f >= t) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Khoảng thời gian không hợp lệ.");
            var accepted = await db.IngestSamples.AsNoTracking().LongCountAsync(s => s.ProjectId == projectId && s.Status == "ACCEPTED" && s.MeasuredAt >= f && s.MeasuredAt < t, ct);
            long? chRows = null; string? chError = null;
            try { chRows = await data.CountAsync(projectId, null, f, t, ct); }
            catch (ClickHouseException ex) { chError = ex.Message; } // không che lỗi: hiện rõ là chưa đối soát được
            var names = await db.SourceIdentities.AsNoTracking().Where(s => s.ProjectId == projectId).ToDictionaryAsync(s => s.SourceIdentityId, s => s.DisplayName, ct);
            var batches = await db.IngestBatchJournals.AsNoTracking().Where(b => b.ProjectId == projectId && b.AcceptedAt >= f && b.AcceptedAt < t)
                .OrderByDescending(b => b.AcceptedAt).Take(100).ToListAsync(ct);
            var quarantined = await (from s in db.IngestSamples.AsNoTracking()
                                     join m in db.Measurements.AsNoTracking() on s.MeasurementId equals m.MeasurementId
                                     where s.ProjectId == projectId && s.Status == "QUARANTINED" && s.ServerReceivedAt >= f && s.ServerReceivedAt < t
                                     orderby s.ServerReceivedAt descending
                                     select new QuarantineDto(s.MeasuredAt, s.ServerReceivedAt, m.Code, s.SourceSampleId, s.ReasonCode)).Take(200).ToListAsync(ct);
            var artifacts = await db.RawArtifacts.AsNoTracking().Where(a => a.ProjectId == projectId && a.ReceivedAt >= f && a.ReceivedAt < t)
                .OrderByDescending(a => a.ReceivedAt).Take(100)
                .Select(a => new ArtifactLogDto(a.ArtifactId, a.ReceivedAt, a.Adapter, a.DeviceSerial, a.SizeBytes, a.ParseStatus, a.ParseNote)).ToListAsync(ct);
            return Results.Ok(new DataLogDto(f, t, accepted, chRows, chError,
                batches.Select(b => new BatchLogDto(b.BatchId, names.GetValueOrDefault(b.SourceIdentityId, b.SourceIdentityId.ToString()), b.AcceptedAt, b.SampleCount, b.Status)).ToList(),
                quarantined, artifacts));
        });

        // Bản tin gốc thiết bị: chỉ AITOGY (chứa thông tin kỹ thuật thiết bị). Trả nguyên byte, không thực thi/hiển thị inline.
        g.MapGet("/raw-artifacts/{id:guid}", async (HttpContext http, Guid id, AitoDbContext db, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            var a = await db.RawArtifacts.AsNoTracking().SingleOrDefaultAsync(x => x.ArtifactId == id, ct);
            if (scope is null || a is null || !scope.CanRead(a.ProjectId)) return ApiProblem.NotFound(http);
            if (!scope.IsAitogy) return ApiProblem.Forbidden(http);
            http.Response.Headers["X-Content-SHA256"] = a.Sha256;
            return Results.File(a.Content, "application/octet-stream", $"{a.Adapter}_{a.DeviceSerial ?? "x"}_{a.ReceivedAt:yyyyMMddHHmmss}_{a.Sha256[..12]}.bin");
        });

        return app;
    }

    private static async Task<(IResult? Error, Project? Project, DateTimeOffset From, DateTimeOffset To)> Validate(HttpContext http, AitoDbContext db, TimeProvider clock,
        Guid projectId, Guid measurementId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct)
    {
        var scope = await http.ScopeAsync();
        if (scope is null || !scope.CanRead(projectId)) return (ApiProblem.NotFound(http), null, default, default);
        var project = await db.Projects.AsNoTracking().SingleAsync(p => p.ProjectId == projectId, ct);
        if (!await db.Measurements.AnyAsync(m => m.MeasurementId == measurementId && m.ProjectId == projectId, ct))
            return (ApiProblem.NotFound(http), null, default, default); // phép đo dự án khác → 404 đồng nhất
        var t = to ?? clock.GetUtcNow(); var f = from ?? t.AddDays(-7);
        if (f >= t) // TR-05: bỏ trần 400 ngày (trang xem có LIMIT + con trỏ; tải CSV ghi theo luồng)
            return (ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Khoảng thời gian không hợp lệ."), null, default, default);
        return (null, project, f, t);
    }

    private static IResult Unavailable(HttpContext http) =>
        ApiProblem.Of(http, 503, "TIMESERIES_UNAVAILABLE", "Kho chuỗi thời gian (ClickHouse) chưa sẵn sàng – không có kết quả, thử lại sau.");

    private static ReadingDto ToDto(RawReadingRow r) => new(r.SampleId, r.SourceSampleId, new DateTimeOffset(r.MeasuredAt, TimeSpan.Zero),
        new DateTimeOffset(r.ServerReceivedAt, TimeSpan.Zero), r.RawKind, r.RawNumber, r.RawText, r.RawBool, r.SourceUnit, r.SourceTimestampQuality, r.QualitySource, r.MappingRevision);

    /// <summary>Ô CSV an toàn: nháy kép khi cần; ô bắt đầu bằng = + @ được thêm dấu ' để Excel không chạy công thức.</summary>
    private static string Csv(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        if (s[0] is '=' or '+' or '@') s = "'" + s;
        return s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }
}
