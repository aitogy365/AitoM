using AitoGSM.Api.Access;
using AitoGSM.Infrastructure.Events;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.TrucTiep;

/// <summary>
/// Kiến trúc tổng thể R01 tầng ④ (chủ dự án 15/12/2026: "khách hàng xem vẫn phải hiển thị liên tục, ít nhất nhấn F5 phải có số liệu hiện thời"):
/// - GET /projects/{id}/latest – bảng giá trị hiện thời (một dòng / phép đo) + mức cảnh báo đang mở; đọc bảng nhỏ nên F5 tức thì.
/// - GET /projects/{id}/stream (một dự án) và GET /stream (mọi dự án được xem – Tổng quan) – Server-Sent Events: "value" khi giá trị hiện thời đổi, "alarm" khi cảnh báo đổi; nhịp tim 25 s.
///   Trình duyệt nhận sự kiện rồi tự tải lại /latest (sự kiện không chở số – không lộ dữ liệu qua kênh chung, không lệch phiên bản).
/// </summary>
public static class LiveEndpoints
{
    public static readonly TimeSpan Heartbeat = TimeSpan.FromSeconds(25);

    public static IEndpointRouteBuilder MapLiveEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization();

        g.MapGet("/projects/{projectId:guid}/latest", async (HttpContext http, Guid projectId, AitoDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) return ApiProblem.NotFound(http);
            var rows = await (from v in db.LatestValues.AsNoTracking().Where(x => x.ProjectId == projectId)
                              join s in db.AlarmStates.AsNoTracking() on v.MeasurementId equals s.MeasurementId into sj
                              from s in sj.DefaultIfEmpty()
                              join e in db.AlarmEpisodes.AsNoTracking() on s.OpenEpisodeId equals (Guid?)e.EpisodeId into ej
                              from e in ej.DefaultIfEmpty()
                              select new
                              {
                                  measurementId = v.MeasurementId, source = v.Source, value = v.Value, text = v.Text, unit = v.Unit, quality = v.Quality,
                                  measuredAtUtc = v.MeasuredAt, updatedAtUtc = v.UpdatedAt,
                                  alarm = e == null ? null : new { level = e.LevelCode, label = e.LevelLabel, rank = e.LevelRank, since = e.OpenedAt },
                              }).ToListAsync(ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { serverTimeUtc = clock.GetUtcNow(), values = rows });
        });

        g.MapGet("/projects/{projectId:guid}/stream", async (HttpContext http, Guid projectId, ProjectEventHub hub, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null || !scope.CanRead(projectId)) { http.Response.StatusCode = 404; return; }
            await PumpAsync(http, hub, hub.Subscribe(projectId), ct);
        });

        // Tổng quan (15/12/2026): MỘT luồng cho mọi dự án người xem được đọc – sự kiện kèm mã dự án để trang chỉ tải lại thẻ cần thiết.
        g.MapGet("/stream", async (HttpContext http, ProjectEventHub hub, CancellationToken ct) =>
        {
            var scope = await http.ScopeAsync();
            if (scope is null) { http.Response.StatusCode = 401; return; }
            await PumpAsync(http, hub, hub.Subscribe(scope.CanRead), ct);
        });
        return app;
    }

    private static async Task PumpAsync(HttpContext http, ProjectEventHub hub, (Guid Id, System.Threading.Channels.ChannelReader<ProjectEvent> Reader) sub, CancellationToken ct)
    {
        var res = http.Response;
        res.Headers.ContentType = "text/event-stream";
        res.Headers.CacheControl = "no-cache, no-transform";
        res.Headers["X-Accel-Buffering"] = "no"; // nginx: không gom đệm luồng sự kiện
        try
        {
            await res.WriteAsync("retry: 3000\nevent: hello\ndata: {}\n\n", ct);
            await res.Body.FlushAsync(ct);
            while (!ct.IsCancellationRequested)
            {
                using var beat = CancellationTokenSource.CreateLinkedTokenSource(ct);
                beat.CancelAfter(Heartbeat);
                string chunk;
                try
                {
                    var e = await sub.Reader.ReadAsync(beat.Token);
                    chunk = e.ProjectId is { } p ? $"event: {e.Kind}\ndata: {{\"projectId\":\"{p}\"}}\n\n" : $"event: {e.Kind}\ndata: {{}}\n\n";
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { chunk = ": nhip-tim\n\n"; }
                catch (System.Threading.Channels.ChannelClosedException) { break; }
                await res.WriteAsync(chunk, ct);
                await res.Body.FlushAsync(ct);
            }
        }
        catch (OperationCanceledException) { /* trình duyệt đóng */ }
        finally { hub.Unsubscribe(sub.Id); }
    }
}
