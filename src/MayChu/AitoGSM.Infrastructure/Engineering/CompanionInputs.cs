using AitoGSM.Domain.Engineering;
using AitoGSM.Infrastructure.TimeSeries;

namespace AitoGSM.Infrastructure.Engineering;

/// <summary>
/// GL-SP (sự cố VPS 20/12/2026): tần số và đầu vào ĐI KÈM của cùng một thời điểm đo (nhiệt độ khi bù nhiệt, khí áp khi cảm biến kín, các dây phụ) có thể về
/// hai lô khác nhau (máy thu thập cắt lô 500 mẫu giữa một bản tin). Lõi tính CHỜ đầu vào đi kèm tới <see cref="EngineeringService.CompanionWait"/> rồi mới tính;
/// quá hạn vẫn thiếu → tính như cũ (UNAVAILABLE có lý do – thiếu thật). Không tự gán nhiệt độ (REQ-ENG-010).
/// </summary>
public static class CompanionInputs
{
    /// <summary>Phép đo đi kèm BẮT BUỘC để công thức cho kết quả đúng.</summary>
    public static List<Guid> Needed(FormulaParameters p, Guid? temperatureMeasurementId)
    {
        var l = new List<Guid>();
        if (p.TemperatureCorrection && temperatureMeasurementId is { } t) l.Add(t);
        if ((p.BarometricMode ?? BarometricModes.None) == BarometricModes.UnventedDelta && p.BarometerMeasurementId is { } b) l.Add(b);
        foreach (var e in p.Extras ?? [])
        {
            l.Add(e.FrequencyMeasurementId);
            if (p.TemperatureCorrection && e.TemperatureMeasurementId is { } et) l.Add(et);
        }
        return l;
    }

    /// <summary>
    /// Tách số đo sẵn sàng tính (đủ đầu vào đi kèm, hoặc đã chờ quá hạn) và số đo còn chờ. <paramref name="have"/>: mỗi phép đo đi kèm → các thời điểm đã có số.
    /// HoldFrom = persisted_at nhỏ nhất của số đo còn chờ (watermark không được vượt qua).
    /// </summary>
    public static (List<EngineInputRow> Ready, DateTime? HoldFrom) Split(IReadOnlyList<EngineInputRow> rows, IReadOnlyList<HashSet<DateTime>> have, DateTimeOffset waitedBefore)
    {
        var ready = new List<EngineInputRow>(rows.Count); DateTime? hold = null;
        var cutoff = waitedBefore.UtcDateTime;
        foreach (var r in rows)
        {
            if (have.All(h => h.Contains(r.MeasuredAt)) || r.PersistedAt <= cutoff) { ready.Add(r); continue; }
            if (hold is not { } h0 || r.PersistedAt < h0) hold = r.PersistedAt;
        }
        return (ready, hold);
    }
}
