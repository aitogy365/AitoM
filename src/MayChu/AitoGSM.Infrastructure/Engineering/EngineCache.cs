using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Infrastructure.Engineering;

/// <summary>
/// QM-09: danh mục đơn vị, đơn vị chuẩn của phép đo, hiệu chuẩn / zero / vị trí chiều sâu ĐÃ DUYỆT nạp MỘT lần cho cả lượt tính (trước: mỗi công thức nạp lại
/// toàn bộ bảng đơn vị + 4–6 truy vấn). Chỉ đọc (AsNoTracking); lọc theo phần tử đo / hiệu lực vẫn làm tại chỗ dùng như trước.
/// </summary>
internal sealed class EngineCache
{
    private readonly Dictionary<Guid, string> _measurementUnits;
    private readonly Dictionary<Guid, List<CalibrationVersion>> _cals;
    private readonly Dictionary<Guid, List<ZeroReadingVersion>> _zeros;
    private readonly Dictionary<Guid, List<DepthPosition>> _depths;

    public Dictionary<string, Unit> Units { get; }

    private EngineCache(Dictionary<string, Unit> units, Dictionary<Guid, string> measurementUnits, Dictionary<Guid, List<CalibrationVersion>> cals,
        Dictionary<Guid, List<ZeroReadingVersion>> zeros, Dictionary<Guid, List<DepthPosition>> depths)
    {
        Units = units; _measurementUnits = measurementUnits; _cals = cals; _zeros = zeros; _depths = depths;
    }

    public static async Task<EngineCache> LoadAsync(AitoDbContext db, IReadOnlyCollection<FormulaVersion> formulas, CancellationToken ct)
    {
        var sensors = formulas.Select(f => f.SensorId).Distinct().ToList();
        var mids = formulas.SelectMany(f => new[] { f.OutputMeasurementId, f.FrequencyMeasurementId }).Distinct().ToList();
        var units = await db.Units.AsNoTracking().ToDictionaryAsync(u => u.Code, ct);
        var mu = await (from m in db.Measurements.AsNoTracking()
                        join qd in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals qd.QuantityId
                        where mids.Contains(m.MeasurementId)
                        select new { m.MeasurementId, qd.CanonicalUnit }).ToDictionaryAsync(x => x.MeasurementId, x => x.CanonicalUnit, ct);
        var cals = (await db.CalibrationVersions.AsNoTracking().Where(c => sensors.Contains(c.SensorId) && c.Status == ApprovalStatuses.Approved && c.SupersededAt == null)
            .ToListAsync(ct)).GroupBy(c => c.SensorId).ToDictionary(g => g.Key, g => g.ToList());
        var zeros = (await db.ZeroReadings.AsNoTracking().Where(z => sensors.Contains(z.SensorId) && z.Status == ApprovalStatuses.Approved && z.SupersededAt == null)
            .ToListAsync(ct)).GroupBy(z => z.SensorId).ToDictionary(g => g.Key, g => g.ToList());
        var depths = (await db.DepthPositions.AsNoTracking().Where(x => sensors.Contains(x.SensorId) && x.Status == ApprovalStatuses.Approved && x.SupersededAt == null
            && x.TipElevationM != null && x.VerticalDatum != null).ToListAsync(ct)).GroupBy(x => x.SensorId).ToDictionary(g => g.Key, g => g.ToList());
        return new EngineCache(units, mu, cals, zeros, depths);
    }

    /// <summary>Đơn vị chuẩn của phép đo; phép đo ngoài tập nạp sẵn (khí áp kế…) hỏi CSDL một lần rồi nhớ. Phép đo không tồn tại → lỗi như trước (SingleAsync).</summary>
    public async Task<string> UnitOfAsync(AitoDbContext db, Guid measurementId, CancellationToken ct)
    {
        if (_measurementUnits.TryGetValue(measurementId, out var u)) return u;
        u = await (from m in db.Measurements.AsNoTracking()
                   join qd in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals qd.QuantityId
                   where m.MeasurementId == measurementId
                   select qd.CanonicalUnit).SingleAsync(ct);
        _measurementUnits[measurementId] = u;
        return u;
    }

    public IEnumerable<CalibrationVersion> Calibrations(Guid sensor) => _cals.TryGetValue(sensor, out var l) ? l : [];
    public IEnumerable<ZeroReadingVersion> Zeros(Guid sensor) => _zeros.TryGetValue(sensor, out var l) ? l : [];
    public IEnumerable<DepthPosition> Depths(Guid sensor) => _depths.TryGetValue(sensor, out var l) ? l : [];
}
