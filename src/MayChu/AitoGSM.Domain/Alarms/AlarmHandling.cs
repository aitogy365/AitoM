using AitoGSM.Domain.DamSafe;

namespace AitoGSM.Domain.Alarms;

/// <summary>
/// GD-2 (hồ sơ giao diện v3 – 2.1, 4.1; S09): xử lý hồ sơ cảnh báo thường – TÁCH khỏi bộ đánh giá ngưỡng (cấp kỹ thuật không đổi khi tiếp nhận / đóng).
/// Hạn tiếp nhận = lúc lên cấp hiện tại + «Hạn tiếp nhận» của cấp đó (bảng 4.2). Bậc leo thang dùng chung quy tắc Dam Safe (<see cref="AckEscalation"/>):
/// bậc 1 trong hạn · bậc 2 khi quá hạn · bậc 3 quá hạn + 1 giờ.
/// </summary>
public static class AlarmHandling
{
    public static DateTimeOffset? DueAt(DateTimeOffset levelSince, int? ackMinutes) => ackMinutes is > 0 ? levelSince.AddMinutes(ackMinutes.Value) : null;

    /// <summary>Bậc người nhận 1–3 tại <paramref name="now"/>.</summary>
    public static int Tier(DateTimeOffset due, DateTimeOffset now) => 1 + AckEscalation.LevelAt(due, now);

    /// <summary>Còn lại / quá hạn, làm tròn xuống tới phút (2.1: «Quá hạn · 31 ngày», «còn 1 giờ 33 phút»).</summary>
    public static (bool Overdue, int Days, int Hours, int Minutes) Remaining(DateTimeOffset due, DateTimeOffset now)
    {
        var d = due - now;
        var overdue = d < TimeSpan.Zero;
        var total = (long)Math.Floor(Math.Abs(d.TotalMinutes));
        return (overdue, (int)(total / 1440), (int)(total % 1440 / 60), (int)(total % 60));
    }

    /// <summary>Chờ tiếp nhận: chưa đóng và chưa tiếp nhận ở cấp hiện tại (lên cấp sau khi tiếp nhận → phải tiếp nhận lại; hạ cấp thì không).</summary>
    public static bool AwaitingAck(int levelRank, int? ackedRank, bool closed) => !closed && levelRank > 0 && (ackedRank ?? 0) < levelRank;

    /// <summary>Lý do không cho Đóng (null = được đóng). Bắt buộc kết quả xử lý + nguyên nhân; số liệu chưa hồi phục thì phải ghi lý do.</summary>
    public static string? CloseError(bool recovered, string? result, string? cause, string? overrideReason)
    {
        if (string.IsNullOrWhiteSpace(result)) return "Đóng hồ sơ cần ghi kết quả xử lý.";
        if (string.IsNullOrWhiteSpace(cause)) return "Đóng hồ sơ cần ghi nguyên nhân.";
        if (!recovered && string.IsNullOrWhiteSpace(overrideReason))
            return "Số liệu chưa hồi phục dưới ngưỡng hết vượt – chỉ đóng được khi ghi rõ lý do.";
        return null;
    }
}
