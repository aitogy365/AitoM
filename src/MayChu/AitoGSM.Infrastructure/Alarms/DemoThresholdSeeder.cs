using System.Text.Json;
using AitoGSM.Domain.Alarms;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Infrastructure.Alarms;

/// <summary>
/// WEB-17 (chủ dự án 21/12/2026: «cài ngưỡng cảnh báo để có nhiều trạng thái khác nhau ở nhiều cảm biến của dự án» giả lập).
/// Cài ngưỡng MẪU Vàng / Cam / Đỏ (DemoThresholdPlan) cho cảm biến chính của dự án giả lập – CHỈ dự án mã «GIALAP…». Không ghi đè cảm biến
/// đã có ngưỡng (chạy lại không đổi gì), không đụng số liệu đo. Quy tắc có hiệu lực ngay, căn cứ ghi rõ «ngưỡng mẫu», có nhật ký.
/// </summary>
public static class DemoThresholdSeeder
{
    public const string Actor = "nguong-mau-cli";
    public const string Source = "WEB-17 – ngưỡng MẪU cho dự án giả lập (demo), không phải ngưỡng thiết kế";

    /// <summary>Đại lượng số đọc gốc / phụ – không cài ngưỡng (cảnh báo theo đại lượng kỹ thuật chính).</summary>
    private static readonly HashSet<string> BoQua = ["temperature", "frequency", "resistance"];

    public sealed record Result(int Created, int Skipped, IReadOnlyDictionary<string, int> ByCategory);

    public sealed record Target(Guid MeasurementId, string Code, string Unit, bool Engineering);

    /// <summary>Lõi ghi CSDL (test tích hợp được): range = khoảng [min, max] gần đây của cảm biến (null = chưa có số liệu → bỏ qua).</summary>
    public static async Task<Result> ApplyAsync(AitoDbContext db, AccessService svc, string projectCode,
        Func<Guid, Target, Task<(double Min, double Max)?>> range, CancellationToken ct)
    {
        if (!DemoThresholdPlan.IsSimulatedProject(projectCode))
            throw new InvalidOperationException($"Chỉ cài ngưỡng mẫu cho dự án giả lập (mã bắt đầu «GIALAP») – «{projectCode}» bị từ chối.");
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Code == projectCode, ct)
            ?? throw new InvalidOperationException($"Không có dự án mã «{projectCode}».");
        var now = DateTimeOffset.UtcNow;
        var outputs = (await db.Formulas.AsNoTracking().Where(f => f.Status == ApprovalStatuses.Approved)
            .Select(f => f.OutputMeasurementId).ToListAsync(ct)).ToHashSet();
        var meas = await (from m in db.Measurements.AsNoTracking()
                          join qd in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals qd.QuantityId
                          where m.ProjectId == project.ProjectId
                          orderby m.Code
                          select new { m.MeasurementId, m.Code, qd.CanonicalUnit, qd.Dimension }).ToListAsync(ct);
        var hasRule = (await db.ThresholdRules.AsNoTracking()
            .Where(r => r.ProjectId == project.ProjectId && (r.Status == AlarmRuleStatuses.Active || r.Status == AlarmRuleStatuses.Pending || r.Status == AlarmRuleStatuses.Draft))
            .Select(r => r.MeasurementId).ToListAsync(ct)).ToHashSet();
        var states = (await db.AlarmStates.AsNoTracking().Where(s => s.ProjectId == project.ProjectId).Select(s => s.MeasurementId).ToListAsync(ct)).ToHashSet();

        int created = 0, skipped = 0;
        var byCat = new Dictionary<string, int>();
        foreach (var m in meas)
        {
            if (BoQua.Contains(m.Dimension) || hasRule.Contains(m.MeasurementId)) { skipped++; continue; }
            var cat = DemoThresholdPlan.Category(m.Code);
            byCat[cat] = byCat.GetValueOrDefault(cat) + 1;
            if (cat == DemoThresholdPlan.None) continue;
            if (await range(project.ProjectId, new Target(m.MeasurementId, m.Code, m.CanonicalUnit, outputs.Contains(m.MeasurementId))) is not { } rg)
            { skipped++; byCat[cat]--; continue; }
            var levels = DemoThresholdPlan.Levels(cat, rg.Min, rg.Max)!;
            var errors = ThresholdEngine.Validate(m.CanonicalUnit, levels);
            if (errors.Count > 0) throw new InvalidOperationException($"{m.Code}: ngưỡng mẫu không hợp lệ – {string.Join("; ", errors)}");
            var rule = new ThresholdRule
            {
                RuleId = Guid.CreateVersion7(), RuleKey = Guid.CreateVersion7(), Revision = 1, ProjectId = project.ProjectId, MeasurementId = m.MeasurementId,
                Unit = m.CanonicalUnit, Levels = JsonSerializer.SerializeToDocument(levels, AlarmService.Json), SourceDocument = Source,
                Note = $"Mức mẫu {cat}", Status = AlarmRuleStatuses.Active, EffectiveFrom = now, CreatedBy = Actor, CreatedAt = now, ApprovedBy = Actor, ApprovedAt = now,
            };
            db.ThresholdRules.Add(rule);
            if (!states.Contains(m.MeasurementId))
                db.AlarmStates.Add(new AlarmMeasurementState
                {
                    MeasurementId = m.MeasurementId, ProjectId = project.ProjectId, Tracker = JsonSerializer.SerializeToDocument(new EpisodeState(), AlarmService.Json),
                    Watermark = now.AddMinutes(-15), UpdatedAt = now, // đánh giá cả số đo vừa nhận gần đây
                });
            svc.Audit(Actor, "alarm_rule.create", "threshold_rule", rule.RuleId, project.ProjectId, new { m.Code, category = cat, rule.Unit, rule.SourceDocument }, "cli");
            created++;
        }
        await db.SaveChangesAsync(ct);
        return new Result(created, skipped, byCat);
    }
}
