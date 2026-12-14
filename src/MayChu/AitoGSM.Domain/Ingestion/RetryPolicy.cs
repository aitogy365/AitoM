namespace AitoMonitoring.Domain.Ingestion;

/// <summary>
/// Lùi thời gian thử lại theo hàm mũ có trần và nhiễu (ICD-04 §6: "capped exponential backoff + jitter").
/// Giá trị mặc định là tham số G1 (chưa có trong ICD) – cấu hình được.
/// </summary>
public sealed record RetryPolicy(TimeSpan BaseDelay, TimeSpan MaxDelay, int MaxAttempts)
{
    public static readonly RetryPolicy Default = new(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(15), 50);

    /// <param name="attempt">Số lần đã thử (≥ 1).</param>
    /// <param name="jitter01">Số ngẫu nhiên [0,1) – truyền vào để kiểm thử tất định.</param>
    public TimeSpan NextDelay(int attempt, double jitter01)
    {
        var exp = BaseDelay.TotalMilliseconds * Math.Pow(2, Math.Clamp(attempt - 1, 0, 30));
        var capped = Math.Min(exp, MaxDelay.TotalMilliseconds);
        // Nhiễu ±20 % quanh giá trị có trần, không vượt trần.
        var withJitter = capped * (0.8 + 0.4 * Math.Clamp(jitter01, 0, 1));
        return TimeSpan.FromMilliseconds(Math.Min(withJitter, MaxDelay.TotalMilliseconds));
    }

    public bool Exhausted(int attempt) => attempt >= MaxAttempts;
}
