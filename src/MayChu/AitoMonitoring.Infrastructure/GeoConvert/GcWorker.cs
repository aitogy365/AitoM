using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using AitoMonitoring.Domain.GeoConvert;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AitoMonitoring.Infrastructure.GeoConvert;

public static class GcRegistration
{
    /// <summary>Dịch vụ AitoGeoConvert dùng chung API + worker. Worker chạy trong tiến trình API khi GeoConvert:Worker = "process".</summary>
    public static IServiceCollection AddAitoGeoConvert(this IServiceCollection services, IConfiguration config, bool hostWorker)
    {
        var o = GcOptions.From(config);
        services.AddSingleton(o);
        services.AddSingleton<GcStorage>();
        services.AddScoped<GcCatalog>();
        services.AddScoped(sp => new GcProcessor(sp.GetRequiredService<GcCatalog>(), sp.GetRequiredService<GcStorage>()));
        services.AddScoped<GcService>();
        if (hostWorker) services.AddHostedService<GcWorker>();
        return services;
    }
}

/// <summary>
/// Bộ xử lý nền AitoGeoConvert (NFR-003): kiểm tra tệp, chạy tác vụ theo hàng đợi (một tác vụ một lúc – VPS nhỏ), cập nhật tiến độ/nhịp tim, hủy an toàn,
/// thử lại khi tiến trình mất (tối đa 2 lần), ghi tạm → xác minh → mới công bố (NFR-006), dọn tệp hết hạn (NFR-005).
/// Trên VPS chạy trong container riêng (geoconvert-worker, giới hạn RAM/CPU riêng) để không làm nghẽn AitoMonitoring.
/// </summary>
public sealed class GcWorker(IServiceScopeFactory scopes, GcStorage storage, ILogger<GcWorker> log, TimeProvider clock) : BackgroundService
{
    private readonly string _id = $"{Environment.MachineName}:{Environment.ProcessId}";
    private DateTimeOffset _lastClean = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        log.LogInformation("AitoGeoConvert worker {Id} bắt đầu, thư mục {Root}", _id, storage.Options.Root);
        while (!stop.IsCancellationRequested)
        {
            bool busy = false;
            try
            {
                busy |= await InspectOneAsync(stop);
                busy |= await EvaluateWaitingAsync(stop);
                busy |= await RunOneAsync(stop);
                await RecoverStaleAsync(stop);
                if (clock.GetUtcNow() - _lastClean > TimeSpan.FromMinutes(10)) { await CleanupAsync(stop); _lastClean = clock.GetUtcNow(); }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogError(ex, "AitoGeoConvert worker lỗi vòng lặp"); }
            if (!busy) await Task.Delay(TimeSpan.FromSeconds(2), stop).ContinueWith(_ => { });
        }
    }

    // ------------------------------------------------------------------ kiểm tra tệp
    private async Task<bool> InspectOneAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var proc = scope.ServiceProvider.GetRequiredService<GcProcessor>();
        var claimed = await db.GcFiles.FromSqlRaw("""
            UPDATE gc.file SET metadata = coalesce(metadata, jsonb_build_object()) || jsonb_build_object('inspect', 'RUNNING')
            WHERE file_id = (SELECT file_id FROM gc.file WHERE upload_status = 'UPLOADED' AND metadata->>'inspect' = 'PENDING' ORDER BY created_at LIMIT 1 FOR UPDATE SKIP LOCKED)
            RETURNING *
            """).AsNoTracking().ToListAsync(ct);
        if (claimed.Count == 0) return false;
        var f = claimed[0];
        var old = f.Metadata is null ? null : JsonNode.Parse(f.Metadata.RootElement.GetRawText())?.AsObject();
        var table = old?["tableOptions"]?.Deserialize<TableIn>(GcSpecIn.Json);
        JsonObject meta;
        var sw = Stopwatch.StartNew();
        try
        {
            meta = await Task.Run(() => proc.Inspect(f.ProjectId, f.FileId, f.Format, storage.FilePath(f.ProjectId, f.FileId), table), ct);
            if (table is not null) meta["tableOptions"] = JsonSerializer.SerializeToNode(table, GcSpecIn.Json);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var (code, msg) = Classify(ex);
            meta = new JsonObject { ["inspect"] = "FAILED", ["errorCode"] = code, ["error"] = msg };
            log.LogWarning(ex, "Kiểm tra tệp {File} lỗi", f.FileId);
        }
        meta["byteSize"] = f.ByteSize;
        meta["inspectMs"] = sw.ElapsedMilliseconds;
        meta["peakWorkingSetMb"] = Process.GetCurrentProcess().PeakWorkingSet64 / 1048576;
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE gc.file SET metadata = {meta.ToJsonString(GcProcessor.J)}::jsonb WHERE file_id = {f.FileId}", ct);
        return true;
    }

    private async Task<bool> EvaluateWaitingAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var svc = scope.ServiceProvider.GetRequiredService<GcService>();
        var waiting = await db.GcJobs.Where(j => j.Status == GcStatus.Inspecting).OrderBy(j => j.CreatedAt).Take(10).ToListAsync(ct);
        bool any = false;
        foreach (var j in waiting) { var before = j.Status; await svc.EvaluateAsync(j, false, ct); any |= j.Status != before; }
        return any;
    }

    // ------------------------------------------------------------------ chạy tác vụ
    private async Task<bool> RunOneAsync(CancellationToken stop)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var proc = scope.ServiceProvider.GetRequiredService<GcProcessor>();
        var now = clock.GetUtcNow();
        var claimed = await db.GcJobs.FromSqlInterpolated($"""
            UPDATE gc.job SET status = 'RUNNING', worker_id = {_id}, started_at = coalesce(started_at, {now}), heartbeat_at = {now}, attempt = attempt + 1, stage = 'READ', progress = 0
            WHERE job_id = (SELECT job_id FROM gc.job WHERE status = 'QUEUED' ORDER BY created_at LIMIT 1 FOR UPDATE SKIP LOCKED)
            RETURNING *
            """).AsNoTracking().ToListAsync(stop);
        if (claimed.Count == 0) return false;
        var jobId = claimed[0].JobId;
        var job = await db.GcJobs.SingleAsync(j => j.JobId == jobId, stop);
        var spec = job.Spec.Deserialize<GcSpecIn>(GcSpecIn.Json)!;
        var files = await db.GcFiles.AsNoTracking().Where(f => job.FileIds.Contains(f.FileId)).ToListAsync(stop);
        files = job.FileIds.Select(id => files.Single(f => f.FileId == id)).ToList();
        var tmp = storage.JobDir(job.ProjectId, job.JobId, "tmp"); var outDir = storage.JobDir(job.ProjectId, job.JobId, "out");
        GcStorage.DeleteDir(tmp); GcStorage.DeleteDir(outDir); Directory.CreateDirectory(tmp);
        var sw = Stopwatch.StartNew();
        var timing = new JsonObject();
        DateTimeOffset lastBeat = DateTimeOffset.MinValue;
        bool cancelled = false;
        async Task Progress(int i, string stage, double frac, string? note = null)
        {
            var p = (i + frac) / files.Count * 0.95;
            if (clock.GetUtcNow() - lastBeat < TimeSpan.FromSeconds(1) && frac is > 0 and < 1) return;
            lastBeat = clock.GetUtcNow();
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE gc.job SET stage = {stage}, progress = {p}, progress_note = {note}, heartbeat_at = {lastBeat}, status = {(stage == "VERIFY" ? GcStatus.Verifying : GcStatus.Running)} WHERE job_id = {job.JobId}", stop);
            cancelled = await db.GcJobs.AsNoTracking().Where(j => j.JobId == job.JobId).Select(j => j.CancelRequested).SingleAsync(stop);
        }
        var reports = new List<JsonObject>(); var assets = new List<GcAsset>(); var warnings = new List<GcIssue>(); var errors = new List<object>();
        var zipEntries = new List<(string, string)>();
        int ok = 0, failed = 0;
        try
        {
            var (t, checks) = await proc.BuildAsync(spec, stop);
            if (t is null) throw new GcProblem(422, checks.FirstOrDefault(c => c.Blocking)?.Code ?? GcErrors.CrsUndefined, checks.FirstOrDefault(c => c.Blocking)?.Message ?? "Không dựng được phép biến đổi");
            for (int i = 0; i < files.Count; i++)
            {
                var f = files[i];
                var meta = f.Metadata is null ? new JsonObject() : JsonNode.Parse(f.Metadata.RootElement.GetRawText())!.AsObject();
                var fileOut = Path.Combine(tmp, i.ToString("D4")); Directory.CreateDirectory(fileOut);
                var fsw = Stopwatch.StartNew();
                try
                {
                    var run = await proc.RunFileAsync(spec, t, f.FileId.ToString(), f.OriginalName, f.RelativeDir, f.Format, storage.FilePath(f.ProjectId, f.FileId), meta, fileOut,
                        (stage, frac) => Progress(i, stage, frac, $"{i + 1}/{files.Count}: {f.OriginalName}"), () => cancelled, stop);
                    run.Report["elapsedMs"] = fsw.ElapsedMilliseconds; run.Report["byteSize"] = f.ByteSize; run.Report["sha256"] = f.Sha256;
                    reports.Add(run.Report);
                    warnings.AddRange(run.Issues.Where(x => x.Severity != "info").Take(200));
                    if (run.Failed) { failed++; errors.Add(new { code = run.ErrorCode, file = f.OriginalName, messageVi = run.Issues.FirstOrDefault(x => x.Severity == "error")?.Message ?? "Lỗi xử lý", recoverable = true }); continue; }
                    ok++;
                    foreach (var (fmt, p) in run.Outputs)
                    {
                        var entry = (f.RelativeDir is null ? "" : f.RelativeDir + "/") + Path.GetFileName(p);
                        zipEntries.Add((p, entry));
                        assets.Add(new GcAsset("", entry, fmt, new FileInfo(p).Length, await GcStorage.Sha256Async(p, stop), "output", f.FileId.ToString()));
                    }
                }
                catch (OperationCanceledException) when (cancelled) { throw; }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    var (code, msg) = Classify(ex);
                    failed++; errors.Add(new { code, file = f.OriginalName, messageVi = msg, recoverable = code is not GcErrors.SecurityRejected });
                    reports.Add(new JsonObject { ["file"] = f.OriginalName, ["error"] = msg, ["errorCode"] = code });
                    log.LogWarning(ex, "Tác vụ {Job} tệp {File} lỗi", job.JobId, f.FileId);
                }
                timing[f.OriginalName] = fsw.ElapsedMilliseconds;
                if (cancelled) throw new OperationCanceledException();
            }
            // ------------------------------------------------ đóng gói (chỉ sau xác minh)
            await Progress(files.Count - 1, "PACKAGE", 0.99, "Đóng gói kết quả");
            var batch = new JsonObject
            {
                ["jobId"] = job.JobId.ToString(), ["status"] = failed == files.Count ? GcStatus.Failed : failed > 0 || warnings.Count > 0 ? GcStatus.CompletedWithWarnings : GcStatus.Completed,
                ["completedAt"] = clock.GetUtcNow().ToString("O"), ["transform"] = t.Describe, ["files"] = files.Count, ["succeeded"] = ok, ["failed"] = failed,
                ["elapsedMs"] = sw.ElapsedMilliseconds, ["timing"] = timing, ["peakWorkingSetMb"] = Process.GetCurrentProcess().PeakWorkingSet64 / 1048576,
                ["spec"] = JsonNode.Parse(job.Spec.RootElement.GetRawText()), ["worker"] = _id, ["engine"] = "AitoGeoConvert R02 · ACadSharp 3.8.35 (đọc/ghi) · biến đổi hình học + TM/Helmert nội bộ, đối chứng PROJ",
            };
            if (t.Datum is { } dd) batch["datumOperation"] = new JsonObject { ["id"] = dd.Id, ["name"] = dd.Name, ["accuracyM"] = dd.AccuracyM, ["areaOfUse"] = dd.ExtentName };
            var rj = Path.Combine(tmp, "bao-cao.json");
            File.WriteAllText(rj, new JsonObject { ["batch"] = batch, ["files"] = new JsonArray(reports.Select(r => (JsonNode)r.DeepClone()).ToArray()) }.ToJsonString(new JsonSerializerOptions(GcProcessor.J) { WriteIndented = true }));
            var rh = Path.Combine(tmp, "bao-cao.html");
            File.WriteAllText(rh, GcProcessor.Html(batch, reports));
            zipEntries.Add((rj, "bao-cao.json")); zipEntries.Add((rh, "bao-cao.html"));
            assets.Add(new GcAsset("", "bao-cao.json", "json", new FileInfo(rj).Length, await GcStorage.Sha256Async(rj, stop), "report", null));
            assets.Add(new GcAsset("", "bao-cao.html", "html", new FileInfo(rh).Length, await GcStorage.Sha256Async(rh, stop), "report", null));
            if (ok > 0)
            {
                var zp = Path.Combine(tmp, "ket-qua.zip");
                GcProcessor.Package(zp, zipEntries);
                assets.Add(new GcAsset("", "ket-qua.zip", "zip", new FileInfo(zp).Length, await GcStorage.Sha256Async(zp, stop), "package", null));
                zipEntries.Add((zp, "ket-qua.zip"));
            }
            // công bố: chuyển tmp → out với tên tài sản ổn định
            Directory.CreateDirectory(outDir);
            var published = new List<GcAsset>();
            for (int k = 0; k < assets.Count; k++)
            {
                var a = assets[k]; var id = $"a{k + 1:D3}";
                var src = zipEntries.First(z => z.Item2 == a.Name || (a.Kind == "report" && Path.GetFileName(z.Item1) == a.Name) || (a.Kind == "package" && Path.GetFileName(z.Item1) == a.Name)).Item1;
                File.Copy(src, Path.Combine(outDir, id + Path.GetExtension(a.Name)), true);
                published.Add(a with { AssetId = id });
            }
            for (int i = 0; i < files.Count; i++)
            {
                var pv = Path.Combine(tmp, i.ToString("D4"), "preview.json");
                if (File.Exists(pv)) File.Copy(pv, Path.Combine(outDir, $"preview-{i}.json"), true);
            }
            GcStorage.DeleteDir(tmp);
            job = await db.GcJobs.SingleAsync(j => j.JobId == jobId, stop);
            job.Status = batch["status"]!.GetValue<string>();
            job.Stage = "PACKAGE"; job.Progress = 1; job.ProgressNote = null; job.CompletedAt = clock.GetUtcNow();
            job.ResultAssets = JsonDocument.Parse(JsonSerializer.Serialize(published, GcProcessor.J));
            job.Warnings = JsonDocument.Parse(JsonSerializer.Serialize(warnings.Take(300), GcProcessor.J));
            job.Errors = JsonDocument.Parse(JsonSerializer.Serialize(errors, GcProcessor.J));
            job.Counts = JsonDocument.Parse(JsonSerializer.Serialize(new { files = files.Count, succeeded = ok, failed, outputs = published.Count(a => a.Kind == "output"), elapsedMs = sw.ElapsedMilliseconds }, GcProcessor.J));
            job.Verification = JsonDocument.Parse(JsonSerializer.Serialize(reports.Select(r => new { file = r["file"]?.ToString(), verification = r["verification"] }), GcProcessor.J));
            await db.SaveChangesAsync(stop);
            log.LogInformation("Tác vụ {Job}: {Status} {Ok}/{Total} tệp, {Ms} ms", job.JobId, job.Status, ok, files.Count, sw.ElapsedMilliseconds);
        }
        catch (OperationCanceledException) when (cancelled)
        {
            GcStorage.DeleteDir(tmp); GcStorage.DeleteDir(outDir);
            await Finish(db, jobId, GcStatus.Cancelled, GcErrors.JobCancelled, "Đã hủy theo yêu cầu – tệp tạm đã xóa.", stop);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            GcStorage.DeleteDir(tmp);
            var (code, msg) = Classify(ex);
            await Finish(db, jobId, GcStatus.Failed, code, msg, stop);
            log.LogWarning(ex, "Tác vụ {Job} thất bại", jobId);
        }
        return true;
    }

    private async Task Finish(AitoDbContext db, Guid jobId, string status, string code, string msg, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var j = await db.GcJobs.SingleAsync(x => x.JobId == jobId, ct);
        j.Status = status; j.CompletedAt = clock.GetUtcNow(); j.ProgressNote = null;
        j.Errors = JsonDocument.Parse(JsonSerializer.Serialize(new[] { new { code, messageVi = msg, recoverable = code is not GcErrors.SecurityRejected } }, GcProcessor.J));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Phân loại lỗi về mã ICD – không lộ đường dẫn máy chủ.</summary>
    public static (string Code, string Message) Classify(Exception ex) => ex switch
    {
        GcProblem p => (p.Code, p.Message),
        GcSecurityException s => (GcErrors.SecurityRejected, "Tệp bị từ chối vì lý do an toàn: " + s.Message),
        GcFileException f => (GcErrors.FileCorrupt, f.Message),
        OutOfMemoryException or InsufficientExecutionStackException => (GcErrors.OutOfMemory, "Không đủ bộ nhớ để xử lý tệp này trên máy chủ hiện tại."),
        IOException io when io.HResult == unchecked((int)0x80070070) || io.Message.Contains("space", StringComparison.OrdinalIgnoreCase) => (GcErrors.DiskQuota, "Máy chủ hết dung lượng đĩa tạm."),
        _ when ex.GetType().Namespace?.StartsWith("ACadSharp", StringComparison.Ordinal) == true || ex is InvalidDataException or EndOfStreamException or FormatException
            => (GcErrors.FileCorrupt, "Tệp hỏng hoặc không đọc được: " + ex.Message.Split('\n')[0]),
        _ => ("INTERNAL_ERROR", "Lỗi xử lý không mong đợi – đã ghi nhật ký."),
    };

    // ------------------------------------------------------------------ phục hồi + dọn dẹp
    private async Task RecoverStaleAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var limit = clock.GetUtcNow().AddMinutes(-3);
        var stale = await db.GcJobs.Where(j => (j.Status == GcStatus.Running || j.Status == GcStatus.Verifying) && j.HeartbeatAt < limit).ToListAsync(ct);
        foreach (var j in stale)
        {
            if (j.CancelRequested) { j.Status = GcStatus.Cancelled; j.CompletedAt = clock.GetUtcNow(); }
            else if (j.Attempt < 2) { j.Status = GcStatus.Queued; j.ProgressNote = "Tiến trình xử lý dừng đột ngột – tự chạy lại (lần 2)"; }
            else
            {
                j.Status = GcStatus.Failed; j.CompletedAt = clock.GetUtcNow();
                j.Errors = JsonDocument.Parse(JsonSerializer.Serialize(new[] { new { code = GcErrors.OutOfMemory, messageVi = "Tiến trình xử lý dừng đột ngột hai lần (thường do vượt giới hạn bộ nhớ của máy chủ).", recoverable = false } }, GcProcessor.J));
            }
        }
        if (stale.Count > 0) await db.SaveChangesAsync(ct);
        // giới hạn thời gian chạy
        var tl = clock.GetUtcNow().AddMinutes(-storage.Options.JobTimeoutMinutes);
        foreach (var j in await db.GcJobs.Where(j => (j.Status == GcStatus.Running || j.Status == GcStatus.Verifying) && j.StartedAt < tl && !j.CancelRequested).ToListAsync(ct))
            j.CancelRequested = true;
        await db.SaveChangesAsync(ct);
    }

    private async Task CleanupAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var now = clock.GetUtcNow();
        foreach (var f in await db.GcFiles.Where(f => f.ExpiresAt < now && f.UploadStatus != "EXPIRED").OrderBy(f => f.ExpiresAt).Take(500).ToListAsync(ct))
        {
            GcStorage.DeleteFile(storage.FilePath(f.ProjectId, f.FileId)); GcStorage.DeleteDir(storage.PartsDir(f.ProjectId, f.FileId)); GcStorage.DeleteDir(storage.InspectDir(f.ProjectId, f.FileId));
            f.UploadStatus = "EXPIRED";
        }
        foreach (var j in await db.GcJobs.Where(j => j.ExpiresAt < now && j.ResultAssets != null).OrderBy(j => j.ExpiresAt).Take(500).ToListAsync(ct))
        {
            GcStorage.DeleteDir(Path.GetDirectoryName(storage.JobDir(j.ProjectId, j.JobId, "out"))!);
            j.ResultAssets = null; j.ProgressNote = "Kết quả đã hết hạn lưu và được xóa";
        }
        await db.SaveChangesAsync(ct);
    }
}
