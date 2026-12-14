using AitoMonitoring.Collector.Core;
using AitoMonitoring.Collector.Core.Spool;
using AitoMonitoring.Collector.Core.Upload;

namespace AitoMonitoring.Collector;

/// <summary>Dịch vụ nền chạy <see cref="CollectorEngine"/> cùng các adapter đã bật.</summary>
public sealed class CollectorHost(SpoolStore spool, IPlatformClient platform, CollectorOptions options, TimeProvider clock,
    IEnumerable<IDeviceAdapter> adapters, ILogger<CollectorHost> log) : BackgroundService
{
    public static readonly string Version = typeof(CollectorHost).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var list = adapters.ToList();
        log.LogInformation("aito-collector {Version} khởi động; spool {Spool}; adapter: {Adapters}", Version, spool.DatabasePath,
            list.Count == 0 ? "(chưa bật adapter nào)" : string.Join(", ", list.Select(a => a.Name)));
        return new CollectorEngine(spool, platform, options, clock, log, Version).RunAsync(list, stoppingToken);
    }
}
