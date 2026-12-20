using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AitoGSM.Infrastructure.Engineering;

/// <summary>Tính tự động (AUTO) cho mẫu raw mới: NGAY khi chuông báo số thô đã vào ClickHouse (Kiến trúc R01 ②), vòng quét 30 giây giữ làm lưới an toàn. Chỉ chạy khi ClickHouse đã cấu hình. Lỗi → thử lại lượt sau, không mất mốc.</summary>
public sealed class EngineeringWorker(IServiceScopeFactory scopes, Events.EventBell bell, ILogger<EngineeringWorker> log) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan RepairInterval = TimeSpan.FromMinutes(15);
    public const string RepairReason = "Tự tính lại: đầu vào đi kèm (nhiệt độ / khí áp / dây phụ) về muộn – GL-SP";

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(15), ct); } catch (OperationCanceledException) { return; } // để worker raw áp schema trước
        var lastRepair = DateTimeOffset.MinValue;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var eng = scope.ServiceProvider.GetRequiredService<EngineeringService>();
                var n = await eng.RunAutoAsync(ct);
                // GL-SP: tự chữa kết quả rỗng vì đầu vào đi kèm về quá muộn (máy thu thập gửi bù, mất mạng giữa hai lô…)
                if (DateTimeOffset.UtcNow - lastRepair >= RepairInterval)
                {
                    lastRepair = DateTimeOffset.UtcNow;
                    var fixedCount = await eng.RepairMissingInputsAsync(null, DateTimeOffset.UtcNow - EngineeringService.RepairWindow, RepairReason, "engine", ct);
                    if (fixedCount > 0) log.LogInformation("Engine: tính lại {N} kết quả rỗng vì thiếu đầu vào đi kèm (nay đã có)", fixedCount);
                    n += fixedCount;
                }
                if (n > 0) { log.LogInformation("Engine: ghi {N} kết quả kỹ thuật", n); await bell.RingAsync(Events.EventBell.Alarm, ct); }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogError(ex, "Engine: lỗi, thử lại lượt sau."); }
            // chuông đến ngay khi số thô vào ClickHouse – chờ hết thời gian lắng (nhiệt độ đi kèm tần số về đủ) rồi mới tính, kẻo lượt tính trống phải đợi vòng quét 30 s
            if (await bell.WaitAsync(Events.EventBell.Engineering, Interval, ct))
                try { await Task.Delay(EngineeringService.SettleDelay + TimeSpan.FromMilliseconds(500), ct); } catch (OperationCanceledException) { }
        }
    }
}
