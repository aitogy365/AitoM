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
    public const int ClaimPerRun = 500;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var schemaReady = false;
        DateTimeOffset? lastReconcile = null, lastFullReconcile = null;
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
                // QM-08: một lượt nhận tối đa 500 job – được gom thành vài INSERT ClickHouse (≤ 50 000 dòng / ≤ 500 lô mỗi INSERT)
                var r = await svc.RunOnceAsync(ClaimPerRun, ct);
                if (r.Done > 0) await bell.RingAsync(Events.EventBell.Engineering, ct); // R01 ②: số thô đã vào ClickHouse → tính ngay
                if (r.Claimed > 0) log.LogInformation("Outbox: nhận {Claimed}, xong {Done}, thử lại {Retried}, thất bại {Failed}", r.Claimed, r.Done, r.Retried, r.Failed);
                var now = DateTimeOffset.UtcNow;
                if (lastReconcile is null || now - lastReconcile.Value > ReconcileInterval)
                {
                    // QM-08: đối soát tăng dần (phần mới + 15 phút chồng lấn) mỗi 10 phút; quét đủ 24 giờ khi khởi động và mỗi 6 giờ
                    var (window, full) = OutboxBatching.ReconcileWindow(now, lastReconcile, lastFullReconcile);
                    var rc = await svc.ReconcileAsync(window, ct);
                    lastReconcile = now;
                    if (full) lastFullReconcile = now;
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
