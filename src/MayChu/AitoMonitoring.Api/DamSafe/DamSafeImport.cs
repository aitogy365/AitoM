using System.Text.Json;
using System.Text.Json.Nodes;
using AitoMonitoring.Api.ThietLap;
using AitoMonitoring.Infrastructure.DamSafe;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Api.DamSafe;

/// <summary>Nhập hồ sơ Dam Safe kèm gói dự án (bộ thử nghiệm – QĐ Q7 30/11/2026): tạo hồ sơ đập (fc.structure_profile) + cấu hình phiên bản 1.</summary>
public static class DamSafeImport
{
    public static async Task RunAsync(AitoDbContext db, Guid projectId, ImportDamSafe d, string actor, DateTimeOffset now, CancellationToken ct)
    {
        var damId = Guid.CreateVersion7();
        db.StructureProfiles.Add(new StructureProfile { VersionId = Guid.CreateVersion7(), StructureId = damId, ProjectId = projectId, Kind = d.Kind, Name = d.Name,
            VerticalDatum = d.VerticalDatum, Params = JsonDocument.Parse("{}"), RecordedAt = now, CreatedBy = actor, ChangeReason = "Nhập bộ thử nghiệm Dam Safe" });
        // phép đo KẾT QUẢ KỸ THUẬT của từng điểm (đầu ra công thức) theo tên điểm
        var outs = await (from f in db.Formulas.AsNoTracking()
                          join m in db.Measurements.AsNoTracking() on f.OutputMeasurementId equals m.MeasurementId
                          join p in db.MonitoringPoints.AsNoTracking() on m.PointId equals p.PointId
                          where p.ProjectId == projectId && f.SupersededAt == null
                          select new { p.Name, m.MeasurementId }).ToListAsync(ct);
        var byName = outs.GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.First().MeasurementId);
        var cfg = JsonNode.Parse(d.Config.GetRawText())!.AsObject();
        var inst = new JsonArray(); var miss = new List<string>();
        foreach (var n in cfg["instruments"]?.AsArray() ?? [])
        {
            var o = n!.AsObject().DeepClone().AsObject();
            var name = o["sensor"]?.GetValue<string>();
            if (name is null || !byName.TryGetValue(name, out var mid)) { miss.Add(name ?? "?"); continue; }
            o.Remove("sensor"); o["measurementId"] = mid.ToString();
            if (o["paired"]?.GetValue<string>() is { } pn) { o.Remove("paired"); if (byName.TryGetValue(pn, out var pm)) o["pairedMeasurementId"] = pm.ToString(); }
            inst.Add(o);
        }
        cfg["instruments"] = inst;
        var config = JsonSerializer.Deserialize<DamSafeConfig>(cfg.ToJsonString(), DamSafeConfig.Json)! with { DamType = d.Kind };
        db.DamConfigs.Add(new DamConfig { ConfigId = Guid.CreateVersion7(), ProjectId = projectId, DamId = damId, Revision = 1,
            Config = JsonSerializer.SerializeToDocument(config, DamSafeConfig.Json), RecordedAt = now, CreatedBy = actor, ChangeReason = "Nhập bộ thử nghiệm Dam Safe" });
        await db.SaveChangesAsync(ct);
        if (miss.Count > 0) Console.Error.WriteLine("Dam Safe: không thấy kết quả kỹ thuật của " + string.Join(", ", miss));
    }
}
