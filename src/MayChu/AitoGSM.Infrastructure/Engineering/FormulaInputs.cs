using System.Text.Json;
using AitoGSM.Domain.Engineering;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Infrastructure.Engineering;

/// <summary>
/// QM-12: các phép đo ĐẦU VÀO (số đo gốc) của một phép đo kết quả kỹ thuật – chính (tần số/mA/V/Ω), nhiệt độ, khí áp, dây phụ – gom qua MỌI phiên bản
/// công thức của phép đo đó (kết quả cũ có thể tính bằng phiên bản cũ). Dùng để đọc số đo gốc theo khóa sắp xếp ClickHouse thay vì lọc theo mã mẫu.
/// </summary>
public static class FormulaInputs
{
    public static IEnumerable<Guid> Of(Guid frequency, Guid? temperature, FormulaParameters? p)
    {
        var set = new List<Guid> { frequency };
        void Add(Guid? g) { if (g is { } x && x != Guid.Empty && !set.Contains(x)) set.Add(x); }
        Add(temperature);
        Add(p?.BarometerMeasurementId);
        foreach (var e in p?.Extras ?? []) { Add(e.FrequencyMeasurementId); Add(e.TemperatureMeasurementId); }
        return set;
    }

    public static async Task<IReadOnlyList<Guid>> MeasurementsAsync(AitoDbContext db, Guid outputMeasurementId, CancellationToken ct)
    {
        var fs = await db.Formulas.AsNoTracking().Where(f => f.OutputMeasurementId == outputMeasurementId)
            .Select(f => new { f.FrequencyMeasurementId, f.TemperatureMeasurementId, f.Parameters }).ToListAsync(ct);
        var all = new HashSet<Guid>();
        foreach (var f in fs)
        {
            FormulaParameters? p = null;
            try { p = JsonSerializer.Deserialize<FormulaParameters>(f.Parameters.RootElement.GetRawText(), EngineeringService.ParamJson); }
            catch (JsonException) { /* tham số hỏng – vẫn còn đầu vào chính + nhiệt độ */ }
            all.UnionWith(Of(f.FrequencyMeasurementId, f.TemperatureMeasurementId, p));
        }
        return all.ToList();
    }
}
