namespace AitoGSM.Domain.Alarms;

// =====================================================================================
// ĐỘ MỚI SỐ LIỆU – MỘT HÀM DUY NHẤT (Báo cáo kiểm tra độc lập 16/12/2026, A1 – S1).
// Trước 16/12: Cảnh báo dùng chu kỳ của datalogger, thiếu thì mặc định 300 s; Bản đồ/Tổng quan mỗi nơi một cách → cùng một số đo
// 27 phút tuổi ở chu kỳ dự án 1 giờ bị Cảnh báo gắn "Số liệu cũ" trong khi health báo "fresh".
// Nay mọi nơi (alarm-states, health, Bản đồ, Tổng quan, đánh giá gửi bù) dùng chung:
//   chu kỳ = chu kỳ khai báo của thiết bị đang nối → nếu không có: tần suất quan trắc của dự án → nếu không có: 300 s;
//   STALE khi tuổi số liệu > Factor × chu kỳ (chu kỳ tối thiểu 60 s).
// =====================================================================================

public static class DataFreshness
{
    public const string Fresh = "FRESH";
    public const string Stale = "STALE";
    public const string NoData = "NO_DATA";

    /// <summary>Chu kỳ dùng khi thiết bị và dự án đều chưa khai báo (giây).</summary>
    public const int DefaultCycleSeconds = 300;

    /// <summary>Hệ số k: STALE khi tuổi số liệu &gt; k × chu kỳ. Báo cáo kiểm tra đề nghị k = 2–3; giữ 3 như mọi nơi đang dùng trước đây.</summary>
    public const double Factor = 3;

    /// <summary>Chu kỳ hiệu lực của một phép đo: thiết bị đang nối → dự án → mặc định.</summary>
    public static int CycleSeconds(int? deviceSeconds, int? projectSeconds) =>
        deviceSeconds is > 0 ? deviceSeconds.Value : projectSeconds is > 0 ? projectSeconds.Value : DefaultCycleSeconds;

    /// <summary>Tuổi tối đa còn coi là số liệu mới.</summary>
    public static TimeSpan MaxAge(int cycleSeconds) => TimeSpan.FromSeconds(Factor * Math.Max(cycleSeconds, 60));

    /// <summary>FRESH / STALE / NO_DATA của số đo cuối <paramref name="last"/> tại thời điểm <paramref name="now"/>.</summary>
    public static string Of(DateTimeOffset? last, int cycleSeconds, DateTimeOffset now) =>
        last is null ? NoData : now - last.Value <= MaxAge(cycleSeconds) ? Fresh : Stale;

    /// <summary>Diễn giải ngắn cho giao diện: "Trong 3 giờ (3 chu kỳ đo)".</summary>
    public static string Describe(int cycleSeconds)
    {
        var t = MaxAge(cycleSeconds);
        var span = t.TotalHours >= 1 ? $"{t.TotalHours:0.#} giờ" : t.TotalMinutes >= 1 ? $"{t.TotalMinutes:0.#} phút" : $"{t.TotalSeconds:0} giây";
        return $"{span} ({Factor:0} chu kỳ đo)";
    }
}
