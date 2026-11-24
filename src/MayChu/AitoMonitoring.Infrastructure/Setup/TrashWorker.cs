using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AitoMonitoring.Infrastructure.Setup;

/// <summary>Mỗi 6 giờ: tự xóa vĩnh viễn mục quá 30 ngày trong Thùng rác (vẫn sao lưu trước; không sao lưu được thì bỏ qua, thử lại lượt sau).</summary>
public sealed class TrashWorker(IServiceScopeFactory scopes, ILogger<TrashWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromMinutes(5), ct); } catch (OperationCanceledException) { return; }
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var n = await scope.ServiceProvider.GetRequiredService<TrashService>().PurgeExpiredAsync(ct);
                if (n > 0) log.LogInformation("Thùng rác: tự xóa vĩnh viễn {N} mục quá 30 ngày", n);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogError(ex, "Thùng rác: lỗi tự dọn, thử lại lượt sau."); }
            try { await Task.Delay(TimeSpan.FromHours(6), ct); } catch (OperationCanceledException) { }
        }
    }
}
