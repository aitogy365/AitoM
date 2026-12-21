using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Domain.Access;
using AitoGSM.Domain.Engineering;
using AitoGSM.Infrastructure.Engineering;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.TimeSeries;

/// <summary>
/// QM-13 (quy mô 1000 cảm biến): tính lại khi sửa hệ số/zero chạy NỀN (bảng eng.recalc_job + worker trong tiến trình thu-nhan), không trong yêu cầu HTTP.
/// Lõi tính thật cần ClickHouse – ở đây thay bằng bộ chạy khúc giả để kiểm thử hàng đợi với PostgreSQL THẬT: tạo tác vụ → chạy hết → DONE;
/// khởi động lại giữa chừng tiếp tục từ khúc chưa xong; hai worker không chạy trùng; xem trạng thái theo quyền dự án.
/// </summary>
public sealed class RecalcJobTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    /// <summary>Bộ chạy khúc giả: ghi lại từng khúc đã chạy (an toàn đa luồng), có thể chậm hoặc hủy sau N khúc.</summary>
    private sealed class FakeRunner(TimeSpan? delay = null, int? cancelAfter = null, CancellationTokenSource? cts = null) : IRecalcChunkRunner
    {
        public ConcurrentQueue<(Guid Formula, DateTimeOffset From, DateTimeOffset To)> Chunks { get; } = new();
        public async Task RunAsync(Guid formulaId, DateTimeOffset from, DateTimeOffset to, string reason, string actor, CancellationToken ct)
        {
            if (delay is { } d) await Task.Delay(d, ct);
            Chunks.Enqueue((formulaId, from, to));
            if (cancelAfter is { } n && Chunks.Count >= n) cts!.Cancel();
        }
    }

    private async Task<Guid> TaoCongThuc(AitoDbContext db, int daysAgo)
    {
        // các ca dùng chung một CSDL và hàng đợi lấy việc cũ nhất trước → khép việc còn treo của ca trước để mỗi ca tất định
        await db.Database.ExecuteSqlRawAsync("UPDATE eng.recalc_job SET status = 'DONE', finished_at = now() WHERE status IN ('QUEUED','RUNNING')");
        var q = new QuantityDefinition { QuantityId = Guid.CreateVersion7(), Code = "qm13_" + Guid.NewGuid().ToString("N")[..8], Dimension = "pressure", CanonicalUnit = "kPa" };
        var outM = new Measurement { MeasurementId = Guid.CreateVersion7(), ProjectId = fx.Seed.Project, QuantityId = q.QuantityId, Code = "QM13-" + Guid.NewGuid().ToString("N")[..8] };
        var s = new PhysicalSensor { SensorId = Guid.CreateVersion7(), Manufacturer = "HU-CAU", ModelCode = "VW", SerialNumber = "QM13-" + Guid.NewGuid().ToString("N")[..8] };
        db.AddRange(q, outM, s);
        await db.SaveChangesAsync();
        var f = new FormulaVersion
        {
            FormulaId = Guid.CreateVersion7(), ProjectId = fx.Seed.Project, OutputMeasurementId = outM.MeasurementId, SensorId = s.SensorId, Method = "VW_LINEAR",
            FrequencyMeasurementId = fx.Seed.Measurement, Parameters = JsonDocument.Parse("{}"), EffectiveFrom = DateTimeOffset.UtcNow.AddDays(-daysAgo),
            RecordedAt = DateTimeOffset.UtcNow, Status = "APPROVED", CreatedBy = "kiem-thu",
        };
        db.Formulas.Add(f);
        await db.SaveChangesAsync();
        return f.FormulaId;
    }

    private static async Task<RecalcJob> Job(AitoDbContext db, Guid id) => await db.RecalcJobs.AsNoTracking().SingleAsync(j => j.JobId == id);

    [PostgresFact]
    public async Task TaoTacVu_WorkerChayHetCacKhuc_DONE_CoNhatKy()
    {
        using var scope = fx.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var svc = scope.ServiceProvider.GetRequiredService<RecalcJobService>();
        var formula = await TaoCongThuc(db, 100);

        var jobs = await svc.EnqueueAsync([formula], "nguoi-sua", "Đính chính hệ số", "qm13-a", default);
        var job = Assert.Single(jobs);
        Assert.Equal(RecalcPlan.Queued, job.Status);
        Assert.Equal(4, job.ChunkCount); // 100 ngày → 4 khúc 30 ngày
        Assert.Equal(fx.Seed.Project, job.ProjectId);
        Assert.True(await db.AuditEvents.AnyAsync(a => a.Action == "recalc.queue" && a.TargetId == job.JobId));

        // gửi lại khi tác vụ cũ còn chờ → dùng lại, không tạo trùng
        var again = await svc.EnqueueAsync([formula], "nguoi-sua", "Đính chính hệ số", "qm13-a2", default);
        Assert.Equal(job.JobId, Assert.Single(again).JobId);

        var run = new FakeRunner();
        Assert.True(await svc.RunNextAsync("w1", run, default));
        var done = await Job(db, job.JobId);
        Assert.Equal((RecalcPlan.Done, 4, 100), (done.Status, done.ChunkDone, RecalcPlan.Percent(done.ChunkDone, done.ChunkCount)));
        Assert.NotNull(done.FinishedAt);
        Assert.Equal(4, run.Chunks.Count);
        Assert.All(run.Chunks, c => Assert.Equal(formula, c.Formula));
        var list = run.Chunks.ToList();
        Assert.Equal(done.FromTime, list[0].From);
        for (var i = 1; i < list.Count; i++) Assert.Equal(list[i - 1].To, list[i].From); // liền nhau, không chồng/hở
        Assert.Equal(done.ToTime, list[^1].To);
        Assert.True(await db.AuditEvents.AnyAsync(a => a.Action == "recalc.done" && a.TargetId == job.JobId));
        Assert.False(await svc.RunNextAsync("w1", run, default)); // hết việc
    }

    [PostgresFact]
    public async Task KhoiDongLaiGiuaChung_TiepTucTuKhucChuaXong()
    {
        using var scope = fx.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var svc = scope.ServiceProvider.GetRequiredService<RecalcJobService>();

        // (a) dừng êm (tiến trình nhận lệnh tắt) sau 2 khúc → về QUEUED, giữ tiến độ; lần sau chỉ chạy 2 khúc còn lại
        var f1 = await TaoCongThuc(db, 100);
        var j1 = Assert.Single(await svc.EnqueueAsync([f1], "nguoi-sua", "Đính chính", "qm13-b", default));
        using var cts = new CancellationTokenSource();
        var first = new FakeRunner(cancelAfter: 2, cts: cts);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => svc.RunNextAsync("w-tat", first, cts.Token));
        var mid = await Job(db, j1.JobId);
        Assert.Equal((RecalcPlan.Queued, 2), (mid.Status, mid.ChunkDone));
        var second = new FakeRunner();
        Assert.True(await svc.RunNextAsync("w-moi", second, default));
        Assert.Equal(2, second.Chunks.Count);
        Assert.Equal(RecalcPlan.Chunk(mid.FromTime, mid.ToTime, 2).From, second.Chunks.First().From);
        Assert.Equal(RecalcPlan.Done, (await Job(db, j1.JobId)).Status);

        // (b) tiến trình chết đột ngột: tác vụ kẹt RUNNING, nhịp tim cũ → worker khác nhận lại, chạy tiếp từ khúc 3
        var f2 = await TaoCongThuc(db, 100);
        var j2 = Assert.Single(await svc.EnqueueAsync([f2], "nguoi-sua", "Đính chính", "qm13-c", default));
        var old = DateTimeOffset.UtcNow - RecalcJobService.StaleAfter - TimeSpan.FromMinutes(1);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE eng.recalc_job SET status = 'RUNNING', worker_id = 'w-chet', chunk_done = 3, heartbeat_at = {old}, started_at = {old} WHERE job_id = {j2.JobId}");
        var third = new FakeRunner();
        Assert.True(await svc.RunNextAsync("w-cuu", third, default));
        Assert.Single(third.Chunks);
        var d2 = await Job(db, j2.JobId);
        Assert.Equal((RecalcPlan.Done, 4, "w-cuu"), (d2.Status, d2.ChunkDone, d2.WorkerId));

        // tác vụ RUNNING có nhịp tim mới (worker khác đang chạy) → KHÔNG bị nhận lại
        var f3 = await TaoCongThuc(db, 40);
        var j3 = Assert.Single(await svc.EnqueueAsync([f3], "nguoi-sua", "Đính chính", "qm13-d", default));
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE eng.recalc_job SET status = 'RUNNING', worker_id = 'w-song', heartbeat_at = {DateTimeOffset.UtcNow} WHERE job_id = {j3.JobId}");
        Assert.False(await svc.RunNextAsync("w-khac", new FakeRunner(), default));
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE eng.recalc_job SET status = 'DONE', finished_at = now() WHERE job_id = {j3.JobId}");
    }

    [PostgresFact]
    public async Task HaiWorker_KhongChayTrungKhuc()
    {
        Guid formula, jobId;
        using (var scope = fx.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            formula = await TaoCongThuc(db, 100);
            jobId = Assert.Single(await scope.ServiceProvider.GetRequiredService<RecalcJobService>().EnqueueAsync([formula], "nguoi-sua", "Đính chính", "qm13-e", default)).JobId;
        }
        var shared = new FakeRunner(delay: TimeSpan.FromMilliseconds(150));
        async Task<bool> Worker(string id)
        {
            using var scope = fx.Factory.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<RecalcJobService>().RunNextAsync(id, shared, default);
        }
        var r = await Task.WhenAll(Worker("w-a"), Worker("w-b"));
        Assert.Equal(1, r.Count(x => x)); // chỉ một worker nhận được tác vụ (FOR UPDATE SKIP LOCKED)
        var chunks = shared.Chunks.Where(c => c.Formula == formula).ToList();
        Assert.Equal(4, chunks.Count);
        Assert.Equal(4, chunks.Select(c => c.From).Distinct().Count());
        using var s2 = fx.Factory.Services.CreateScope();
        Assert.Equal(RecalcPlan.Done, (await Job(s2.ServiceProvider.GetRequiredService<AitoDbContext>(), jobId)).Status);
    }

    [PostgresFact]
    public async Task XemTrangThai_TheoQuyenDuAn()
    {
        Guid jobId;
        using (var scope = fx.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
            var formula = await TaoCongThuc(db, 45);
            jobId = Assert.Single(await scope.ServiceProvider.GetRequiredService<RecalcJobService>().EnqueueAsync([formula], "nguoi-sua", "Đính chính", "qm13-f", default)).JobId;
        }
        var p = fx.Seed.Project;
        var url = $"/api/v1/projects/{p}/recalc-jobs/{jobId}";

        var anon = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync(url)).StatusCode);

        var admin = await User(fx.Seed.Admin);
        var r = await admin.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var j = await r.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((RecalcPlan.Queued, 0, 2), (j.GetProperty("status").GetString(), j.GetProperty("percent").GetInt32(), j.GetProperty("chunkCount").GetInt32()));
        var all = await (await admin.GetAsync($"/api/v1/projects/{p}/recalc-jobs?active=true")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(all.EnumerateArray(), x => x.GetProperty("jobId").GetGuid() == jobId);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/projects/{fx.Seed.OtherProject}/recalc-jobs/{jobId}")).StatusCode); // sai dự án

        var viewer = await User(fx.Seed.Viewer); // khách hàng được cấp dự án → xem được
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync(url)).StatusCode);
        var outsider = await User(fx.Seed.Outsider); // khách hàng khác → không thấy (404, không lộ tồn tại)
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/v1/projects/{p}/recalc-jobs")).StatusCode);
    }

    private async Task<HttpClient> User(Account a)
    {
        var c = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new LoginRequest(a.Email, SeedData.Password)) };
        req.Headers.Add(UserAuth.CsrfHeader, "1");
        Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(req)).StatusCode);
        return c;
    }
}
