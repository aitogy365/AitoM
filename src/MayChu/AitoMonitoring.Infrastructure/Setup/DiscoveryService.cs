using System.Text.Json;
using AitoMonitoring.Contracts.Edge;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Infrastructure.Setup;

/// <summary>Datalogger đã khai nhưng đang mất cổng – có thể chính là thiết bị vừa phát hiện ở cổng khác (rút cắm USB đổi tên cổng).</summary>
public sealed record LostLogger(Guid DataloggerId, string Serial, string? Port, string? Code);

/// <summary>Một thiết bị máy thu thập vừa phát hiện mà dự án CHƯA khai (website hiện "Phát hiện … – Thêm?").</summary>
public sealed record DiscoveryView(Guid SourceIdentityId, string CollectorName, string Port, int BaudRate, string Parity, int StopBits, int UnitId,
    string Kind, string? ProfileCode, int MachineId, int? Firmware, DateTimeOffset? SeenAt, DateTimeOffset ReportedAt, IReadOnlyList<LostLogger> Lost);

/// <summary>
/// Đọc kết quả tự dò (QĐ đơn giản hóa 24/11 điểm 4) từ heartbeat của các máy thu thập trong dự án ("discovery.found"), bỏ thiết bị đã khai
/// (cùng máy thu thập/không gán máy + cùng cổng + cùng slave). Không ghi gì; không cần bảng mới.
/// </summary>
public sealed class DiscoveryService(AitoDbContext db, TimeProvider clock)
{
    /// <summary>Heartbeat cũ hơn mốc này = máy thu thập đang tắt → không hiện kết quả dò cũ.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(30);
    private static readonly string[] LostCodes = ["PORT_NOT_FOUND", "PORT_DISCONNECTED", "RECONNECT_WAIT"];

    public async Task<IReadOnlyList<DiscoveryView>> ListAsync(Guid projectId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var gatewayIds = db.Gateways.Select(g => g.SourceIdentityId);
        var collectors = await (from s in db.SourceIdentities.AsNoTracking()
                                join h in db.CollectorHealth.AsNoTracking() on s.SourceIdentityId equals h.SourceIdentityId
                                where s.ProjectId == projectId && s.Status == "active" && !gatewayIds.Contains(s.SourceIdentityId)
                                select new { s.SourceIdentityId, s.DisplayName, h.ReceivedAt, h.Snapshot }).ToListAsync(ct);
        collectors = collectors.Where(c => now - c.ReceivedAt <= MaxAge).ToList();
        if (collectors.Count == 0) return [];

        var loggers = await (from a in db.StationDeviceAssignments.AsNoTracking()
                             join st in db.Stations.AsNoTracking() on a.StationId equals st.StationId
                             join d in db.Dataloggers.AsNoTracking() on a.DeviceId equals d.DataloggerId
                             where st.ProjectId == projectId && a.DeviceKind == "DATALOGGER" && a.SupersededAt == null && a.EffectiveFrom <= now
                                   && (a.EffectiveTo == null || a.EffectiveTo > now) && d.Transport == Transports.Rs485
                             select new { d.DataloggerId, d.SerialNumber, d.ProfileCode, d.ConnectionConfig }).ToListAsync(ct);
        var declared = loggers.Select(l => new
        {
            l.DataloggerId, l.SerialNumber, l.ProfileCode,
            Port = l.ConnectionConfig is { } c ? Gateway.GatewayService.Str(c.RootElement, "port") : null,
            Unit = l.ConnectionConfig is { } c2 ? Gateway.GatewayService.Int(c2.RootElement, "unitId") : null,
            Owner = l.ConnectionConfig is { } c3 && Guid.TryParse(Gateway.GatewayService.Str(c3.RootElement, "sourceIdentityId"), out var o) ? o : (Guid?)null,
        }).ToList();

        var result = new List<DiscoveryView>();
        foreach (var col in collectors)
        {
            var snap = col.Snapshot.RootElement;
            if (!snap.TryGetProperty("discovery.found", out var found) || found.ValueKind != JsonValueKind.Array) continue;
            var mine = declared.Where(d => d.Owner is null || d.Owner == col.SourceIdentityId).ToList();
            foreach (var f in found.EnumerateArray())
            {
                if (f.ValueKind != JsonValueKind.Object) continue;
                var port = Gateway.GatewayService.Str(f, "port"); var unit = Gateway.GatewayService.Int(f, "unitId");
                var baud = Gateway.GatewayService.Int(f, "baudRate"); var stop = Gateway.GatewayService.Int(f, "stopBits");
                var parity = Gateway.GatewayService.Str(f, "parity"); var kind = Gateway.GatewayService.Str(f, "kind");
                if (port is null || unit is null || baud is null || stop is null || parity is null || kind is null) continue;
                if (mine.Any(d => string.Equals(d.Port, port, StringComparison.OrdinalIgnoreCase) && d.Unit == unit)) continue;
                var profile = Gateway.GatewayService.Str(f, "profileCode");
                // Datalogger cùng loại của máy này đang mất cổng → gợi ý "chuyển sang cổng mới" thay vì thêm thiết bị mới.
                var lost = mine.Where(d => profile is not null && d.ProfileCode == profile)
                    .Select(d => new { d, Code = CommCode(snap, d.SerialNumber) })
                    .Where(x => x.Code is not null && LostCodes.Contains(x.Code))
                    .Select(x => new LostLogger(x.d.DataloggerId, x.d.SerialNumber, x.d.Port, x.Code)).ToList();
                DateTimeOffset? seen = f.TryGetProperty("seenAt", out var sa) && sa.ValueKind == JsonValueKind.String && sa.TryGetDateTimeOffset(out var t) ? t : null;
                result.Add(new DiscoveryView(col.SourceIdentityId, col.DisplayName, port, baud.Value, parity, stop.Value, unit.Value, kind, profile,
                    Gateway.GatewayService.Int(f, "machineId") ?? 0, Gateway.GatewayService.Int(f, "firmware"), seen, col.ReceivedAt, lost));
            }
        }
        return result.OrderBy(r => r.CollectorName).ThenBy(r => r.Port).ThenBy(r => r.UnitId).ToList();
    }

    /// <summary>Mã lỗi truyền thông gần nhất của datalogger trong heartbeat (adapter Z-8AI ghi "seneca-z8ai.&lt;serial&gt;.comm").</summary>
    private static string? CommCode(JsonElement snap, string serial)
    {
        foreach (var p in snap.EnumerateObject())
            if (p.Name.EndsWith($".{serial}.comm", StringComparison.Ordinal) && p.Value.ValueKind == JsonValueKind.Object
                && p.Value.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String)
                return c.GetString();
        return null;
    }
}
