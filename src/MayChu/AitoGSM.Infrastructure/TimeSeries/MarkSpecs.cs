using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Infrastructure.TimeSeries;

/// <summary>Chu kỳ đo + múi giờ dự án của một phép đo – căn cứ chọn "giá trị tại mốc" (QĐ 25/11/2026).</summary>
public sealed record MarkSpec(int PeriodSeconds, TimeZoneInfo Zone)
{
    /// <summary>Độ lệch giờ địa phương hiện hành (ms) – dùng cho truy vấn ClickHouse.</summary>
    public long OffsetMs(DateTimeOffset now) => (long)Zone.GetUtcOffset(now).TotalMilliseconds;
}

public static class MarkSpecs
{
    /// <summary>
    /// Chu kỳ đo (connectionConfig.pollSeconds) của thiết bị đang nối phép đo (ánh xạ nguồn còn hiệu lực).
    /// Thiết bị chưa khai chu kỳ → không có trong kết quả (dùng mọi số đo như trước).
    /// </summary>
    public static async Task<Dictionary<Guid, int>> PollSecondsAsync(AitoDbContext db, IReadOnlyCollection<Guid> measurements, DateTimeOffset now, CancellationToken ct)
    {
        var rows = await (from m in db.SourceMappingVersions.AsNoTracking()
                          join c in db.PhysicalChannels.AsNoTracking() on m.ChannelId equals c.ChannelId
                          join d in db.Dataloggers.AsNoTracking() on c.DataloggerId equals d.DataloggerId
                          where measurements.Contains(m.MeasurementId) && m.SupersededAt == null && (m.EffectiveTo == null || m.EffectiveTo > now)
                          select new { m.MeasurementId, d.ConnectionConfig }).ToListAsync(ct);
        var res = new Dictionary<Guid, int>();
        foreach (var r in rows)
            if (r.ConnectionConfig?.RootElement is { ValueKind: System.Text.Json.JsonValueKind.Object } o && o.TryGetProperty("pollSeconds", out var p)
                && p.ValueKind == System.Text.Json.JsonValueKind.Number && p.TryGetInt32(out var s) && s > 0) res[r.MeasurementId] = s;
        return res;
    }

    /// <summary>
    /// Chu kỳ dùng để xét ĐỘ MỚI (A1, 16/12/2026) cho MỌI phép đo được hỏi: thiết bị đang nối → tần suất quan trắc của dự án → 300 s.
    /// Khác <see cref="PollSecondsAsync"/> (chỉ thiết bị thật, dùng chọn số đo tại mốc).
    /// </summary>
    public static async Task<Dictionary<Guid, int>> CycleSecondsAsync(AitoDbContext db, IReadOnlyCollection<Guid> measurements, DateTimeOffset now, CancellationToken ct)
    {
        if (measurements.Count == 0) return [];
        var device = await PollSecondsAsync(db, measurements, now, ct);
        var ids = measurements.ToList();
        var project = await (from m in db.Measurements.AsNoTracking()
                             join p in db.Projects.AsNoTracking() on m.ProjectId equals p.ProjectId
                             where ids.Contains(m.MeasurementId)
                             select new { m.MeasurementId, p.MeasureIntervalSeconds }).ToListAsync(ct);
        var res = new Dictionary<Guid, int>();
        foreach (var id in ids)
            res[id] = Domain.Alarms.DataFreshness.CycleSeconds(device.TryGetValue(id, out var d) ? d : null,
                project.FirstOrDefault(x => x.MeasurementId == id)?.MeasureIntervalSeconds);
        return res;
    }

    public static async Task<Dictionary<Guid, MarkSpec>> ForAsync(AitoDbContext db, IReadOnlyCollection<Guid> measurements, DateTimeOffset now, CancellationToken ct)
    {
        var polls = await PollSecondsAsync(db, measurements, now, ct);
        if (polls.Count == 0) return [];
        var ids = polls.Keys.ToList();
        var tzs = await (from m in db.Measurements.AsNoTracking()
                         join p in db.Projects.AsNoTracking() on m.ProjectId equals p.ProjectId
                         where ids.Contains(m.MeasurementId)
                         select new { m.MeasurementId, p.Timezone }).ToListAsync(ct);
        var res = new Dictionary<Guid, MarkSpec>();
        foreach (var t in tzs)
            if (TimeZoneInfo.TryFindSystemTimeZoneById(t.Timezone, out var z)) res[t.MeasurementId] = new MarkSpec(polls[t.MeasurementId], z);
        return res;
    }

    public static async Task<MarkSpec?> ForAsync(AitoDbContext db, Guid measurement, DateTimeOffset now, CancellationToken ct) =>
        (await ForAsync(db, [measurement], now, ct)).GetValueOrDefault(measurement);
}
