using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace AitoGSM.Infrastructure.Events;

/// <summary>
/// Chuông báo sự kiện – tầng ② «xử lý theo sự kiện» (Kiến trúc tổng thể R01, chủ dự án chốt 15/12/2026).
/// Có số mới là đánh thức worker ngay thay vì chờ vòng quét (raw 2 s, engine 30 s, cảnh báo 15 s). Dùng PostgreSQL LISTEN/NOTIFY nên đi được
/// giữa các tiến trình / container (worker tách riêng vẫn nghe được). Vòng quét định kỳ GIỮ LẠI làm lưới an toàn: mất chuông không mất số.
/// </summary>
public sealed class EventBell
{
    /// <summary>Tiếp nhận đã ghi sổ + outbox (phát TRONG giao dịch tiếp nhận – chỉ đi khi giao dịch thành công).</summary>
    public const string Raw = "aito_raw";
    /// <summary>Số đo thô đã vào ClickHouse – đến lượt tính giá trị kỹ thuật.</summary>
    public const string Engineering = "aito_eng";
    /// <summary>Đã có kết quả kỹ thuật mới – đến lượt đánh giá cảnh báo.</summary>
    public const string Alarm = "aito_alarm";
    /// <summary>Giá trị hiện thời của một dự án vừa đổi (payload = mã dự án) – đẩy SSE ra trình duyệt.</summary>
    public const string Value = "aito_value";
    /// <summary>Trạng thái cảnh báo vừa đổi (payload trống = mọi dự án) – đẩy SSE.</summary>
    public const string AlarmChanged = "aito_almx";
    public static readonly string[] Channels = [Raw, Engineering, Alarm, Value, AlarmChanged];

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _signals = new(StringComparer.Ordinal);
    private readonly NpgsqlDataSource? _source;

    public EventBell(string? connectionString) { if (!string.IsNullOrWhiteSpace(connectionString)) _source = NpgsqlDataSource.Create(connectionString); }

    private SemaphoreSlim Sig(string channel) => _signals.GetOrAdd(channel, _ => new SemaphoreSlim(0, 1));

    /// <summary>Đánh thức worker đang chờ kênh này trong CÙNG tiến trình (bộ nghe LISTEN gọi khi nhận NOTIFY).</summary>
    public void Signal(string channel) { var s = Sig(channel); if (s.CurrentCount == 0) { try { s.Release(); } catch (SemaphoreFullException) { /* đã có tín hiệu chờ */ } } }

    /// <summary>Chờ chuông hoặc hết <paramref name="fallback"/> (vòng quét an toàn). Trả true nếu được chuông đánh thức.</summary>
    public async Task<bool> WaitAsync(string channel, TimeSpan fallback, CancellationToken ct)
    {
        try { return await Sig(channel).WaitAsync(fallback, ct); }
        catch (OperationCanceledException) { return false; }
    }

    /// <summary>Báo cho mọi tiến trình (NOTIFY) + đánh thức ngay trong tiến trình này. Lỗi CSDL không làm hỏng luồng chính (vòng quét lo phần còn lại).</summary>
    public async Task RingAsync(string channel, CancellationToken ct)
    {
        Signal(channel);
        if (_source is null) return;
        try
        {
            await using var cmd = _source.CreateCommand("SELECT pg_notify(@c, '')");
            cmd.Parameters.AddWithValue("c", channel);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested) { /* vòng quét an toàn */ }
    }

    /// <summary>Phát NOTIFY trong giao dịch đang mở của <paramref name="db"/> – PostgreSQL chỉ gửi khi COMMIT thành công.</summary>
    public static Task NotifyInTransactionAsync(DbContext db, string channel, CancellationToken ct) =>
        db.Database.IsNpgsql() ? db.Database.ExecuteSqlRawAsync("SELECT pg_notify({0}, '')", [channel], ct) : Task.CompletedTask;

    internal NpgsqlDataSource? Source => _source;
}

/// <summary>
/// Giữ một kết nối LISTEN các kênh của <see cref="EventBell"/>; mất kết nối thì nối lại sau 5 s (trong lúc đó worker chạy theo vòng quét).
/// QM-10: sự kiện SSE đi qua <see cref="ProjectEventGate"/> – «value» tối đa 1 lần / dự án / giây (sự kiện cuối phát ở cuối cửa sổ), «alarm» đi ngay.
/// </summary>
public sealed class EventBellListener(EventBell bell, ProjectEventHub hub, TimeProvider clock, ILogger<EventBellListener> log) : BackgroundService
{
    private readonly ProjectEventGate _gate = new(hub);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (bell.Source is not { } source) return;
        var flusher = FlushLoopAsync(ct);
        try { await ListenAsync(source, ct); }
        finally { await flusher; }
    }

    /// <summary>Xả sự kiện «value» đã gộp khi hết cửa sổ – để sự kiện cuối của một đợt không bị mất.</summary>
    private async Task FlushLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(ProjectEventGate.FlushInterval, clock);
        try { while (await timer.WaitForNextTickAsync(ct)) _gate.Flush(clock.GetUtcNow()); }
        catch (OperationCanceledException) { }
    }

    private async Task ListenAsync(NpgsqlDataSource source, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var conn = await source.OpenConnectionAsync(ct);
                conn.Notification += (_, e) =>
                {
                    if (e.Channel == EventBell.Value) _gate.Accept(new ProjectEvent(ProjectEventGate.ValueKind, Guid.TryParse(e.Payload, out var p) ? p : null), clock.GetUtcNow());
                    else if (e.Channel == EventBell.AlarmChanged) _gate.Accept(new ProjectEvent("alarm", Guid.TryParse(e.Payload, out var p) ? p : null), clock.GetUtcNow());
                    else bell.Signal(e.Channel);
                };
                foreach (var c in EventBell.Channels)
                {
                    await using var cmd = new NpgsqlCommand($"LISTEN {c}", conn);
                    await cmd.ExecuteNonQueryAsync(ct);
                }
                log.LogInformation("Chuông sự kiện: đang nghe {Channels}", string.Join(", ", EventBell.Channels));
                while (!ct.IsCancellationRequested) await conn.WaitAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Chuông sự kiện: mất kết nối LISTEN, nối lại sau 5 s (worker vẫn chạy theo vòng quét).");
                try { await Task.Delay(TimeSpan.FromSeconds(5), ct); } catch (OperationCanceledException) { return; }
            }
        }
    }
}
