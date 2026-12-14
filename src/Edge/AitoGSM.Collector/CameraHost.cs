using AitoMonitoring.Collector.Core.Camera;

namespace AitoMonitoring.Collector;

/// <summary>Chạy bộ kết nối camera như một dịch vụ nền riêng – lỗi camera không làm dừng thu cảm biến (SRS-VID-04).</summary>
public sealed class CameraHost(CameraConnector connector) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); await connector.RunAsync(stoppingToken); }
        catch (OperationCanceledException) { }
    }
}
