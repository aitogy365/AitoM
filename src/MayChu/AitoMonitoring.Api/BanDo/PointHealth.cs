using System.Text.Json;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.BanDo;

/// <summary>Ba trục trạng thái của một điểm trên bản đồ (cảnh báo tính riêng ở AlarmByPoint).</summary>
public sealed record PointAxes(string Quality, string QualityReason, string Connectivity, string ConnectivityReason, string Freshness, string FreshnessReason);

/// <summary>
/// Nối bản đồ với dữ liệu vận hành thật (25/11 – trước đây ba trục để tạm NOT_EVALUATED/UNKNOWN/POLICY_NOT_SET từ đợt GIS, trước khi có
/// cảnh báo/QA/Tổng quan). Cùng logic trang Tổng quan:
///  • Kết nối = trạng thái datalogger mà cảm biến của điểm đang nối, từ heartbeat máy thu thập/gateway (OK / mất liên lạc &gt; 5 phút / lỗi đọc / chưa kết nối);
///  • Độ mới = tuổi số đo ≤ 3 chu kỳ đọc của datalogger (mặc định 300 s) → FRESH, quá → STALE (tự động theo chu kỳ, QĐ đơn giản hóa 24/11);
///  • Chất lượng = chất lượng số đo ở lần đánh giá ngưỡng gần nhất (VALID/SUSPECT/INVALID); chưa đánh giá → NOT_EVALUATED.
/// Xem thời điểm quá khứ: kết nối không suy ra được → UNKNOWN.
/// </summary>
public static class PointHealth
{
    public static async Task<Dictionary<Guid, PointAxes>> ForPointsAsync(AitoDbContext db, Guid projectId, IReadOnlyCollection<Guid> pointIds,
        IReadOnlyDictionary<Guid, DateTimeOffset?> lastMeasured, DateTimeOffset at, DateTimeOffset now, CancellationToken ct)
    {
        var result = new Dictionary<Guid, PointAxes>();
        if (pointIds.Count == 0) return result;
        var pids = pointIds.ToList();
        var live = (now - at).Duration() <= TimeSpan.FromMinutes(5);

        // cảm biến đang lắp ở điểm → kênh → datalogger (hiện hành)
        var sensorsOf = await db.InstallationVersions.AsNoTracking()
            .Where(i => pids.Contains(i.PointId) && i.SupersededAt == null && i.EffectiveFrom <= at && (i.EffectiveTo == null || i.EffectiveTo > at))
            .Select(i => new { i.PointId, i.SensorId }).ToListAsync(ct);
        var sids = sensorsOf.Select(s => (Guid?)s.SensorId).Distinct().ToList();
        var measOf = await db.Measurements.AsNoTracking().Where(m => m.PointId != null && pids.Contains(m.PointId.Value)).Select(m => new { m.MeasurementId, PointId = m.PointId!.Value }).ToListAsync(ct);
        var mids = measOf.Select(m => (Guid?)m.MeasurementId).ToList();
        var links = await (from mv in db.SourceMappingVersions.AsNoTracking()
                           join c in db.PhysicalChannels.AsNoTracking() on mv.ChannelId equals c.ChannelId
                           join d in db.Dataloggers.AsNoTracking() on c.DataloggerId equals d.DataloggerId
                           where mv.SupersededAt == null && mv.EffectiveFrom <= at && (mv.EffectiveTo == null || mv.EffectiveTo > at)
                                 && (sids.Contains(mv.SensorId) || mids.Contains(mv.MeasurementId))
                           select new { mv.SensorId, mv.MeasurementId, d.DataloggerId, d.SerialNumber, d.ConnectionConfig }).ToListAsync(ct);
        var health = live ? await db.CollectorHealth.AsNoTracking().Where(h => h.ProjectId == projectId).ToListAsync(ct) : [];

        var midList = mids.Where(x => x is not null).Select(x => x!.Value).ToList();
        var lastEval = await db.AlarmEvaluations.AsNoTracking().Where(e => midList.Contains(e.MeasurementId) && e.MeasuredAt <= at)
            .GroupBy(e => e.MeasurementId).Select(g => g.OrderByDescending(e => e.MeasuredAt).ThenByDescending(e => e.EvaluatedAt).Select(e => new { e.MeasurementId, e.MeasuredAt, e.Quality }).First())
            .ToListAsync(ct);

        foreach (var pid in pids)
        {
            var mySensors = sensorsOf.Where(s => s.PointId == pid).Select(s => (Guid?)s.SensorId).ToHashSet();
            var myMeas = measOf.Where(m => m.PointId == pid).Select(m => (Guid?)m.MeasurementId).ToHashSet();
            var loggers = links.Where(l => mySensors.Contains(l.SensorId) || myMeas.Contains(l.MeasurementId)).DistinctBy(l => l.DataloggerId).ToList();

            // Kết nối: xấu nhất trong các datalogger của điểm
            string conn = "UNKNOWN", connReason = live ? "Cảm biến chưa nối vào datalogger nào" : "Không suy ra trạng thái kết nối cho thời điểm quá khứ";
            if (live && loggers.Count > 0)
            {
                var states = loggers.Select(l => DeviceState(health, l.SerialNumber, now)).ToList();
                var worst = states.OrderBy(s => Rank(s.State)).First();
                (conn, connReason) = worst;
            }

            // Độ mới: theo chu kỳ đọc nhỏ nhất của các datalogger (mặc định 300 s)
            var poll = loggers.Select(l => l.ConnectionConfig is { } c && c.RootElement.TryGetProperty("pollSeconds", out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var v) ? v : 300)
                .DefaultIfEmpty(300).Min();
            var maxAge = TimeSpan.FromSeconds(3 * Math.Max(poll, 1));
            var lm = lastMeasured.GetValueOrDefault(pid);
            var (fresh, freshReason) = lm is null ? ("NO_DATA", "Chưa có số đo được chấp nhận")
                : at - lm.Value <= maxAge ? ("FRESH", $"Trong {FormatAge(maxAge)} (3 chu kỳ đọc)")
                : ("STALE", $"Quá {FormatAge(maxAge)} (3 chu kỳ đọc) chưa có số mới");

            // Chất lượng: lần đánh giá gần nhất của các phép đo thuộc điểm
            var ev = lastEval.Where(e => myMeas.Contains(e.MeasurementId)).OrderByDescending(e => e.MeasuredAt).FirstOrDefault();
            var (q, qReason) = ev is null ? ("NOT_EVALUATED", "Chưa có lần đánh giá nào (cần ngưỡng + số đo)")
                : (ev.Quality, $"Số đo lúc {ev.MeasuredAt:yyyy-MM-dd HH:mm:ss} UTC");

            result[pid] = new PointAxes(q, qReason, conn, connReason, fresh, freshReason);
        }
        return result;
    }

    private static (string State, string Reason) DeviceState(List<CollectorHealth> health, string serial, DateTimeOffset now)
    {
        foreach (var h in health.OrderByDescending(h => h.ReceivedAt))
            foreach (var p in h.Snapshot.RootElement.EnumerateObject())
                if (p.Name.EndsWith($".{serial}.comm", StringComparison.Ordinal))
                {
                    if (now - h.ReceivedAt > TimeSpan.FromMinutes(5)) return ("OFFLINE", "Máy thu thập không báo về quá 5 phút (tắt máy / mất mạng?)");
                    if (p.Value.ValueKind == JsonValueKind.Object && p.Value.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String)
                        return ("DEVICE_ERROR", p.Value.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString()! : c.GetString()!);
                    return ("ONLINE", $"Datalogger {serial} đang đọc bình thường");
                }
        return ("NOT_CONNECTED", $"Chưa có máy thu thập nào báo về datalogger {serial}");
    }

    private static int Rank(string s) => s switch { "DEVICE_ERROR" => 0, "OFFLINE" => 1, "NOT_CONNECTED" => 2, "ONLINE" => 3, _ => 4 };
    private static string FormatAge(TimeSpan t) => t.TotalMinutes >= 1 ? $"{t.TotalMinutes:0.#} phút" : $"{t.TotalSeconds:0} giây";
}
