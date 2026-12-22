namespace AitoGSM.Infrastructure.Gateway;

/// <summary>
/// RS-12 (rà soát 22/12/2026, quy tắc C1): ghi bản tin do MÁY CHỦ tự dựng (USR-M100 hỏi ADL-200A) – không có hàng đợi / gửi lại như MQTT QoS 1,
/// nên kho tạm lỗi thoáng qua (PostgreSQL khởi động lại / quá tải) phải được thử lại ở đây; tổng giãn cách &lt; chu kỳ ACE nhỏ nhất (5 phút).
/// </summary>
public static class IngestRetry
{
    public static readonly TimeSpan[] Delays = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20),
        TimeSpan.FromSeconds(40), TimeSpan.FromSeconds(60)];

    /// <param name="attempt">true = xong (đã ghi / trùng / bị từ chối vĩnh viễn); false = kho tạm chưa sẵn sàng → thử lại.</param>
    /// <param name="transient">Ngoại lệ tạm thời (kho tạm) → thử lại; ngoại lệ khác ném ra ngay.</param>
    /// <returns>false = hết lượt thử mà kho vẫn lỗi.</returns>
    public static async Task<bool> RunAsync(Func<CancellationToken, Task<bool>> attempt, Func<TimeSpan, CancellationToken, Task> delay,
        Func<Exception, bool> transient, CancellationToken ct)
    {
        for (var i = 0; ; i++)
        {
            try { if (await attempt(ct)) return true; }
            catch (Exception ex) when (transient(ex) && !ct.IsCancellationRequested) { }
            if (i >= Delays.Length) return false;
            await delay(Delays[i], ct);
        }
    }
}
