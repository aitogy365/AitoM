namespace AitoGSM.Domain.Alarms;

// =====================================================================================
// TRẠNG THÁI DỰ ÁN – TÍNH Ở MÁY CHỦ (R04/R02 mục B3 – S1; Báo cáo 16/12 mục A4).
// Trước đây Tổng quan: nhãn = có cảnh báo ? cấp cảnh báo : "Bình thường" → DEMO4 (0/6, 10 ngày) và GIALAP-Z8AI (0/35, 18 ngày,
// 1 mất kết nối) hiện "Bình thường". Không có số liệu ≠ an toàn.
// Thứ tự ưu tiên (R02 B3 + hồ sơ giao diện v3 mục 1.1): Cảnh báo (Đỏ > Cam > Vàng) > Mất kết nối > Mất dữ liệu > Chờ gán cảm biến
// > Chưa cấu hình ngưỡng > Chưa có số liệu > Không vượt ngưỡng.
// GD-v3 1.x (20/12/2026): từ ngữ theo hồ sơ 1.1 – «Mất dữ liệu · 19 ngày», «Chờ gán cảm biến», «Chưa cấu hình ngưỡng», «Không vượt ngưỡng»,
// «Đỏ · 3 vượt ngưỡng». KHÔNG dùng chữ «Bình thường» cho số liệu. Giao diện chỉ hiển thị, không tự suy ra.
// =====================================================================================

public static class ProjectStatus
{
    public const string Alarm = "ALARM";
    public const string Offline = "OFFLINE";
    public const string Stale = "STALE";
    public const string NoData = "NO_DATA";
    /// <summary>Có số thô từ datalogger nhưng chưa gắn cảm biến / chưa ra giá trị kỹ thuật (BC 16/12 B3, R04 D3, hồ sơ giao diện 1.1).</summary>
    public const string AwaitingAssignment = "AWAITING_ASSIGNMENT";
    /// <summary>Có số liệu kỹ thuật nhưng chưa cảm biến nào có ngưỡng đang hiệu lực (hồ sơ giao diện 1.1 – viền nét đứt).</summary>
    public const string NotConfigured = "NOT_CONFIGURED";
    /// <summary>Có số mới, có ngưỡng, không hồ sơ cảnh báo nào mở – nhãn «Không vượt ngưỡng».</summary>
    public const string Normal = "NORMAL";

    /// <summary>Thứ tự hiển thị (nhỏ = nghiêm trọng hơn) – dùng để sắp xếp và lọc "Cần xử lý".</summary>
    public static int Order(string status) => status switch
    {
        Alarm => 0, Offline => 1, Stale => 2, AwaitingAssignment => 3, NotConfigured => 4, NoData => 5, _ => 6,
    };

    /// <summary>Cần người xử lý (lọc "Cần xử lý" ở Tổng quan): mọi trạng thái trừ Không vượt ngưỡng.</summary>
    public static bool NeedsAction(string status) => status != Normal;

    public sealed record Result(string Status, string LabelVi, string LabelEn, int? AlarmRank, string? AlarmLevel);

    /// <summary>Tên cấp tiếng Anh theo mã cấp (nhãn cấp trong CSDL là tiếng Việt).</summary>
    public static string LevelEn(string? levelCode, string? fallback) => levelCode switch
    {
        "RED" => "Red", "ORANGE" => "Orange", "YELLOW" => "Yellow", _ => fallback ?? "Alarm",
    };

    /// <summary>Tuổi số liệu: «19 ngày» · «5 giờ» · «12 phút» (làm tròn xuống) – null khi không biết lần đo cuối.</summary>
    public static (string Vi, string En)? Age(DateTimeOffset? last, DateTimeOffset? now)
    {
        if (last is not { } l || now is not { } n) return null;
        var m = (long)Math.Floor(Math.Max(0, (n - l).TotalMinutes));
        if (m >= 1440) { var d = m / 1440; return ($"{d} ngày", d == 1 ? "1 day" : $"{d} days"); }
        if (m >= 60) { var h = m / 60; return ($"{h} giờ", h == 1 ? "1 hour" : $"{h} hours"); }
        return ($"{m} phút", $"{m} min");
    }

    /// <param name="alarmRank">Cấp cao nhất đang mở (null/0 = không có).</param>
    /// <param name="devicesOffline">Số gateway + máy thu thập mất kết nối.</param>
    /// <param name="sensorsWithData">Số cảm biến đã có ít nhất một số đo.</param>
    /// <param name="sensorsStale">Số cảm biến có số đo nhưng không còn mới (theo <see cref="DataFreshness"/>).</param>
    /// <param name="unassignedChannels">Số kênh có số thô nhưng chưa có giá trị kỹ thuật (chưa gắn cảm biến).</param>
    /// <param name="alarmSensors">Số cảm biến đang có hồ sơ cảnh báo mở – «Đỏ · 3 vượt ngưỡng».</param>
    /// <param name="sensorsWithRule">Số cảm biến có ngưỡng đang hiệu lực; null = không biết (coi như đã cấu hình).</param>
    /// <param name="lastMeasuredAt">Lần đo cuối của dự án – để ghi «Mất dữ liệu · 19 ngày».</param>
    /// <param name="now">Giờ máy chủ.</param>
    public static Result Of(int? alarmRank, string? alarmLevel, string? alarmLabel, int devicesOffline, int sensorsWithData, int sensorsStale,
        int unassignedChannels = 0, int alarmSensors = 0, int? sensorsWithRule = null, DateTimeOffset? lastMeasuredAt = null, DateTimeOffset? now = null)
    {
        if (alarmRank is > 0)
        {
            var vi = alarmLabel ?? "Cảnh báo";
            var en = LevelEn(alarmLevel, alarmLabel);
            return alarmSensors > 0
                ? new(Alarm, $"{vi} · {alarmSensors} vượt ngưỡng", $"{en} · {alarmSensors} exceeding", alarmRank, alarmLevel)
                : new(Alarm, vi, en, alarmRank, alarmLevel);
        }
        var age = Age(lastMeasuredAt, now);
        var allLost = sensorsWithData == 0 || sensorsStale >= sensorsWithData;
        if (devicesOffline > 0)
        {
            // Thiết bị mất kết nối và không còn số mới → «Mất dữ liệu · 19 ngày» (dòng thiết bị trên thẻ ghi «mất kết nối»)
            if (allLost && (sensorsWithData > 0 || unassignedChannels > 0 || age is not null))
                return new(Offline, age is { } a ? $"Mất dữ liệu · {a.Vi}" : "Mất dữ liệu", age is { } b ? $"Data lost · {b.En}" : "Data lost", null, null);
            return new(Offline, $"Mất kết nối · {devicesOffline} thiết bị", $"Offline · {devicesOffline} devices", null, null);
        }
        if (sensorsWithData == 0 && unassignedChannels > 0)
            return new(AwaitingAssignment, "Chờ gán cảm biến", "Awaiting sensor assignment", null, null);
        if (sensorsWithData == 0) return new(NoData, "Chưa có số liệu", "No data yet", null, null);
        if (sensorsStale > 0)
            return sensorsStale >= sensorsWithData
                ? new(Stale, age is { } a ? $"Mất dữ liệu · {a.Vi}" : "Mất dữ liệu", age is { } b ? $"Data lost · {b.En}" : "Data lost", null, null)
                : new(Stale, $"Mất dữ liệu · {sensorsStale}/{sensorsWithData} cảm biến", $"Data lost · {sensorsStale}/{sensorsWithData} sensors", null, null);
        if (sensorsWithRule is 0) return new(NotConfigured, "Chưa cấu hình ngưỡng", "No threshold configured", null, null);
        return new(Normal, "Không vượt ngưỡng", "Within thresholds", null, null);
    }
}
