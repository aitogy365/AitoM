using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AitoGSM.Infrastructure.Engineering;

/// <summary>Tính tự động (AUTO) cho mẫu raw mới: NGAY khi chuông báo số thô đã vào ClickHouse (Kiến trúc R01 ②), vòng quét 30 giây giữ làm lưới an toàn. Chỉ chạy khi ClickHouse đã cấu hình. Lỗi → thử lại lượt sau, không mất mốc.</summary>
public sealed class EngineeringWorker(IServiceScopeFactory scopes, Events.EventBell bell, ILogger<EngineeringWorker> log) : BackgroundService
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
                if (n > 0) { log.LogInformation("Engine: ghi {N} kết quả kỹ thuật", n); await bell.RingAsync(Events.EventBell.Alarm, ct); }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogError(ex, "Engine: lỗi, thử lại lượt sau."); }
            // chuông đến ngay khi số thô vào ClickHouse – chờ hết thời gian lắng (nhiệt độ đi kèm tần số về đủ) rồi mới tính, kẻo lượt tính trống phải đợi vòng quét 30 s
            if (await bell.WaitAsync(Events.EventBell.Engineering, Interval, ct))
                try { await Task.Delay(EngineeringService.SettleDelay + TimeSpan.FromMilliseconds(500), ct); } catch (OperationCanceledException) { }
        }
    }
}
