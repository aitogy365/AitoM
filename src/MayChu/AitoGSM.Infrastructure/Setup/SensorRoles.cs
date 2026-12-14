using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.Infrastructure.Setup;

/// <summary>
/// Vai của từng chuỗi số liệu khi hiển thị theo cảm biến (QĐ 24/11/2026): người xem thấy GIÁ TRỊ KỸ THUẬT của cảm biến (kPa, mm, °…);
/// số đọc thô ĐẦU VÀO của công thức (Hz, mA, V) ẩn phía sau; nhiệt độ đi kèm cảm biến dây rung vẫn hiện để tham khảo.
/// Chuỗi không thuộc công thức nào (khai báo cũ) giữ nguyên như trước.
/// </summary>
public sealed record SensorRoleMap(IReadOnlySet<Guid> Outputs, IReadOnlySet<Guid> HiddenInputs, IReadOnlyDictionary<Guid, Guid> PrimaryOf)
{
    public const string Output = "OUTPUT", Input = "INPUT", Raw = "RAW";
    public string RoleOf(Guid measurementId) => Outputs.Contains(measurementId) ? Output : HiddenInputs.Contains(measurementId) ? Input : Raw;
    public bool Visible(Guid measurementId) => !HiddenInputs.Contains(measurementId) || Outputs.Contains(measurementId);

    public static async Task<SensorRoleMap> LoadAsync(AitoDbContext db, Guid projectId, CancellationToken ct)
    {
        var f = await db.Formulas.AsNoTracking().Where(x => x.ProjectId == projectId && x.Status == ApprovalStatuses.Approved && x.SupersededAt == null)
            .OrderByDescending(x => x.EffectiveFrom).Select(x => new { x.OutputMeasurementId, x.FrequencyMeasurementId }).ToListAsync(ct);
        var primary = new Dictionary<Guid, Guid>();
        foreach (var x in f) primary.TryAdd(x.OutputMeasurementId, x.FrequencyMeasurementId); // bản hiệu lực mới nhất
        return new SensorRoleMap(f.Select(x => x.OutputMeasurementId).ToHashSet(), f.Select(x => x.FrequencyMeasurementId).ToHashSet(), primary);
    }
}
