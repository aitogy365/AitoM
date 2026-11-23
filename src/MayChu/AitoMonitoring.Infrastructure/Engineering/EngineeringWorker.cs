using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AitoMonitoring.Infrastructure.Engineering;

/// <summary>Tính tự động (AUTO) cho mẫu raw mới mỗi 30 giây. Chỉ chạy khi ClickHouse đã cấu hình. Lỗi → thử lại lượt sau, không mất mốc.</summary>
public sealed class EngineeringWorker(IServiceScopeFactory scopes, ILogger<EngineeringWorker> log) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(15), ct); } catch (OperationCanceledException) { return; } // để worker raw áp schema trước
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var n = await scope.ServiceProvider.GetRequiredService<EngineeringService>().RunAutoAsync(ct);
                if (n > 0) log.LogInformation("Engine: ghi {N} kết quả kỹ thuật", n);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogError(ex, "Engine: lỗi, thử lại lượt sau."); }
            try { await Task.Delay(Interval, ct); } catch (OperationCanceledException) { }
        }
    }
}
