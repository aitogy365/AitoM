using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AitoGSM.Infrastructure.Alarms;

/// <summary>RS-26: gửi leo thang cảnh báo thường mỗi phút (tiến trình thu-nhan); lỗi chỉ ghi log, lượt sau thử lại.</summary>
public sealed class AlarmEscalationWorker(IServiceScopeFactory scopes, ILogger<AlarmEscalationWorker> log) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(45), ct); } catch (OperationCanceledException) { return; }
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var n = await scope.ServiceProvider.GetRequiredService<AlarmEscalationService>().RunAsync(ct);
                if (n > 0) log.LogInformation("Leo thang cảnh báo: đã gửi {N} tin", n);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogError(ex, "Leo thang cảnh báo: lỗi, thử lại lượt sau."); }
            try { await Task.Delay(Interval, ct); } catch (OperationCanceledException) { return; }
        }
    }
}
