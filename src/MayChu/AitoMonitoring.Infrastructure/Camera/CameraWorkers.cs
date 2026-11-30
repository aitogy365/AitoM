using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AitoMonitoring.Infrastructure.Camera;

public static class CameraRegistration
{
    /// <param name="worker">true trong tiến trình API (nơi máy thu thập nối đường hầm) – chạy luồng nền sức khỏe / ảnh cảnh báo / dọn dẹp.</param>
    public static IServiceCollection AddAitoCamera(this IServiceCollection services, IConfiguration cfg, bool worker)
    {
        services.AddHttpClient("mediamtx");
        services.AddHttpClient("imou");
        services.AddSingleton<CameraTunnelBroker>();
        services.AddSingleton<CameraSecrets>();
        services.AddSingleton<CameraDevice>();
        services.AddSingleton<CameraVideo>();
        services.AddSingleton<ImouCloud>();
        services.AddScoped<CameraService>();
        if (worker && cfg.GetValue("Camera:Worker", true)) services.AddHostedService<CameraWorker>();
        return services;
    }
}

/// <summary>Luồng nền camera (30 s): dọn phiên tạm, kiểm tra sức khỏe có lùi thời gian + nhiễu, ảnh khi cảnh báo. Lỗi camera không ảnh hưởng quan trắc (SRS-VID-04).</summary>
public sealed class CameraWorker(IServiceScopeFactory scopes, ILogger<CameraWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(20), ct); } catch (OperationCanceledException) { return; }
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var svc = scope.ServiceProvider.GetRequiredService<CameraService>();
                await svc.CleanupAsync(ct);
                await svc.HealthSweepAsync(ct);
                var s = await svc.SnapshotSweepAsync(ct);
                if (s > 0) log.LogInformation("Camera: {N} ảnh tham khảo theo cảnh báo", s);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogError(ex, "Camera: lỗi luồng nền, thử lại lượt sau."); }
            try { await Task.Delay(TimeSpan.FromSeconds(30), ct); } catch (OperationCanceledException) { }
        }
    }
}
