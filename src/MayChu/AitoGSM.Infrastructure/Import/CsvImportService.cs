using AitoGSM.Contracts.Ingestion;
using AitoGSM.Domain.Import;
using AitoGSM.Infrastructure.Forecast;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Infrastructure.Import;

/// <summary>Phép đo nhận được số từ tệp (đầu vào thô – không nhập thẳng giá trị kỹ thuật do bộ tính sinh ra).</summary>
public sealed record CsvTarget(Guid MeasurementId, string Code, string Label, string Unit, string? PointCode, string? PointName);

public sealed record CsvPreview(CsvParsed Parsed, IReadOnlyList<CsvTarget> Targets, IReadOnlyDictionary<string, Guid> Suggested);

public sealed record CsvImportResult(int Readings, int Accepted, int Rejected, int Batches, IReadOnlyList<string> Problems, DateTimeOffset? From, DateTimeOffset? To);

/// <summary>
/// Nhập tệp CSV / TOA5 / số đo tay trên web (Kiến trúc R01 tầng ⓪, chủ dự án 15/12/2026: "CSV tải dữ liệu trên web").
/// Đi qua ĐÚNG cổng tiếp nhận chuẩn (ManualEntryService → IngestionService): mã mẫu tất định theo phép đo + thời điểm → nhập lại cùng tệp không trùng;
/// chia lô 2 000 số; chỉ phần đạt được nhập, dòng lỗi báo theo số dòng. Tệp datalogger (TOA5 / dạng ngang) gắn chất lượng thời điểm SOURCE_CLOCK,
/// số đo tay (dạng dọc) gắn MANUAL_RECORDED.
/// </summary>
public sealed class CsvImportService(AitoDbContext db, ManualEntryService manual)
{
    public const int BatchSize = 2000;
    public const int MaxReadings = 2_000_000;

    public async Task<IReadOnlyList<CsvTarget>> TargetsAsync(Guid projectId, CancellationToken ct)
    {
        var roles = await Setup.SensorRoleMap.LoadAsync(db, projectId, ct);
        var list = await (from m in db.Measurements.AsNoTracking()
                          join q in db.QuantityDefinitions.AsNoTracking() on m.QuantityId equals q.QuantityId
                          join p in db.MonitoringPoints.AsNoTracking() on m.PointId equals p.PointId into pj
                          from p in pj.DefaultIfEmpty()
                          where m.ProjectId == projectId
                          orderby p.Code, m.Code
                          select new { m.MeasurementId, m.Code, Q = q.Code, q.CanonicalUnit, PCode = p == null ? null : p.Code, PName = p == null ? null : p.Name }).ToListAsync(ct);
        return list.Where(x => roles.RoleOf(x.MeasurementId) != Setup.SensorRoleMap.Output)
            .Select(x => new CsvTarget(x.MeasurementId, x.Code, $"{x.PName ?? x.PCode ?? x.Code} · {x.Q} ({x.CanonicalUnit})", x.CanonicalUnit, x.PCode, x.PName)).ToList();
    }

    public async Task<CsvPreview> PreviewAsync(Guid projectId, string text, TimeZoneInfo tz, string? dateOrder, CancellationToken ct)
    {
        var parsed = CsvTable.Parse(text, tz, dateOrder);
        var targets = await TargetsAsync(projectId, ct);
        var keys = parsed.Format == "LONG" ? parsed.Sensors.ToList() : parsed.Columns.Select(c => c.Index.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
        var names = parsed.Format == "LONG" ? parsed.Sensors.ToList() : parsed.Columns.Select(c => c.Name).ToList();
        var units = parsed.Format == "LONG" ? names.Select(_ => (string?)null).ToList() : parsed.Columns.Select(c => c.Unit).ToList();
        var suggested = new Dictionary<string, Guid>(StringComparer.Ordinal);
        for (var i = 0; i < keys.Count; i++)
            if (Suggest(names[i], units[i], targets) is { } t) suggested[keys[i]] = t.MeasurementId;
        return new(parsed, targets, suggested);
    }

    /// <summary>Ghép tên cột / tên cảm biến với phép đo: trùng mã phép đo, mã/tên điểm; ưu tiên cùng đơn vị (Hz ↔ tần số, °C ↔ nhiệt độ).</summary>
    public static CsvTarget? Suggest(string name, string? unit, IReadOnlyList<CsvTarget> targets)
    {
        static string N(string? s) => new((s ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        var n = N(name);
        if (n.Length < 2) return null;
        var hits = targets.Where(t => N(t.Code) == n || (t.PointCode is { } pc && N(pc).Length >= 2 && n.Contains(N(pc), StringComparison.Ordinal))
                                      || (t.PointName is { } pn && N(pn).Length >= 3 && n.Contains(N(pn), StringComparison.Ordinal))).ToList();
        if (hits.Count <= 1) return hits.FirstOrDefault();
        // cách viết đơn vị hay gặp: Deg C / degC / oC / °C → c; Hz
        static string UnitKey(string? s) => N(s) switch { "c" or "degc" or "oc" or "degreesc" or "celsius" => "c", var x => x };
        var u = UnitKey(unit) is { Length: > 0 } nu ? nu : n.EndsWith("hz", StringComparison.Ordinal) ? "hz" : n.EndsWith('t') || n.Contains("temp", StringComparison.Ordinal) || n.Contains("nhiet", StringComparison.Ordinal) ? "c" : "";
        var byUnit = hits.Where(t => u.Length > 0 && UnitKey(t.Unit) == u).ToList();
        return byUnit.Count == 1 ? byUnit[0] : null;
    }

    /// <summary>Nhập: <paramref name="mapping"/> khóa = chỉ số cột (dạng ngang/TOA5) hoặc tên cảm biến (dạng dọc) → phép đo đích.</summary>
    public async Task<CsvImportResult> CommitAsync(Guid projectId, string text, TimeZoneInfo tz, string? dateOrder, IReadOnlyDictionary<string, Guid> mapping,
        string actor, CancellationToken ct)
    {
        var parsed = CsvTable.Parse(text, tz, dateOrder);
        var targets = (await TargetsAsync(projectId, ct)).ToDictionary(t => t.MeasurementId);
        var problems = parsed.Errors.Select(e => $"Dòng {e.Line}: {e.Message}").ToList();
        foreach (var (k, m) in mapping)
            if (!targets.ContainsKey(m)) throw new InvalidOperationException($"Cột/cảm biến \"{k}\": phép đo không thuộc dự án hoặc là giá trị kỹ thuật (không nhập trực tiếp).");
        var readings = new List<ManualReading>();
        foreach (var r in parsed.Rows)
        {
            if (parsed.Format == "LONG")
            {
                if (r.Sensor is { } s && mapping.TryGetValue(s, out var m) && r.Value is { } v) readings.Add(new(m, r.Time, v, r.Unit ?? targets[m].Unit));
            }
            else
                foreach (var (col, v) in r.Values)
                    if (mapping.TryGetValue(col.ToString(System.Globalization.CultureInfo.InvariantCulture), out var m))
                        readings.Add(new(m, r.Time, v, UnitFor(parsed, col) ?? targets[m].Unit));
        }
        if (readings.Count > MaxReadings) throw new InvalidOperationException($"Tệp có {readings.Count:N0} số – tối đa {MaxReadings:N0} số mỗi lần; tách tệp theo năm.");
        // trùng phép đo + thời điểm trong cùng tệp → giữ dòng sau cùng (sổ đo sửa tay thường ghi đè phía dưới)
        readings = readings.GroupBy(r => (r.MeasurementId, r.MeasuredAt.UtcTicks)).Select(g => g.Last()).OrderBy(r => r.MeasuredAt).ToList();
        var quality = parsed.Format == "LONG" ? SourceTimestampQualities.ManualRecorded : SourceTimestampQualities.SourceClock;
        int acc = 0, rej = 0, batches = 0;
        foreach (var chunk in readings.Chunk(BatchSize))
        {
            var res = await manual.CommitAsync(projectId, chunk, actor, ct, timestampQuality: quality);
            acc += res.Accepted; rej += res.Rejected; batches++;
            problems.AddRange(res.Problems.Take(50));
        }
        return new(readings.Count, acc, rej, batches, problems.Take(300).ToList(), readings.FirstOrDefault()?.MeasuredAt, readings.LastOrDefault()?.MeasuredAt);
    }

    /// <summary>Đơn vị ghi trong tệp (TOA5 dòng 3 / "Tên (kPa)") – chuẩn hóa vài cách viết hay gặp; không có → đơn vị của phép đo.</summary>
    private static string? UnitFor(CsvParsed p, int col)
    {
        var u = p.Columns.FirstOrDefault(c => c.Index == col)?.Unit;
        return u?.Trim() switch
        {
            null or "" => null,
            "Deg C" or "DegC" or "deg C" or "oC" or "C" => "°C",
            "hz" or "HZ" => "Hz",
            var x => x,
        };
    }
}
