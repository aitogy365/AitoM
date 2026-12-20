using AitoGSM.Domain.Access;
using AitoGSM.Domain.Gateway;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.TongQuan;

/// <summary>Một dòng Tổng quan nhẹ (GET /api/v1/overview/health) – tên thuộc tính JSON giữ như trước (camelCase).</summary>
public sealed record ProjectHealth(Guid ProjectId, string Code, string Name, string Timezone, int? IntervalSeconds,
    string Status, string StatusLabel, string StatusLabelEn, int StatusOrder, string? AlarmLevel, int? AlarmRank,
    int Sensors, int UnassignedChannels, int Fresh, int Stale, DateTimeOffset? LastMeasuredAtUtc,
    int Gateways, int GatewaysOffline, int Collectors, int CollectorsOffline,
    /// <summary>GD-v3 2.1: số cảm biến đang vượt ngưỡng (hồ sơ mở) – «Đỏ · 3 vượt ngưỡng».</summary>
    int AlarmSensors,
    /// <summary>GD-v3 2.1: số cảm biến có ngưỡng đang hiệu lực – 0 → «Chưa cấu hình ngưỡng».</summary>
    int SensorsWithRule,
    /// <summary>GD-v3 2.1: model gateway (vd. «USR-M100») – thẻ dự án «1 gateway USR-M100 · trực tuyến».</summary>
    IReadOnlyList<string> GatewayModels);

/// <summary>
/// Tổng quan nhẹ dùng chung cho API Tổng quan và bản tin trạng thái PDF (GD-v3 2.1): mỗi dự án số cảm biến có số mới / đã cũ (bảng giá trị hiện thời),
/// gateway + máy thu thập mất kết nối, trạng thái tính ở máy chủ (<see cref="Domain.Alarms.ProjectStatus"/>).
/// </summary>
public static class OverviewHealth
{
    /// <summary>Trực tuyến khi lần liên lạc cuối trong 3 chu kỳ đo của dự án (ít nhất 15 phút).</summary>
    public static TimeSpan OnlineWindow(int? intervalSeconds) => TimeSpan.FromSeconds(Math.Max(900, 3 * (intervalSeconds ?? 300)));

    /// <param name="onlyProject">GD-v3 2.1: chỉ một dự án (dự án đang chọn ở khung); null = mọi dự án được xem.</param>
    public static async Task<List<ProjectHealth>> ComputeAsync(AccessScope scope, AitoDbContext db, DateTimeOffset now, Guid? onlyProject, CancellationToken ct)
    {
        var projects = (await db.Projects.AsNoTracking().OrderBy(p => p.Code)
                .Select(p => new { p.ProjectId, p.Code, p.Name, p.Timezone, p.MeasureIntervalSeconds }).ToListAsync(ct))
            .Where(p => scope.CanRead(p.ProjectId) && (onlyProject is null || p.ProjectId == onlyProject)).ToList();
        var ids = projects.Select(p => p.ProjectId).ToList();
        var latest = await db.LatestValues.AsNoTracking().Where(v => ids.Contains(v.ProjectId) && v.Source == "ENG")
            .Select(v => new { v.ProjectId, v.MeasurementId, v.MeasuredAt }).ToListAsync(ct);
        // D3 / BC B3: kênh có số thô nhưng chưa có giá trị kỹ thuật (chưa gắn cảm biến) – đếm để Tổng quan không hiện "0/0 · Bình thường"
        var rawCh = (await db.LatestValues.AsNoTracking().Where(v => ids.Contains(v.ProjectId) && v.Source != "ENG")
                .Select(v => new { v.ProjectId, v.MeasurementId }).ToListAsync(ct))
            .GroupBy(v => v.ProjectId).ToDictionary(g => g.Key, g => g.Select(v => v.MeasurementId).Distinct().Count());
        var raw = await db.LatestValues.AsNoTracking().Where(v => ids.Contains(v.ProjectId))
            .GroupBy(v => v.ProjectId).Select(g => new { ProjectId = g.Key, Last = g.Max(v => v.MeasuredAt) }).ToDictionaryAsync(x => x.ProjectId, x => x.Last, ct);
        var gws = scope.IsAitogy ? await db.Gateways.AsNoTracking().Where(g => ids.Contains(g.ProjectId) && g.Status == "active")
            .Select(g => new { g.ProjectId, g.Model, g.LastSeenAt, g.MqttConnectedAt, g.MqttDisconnectedAt }).ToListAsync(ct) : [];
        var machines = scope.IsAitogy ? await (from l in db.EdgeMachineIdentities.AsNoTracking()
                                               join m in db.EdgeMachines.AsNoTracking() on l.MachineId equals m.MachineId
                                               join s in db.SourceIdentities.AsNoTracking() on l.SourceIdentityId equals s.SourceIdentityId
                                               where ids.Contains(s.ProjectId)
                                               select new { s.ProjectId, m.MachineId, m.LastSeenAt }).ToListAsync(ct) : [];
        // Cảnh báo đang mở theo dự án – cùng nguồn với trang Cảnh báo (alm.episode ACTIVE)
        var episodes = await db.AlarmEpisodes.AsNoTracking().Where(e => ids.Contains(e.ProjectId) && e.Status == "ACTIVE")
            .Select(e => new { e.ProjectId, e.MeasurementId, e.LevelRank, e.LevelCode, e.LevelLabel }).ToListAsync(ct);
        var alarms = episodes.GroupBy(e => e.ProjectId).ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.LevelRank).First());
        var alarmSensors = episodes.GroupBy(e => e.ProjectId).ToDictionary(g => g.Key, g => g.Select(e => e.MeasurementId).Distinct().Count());
        // Ngưỡng đang hiệu lực theo dự án (số cảm biến có ít nhất một quy tắc ACTIVE còn hiệu lực)
        var withRule = (await db.ThresholdRules.AsNoTracking()
                .Where(r => ids.Contains(r.ProjectId) && r.Status == AlarmRuleStatuses.Active && (r.EffectiveTo == null || r.EffectiveTo > now))
                .Select(r => new { r.ProjectId, r.MeasurementId }).ToListAsync(ct))
            .GroupBy(r => r.ProjectId).ToDictionary(g => g.Key, g => g.Select(r => r.MeasurementId).Distinct().Count());

        return projects.Select(p =>
        {
            var win = OnlineWindow(p.MeasureIntervalSeconds);
            var mine = latest.Where(v => v.ProjectId == p.ProjectId).ToList();
            var g = gws.Where(x => x.ProjectId == p.ProjectId).ToList();
            var m = machines.Where(x => x.ProjectId == p.ProjectId).DistinctBy(x => x.MachineId).ToList();
            var cycle = Domain.Alarms.DataFreshness.CycleSeconds(null, p.MeasureIntervalSeconds);
            var freshN = mine.Count(v => Domain.Alarms.DataFreshness.Of(v.MeasuredAt, cycle, now) == Domain.Alarms.DataFreshness.Fresh);
            var gOff = g.Count(x => !GatewayPresence.Up(x.LastSeenAt, x.MqttConnectedAt, x.MqttDisconnectedAt, now, win));
            var mOff = m.Count(x => now - x.LastSeenAt > win);
            alarms.TryGetValue(p.ProjectId, out var al);
            var unassigned = mine.Count == 0 ? rawCh.GetValueOrDefault(p.ProjectId) : 0;
            DateTimeOffset? last = raw.TryGetValue(p.ProjectId, out var l) ? l : null;
            // B3 (R04, S1): trạng thái tính ở máy chủ theo thứ tự ưu tiên – giao diện chỉ hiển thị
            var st = Domain.Alarms.ProjectStatus.Of(al?.LevelRank, al?.LevelCode, al?.LevelLabel, gOff + mOff, mine.Count, mine.Count - freshN, unassigned,
                alarmSensors.GetValueOrDefault(p.ProjectId), withRule.GetValueOrDefault(p.ProjectId), last, now);
            return new ProjectHealth(p.ProjectId, p.Code, p.Name, p.Timezone, p.MeasureIntervalSeconds,
                st.Status, st.LabelVi, st.LabelEn, Domain.Alarms.ProjectStatus.Order(st.Status), st.AlarmLevel, st.AlarmRank,
                mine.Count, unassigned, freshN, mine.Count - freshN, last,
                g.Count, gOff, m.Count, mOff,
                alarmSensors.GetValueOrDefault(p.ProjectId), withRule.GetValueOrDefault(p.ProjectId),
                g.Select(x => x.Model).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().OrderBy(x => x).ToList());
        }).ToList();
    }
}
