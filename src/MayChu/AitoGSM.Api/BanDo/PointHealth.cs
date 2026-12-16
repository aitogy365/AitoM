using System.Text.Json;
using AitoGSM.Domain.Alarms;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.BanDo;

/// <summary>Ba trục trạng thái của một điểm trên bản đồ (cảnh báo tính riêng ở AlarmByPoint).</summary>
public sealed record PointAxes(string Quality, string QualityReason, string Connectivity, string ConnectivityReason, string Freshness, string FreshnessReason);

/// <summary>
/// Nối bản đồ với dữ liệu vận hành thật (25/11 – trước đây ba trục để tạm NOT_EVALUATED/UNKNOWN/POLICY_NOT_SET từ đợt GIS, trước khi có
/// cảnh báo/QA/Tổng quan). Cùng logic trang Tổng quan:
///  • Kết nối = trạng thái datalogger mà cảm biến của điểm đang nối, từ heartbeat máy thu thập/gateway (OK / mất liên lạc &gt; 5 phút / lỗi đọc / chưa kết nối);
///  • Độ mới = DataFreshness (16/12/2026): tuổi số đo ≤ 3 chu kỳ (thiết bị → dự án → 300 s) → FRESH, quá → STALE;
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
        var projectCycle = await db.Projects.AsNoTracking().Where(p => p.ProjectId == projectId).Select(p => p.MeasureIntervalSeconds).FirstOrDefaultAsync(ct);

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
                var states = loggers.Select(l => DeviceState(health, l.SerialNumber, PollOf(l.ConnectionConfig), now)).ToList();
                var worst = states.OrderBy(s => Rank(s.State)).First();
                (conn, connReason) = worst;
            }

            // Độ mới (A1, 16/12/2026 – hàm chung DataFreshness): chu kỳ nhỏ nhất của các datalogger đang nối → tần suất dự án → 300 s
            var cycle = DataFreshness.CycleSeconds(loggers.Select(l => PollOfOrNull(l.ConnectionConfig)).Min(), projectCycle); // Min bỏ qua null
            var lm = lastMeasured.GetValueOrDefault(pid);
            var fresh = DataFreshness.Of(lm, cycle, at);
            var freshReason = fresh switch
            {
                DataFreshness.NoData => "Chưa có số đo được chấp nhận",
                DataFreshness.Fresh => $"Trong {DataFreshness.Describe(cycle)}",
                _ => $"Quá {DataFreshness.Describe(cycle)} chưa có số mới",
            };

            // Chất lượng: lần đánh giá gần nhất của các phép đo thuộc điểm
            var ev = lastEval.Where(e => myMeas.Contains(e.MeasurementId)).OrderByDescending(e => e.MeasuredAt).FirstOrDefault();
            var (q, qReason) = ev is null ? ("NOT_EVALUATED", "Chưa có lần đánh giá nào (cần ngưỡng + số đo)")
                : (ev.Quality, $"Số đo lúc {ev.MeasuredAt:yyyy-MM-dd HH:mm:ss} UTC");

            result[pid] = new PointAxes(q, qReason, conn, connReason, fresh, freshReason);
        }
        return result;
    }

    private static (string State, string Reason) DeviceState(List<CollectorHealth> health, string serial, int pollSeconds, DateTimeOffset now)
    {
        var d = Device(health, serial, pollSeconds, now);
        return (d.State, d.Reason);
    }

    /// <summary>
    /// Trạng thái một datalogger từ heartbeat máy thu thập (dùng chung Bản đồ + Tổng quan).
    /// Thiết bị máy thu thập HỎI (Z-8AI, ADL-200A…) báo "&lt;serial&gt;.comm"; thiết bị TỰ GỬI (DCT20S, VW-RTU) chỉ báo "&lt;serial&gt;.lastFrameAt"
    /// – trước 27/11/2026 chỉ xét ".comm" nên mọi DCT20S hiện "Chưa kết nối" dù đang gửi đều (dự án mẫu bắt được).
    /// Tự gửi: bản tin cuối quá 3 chu kỳ đo → mất liên lạc.
    /// </summary>
    public static (string State, string Reason, DateTimeOffset? Heartbeat, JsonElement? Comm) Device(List<CollectorHealth> health, string serial, int pollSeconds, DateTimeOffset now)
    {
        foreach (var h in health.OrderByDescending(h => h.ReceivedAt))
            foreach (var p in h.Snapshot.RootElement.EnumerateObject())
            {
                var comm = p.Name.EndsWith($".{serial}.comm", StringComparison.Ordinal);
                if (!comm && !p.Name.EndsWith($".{serial}.lastFrameAt", StringComparison.Ordinal)) continue;
                if (now - h.ReceivedAt > TimeSpan.FromMinutes(5)) return ("OFFLINE", "Máy thu thập không báo về quá 5 phút (tắt máy / mất mạng?)", h.ReceivedAt, comm ? p.Value.Clone() : null);
                if (comm)
                {
                    if (p.Value.ValueKind == JsonValueKind.Object && p.Value.TryGetProperty("code", out var gc) && gc.GetString() is WaitingGatewayCode or GatewayOfflineCode)
                        return (WaitingGateway, p.Value.TryGetProperty("error", out var ge) && ge.ValueKind == JsonValueKind.String ? ge.GetString()! : "Chờ gateway", h.ReceivedAt, p.Value.Clone()); // N1
                    if (p.Value.ValueKind == JsonValueKind.Object && p.Value.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String)
                        return ("DEVICE_ERROR", p.Value.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString()! : c.GetString()!, h.ReceivedAt, p.Value.Clone());
                    return ("ONLINE", $"Datalogger {serial} đang đọc bình thường", h.ReceivedAt, p.Value.Clone());
                }
                if (p.Value.ValueKind != JsonValueKind.String || !p.Value.TryGetDateTimeOffset(out var last)) continue;
                var maxSilence = TimeSpan.FromSeconds(3 * Math.Max(pollSeconds, 60));
                return now - last > maxSilence
                    ? ("OFFLINE", $"Datalogger {serial} không gửi bản tin quá {FormatAge(maxSilence)} (3 chu kỳ đo)", h.ReceivedAt, null)
                    : ("ONLINE", $"Datalogger {serial} tự gửi bản tin – lần cuối {last.ToUniversalTime():yyyy-MM-dd HH:mm} UTC", h.ReceivedAt, null);
            }
        return ("NOT_CONNECTED", $"Chưa có máy thu thập nào báo về datalogger {serial}", null, null);
    }

    /// <summary>Chu kỳ đo khai báo của datalogger (connectionConfig.pollSeconds), mặc định 300 s.</summary>
    public static int PollOf(JsonDocument? cfg) => PollOfOrNull(cfg) ?? DataFreshness.DefaultCycleSeconds;

    /// <summary>Chu kỳ đo khai báo của datalogger; null khi chưa khai (để rơi về tần suất của dự án).</summary>
    public static int? PollOfOrNull(JsonDocument? cfg) =>
        cfg is { } c && c.RootElement.ValueKind == JsonValueKind.Object && c.RootElement.TryGetProperty("pollSeconds", out var p)
            && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var v) && v > 0 ? v : null;

    /// <summary>N1 (R04): datalogger chưa hỏi được vì gateway chưa nối / mất nối – không phải lỗi datalogger.</summary>
    public const string WaitingGateway = "WAITING_GATEWAY";
    public const string WaitingGatewayCode = "WAITING_GATEWAY", GatewayOfflineCode = "GATEWAY_OFFLINE";

    private static int Rank(string s) => s switch { "DEVICE_ERROR" => 0, "OFFLINE" => 1, WaitingGateway => 2, "NOT_CONNECTED" => 3, "ONLINE" => 4, _ => 5 };
    private static string FormatAge(TimeSpan t) => t.TotalMinutes >= 1 ? $"{t.TotalMinutes:0.#} phút" : $"{t.TotalSeconds:0} giây";
}
