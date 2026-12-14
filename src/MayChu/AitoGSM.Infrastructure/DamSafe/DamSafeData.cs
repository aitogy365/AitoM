using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AitoMonitoring.Domain.Forecast;
using AitoMonitoring.Infrastructure.Analytics;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Infrastructure.DamSafe;

/// <summary>Chuỗi đã qua Cổng QA, đổi về đơn vị tính của vai trò. Last = lần đo hợp lệ cuối; Quality = ACCEPTED / MISSING / STALE / REVIEW_REQUIRED.</summary>
public sealed record DamSeries(Guid MeasurementId, string Code, string? PointCode, string? PointName, Guid? PointId, string Role, string Unit, List<ObsPoint> Points,
    DateTimeOffset? Last, string Quality, string Fingerprint, string? Note);

/// <summary>Đọc dữ liệu AitoMonitoring cho phân hệ an toàn đập – KHÔNG sửa số liệu gốc (R09 §V). Chỉ số đo qua Cổng QA được dùng.</summary>
public sealed class DamSafeData(AitoDbContext db, AnalyticsService analytics, TimeProvider clock)
{
    public async Task<(StructureProfile Dam, DamConfig? Row, DamSafeConfig Config)> DamAsync(Guid projectId, Guid damId, CancellationToken ct)
    {
        var dam = await db.StructureProfiles.AsNoTracking().FirstOrDefaultAsync(s => s.ProjectId == projectId && s.StructureId == damId && s.SupersededAt == null, ct)
            ?? throw new DamSafeException("NOT_FOUND", "Không tìm thấy đập trong dự án.");
        if (!dam.Kind.StartsWith("DAM_", StringComparison.Ordinal)) throw new DamSafeException("NOT_DAM", "Công trình không phải đập.");
        var row = await db.DamConfigs.AsNoTracking().FirstOrDefaultAsync(c => c.DamId == damId && c.SupersededAt == null, ct);
        var cfg = row is null ? new DamSafeConfig { DamType = dam.Kind } : JsonSerializer.Deserialize<DamSafeConfig>(row.Config.RootElement.GetRawText(), DamSafeConfig.Json)! with { DamType = dam.Kind };
        return (dam, row, cfg);
    }

    public async Task<List<StructureProfile>> DamsAsync(Guid projectId, CancellationToken ct) =>
        await db.StructureProfiles.AsNoTracking().Where(s => s.ProjectId == projectId && s.SupersededAt == null && s.Kind.StartsWith("DAM_")).OrderBy(s => s.Name).ToListAsync(ct);

    public async Task<DamSeries> SeriesAsync(Guid projectId, InstrumentBinding b, DateTimeOffset from, DateTimeOffset to, double staleHours, CancellationToken ct)
    {
        var m = await (from x in db.Measurements.AsNoTracking()
                       join p in db.MonitoringPoints.AsNoTracking() on x.PointId equals p.PointId into pj
                       from p in pj.DefaultIfEmpty()
                       where x.MeasurementId == b.MeasurementId && x.ProjectId == projectId
                       select new { x.Code, PointCode = p != null ? p.Code : null, PointName = p != null ? p.Name : null, x.PointId }).FirstOrDefaultAsync(ct);
        var target = DamRoles.Unit(b.Role);
        if (m is null) return new(b.MeasurementId, "?", null, null, null, b.Role, target, [], null, "MISSING", "", "Phép đo không thuộc dự án / đã xóa");
        var cutoff = clock.GetUtcNow();
        var (pts, unit, _, _, _) = await analytics.SeriesAsync(projectId, b.MeasurementId, from, to < cutoff ? to : cutoff, cutoff, new AnalysisParams(), ct);
        var conv = await ConverterAsync(unit, target, b.Role, ct);
        var outp = pts.Where(p => p.Included && p.Value is { } v && double.IsFinite(v)).OrderBy(p => p.MeasuredAt)
            .Select(p => new ObsPoint(p.MeasuredAt, conv.F(p.Value!.Value))).ToList();
        var last = outp.Count > 0 ? outp[^1].T : (DateTimeOffset?)null;
        var rejected = pts.Count(p => !p.Included);
        var quality = outp.Count == 0 ? "MISSING" : (cutoff - last!.Value).TotalHours > staleHours ? "STALE" : rejected > pts.Count / 2 ? "REVIEW_REQUIRED" : "ACCEPTED";
        var fp = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", outp.Select(o => $"{o.T.UtcTicks}|{o.V:R}")) + "|" + conv.Unit)));
        return new(b.MeasurementId, m.Code, m.PointCode, m.PointName, m.PointId, b.Role, conv.Unit, outp, last, quality, fp,
            conv.Note ?? (rejected > 0 ? $"{rejected} số đo bị Cổng QA loại (không dùng)" : null));
    }

    private async Task<(Func<double, double> F, string Unit, string? Note)> ConverterAsync(string from, string to, string role, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(to) || from == to) return (x => x, from, null);
        var units = await db.Units.AsNoTracking().Where(u => u.Code == from || u.Code == to).ToListAsync(ct);
        var src = units.FirstOrDefault(u => u.Code == from); var dst = units.FirstOrDefault(u => u.Code == to);
        if (src is null || dst is null) return (x => x, from, $"Không có quy đổi {from} → {to} – giữ đơn vị gốc");
        if (src.Dimension == dst.Dimension) return (x => (x * src.ToSiFactor + src.ToSiOffset - dst.ToSiOffset) / dst.ToSiFactor, to, null);
        // piezometer khai báo theo cột nước (m) → áp lực dư kPa = γw·h (γw = 9,81 kN/m³)
        if (role is DamRoles.Piezometer or DamRoles.DrainPiezometer && src.Dimension == "length" && dst.Dimension == "pressure")
            return (x => 9.81 * (x * src.ToSiFactor + src.ToSiOffset) / (dst.ToSiFactor / 1000.0) / 1000.0, to, "Quy đổi cột nước → áp lực bằng γw = 9,81 kN/m³");
        return (x => x, from, $"Khác thứ nguyên {from} ≠ {to} – giữ đơn vị gốc, kiểm tra gán vai trò");
    }

    /// <summary>Thời điểm đổi mốc / thay cảm biến gần nhất của phép đo (để không nối chuỗi xuyên điểm gián đoạn – R07.1 T05, R07.2 T08, R07.3 T07).</summary>
    public async Task<DateTimeOffset?> SegmentStartAsync(Guid measurementId, Guid? pointId, CancellationToken ct)
    {
        var bl = await db.Baselines.AsNoTracking().Where(b => b.MeasurementId == measurementId && b.SupersededAt == null && b.EffectiveTo == null)
            .OrderByDescending(b => b.EffectiveFrom).Select(b => (DateTimeOffset?)b.EffectiveFrom).FirstOrDefaultAsync(ct);
        DateTimeOffset? inst = null;
        if (pointId is { } pid)
        {
            var list = await db.InstallationVersions.AsNoTracking().Where(i => i.PointId == pid && i.SupersededAt == null).OrderBy(i => i.EffectiveFrom).ToListAsync(ct);
            // chỉ tính là gián đoạn khi ĐỔI serial cảm biến (lần lắp đầu không phải gián đoạn)
            for (var i = 1; i < list.Count; i++) if (list[i].SensorId != list[i - 1].SensorId) inst = list[i].EffectiveFrom;
        }
        // baseline đầu tiên không phải gián đoạn: chỉ khi có ≥ 2 phiên bản
        var nBl = await db.Baselines.AsNoTracking().CountAsync(b => b.MeasurementId == measurementId && b.SupersededAt == null, ct);
        var blBreak = nBl >= 2 ? bl : null;
        return new[] { blBreak, inst }.Where(x => x is not null).DefaultIfEmpty(null).Max();
    }

    /// <summary>Khóa độc lập mặc định = datalogger đang nối phép đo (nguồn lỗi chung).</summary>
    public async Task<string> IndependenceKeyAsync(InstrumentBinding b, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(b.IndependenceKey)) return b.IndependenceKey!;
        var logger = await (from mv in db.SourceMappingVersions.AsNoTracking()
                            join ch in db.PhysicalChannels.AsNoTracking() on mv.ChannelId equals ch.ChannelId
                            where mv.MeasurementId == b.MeasurementId && mv.EffectiveTo == null
                            select (Guid?)ch.DataloggerId).FirstOrDefaultAsync(ct);
        return logger?.ToString() ?? b.MeasurementId.ToString();
    }

    public static string Hash(object o) => Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(o, DamSafeConfig.Json)));
}

public sealed class DamSafeException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
