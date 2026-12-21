using AitoGSM.Domain.Engineering;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AitoGSM.Infrastructure.Engineering;

/// <summary>Chạy MỘT khúc tính lại (≤ 30 ngày) của một công thức. Mặc định gọi lõi tính thật; kiểm thử thay bằng bộ giả.</summary>
public interface IRecalcChunkRunner
{
    Task RunAsync(Guid formulaId, DateTimeOffset from, DateTimeOffset to, string reason, string actor, CancellationToken ct);
}

/// <summary>Gọi <see cref="EngineeringService.RecalculateAsync"/> (không sửa ruột lõi tính) – mỗi khúc một scope riêng để DbContext không phình theo số khúc.</summary>
public sealed class EngineRecalcChunkRunner(IServiceScopeFactory scopes) : IRecalcChunkRunner
{
    public async Task RunAsync(Guid formulaId, DateTimeOffset from, DateTimeOffset to, string reason, string actor, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<EngineeringService>().RecalculateAsync(formulaId, from, to, reason, actor, ct);
    }
}

/// <summary>
/// QM-13: hàng đợi tính lại nền (eng.recalc_job). API chỉ XẾP việc (trả 202 + mã tác vụ); worker trong tiến trình thu-nhan lấy việc bằng
/// FOR UPDATE SKIP LOCKED (nhiều worker không giẫm nhau), chạy từng khúc 30 ngày, ghi tiến độ sau MỖI khúc → khởi động lại chạy tiếp từ khúc chưa xong
/// (khúc dở dang chạy lại là an toàn: lần tính RECALC mới thay bản cũ, số gốc không đổi). Tác vụ RUNNING mất nhịp tim quá <see cref="StaleAfter"/>
/// (tiến trình chết đột ngột) được worker khác nhận lại.
/// </summary>
public sealed class RecalcJobService(AitoDbContext db, AccessService access, TimeProvider clock, ILogger<RecalcJobService> log)
{
    /// <summary>Một khúc 30 ngày thường xong trong vài giây – 5 phút không có nhịp tim coi như worker đã chết.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(5);
    public const string SystemActor = "he-thong:tinh-lai";
    public const string DefaultReason = "Đính chính hệ số / zero khi thiết lập cảm biến";

    /// <summary>Xếp tính lại toàn bộ khoảng hiệu lực của các công thức (như vòng đồng bộ cũ). Công thức đang có tác vụ CHỜ chưa chạy → dùng lại tác vụ đó.</summary>
    public async Task<List<RecalcJob>> EnqueueAsync(IReadOnlyList<Guid> formulas, string actor, string reason, string correlationId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var jobs = new List<RecalcJob>();
        foreach (var id in formulas.Distinct())
        {
            var f = await db.Formulas.AsNoTracking().SingleOrDefaultAsync(x => x.FormulaId == id, ct);
            if (f is null) continue;
            var to = (f.EffectiveTo ?? now).AddSeconds(1); // gồm cả mốc cuối (như vòng cũ: end + 1 s)
            if (to <= f.EffectiveFrom) continue;
            var waiting = await db.RecalcJobs.FirstOrDefaultAsync(j => j.FormulaId == id && j.Status == RecalcPlan.Queued && j.ChunkDone == 0, ct);
            if (waiting is not null)
            {
                if (to > waiting.ToTime) { waiting.ToTime = to; waiting.ChunkCount = RecalcPlan.ChunkCount(waiting.FromTime, to); }
                jobs.Add(waiting);
                continue;
            }
            var job = new RecalcJob
            {
                JobId = Guid.CreateVersion7(), ProjectId = f.ProjectId, FormulaId = id, FromTime = f.EffectiveFrom, ToTime = to,
                ChunkCount = RecalcPlan.ChunkCount(f.EffectiveFrom, to), Status = RecalcPlan.Queued, Reason = Trim(reason, 500), RequestedBy = Trim(actor, 100),
                CreatedAt = now, NextAttemptAt = now,
            };
            db.RecalcJobs.Add(job);
            access.Audit(actor, "recalc.queue", "recalc_job", job.JobId, f.ProjectId,
                new { formulaId = id, from = job.FromTime, to = job.ToTime, chunks = job.ChunkCount, reason = job.Reason }, correlationId);
            jobs.Add(job);
        }
        await db.SaveChangesAsync(ct);
        return jobs;
    }

    /// <summary>Nhận một tác vụ: CHỜ đến hạn, hoặc ĐANG CHẠY mà mất nhịp tim. Không nhận khi cùng công thức đang có worker sống chạy.</summary>
    public async Task<RecalcJob?> ClaimAsync(string workerId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var stale = now - StaleAfter;
        var rows = await db.RecalcJobs.FromSqlInterpolated($"""
            UPDATE eng.recalc_job SET status = 'RUNNING', worker_id = {workerId}, started_at = coalesce(started_at, {now}), heartbeat_at = {now}
            WHERE job_id = (
              SELECT j.job_id FROM eng.recalc_job j
              WHERE ((j.status = 'QUEUED' AND j.next_attempt_at <= {now}) OR (j.status = 'RUNNING' AND j.heartbeat_at < {stale}))
                AND NOT EXISTS (SELECT 1 FROM eng.recalc_job r WHERE r.formula_id = j.formula_id AND r.job_id <> j.job_id
                                AND r.status = 'RUNNING' AND r.heartbeat_at >= {stale})
              ORDER BY j.created_at LIMIT 1 FOR UPDATE SKIP LOCKED)
            RETURNING *
            """).AsNoTracking().ToListAsync(ct);
        return rows.Count == 0 ? null : rows[0];
    }

    /// <summary>Nhận và chạy hết một tác vụ. Trả false khi không có việc. Bị hủy (tiến trình tắt) → trả tác vụ về CHỜ, giữ tiến độ, rồi ném lại OperationCanceledException.</summary>
    public async Task<bool> RunNextAsync(string workerId, IRecalcChunkRunner runner, CancellationToken ct)
    {
        var job = await ClaimAsync(workerId, ct);
        if (job is null) return false;
        if (job.ChunkDone > 0) log.LogInformation("Tính lại {Job}: tiếp tục từ khúc {N}/{Total}", job.JobId, job.ChunkDone + 1, job.ChunkCount);
        var skipped = 0;
        try
        {
            for (var i = job.ChunkDone; i < job.ChunkCount; i++)
            {
                ct.ThrowIfCancellationRequested();
                var (from, to) = RecalcPlan.Chunk(job.FromTime, job.ToTime, i);
                var skip = 0;
                try { await runner.RunAsync(job.FormulaId, from, to, job.Reason, job.RequestedBy, ct); }
                catch (InvalidOperationException ex)
                {
                    // như vòng đồng bộ cũ: khúc vượt số mẫu tối đa của lõi tính → ghi cảnh báo, chạy tiếp khúc sau
                    skip = 1; skipped++;
                    log.LogWarning(ex, "Tính lại {Job} khúc {From:o}: {Msg}", job.JobId, from, ex.Message);
                }
                // khúc đã xong phải được ghi dù tiến trình đang tắt (CancellationToken.None) – lần sau không chạy lại khúc này
                var owned = await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE eng.recalc_job SET chunk_done = {i + 1}, heartbeat_at = {clock.GetUtcNow()}, skipped_chunks = skipped_chunks + {skip}, failures = 0
                    WHERE job_id = {job.JobId} AND worker_id = {workerId} AND status = 'RUNNING'
                    """, CancellationToken.None);
                if (owned == 0) { log.LogWarning("Tính lại {Job}: tác vụ đã được worker khác nhận lại – dừng.", job.JobId); return true; }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE eng.recalc_job SET status = 'QUEUED', worker_id = NULL, heartbeat_at = NULL WHERE job_id = {job.JobId} AND worker_id = {workerId} AND status = 'RUNNING'",
                CancellationToken.None);
            throw;
        }
        catch (Exception ex)
        {
            var failures = job.Failures + 1;
            var msg = Trim(ex.Message, 1000);
            if (RecalcPlan.GiveUp(failures))
            {
                await Finish(job, workerId, RecalcPlan.Failed, failures, msg);
                access.Audit(SystemActor, "recalc.failed", "recalc_job", job.JobId, job.ProjectId, new { job.FormulaId, failures, error = msg }, "recalc");
                await db.SaveChangesAsync(CancellationToken.None);
                log.LogError(ex, "Tính lại {Job}: lỗi {N} lần liên tiếp – dừng (FAILED).", job.JobId, failures);
            }
            else
            {
                var next = clock.GetUtcNow() + RecalcPlan.RetryDelay(failures);
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE eng.recalc_job SET status = 'QUEUED', worker_id = NULL, heartbeat_at = NULL, failures = {failures}, error = {msg}, next_attempt_at = {next}
                    WHERE job_id = {job.JobId} AND worker_id = {workerId}
                    """, CancellationToken.None);
                log.LogWarning(ex, "Tính lại {Job}: lỗi lần {N}, thử lại lúc {Next:o}", job.JobId, failures, next);
            }
            return true;
        }
        await Finish(job, workerId, RecalcPlan.Done, 0, null);
        access.Audit(SystemActor, "recalc.done", "recalc_job", job.JobId, job.ProjectId,
            new { job.FormulaId, chunks = job.ChunkCount, skipped, requestedBy = job.RequestedBy }, "recalc");
        await db.SaveChangesAsync(CancellationToken.None);
        return true;
    }

    private Task<int> Finish(RecalcJob job, string workerId, string status, int failures, string? error) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE eng.recalc_job SET status = {status}, finished_at = {clock.GetUtcNow()}, heartbeat_at = {clock.GetUtcNow()}, failures = {failures},
              error = coalesce({error}, error)
            WHERE job_id = {job.JobId} AND worker_id = {workerId}
            """, CancellationToken.None);

    private static string Trim(string s, int max) => s.Length > max ? s[..max] : s;
}

/// <summary>
/// QM-13: worker tính lại nền – chạy trong tiến trình có thu nhận (Acquisition:Mode = InProcess | Worker, tức «thu-nhan»), cần ClickHouse.
/// Tắt riêng bằng Recalc:WorkerEnabled=false. Một tác vụ một lúc (VPS nhỏ); nhiều bản sao tiến trình vẫn an toàn nhờ SKIP LOCKED.
/// </summary>
public sealed class RecalcJobWorker(IServiceScopeFactory scopes, IRecalcChunkRunner runner, Events.EventBell bell, ILogger<RecalcJobWorker> log) : BackgroundService
{
    public static readonly TimeSpan Idle = TimeSpan.FromSeconds(3);
    private readonly string _id = $"{Environment.MachineName}:{Environment.ProcessId}:recalc";

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(15), stop); } catch (OperationCanceledException) { return; } // để worker raw áp schema ClickHouse trước
        while (!stop.IsCancellationRequested)
        {
            var busy = false;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                busy = await scope.ServiceProvider.GetRequiredService<RecalcJobService>().RunNextAsync(_id, runner, stop);
                if (busy) await bell.RingAsync(Events.EventBell.Alarm, stop); // kết quả mới → đánh giá cảnh báo
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogError(ex, "Tính lại nền: lỗi vòng lặp, thử lại sau."); }
            if (!busy) try { await Task.Delay(Idle, stop); } catch (OperationCanceledException) { break; }
        }
    }
}
