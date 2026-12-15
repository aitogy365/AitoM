using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AitoGSM.Infrastructure.Alarms;

/// <summary>Đánh giá vượt ngưỡng NGAY khi có kết quả kỹ thuật mới (chuông – Kiến trúc R01 ②), vòng quét 15 s giữ làm lưới an toàn – tách khỏi tiếp nhận; lỗi chỉ ghi log và thử lại lượt sau (ALM-SRS-49/50).</summary>
public sealed class AlarmWorker(IServiceScopeFactory scopes, Events.EventBell bell, ILogger<AlarmWorker> log) : BackgroundService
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
                if (n > 0) { log.LogInformation("Cảnh báo: {N} phiên đánh giá", n); await bell.RingAsync(Events.EventBell.AlarmChanged, ct); }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogError(ex, "Cảnh báo: lỗi, thử lại lượt sau."); }
            if (await bell.WaitAsync(Events.EventBell.Alarm, Interval, ct)) await TimeSeries.RawPersistenceWorker.Pause(ct);
        }
    }
}
