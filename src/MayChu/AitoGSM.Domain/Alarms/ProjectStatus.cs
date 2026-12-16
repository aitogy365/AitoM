namespace AitoGSM.Domain.Alarms;

// =====================================================================================
// TRẠNG THÁI DỰ ÁN – TÍNH Ở MÁY CHỦ (R04/R02 mục B3 – S1; Báo cáo 16/12 mục A4).
// Trước đây Tổng quan: nhãn = có cảnh báo ? cấp cảnh báo : "Bình thường" → DEMO4 (0/6, 10 ngày) và GIALAP-Z8AI (0/35, 18 ngày,
// 1 mất kết nối) hiện "Bình thường". Không có số liệu ≠ an toàn.
// Thứ tự ưu tiên (R02 B3): Cảnh báo (cấp cao nhất trước: Đỏ > Cam > Vàng) > Mất kết nối > Trễ số liệu > Chưa có số liệu > Bình thường.
// Giao diện chỉ hiển thị, không tự suy ra.
// =====================================================================================

public static class ProjectStatus
{
    public const string Alarm = "ALARM";
    public const string Offline = "OFFLINE";
    public const string Stale = "STALE";
    public const string NoData = "NO_DATA";
    /// <summary>Có số thô từ datalogger nhưng chưa gắn cảm biến / chưa ra giá trị kỹ thuật (BC 16/12 B3, R04 D3, hồ sơ giao diện 1.1).</summary>
    public const string AwaitingAssignment = "AWAITING_ASSIGNMENT";
    public const string Normal = "NORMAL";

    /// <summary>Thứ tự hiển thị (nhỏ = nghiêm trọng hơn) – dùng để sắp xếp và lọc "Cần xử lý".</summary>
    public static int Order(string status) => status switch { Alarm => 0, Offline => 1, Stale => 2, AwaitingAssignment => 3, NoData => 4, _ => 5 };

    /// <summary>Cần người xử lý (lọc "Cần xử lý" ở Tổng quan): mọi trạng thái trừ Bình thường.</summary>
    public static bool NeedsAction(string status) => status != Normal;

    public sealed record Result(string Status, string LabelVi, string LabelEn, int? AlarmRank, string? AlarmLevel);

    /// <param name="alarmRank">Cấp cao nhất đang mở (null/0 = không có).</param>
    /// <param name="devicesOffline">Số gateway + máy thu thập mất kết nối.</param>
    /// <param name="sensorsWithData">Số cảm biến đã có ít nhất một số đo.</param>
    /// <param name="sensorsStale">Số cảm biến có số đo nhưng không còn mới (theo <see cref="DataFreshness"/>).</param>
    /// <param name="unassignedChannels">Số kênh có số thô nhưng chưa có giá trị kỹ thuật (chưa gắn cảm biến).</param>
    public static Result Of(int? alarmRank, string? alarmLevel, string? alarmLabel, int devicesOffline, int sensorsWithData, int sensorsStale, int unassignedChannels = 0)
    {
        if (alarmRank is > 0) return new(Alarm, alarmLabel ?? "Cảnh báo", alarmLabel ?? "Alarm", alarmRank, alarmLevel);
        if (devicesOffline > 0) return new(Offline, $"Mất kết nối · {devicesOffline}", $"Offline · {devicesOffline}", null, null);
        if (sensorsWithData == 0 && unassignedChannels > 0)
            return new(AwaitingAssignment, $"Chờ gán cảm biến · {unassignedChannels} kênh có số thô", $"Awaiting sensor assignment · {unassignedChannels} raw channels", null, null);
        if (sensorsWithData == 0) return new(NoData, "Chưa có số liệu", "No data yet", null, null);
        if (sensorsStale > 0) return new(Stale, $"Trễ số liệu · {sensorsStale}/{sensorsWithData}", $"Data late · {sensorsStale}/{sensorsWithData}", null, null);
        return new(Normal, "Bình thường", "Normal", null, null);
    }
}
