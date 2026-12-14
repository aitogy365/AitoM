using System.Text.Json;
using AitoMonitoring.Contracts.Edge;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Infrastructure.Setup;

/// <summary>
/// Datalogger của dự án đang xem có thể chính là thiết bị vừa phát hiện: chưa có cổng (Code = NO_PORT) hoặc đang mất cổng trên đúng máy này
/// (PORT_NOT_FOUND…, vd. rút cắm USB đổi tên cổng) → website gợi ý "Gán vào …".
/// </summary>
public sealed record LostLogger(Guid DataloggerId, string Serial, string? Port, string? Code);

/// <summary>Một thiết bị máy thu thập vừa dò thấy mà máy đó CHƯA đọc. ProjectCode = dự án máy đang thuộc (null = máy chưa gán).</summary>
public sealed record DiscoveryView(Guid MachineId, string CollectorName, string? ProjectCode, string Port, int BaudRate, string Parity, int StopBits, int UnitId,
    string Kind, string? ProfileCode, int MachineIdRegister, int? Firmware, DateTimeOffset? SeenAt, DateTimeOffset ReportedAt, IReadOnlyList<LostLogger> Lost);

/// <summary>
/// "Phát hiện thiết bị" (QĐ 24/11 điểm 4 + QĐ 25/11 bỏ mã kết nối): đọc kết quả tự dò trong heartbeat của mọi máy thu thập tự đăng ký còn hoạt động
/// (ops.edge_machine.snapshot "discovery.found") – kể cả máy chưa gán dự án. Máy tự bỏ qua cổng nó đang đọc; ở đây chỉ lọc thêm khoảng trễ ngay sau khi Gán.
/// Chỉ đọc.
/// </summary>
public sealed class DiscoveryService(AitoDbContext db, TimeProvider clock)
{
    /// <summary>Máy im lặng lâu hơn mốc này = đang tắt → không hiện kết quả dò cũ.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(30);
    public const string NoPort = "NO_PORT";
    private static readonly string[] LostCodes = ["PORT_NOT_FOUND", "PORT_DISCONNECTED", "RECONNECT_WAIT"];

    public async Task<IReadOnlyList<DiscoveryView>> ListAsync(Guid projectId, CancellationToken ct)
    {
        var since = clock.GetUtcNow() - MaxAge;
        var machines = await db.EdgeMachines.AsNoTracking().Where(m => m.LastSeenAt >= since && m.Snapshot != null)
            .Select(m => new { m.MachineId, m.Hostname, m.LastSeenAt, m.Snapshot }).ToListAsync(ct);
        if (machines.Count == 0) return [];
        // một máy – nhiều dự án (28/11/2026): mọi danh tính đang hoạt động của máy
        var mids = machines.Select(m => m.MachineId).ToList();
        var links = await (from l in db.EdgeMachineIdentities.AsNoTracking()
                           join s in db.SourceIdentities.AsNoTracking() on l.SourceIdentityId equals s.SourceIdentityId
                           join p in db.Projects.AsNoTracking() on s.ProjectId equals p.ProjectId
                           where mids.Contains(l.MachineId) && s.Status == "active"
                           orderby l.LinkedAt
                           select new { l.MachineId, s.SourceIdentityId, s.ProjectId, p.Code }).ToListAsync(ct);

        var now = clock.GetUtcNow();
        var loggers = await (from a in db.StationDeviceAssignments.AsNoTracking()
                             join st in db.Stations.AsNoTracking() on a.StationId equals st.StationId
                             join d in db.Dataloggers.AsNoTracking() on a.DeviceId equals d.DataloggerId
                             where a.DeviceKind == "DATALOGGER" && a.SupersededAt == null && a.EffectiveFrom <= now
                                   && (a.EffectiveTo == null || a.EffectiveTo > now) && d.Transport == Transports.Rs485
                             select new { d.DataloggerId, d.SerialNumber, d.ProfileCode, d.ConnectionConfig, st.ProjectId }).ToListAsync(ct);
        var declared = loggers.Select(l => new
        {
            l.DataloggerId, l.SerialNumber, l.ProfileCode, l.ProjectId,
            Port = l.ConnectionConfig is { } c ? Gateway.GatewayService.Str(c.RootElement, "port") : null,
            Unit = l.ConnectionConfig is { } c2 ? Gateway.GatewayService.Int(c2.RootElement, "unitId") : null,
            Owner = l.ConnectionConfig is { } c3 && Guid.TryParse(Gateway.GatewayService.Str(c3.RootElement, "sourceIdentityId"), out var o) ? o : (Guid?)null,
        }).ToList();

        var result = new List<DiscoveryView>();
        foreach (var mc in machines)
        {
            var snap = mc.Snapshot!.RootElement;
            if (!snap.TryGetProperty("discovery.found", out var found) || found.ValueKind != JsonValueKind.Array) continue;
            // Datalogger máy này phụ trách: giao rõ cho máy, hoặc (dữ liệu cũ) không giao ai nhưng cùng dự án với máy.
            var ml = links.Where(l => l.MachineId == mc.MachineId).ToList();
            var ids = ml.Select(l => l.SourceIdentityId).ToHashSet(); var pids = ml.Select(l => l.ProjectId).ToHashSet();
            var codes = ml.Count == 0 ? null : string.Join(", ", ml.Select(l => l.Code).Distinct());
            var mine = declared.Where(d => (d.Owner is { } o && ids.Contains(o)) || (d.Owner is null && pids.Contains(d.ProjectId))).ToList();
            foreach (var f in found.EnumerateArray())
            {
                if (f.ValueKind != JsonValueKind.Object) continue;
                var port = Gateway.GatewayService.Str(f, "port"); var unit = Gateway.GatewayService.Int(f, "unitId");
                var baud = Gateway.GatewayService.Int(f, "baudRate"); var stop = Gateway.GatewayService.Int(f, "stopBits");
                var parity = Gateway.GatewayService.Str(f, "parity"); var kind = Gateway.GatewayService.Str(f, "kind");
                if (port is null || unit is null || baud is null || stop is null || parity is null || kind is null) continue;
                // Vừa Gán, máy chưa tải cấu hình mới → đừng hiện lại.
                if (mine.Any(d => d.Owner is { } o && ids.Contains(o) && string.Equals(d.Port, port, StringComparison.OrdinalIgnoreCase) && d.Unit == unit)) continue;
                var profile = Gateway.GatewayService.Str(f, "profileCode");
                var lost = new List<LostLogger>();
                if (profile is not null)
                    foreach (var d in declared.Where(d => d.ProjectId == projectId && d.ProfileCode == profile))
                    {
                        if (string.IsNullOrWhiteSpace(d.Port)) lost.Add(new(d.DataloggerId, d.SerialNumber, null, NoPort));
                        else if (mine.Contains(d) && CommCode(snap, d.SerialNumber) is { } code && LostCodes.Contains(code)) lost.Add(new(d.DataloggerId, d.SerialNumber, d.Port, code));
                    }
                DateTimeOffset? seen = f.TryGetProperty("seenAt", out var sa) && sa.ValueKind == JsonValueKind.String && sa.TryGetDateTimeOffset(out var t) ? t : null;
                result.Add(new DiscoveryView(mc.MachineId, mc.Hostname, codes, port, baud.Value, parity, stop.Value, unit.Value, kind, profile,
                    Gateway.GatewayService.Int(f, "machineId") ?? 0, Gateway.GatewayService.Int(f, "firmware"), seen, mc.LastSeenAt, lost));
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
