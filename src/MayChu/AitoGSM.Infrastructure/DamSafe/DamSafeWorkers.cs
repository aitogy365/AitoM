using System.Text.Json;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AitoMonitoring.Infrastructure.DamSafe;

public static class DamSafeRegistration
{
    public const string JobKind = "DAMSAFE_RUN";

    /// <param name="analysisWorker">true trong tiến trình damsafe-worker (tính toán nặng tách khỏi API và luồng cảnh báo – R08 §04).</param>
    public static IServiceCollection AddAitoDamSafe(this IServiceCollection services, IConfiguration cfg, bool analysisWorker)
    {
        services.AddHttpClient("damsafe-telegram");
        services.AddScoped<DamSafeData>();
        services.AddScoped<DamSafeNotifier>();
        services.AddScoped<DamSafeEvents>();
        services.AddScoped<DamSafeAnalysis>();
        services.AddScoped<DamSafeReports>();
        if (analysisWorker) services.AddHostedService<DamSafeAnalysisWorker>();
        else if (cfg.GetValue("DamSafe:AlertWorker", true)) services.AddHostedService<DamSafeAlertWorker>();
        return services;
    }
}

/// <summary>Luồng KHẨN (15 s, trong tiến trình API): đợt vượt ngưỡng → sự kiện + thông báo; chuyển cấp quá hạn. Không phụ thuộc dịch vụ phân tích (R07.5 TC-01).</summary>
public sealed class DamSafeAlertWorker(IServiceScopeFactory scopes, ILogger<DamSafeAlertWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(30), ct); } catch (OperationCanceledException) { return; }
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var n = await scope.ServiceProvider.GetRequiredService<DamSafeEvents>().SyncAsync(ct);
                if (n > 0) log.LogInformation("Dam Safe: {N} cập nhật sự kiện", n);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogError(ex, "Dam Safe cảnh báo: lỗi, thử lại lượt sau."); }
            try { await Task.Delay(TimeSpan.FromSeconds(15), ct); } catch (OperationCanceledException) { }
        }
    }
}

/// <summary>Luồng PHÂN TÍCH (tiến trình damsafe-worker): tác vụ yêu cầu từ giao diện (fc.job loại DAMSAFE_RUN) + chạy định kỳ theo AnalysisEveryHours của từng đập.</summary>
public sealed class DamSafeAnalysisWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<DamSafeAnalysisWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(10), ct); } catch (OperationCanceledException) { return; }
        var lastSweep = DateTimeOffset.MinValue;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
                var an = scope.ServiceProvider.GetRequiredService<DamSafeAnalysis>();
                var now = clock.GetUtcNow();
                // 1) tác vụ theo yêu cầu
                var job = await db.ForecastJobs.Where(j => j.Kind == DamSafeRegistration.JobKind && (j.Status == "QUEUED" || (j.Status == "RUNNING" && j.LeasedUntil < now)))
                    .OrderBy(j => j.CreatedAt).FirstOrDefaultAsync(ct);
                if (job is not null)
                {
                    job.Status = "RUNNING"; job.StartedAt = now; job.LeasedUntil = now.AddMinutes(30); await db.SaveChangesAsync(ct);
                    try
                    {
                        var p = job.Payload.RootElement; var damId = p.GetProperty("damId").GetGuid();
                        string[]? mods = p.TryGetProperty("modules", out var m) && m.ValueKind == JsonValueKind.Array ? [.. m.EnumerateArray().Select(x => x.GetString()!)] : null;
                        var runs = await an.RunAsync(job.ProjectId, damId, job.CreatedBy, ct, mods);
                        job.Status = "DONE"; job.Progress = 1; job.Error = null; job.FinishedAt = clock.GetUtcNow();
                        log.LogInformation("Dam Safe: tác vụ {Job} xong, {N} kết quả", job.JobId, runs.Count);
                    }
                    catch (Exception ex) when (!ct.IsCancellationRequested) { job.Status = "FAILED"; job.Error = ex.Message; job.FinishedAt = clock.GetUtcNow(); }
                    await db.SaveChangesAsync(ct);
                    continue;
                }
                // 2) định kỳ (quét mỗi 5 phút)
                if (now - lastSweep > TimeSpan.FromMinutes(5))
                {
                    lastSweep = now;
                    var cfgs = await db.DamConfigs.AsNoTracking().Where(c => c.SupersededAt == null).ToListAsync(ct);
                    foreach (var c in cfgs)
                    {
                        var cfg = JsonSerializer.Deserialize<DamSafeConfig>(c.Config.RootElement.GetRawText(), DamSafeConfig.Json)!;
                        var last = await db.DsRuns.AsNoTracking().Where(r => r.DamId == c.DamId && r.Module == DsModules.Evidence).MaxAsync(r => (DateTimeOffset?)r.CalculatedAt, ct);
                        if (last is null || now - last.Value > TimeSpan.FromHours(Math.Max(0.5, cfg.AnalysisEveryHours)))
                            await an.RunAsync(c.ProjectId, c.DamId, "SYSTEM", ct);
                    }
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogError(ex, "Dam Safe phân tích: lỗi, thử lại lượt sau."); }
            try { await Task.Delay(TimeSpan.FromSeconds(10), ct); } catch (OperationCanceledException) { }
        }
    }
}
