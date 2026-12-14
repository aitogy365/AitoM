using AitoMonitoring.Domain.Tools;

namespace AitoMonitoring.Domain.Forecast;

/// <summary>Một giá trị chuỗi theo thời gian thực (UTC). V = null là THIẾU – không bao giờ coi là 0.</summary>
public sealed record ObsPoint(DateTimeOffset T, double? V);

/// <summary>
/// Hàm nền dùng chung N1 (G1-DOT1/01 §2; EX01, ST01, Asaoka ICD §4). Quy ước: lún dương hướng xuống, mm; cao độ m.
/// </summary>
public static class SettlementMath
{
    /// <summary>s(t) = 1000·[Z(t0) − Z(t)] mm. Z0 phải là mốc tham chiếu ĐÃ DUYỆT (baseline) – không tự lấy lần đo đầu.</summary>
    public static IReadOnlyList<ObsPoint> FromElevation(IReadOnlyList<ObsPoint> elevationM, double z0M)
    {
        if (!double.IsFinite(z0M)) throw new ForecastException(ForecastCodes.InvalidReference, Lx.T("Cao độ mốc tham chiếu không hợp lệ.", "The reference elevation is not valid."));
        return [.. elevationM.Select(p => new ObsPoint(p.T, p.V is { } z && double.IsFinite(z) ? 1000 * (z0M - z) : null))];
    }

    /// <summary>Lún kỳ Δs_k = s(t_k) − s(t_(k−1)) và vận tốc mm/ngày; bỏ qua giá trị thiếu (không nối qua chỗ thiếu bằng 0).</summary>
    public static IReadOnlyList<(DateTimeOffset T, double DeltaMm, double RateMmPerDay)> Increments(IReadOnlyList<ObsPoint> s)
    {
        var x = s.Where(p => p.V is { } v && double.IsFinite(v)).OrderBy(p => p.T).ToList();
        var r = new List<(DateTimeOffset, double, double)>();
        for (var i = 1; i < x.Count; i++)
        {
            var dt = (x[i].T - x[i - 1].T).TotalDays;
            if (dt <= 0) throw new ForecastException(ForecastCodes.DuplicateTime, Lx.T($"Hai lần đo trùng thời điểm {x[i].T:yyyy-MM-dd HH:mm}.", $"Two readings share the time {x[i].T:yyyy-MM-dd HH:mm}."));
            var d = x[i].V!.Value - x[i - 1].V!.Value;
            r.Add((x[i].T, d, d / dt));
        }
        return r;
    }
}

/// <summary>Lỗi đầu vào có mã ổn định (ICD) – dịch vụ đổi thành ProblemDetails, không bao giờ trả "thành công với 0".</summary>
public sealed class ForecastException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
