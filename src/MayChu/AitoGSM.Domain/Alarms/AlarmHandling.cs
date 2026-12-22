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

    /// <summary>
    /// RS-01: chuyển cấp nào làm hồ sơ «hết vượt» (CLEARED). Chỉ khi về 0 (Bình thường); hạ cấp mà vẫn vượt cấp thấp hơn (Đỏ → Cam)
    /// chỉ đổi cấp hiện tại, hồ sơ giữ ACTIVE (vẫn theo dõi tiếp nhận, vẫn trong danh sách đang hoạt động).
    /// </summary>
    public static bool ClearsEpisode(int fromRank, int toRank) => toRank == 0 && fromRank > 0;

    /// <summary>
    /// GD-v3 4.1: «Mỗi cảm biến một hồ sơ cảnh báo cho tới khi đóng» – hồ sơ đã hết vượt (CLEARED) nhưng CHƯA đóng mà số đo lại vượt
    /// → ghi vào chính hồ sơ đó (mở lại), không tạo hồ sơ mới.
    /// </summary>
    public static bool ReopenInsteadOfNew(string status, DateTimeOffset? closedAt) => status == "CLEARED" && closedAt is null;

    /// <summary>
    /// GD-v3 4.1 «Lần vượt lặp lại»: số lần số đo trở lại vượt sau khi đã xuống dưới ngưỡng hồi phục trong CÙNG hồ sơ
    /// = số lần mở (0 → cấp &gt; 0) trừ lần mở đầu. <paramref name="raises"/> = số chuyển cấp từ 0 lên cấp &gt; 0 của hồ sơ.
    /// </summary>
    public static int RepeatCount(int raises) => Math.Max(0, raises - 1);

    /// <summary>
    /// Mốc tính hạn khi mở / lên cấp / vượt lặp lại (S09, «hạn không tự lùi»). Vượt lặp lại ở cấp KHÔNG cao hơn cấp đã có của hồ sơ → giữ mốc và hạn cũ;
    /// mở mới hoặc lên cấp cao hơn → mốc = lúc lên cấp, hạn = mốc + hạn tiếp nhận của cấp mới.
    /// </summary>
    public static (DateTimeOffset LevelSince, DateTimeOffset? AckDueAt) OnRaise(bool reopened, int episodeRank, int newRank,
        DateTimeOffset? levelSince, DateTimeOffset? ackDueAt, DateTimeOffset at, int? ackMinutes)
    {
        if (reopened && newRank <= episodeRank && levelSince is { } ls) return (ls, ackDueAt);
        return (at, DueAt(at, ackMinutes));
    }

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
