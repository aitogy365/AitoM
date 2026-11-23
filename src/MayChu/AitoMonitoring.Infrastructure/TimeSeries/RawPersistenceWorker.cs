using AitoMonitoring.Domain.Ingestion;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AitoMonitoring.Infrastructure.TimeSeries;

/// <summary>
/// Tiến trình nền: áp schema ClickHouse, xử lý outbox RAW_PERSIST theo chu kỳ và đối soát định kỳ.
/// Chạy trong host API ở P1 (QĐ-03 cho phép tách điểm chạy riêng khi cần). Lỗi ClickHouse không làm dừng tiếp nhận.
/// </summary>
public sealed class RawPersistenceWorker(IServiceScopeFactory scopes, ILogger<RawPersistenceWorker> log) : BackgroundService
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
                }
                var svc = scope.ServiceProvider.GetRequiredService<RawPersistenceService>();
                var r = await svc.RunOnceAsync(100, ct);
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
            try { await Task.Delay(PollInterval, ct); } catch (OperationCanceledException) { }
        }
    }
}
