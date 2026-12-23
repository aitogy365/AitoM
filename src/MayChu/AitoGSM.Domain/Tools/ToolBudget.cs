namespace AitoGSM.Domain.Tools;

/// <summary>Hết ngân sách thời gian của một lần tính (TR-07).</summary>
public sealed class ToolTimeoutException(TimeSpan limit) : Exception($"Quá {limit.TotalSeconds:0} giây")
{
    public TimeSpan Limit { get; } = limit;
}

/// <summary>
/// TR-07 (chủ dự án 23/12/2026): «chỉ khách hàng có tài khoản mới được tính toán lâu, còn khách vãng lai chỉ được 2 phút».
/// Ngân sách thời gian MỘT lần tính, truyền theo luồng gọi (AsyncLocal). Vòng lặp tính nặng gọi <see cref="Check"/> (chỉ đọc một cờ – rất rẻ)
/// để DỪNG thật khi hết hạn, không chạy ngầm chiếm CPU. Ngoài phép tính có hạn: Token không thể hủy → Check không làm gì.
/// </summary>
public static class ToolBudget
{
    private static readonly AsyncLocal<CancellationToken> Current = new();

    public static CancellationToken Token => Current.Value;

    /// <summary>Gọi trong vòng lặp nặng: hết hạn → OperationCanceledException.</summary>
    public static void Check() => Current.Value.ThrowIfCancellationRequested();

    /// <summary>
    /// Chạy <paramref name="work"/> với hạn <paramref name="limit"/> (null = không hạn – khách có tài khoản). Hết hạn → <see cref="ToolTimeoutException"/>:
    /// phép tính có gọi Check thì dừng ngay; mã chưa gọi Check vẫn được trả lời đúng hạn (phần tính còn lại chạy nốt ở nền).
    /// Lỗi của phép tính (ToolException…) giữ nguyên.
    /// </summary>
    public static async Task<T> RunAsync<T>(Func<T> work, TimeSpan? limit, CancellationToken ct = default)
    {
        if (limit is not { } lim)
        {
            Current.Value = CancellationToken.None;
            return work();
        }
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(lim);
        var token = cts.Token;
        var task = Task.Run(() =>
        {
            Current.Value = token;
            try { return work(); }
            finally { Current.Value = CancellationToken.None; }
        }, CancellationToken.None);
        try
        {
            // dự phòng: mã chưa gọi Check – vẫn trả lời ngay khi hết hạn (+ 1 s cho phép tính kịp dừng gọn)
            return await task.WaitAsync(lim + TimeSpan.FromSeconds(1), ct);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested && !ct.IsCancellationRequested) { throw new ToolTimeoutException(lim); }
        catch (TimeoutException) { cts.Cancel(); throw new ToolTimeoutException(lim); }
    }
}
