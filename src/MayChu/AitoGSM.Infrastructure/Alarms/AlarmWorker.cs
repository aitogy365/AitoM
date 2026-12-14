using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AitoMonitoring.Infrastructure.Alarms;

/// <summary>Đánh giá vượt ngưỡng định kỳ (15 s) – tách khỏi tiếp nhận; lỗi chỉ ghi log và thử lại lượt sau (ALM-SRS-49/50).</summary>
public sealed class AlarmWorker(IServiceScopeFactory scopes, ILogger<AlarmWorker> log) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(20), ct); } catch (OperationCanceledException) { return; }
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var n = await scope.ServiceProvider.GetRequiredService<AlarmService>().RunAsync(ct);
                if (n > 0) log.LogInformation("Cảnh báo: {N} phiên đánh giá", n);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogError(ex, "Cảnh báo: lỗi, thử lại lượt sau."); }
            try { await Task.Delay(Interval, ct); } catch (OperationCanceledException) { }
        }
    }
}
