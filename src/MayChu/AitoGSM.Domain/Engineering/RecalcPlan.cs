namespace AitoGSM.Domain.Engineering;

/// <summary>
/// QM-13: kế hoạch tính lại nền khi sửa hệ số / zero. Khoảng [từ, đến) chia khúc 30 ngày (giới hạn số mẫu của lõi tính); mỗi khúc là một đơn vị
/// idempotent (tính lại một khúc hai lần chỉ tạo lần tính RECALC mới thay bản cũ – không đổi số gốc). Trạng thái tác vụ và chính sách thử lại.
/// </summary>
public static class RecalcPlan
{
    public const string Queued = "QUEUED";
    public const string Running = "RUNNING";
    public const string Done = "DONE";
    public const string Failed = "FAILED";
    public static readonly string[] Statuses = [Queued, Running, Done, Failed];

    /// <summary>Độ dài một khúc (như vòng lặp đồng bộ cũ trong SensorSetupService.RecalculateAsync).</summary>
    public static readonly TimeSpan ChunkLength = TimeSpan.FromDays(30);

    /// <summary>Kho chuỗi thời gian lỗi liên tiếp quá số lần này → FAILED (người vận hành xem lỗi rồi tạo lại).</summary>
    public const int MaxFailures = 6;

    public static int ChunkCount(DateTimeOffset from, DateTimeOffset to) =>
        to <= from ? 0 : (int)Math.Ceiling((to - from).Ticks / (double)ChunkLength.Ticks);

    public static (DateTimeOffset From, DateTimeOffset To) Chunk(DateTimeOffset from, DateTimeOffset to, int index)
    {
        if (index < 0 || index >= ChunkCount(from, to)) throw new ArgumentOutOfRangeException(nameof(index));
        var f = from + ChunkLength * index;
        var t = f + ChunkLength;
        return (f, t < to ? t : to);
    }

    /// <summary>Tiến độ % (làm tròn xuống; khoảng rỗng = 100 %).</summary>
    public static int Percent(int done, int total) => total <= 0 ? 100 : Math.Clamp(done * 100 / total, 0, 100);

    /// <summary>Giãn cách thử lại sau lần lỗi thứ <paramref name="failures"/>: 1, 2, 4, 8, 16, 30, 30… phút.</summary>
    public static TimeSpan RetryDelay(int failures) =>
        TimeSpan.FromMinutes(Math.Min(30, Math.Pow(2, Math.Max(0, failures - 1))));

    public static bool GiveUp(int failures) => failures >= MaxFailures;
}
