using AitoGSM.Domain.Ingestion;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AitoGSM.Infrastructure.TimeSeries;

/// <summary>
/// Tiến trình nền: áp schema ClickHouse, xử lý outbox RAW_PERSIST theo chu kỳ và đối soát định kỳ.
/// Chạy trong host API ở P1 (QĐ-03 cho phép tách điểm chạy riêng khi cần). Lỗi ClickHouse không làm dừng tiếp nhận.
/// </summary>
public sealed class RawPersistenceWorker(IServiceScopeFactory scopes, Events.EventBell bell, ILogger<RawPersistenceWorker> log) : BackgroundService
{
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan ReconcileInterval = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var schemaReady = false;
        var lastReconcile = DateTimeOffset.MinValue;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                if (!schemaReady)
                {
                    await scope.ServiceProvider.GetRequiredService<ClickHouseSchema>().EnsureAsync(ct);
                    schemaReady = true;
                    log.LogInformation("Schema ClickHouse sẵn sàng.");
                    // Kiến trúc R01 tầng ③: lần đầu (bảng giá trị hiện thời trống) → dựng từ kho gốc
                    try
                    {
                        var n = await scope.ServiceProvider.GetRequiredService<LatestValueRebuild>().EnsureAsync(ct);
                        if (n > 0) log.LogInformation("Giá trị hiện thời: đã dựng {N} phép đo từ kho gốc.", n);
                    }
                    catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogWarning(ex, "Giá trị hiện thời: dựng lần đầu thất bại (sẽ tự đầy dần theo số mới)."); }
                }
                var svc = scope.ServiceProvider.GetRequiredService<RawPersistenceService>();
                var r = await svc.RunOnceAsync(100, ct);
                if (r.Done > 0) await bell.RingAsync(Events.EventBell.Engineering, ct); // R01 ②: số thô đã vào ClickHouse → tính ngay
                if (r.Claimed > 0) log.LogInformation("Outbox: nhận {Claimed}, xong {Done}, thử lại {Retried}, thất bại {Failed}", r.Claimed, r.Done, r.Retried, r.Failed);
                if (DateTimeOffset.UtcNow - lastReconcile > ReconcileInterval)
                {
                    var rc = await svc.ReconcileAsync(TimeSpan.FromHours(24), ct);
                    lastReconcile = DateTimeOffset.UtcNow;
                    if (rc.BatchesRepaired > 0) log.LogWarning("Đối soát: bổ sung {N} mẫu cho {B} lô", rc.SamplesInserted, rc.BatchesRepaired);
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                log.LogError(ex, "Worker raw: lỗi, sẽ thử lại.");
            }
            if (await bell.WaitAsync(Events.EventBell.Raw, PollInterval, ct)) await Pause(ct); // chuông tiếp nhận hoặc vòng quét 2 s
        }
    }

    /// <summary>Gom các lô đến dồn dập trong 0,3 s thành một lượt.</summary>
    internal static async Task Pause(CancellationToken ct) { try { await Task.Delay(300, ct); } catch (OperationCanceledException) { } }
}
