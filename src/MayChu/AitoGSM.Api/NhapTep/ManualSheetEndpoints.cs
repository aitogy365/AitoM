using System.Globalization;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Forecast;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Forecast;
using AitoGSM.Infrastructure.Ingestion;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.NhapTep;

public sealed record SheetValueIn(Guid MeasurementId, double Value);
public sealed record SheetSaveRequest(string Local, List<SheetValueIn> Values, string? Reason = null, bool DryRun = false);

/// <summary>
/// Nhập tay ĐỢT ĐO (chủ dự án 15/12/2026: "làm lại nhập tay"): một bảng duy nhất – chọn ngày giờ đợt đo, gõ (hoặc dán từ Excel) giá trị cho từng điểm đo tay.
/// - GET  /projects/{id}/manual-sheet – các phép đo tay của dự án (điểm có vai trò đo định kỳ), giá trị mới nhất, các đợt đã nhập;
/// - GET  /projects/{id}/manual-sheet/at?local=yyyy-MM-ddTHH:mm – giá trị đã có tại đợt đó + giá trị đợt trước (để tính chênh lệch);
/// - POST /projects/{id}/manual-sheet – ghi đợt đo (dryRun = chỉ kiểm tra). Giá trị mới → lô tiếp nhận chuẩn; giá trị đã có mà khác → SỬA (bắt buộc lý do,
///   giữ bản cũ để truy vết – QĐ-G1-03); giống hệt → bỏ qua. Ngày giờ hiểu theo múi giờ dự án. Chỉ AITOGY ghi. Đơn vị = đơn vị gốc của phép đo (không quy đổi).
/// </summary>
public static class ManualSheetEndpoints
{
    public static IEndpointRouteBuilder MapManualSheetEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/projects/{projectId:guid}/manual-sheet").RequireAuthorization().RequireCsrfHeaderOnWrites();

        g.MapGet("", async (HttpContext http, Guid projectId, AitoDbContext db, ClickHouseClient ch, ILoggerFactory lf, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var project = await db.Projects.AsNoTracking().Where(p => p.ProjectId == projectId).Select(p => new { p.Timezone }).SingleOrDefaultAsync(ct);
            if (project is null) return ApiProblem.NotFound(http);
            var items = await ItemsAsync(db, projectId, ct);
            var ids = items.Select(i => i.MeasurementId).ToList();
            var last = await db.LatestValues.AsNoTracking().Where(v => ids.Contains(v.MeasurementId)).ToDictionaryAsync(v => v.MeasurementId, ct);
            var tz = Tz(project.Timezone);
            var epochs = new List<object>();
            try
            {
                if (ids.Count > 0)
                {
                    var set = ids.ToHashSet();
                    var rows = await Rows(ch, $"""
                        SELECT toUnixTimestamp64Milli(measured_at) AS ms, toString(measurement_id) AS m FROM {ch.Database}.raw_reading
                        WHERE project_id = {"{p:UUID}"} AND startsWith(source_sample_id, 'M|') GROUP BY measured_at, measurement_id
                        ORDER BY measured_at DESC LIMIT 20000 FORMAT JSONEachRow
                        """, new() { ["param_p"] = projectId.ToString() }, ct);
                    foreach (var e in rows.Where(r => set.Contains(Guid.Parse(r.GetProperty("m").GetString()!))).GroupBy(r => r.GetProperty("ms").GetInt64()).OrderByDescending(x => x.Key).Take(40))
                    {
                        var at = DateTimeOffset.FromUnixTimeMilliseconds(e.Key);
                        epochs.Add(new { atUtc = at, local = Local(at, tz), count = e.Count() });
                    }
                }
            }
            catch (Exception ex) when (ex is ClickHouseException or HttpRequestException) { lf.CreateLogger("ManualSheet").LogWarning(ex, "Không đọc được danh sách đợt đo tay"); }
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new
            {
                timezone = project.Timezone, nowLocal = Local(DateTimeOffset.UtcNow, tz),
                items = items.Select(i => new
                {
                    i.MeasurementId, i.Code, i.PointId, i.PointCode, i.PointName, i.PointType, i.Role, i.Unit,
                    last = last.TryGetValue(i.MeasurementId, out var v) && v.Value is { } lv ? new { atUtc = v.MeasuredAt, local = Local(v.MeasuredAt, tz), value = lv } : null,
                }),
                epochs,
            });
        });

        g.MapGet("/at", async (HttpContext http, Guid projectId, string local, AitoDbContext db, ClickHouseClient ch, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var project = await db.Projects.AsNoTracking().Where(p => p.ProjectId == projectId).Select(p => new { p.Timezone }).SingleOrDefaultAsync(ct);
            if (project is null) return ApiProblem.NotFound(http);
            DateTimeOffset at;
            try { at = ManualParse.Time(local, ManualParse.DateIso, Tz(project.Timezone)); }
            catch (ForecastException e) { return ApiProblem.Of(http, 422, "VALIDATION_ERROR", e.Message); }
            Dictionary<Guid, double> existing; Dictionary<Guid, (double Value, DateTimeOffset At)> prev;
            try { (existing, prev) = await AtAsync(ch, projectId, at, ct); }
            catch (Exception ex) when (ex is ClickHouseException or HttpRequestException) { existing = []; prev = []; }
            var tz = Tz(project.Timezone);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new
            {
                atUtc = at,
                values = existing.Select(x => new { measurementId = x.Key, value = x.Value }),
                previous = prev.Select(x => new { measurementId = x.Key, value = x.Value.Value, atUtc = x.Value.At, local = Local(x.Value.At, tz) }),
            });
        });

        g.MapPost("", async (HttpContext http, Guid projectId, SheetSaveRequest r, AitoDbContext db, ClickHouseClient ch, ManualEntryService svc, AccessService audit,
            TimeProvider clock, CancellationToken ct) =>
        {
            if (await Admin(http) is { } d) return d;
            var project = await db.Projects.AsNoTracking().Where(p => p.ProjectId == projectId).Select(p => new { p.Timezone }).SingleOrDefaultAsync(ct);
            if (project is null) return ApiProblem.NotFound(http);
            DateTimeOffset at;
            try { at = ManualParse.Time(r.Local, ManualParse.DateIso, Tz(project.Timezone)); }
            catch (ForecastException e) { return ApiProblem.Of(http, 422, "VALIDATION_ERROR", e.Message); }
            if (at > clock.GetUtcNow().AddMinutes(10)) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Ngày giờ đợt đo nằm ở tương lai.");
            if (r.Values is not { Count: > 0 }) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Chưa có giá trị nào để ghi.");
            if (r.Values.Count > 5000) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Tối đa 5 000 giá trị mỗi lần ghi.");
            var items = (await ItemsAsync(db, projectId, ct)).ToDictionary(i => i.MeasurementId);
            if (r.Values.Any(v => !items.ContainsKey(v.MeasurementId))) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Có giá trị không thuộc điểm đo tay của dự án.");
            if (r.Values.Any(v => !double.IsFinite(v.Value))) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Có giá trị không phải số.");
            if (r.Values.Select(v => v.MeasurementId).Distinct().Count() != r.Values.Count) return ApiProblem.Of(http, 422, "VALIDATION_ERROR", "Một điểm đo chỉ có một giá trị trong đợt đo.");

            var readings = r.Values.Select(v => new ManualReading(v.MeasurementId, at, v.Value, items[v.MeasurementId].Unit)).ToList();
            var known = await svc.ExistingAsync(projectId, readings, ct);
            Dictionary<Guid, double> old;
            try { old = (await AtAsync(ch, projectId, at, ct)).Existing; }
            catch (Exception ex) when (ex is ClickHouseException or HttpRequestException) { old = []; }
            var rows = readings.Select(x =>
            {
                var exists = known.Contains(ManualParse.SampleId(x.MeasurementId, at));
                double? o = old.TryGetValue(x.MeasurementId, out var ov) ? ov : null;
                var status = !exists ? "NEW" : o is { } oo && Math.Abs(oo - x.Value) > 1e-9 * Math.Max(1, Math.Abs(oo)) ? "CHANGE" : "SAME";
                return (Reading: x, Status: status, Old: o);
            }).ToList();
            var dto = rows.Select(x => new { measurementId = x.Reading.MeasurementId, status = x.Status, old = x.Old, value = x.Reading.Value }).ToList();
            var changes = rows.Count(x => x.Status == "CHANGE");
            if (r.DryRun) return Results.Ok(new { atUtc = at, rows = dto, added = rows.Count(x => x.Status == "NEW"), changed = changes, unchanged = rows.Count(x => x.Status == "SAME") });
            if (changes > 0 && string.IsNullOrWhiteSpace(r.Reason))
                return Results.UnprocessableEntity(new { code = "REASON_REQUIRED", message = $"Có {changes} giá trị khác với số đã nhập trước đây – sửa số liệu bắt buộc ghi lý do.", rows = dto });

            var actor = http.User.AccountId().ToString();
            var problems = new List<string>(); Guid? batch = null; int added = 0, changed = 0;
            // "SAME" vẫn gửi cùng lô mới: mã mẫu tất định → trùng hoàn toàn thì tiếp nhận coi là đã có (không nhân đôi)
            var fresh = rows.Where(x => x.Status != "CHANGE").Select(x => x.Reading).ToList();
            if (fresh.Count > 0)
            {
                var res = await svc.CommitAsync(projectId, fresh, actor, ct);
                if (res.Kind is not (IngestionResultKind.DurableAccepted or IngestionResultKind.AlreadyAccepted))
                    return Results.UnprocessableEntity(new { code = "INGEST_REJECTED", message = "Máy chủ từ chối lô nhập tay.", result = res });
                batch = res.BatchId; problems.AddRange(res.Problems);
                added = rows.Count(x => x.Status == "NEW");
            }
            foreach (var x in rows.Where(x => x.Status == "CHANGE"))
            {
                var res = await svc.CorrectAsync(projectId, x.Reading, r.Reason!, actor, ct);
                if (res.Accepted == 1) changed++; else problems.AddRange(res.Problems.Select(p => $"{items[x.Reading.MeasurementId].Code}: {p}"));
            }
            audit.Audit(actor, "manual_sheet.save", "ingest_batch", batch ?? Guid.Empty, projectId,
                new { atUtc = at, values = rows.Count, added, changed, reason = r.Reason?.Trim() }, http.TraceIdentifier);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { atUtc = at, added, changed, unchanged = rows.Count(x => x.Status == "SAME"), problems });
        });
        return app;
    }

    private sealed record Item(Guid MeasurementId, string Code, Guid PointId, string PointCode, string PointName, string PointType, string Role, string Unit);

    /// <summary>Phép đo tay = phép đo của điểm có vai trò đo định kỳ còn hiệu lực (tạo bằng «Thêm điểm đo tay»).</summary>
    private static async Task<List<Item>> ItemsAsync(AitoDbContext db, Guid projectId, CancellationToken ct) =>
        (await (from sr in db.SeriesRoleSet.AsNoTracking()
                join m in db.Measurements.AsNoTracking() on sr.MeasurementId equals m.MeasurementId
                join p in db.MonitoringPoints.AsNoTracking() on m.PointId equals p.PointId
                join q in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals q.QuantityId
                where sr.ProjectId == projectId && sr.SupersededAt == null && sr.DeletedAt == null
                select new Item(m.MeasurementId, m.Code, p.PointId, p.Code, p.Name, p.PointType, sr.Role, q.CanonicalUnit)).ToListAsync(ct))
        .DistinctBy(i => i.MeasurementId).OrderBy(i => i.PointCode, StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.NumericOrdering)).ThenBy(i => i.Role).ToList();

    /// <summary>Giá trị nhập tay tại đúng thời điểm (bản sửa sau cùng) + giá trị nhập tay gần nhất TRƯỚC thời điểm đó của từng phép đo.</summary>
    private static async Task<(Dictionary<Guid, double> Existing, Dictionary<Guid, (double Value, DateTimeOffset At)> Prev)> AtAsync(ClickHouseClient ch, Guid projectId, DateTimeOffset at, CancellationToken ct)
    {
        var p = new Dictionary<string, string> { ["param_p"] = projectId.ToString(), ["param_t"] = at.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) };
        var now = await Rows(ch, $"""
            SELECT toString(measurement_id) AS m, argMax(raw_number, server_received_at) AS v FROM {ch.Database}.raw_reading
            WHERE project_id = {"{p:UUID}"} AND measured_at = {"{t:DateTime64(3, 'UTC')}"} AND startsWith(source_sample_id, 'M|') GROUP BY measurement_id FORMAT JSONEachRow
            """, p, ct);
        var prev = await Rows(ch, $"""
            SELECT toString(measurement_id) AS m, argMax(raw_number, (measured_at, server_received_at)) AS v, toUnixTimestamp64Milli(max(measured_at)) AS ms FROM {ch.Database}.raw_reading
            WHERE project_id = {"{p:UUID}"} AND measured_at < {"{t:DateTime64(3, 'UTC')}"} AND startsWith(source_sample_id, 'M|') GROUP BY measurement_id FORMAT JSONEachRow
            """, p, ct);
        return (now.Where(x => x.GetProperty("v").ValueKind == JsonValueKind.Number).ToDictionary(x => Guid.Parse(x.GetProperty("m").GetString()!), x => x.GetProperty("v").GetDouble()),
            prev.Where(x => x.GetProperty("v").ValueKind == JsonValueKind.Number).ToDictionary(x => Guid.Parse(x.GetProperty("m").GetString()!),
                x => (x.GetProperty("v").GetDouble(), DateTimeOffset.FromUnixTimeMilliseconds(x.GetProperty("ms").ValueKind == JsonValueKind.String ? long.Parse(x.GetProperty("ms").GetString()!, CultureInfo.InvariantCulture) : x.GetProperty("ms").GetInt64()))));
    }

    private static async Task<List<JsonElement>> Rows(ClickHouseClient ch, string sql, Dictionary<string, string> p, CancellationToken ct)
    {
        var text = await ch.QueryAsync(sql, p, ct);
        // ClickHouse trả số nguyên 64 bit dạng chuỗi trong JSON – chuẩn hóa ms về số
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l =>
        {
            using var doc = JsonDocument.Parse(l);
            var o = new Dictionary<string, object?>();
            foreach (var prop in doc.RootElement.EnumerateObject())
                o[prop.Name] = prop.Name == "ms" && prop.Value.ValueKind == JsonValueKind.String ? long.Parse(prop.Value.GetString()!, CultureInfo.InvariantCulture) : prop.Value.Clone();
            return JsonSerializer.SerializeToElement(o);
        }).ToList();
    }

    private static TimeZoneInfo Tz(string id) => TimeZoneInfo.TryFindSystemTimeZoneById(id, out var z) ? z : TimeZoneInfo.Utc;
    private static string Local(DateTimeOffset t, TimeZoneInfo tz) => TimeZoneInfo.ConvertTime(t, tz).ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);

    private static async Task<IResult?> Admin(HttpContext http)
    {
        var scope = await http.ScopeAsync();
        if (scope is null) return Results.Unauthorized();
        return scope.IsAitogy ? null : ApiProblem.Forbidden(http);
    }
}
