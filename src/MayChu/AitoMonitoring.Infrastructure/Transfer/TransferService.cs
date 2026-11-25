using System.Text;
using AitoMonitoring.Infrastructure.Access;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.Infrastructure.TimeSeries;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AitoMonitoring.Infrastructure.Transfer;

public sealed record TransferRunResult(string Status, int Records, IReadOnlyList<string> Files, string? Error);

/// <summary>
/// Truyền số liệu quan trắc về cơ quan quản lý (TT 17/2021 Phụ lục III; TT 64/2025):
///  • gửi giá trị kỹ thuật (cảm biến có công thức) hoặc số đo (chưa có công thức) của các cảm biến được chọn, theo chu kỳ của nơi nhận;
///  • KHÔNG TRUYỀN TRÙNG: mốc "đã gửi đến" (SentUntil) tính theo THỜI ĐIỂM SỐ LIỆU VỀ MÁY CHỦ (kết quả kỹ thuật: lần tính đầu; số đo: lúc lưu),
///    chỉ tiến khi gửi thành công → số đo về muộn (máy thu thập gửi bù sau mất mạng) vẫn được gửi, mỗi số đúng một lần;
///  • TRUYỀN BÙ: gửi lỗi → giữ mốc, lượt sau gửi lại cả khoảng gián đoạn (chia khối 24 giờ);
///  • trễ an toàn 30 giây để kho số liệu kịp ghi (Phụ lục III: chậm nhất 5 phút sau khi có kết quả);
///  • gián đoạn &gt; 12 giờ → hiện cảnh báo "phải thông báo cơ quan bằng văn bản/email".
/// </summary>
public sealed class TransferService(AitoDbContext db, EngineeringQueries eng, MfaService crypto, ITransferTransport transport, TimeProvider clock,
    ILogger<TransferService> log)
{
    public static readonly TimeSpan SettleLag = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan MaxChunk = TimeSpan.FromHours(24);
    public static readonly TimeSpan GapNotice = TimeSpan.FromHours(12);

    // ------------------------------------------------------------------ bí mật
    public byte[] Protect(Guid destinationId, string secret)
    {
        if (!crypto.Configured) throw new TransferException("Máy chủ chưa có khóa mã hóa (Security:MfaKey) – không lưu được mật khẩu.");
        return crypto.Protect(destinationId, Encoding.UTF8.GetBytes(secret));
    }

    public string? Reveal(TransferDestination d) =>
        d.SecretEnc is { Length: > 0 } b && crypto.Configured ? Encoding.UTF8.GetString(crypto.Unprotect(d.DestinationId, b)) : null;

    // ------------------------------------------------------------------ chạy định kỳ
    /// <summary>Chạy các nơi nhận đã đến hạn. Trả số lần gửi thành công có số liệu.</summary>
    public async Task<int> RunDueAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var due = await db.TransferDestinations.Where(d => d.Enabled).ToListAsync(ct);
        var n = 0;
        foreach (var d in due.Where(d => d.LastRunAt is null || now - d.LastRunAt >= TimeSpan.FromMinutes(d.IntervalMinutes)))
        {
            // khoảng chưa gửi có thể dài (mất mạng nhiều ngày) → gửi bù từng khối 24 giờ, tối đa 7 khối mỗi lượt
            for (var chunk = 0; chunk < 7; chunk++)
            {
                var to = Min(now - SettleLag, d.SentUntil + MaxChunk);
                if (to <= d.SentUntil) break;
                var r = await RunWindowAsync(d, d.SentUntil, to, "AUTO", null, ct);
                if (r.Status == "FAILED") break;
                if (r.Records > 0) n++;
                if (to >= now - SettleLag) break;
            }
            d.LastRunAt = now;
            await db.SaveChangesAsync(ct);
        }
        return n;
    }

    /// <summary>
    /// Một lần gửi cửa sổ [from, to). AUTO: thành công → tiến mốc; thất bại → giữ mốc (truyền bù). RESEND: gửi lại theo yêu cầu, không đổi mốc.
    /// Cửa sổ rỗng (AUTO) → tiến mốc, không ghi nhật ký (tránh nhật ký rác).
    /// </summary>
    public async Task<TransferRunResult> RunWindowAsync(TransferDestination d, DateTimeOffset from, DateTimeOffset to, string kind, string? actor, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        List<TransferRecord> records;
        try { records = await CollectAsync(d, from, to, byArrival: kind == "AUTO", ct); }
        catch (Exception ex) when (ex is ClickHouseException or HttpRequestException)
        {
            return await LogAsync(d, kind, from, to, 0, "FAILED", [], $"Kho số liệu tạm không đọc được: {ex.Message}", actor, now, advance: false, ct);
        }
        if (records.Count == 0)
        {
            if (kind == "AUTO") { d.SentUntil = to; await db.SaveChangesAsync(ct); return new("EMPTY", 0, [], null); }
            return await LogAsync(d, kind, from, to, 0, "EMPTY", [], "Không có số liệu trong khoảng này.", actor, now, advance: false, ct);
        }
        var files = TransferFormats.Build(d.Format, d.ProvinceCode, d.FacilityCode, records, now, d.Separator);
        try
        {
            await transport.SendAsync(d, Reveal(d), files, ct);
            return await LogAsync(d, kind, from, to, records.Count, "OK", files.Select(f => f.FileName).ToList(), null, actor, now, advance: kind == "AUTO", ct);
        }
        catch (TransferException ex)
        {
            log.LogWarning("Truyền dữ liệu {Name}: {Error}", d.Name, ex.Message);
            return await LogAsync(d, kind, from, to, records.Count, "FAILED", files.Select(f => f.FileName).ToList(), ex.Message, actor, now, advance: false, ct);
        }
    }

    /// <summary>Xem trước tệp/gói tin của <paramref name="hours"/> giờ gần nhất – KHÔNG gửi.</summary>
    public async Task<(List<TransferPayload> Files, int Records)> PreviewAsync(TransferDestination d, int hours, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var records = await CollectAsync(d, now - TimeSpan.FromHours(Math.Clamp(hours, 1, 72)), now, byArrival: false, ct);
        return (records.Count == 0 ? [] : TransferFormats.Build(d.Format, d.ProvinceCode, d.FacilityCode, records, now, d.Separator), records.Count);
    }

    /// <summary>
    /// Số liệu của các cảm biến được chọn: kết quả kỹ thuật hiện hành nếu cảm biến có công thức, không thì số đo.
    /// byArrival = true (gửi tự động): theo thời điểm số liệu về máy chủ trong cửa sổ; false (xem trước / gửi lại theo yêu cầu): theo thời điểm đo trong [from, to).
    /// </summary>
    public async Task<List<TransferRecord>> CollectAsync(TransferDestination d, DateTimeOffset from, DateTimeOffset to, bool byArrival, CancellationToken ct)
    {
        var items = await db.TransferItems.AsNoTracking().Where(i => i.DestinationId == d.DestinationId).OrderBy(i => i.SortOrder).ToListAsync(ct);
        var ids = items.Select(i => i.MeasurementId).ToList();
        var outputs = (await db.Formulas.AsNoTracking().Where(f => ids.Contains(f.OutputMeasurementId) && f.Status == ApprovalStatuses.Approved)
            .Select(f => f.OutputMeasurementId).Distinct().ToListAsync(ct)).ToHashSet();
        var list = new List<TransferRecord>();
        foreach (var i in items)
        {
            if (outputs.Contains(i.MeasurementId))
            {
                var rows = byArrival ? await eng.FirstComputedAsync(d.ProjectId, i.MeasurementId, from, to, 20000, ct)
                    : await eng.CurrentAsync(d.ProjectId, i.MeasurementId, from, to, 20000, ct);
                foreach (var r in rows)
                    if (r.Value is { } v && double.IsFinite(v))
                        list.Add(new(i.StationCode, i.ParameterCode, v, i.Unit, Utc(r.MeasuredAt), TransferFormats.StatusFromQuality(r.Quality)));
            }
            else
            {
                // số đo: theo lúc lưu (persisted_at ∈ (from, to]) hoặc theo thời điểm đo [from, to)
                var rows = byArrival ? await eng.InputsAfterAsync(d.ProjectId, i.MeasurementId, from, to, 20000, ct)
                    : (await eng.InputsByTimeAsync(d.ProjectId, i.MeasurementId, from, to, 20000, ct)).Where(r => Utc(r.MeasuredAt) < to).ToList();
                foreach (var r in rows)
                    if (r.RawNumber is { } v && double.IsFinite(v))
                        list.Add(new(i.StationCode, i.ParameterCode, v, i.Unit, Utc(r.MeasuredAt),
                            r.QualitySource is { Length: > 0 } ? TransferFormats.DeviceError : TransferFormats.Measuring));
            }
        }
        return list;
    }

    private async Task<TransferRunResult> LogAsync(TransferDestination d, string kind, DateTimeOffset from, DateTimeOffset to, int records, string status,
        List<string> files, string? error, string? actor, DateTimeOffset started, bool advance, CancellationToken ct)
    {
        db.TransferLogs.Add(new TransferLog
        {
            LogId = Guid.CreateVersion7(), DestinationId = d.DestinationId, ProjectId = d.ProjectId, Kind = kind, StartedAt = started, FinishedAt = clock.GetUtcNow(),
            PeriodFrom = from, PeriodTo = to, Records = records, Status = status, Files = files.Count == 0 ? null : string.Join("\n", files.Take(50)),
            Error = error is { Length: > 1000 } e ? e[..1000] : error, Actor = actor,
        });
        if (status == "OK") { d.LastSuccessAt = clock.GetUtcNow(); if (kind == "AUTO") d.LastError = null; }
        if (status == "FAILED" && kind == "AUTO") d.LastError = error;
        if (advance) d.SentUntil = to;
        await db.SaveChangesAsync(ct);
        return new(status, records, files, error);
    }

    private static DateTimeOffset Utc(DateTime t) => new(DateTime.SpecifyKind(t, DateTimeKind.Utc));
    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;
}

/// <summary>Chạy truyền dữ liệu mỗi 30 giây (từng nơi nhận theo chu kỳ riêng). Lỗi chỉ ghi log, lượt sau thử lại.</summary>
public sealed class TransferWorker(IServiceScopeFactory scopes, ILogger<TransferWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(30), ct); } catch (OperationCanceledException) { return; }
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var n = await scope.ServiceProvider.GetRequiredService<TransferService>().RunDueAsync(ct);
                if (n > 0) log.LogInformation("Truyền dữ liệu: {N} lần gửi thành công", n);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogError(ex, "Truyền dữ liệu: lỗi, thử lại lượt sau."); }
            try { await Task.Delay(TimeSpan.FromSeconds(30), ct); } catch (OperationCanceledException) { }
        }
    }
}
