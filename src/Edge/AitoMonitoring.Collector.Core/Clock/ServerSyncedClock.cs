using System.Globalization;

namespace AitoMonitoring.Collector.Core.Clock;

/// <summary>
/// Đồng hồ bộ thu hiệu chỉnh theo máy chủ (QĐ 25/11/2026 – đồng bộ thời gian là yêu cầu cốt lõi).
/// Máy chủ (VPS) đồng bộ NTP; mỗi phản hồi HTTPS mang giờ máy chủ (X-Aito-Server-Time). Độ lệch đo theo kiểu NTP:
/// lệch = giờ máy chủ − (lúc gửi + nửa thời gian đi-về). Lấy mẫu có thời gian đi-về nhỏ nhất trong 8 mẫu gần nhất (≤ 30 phút)
/// → sai số ≤ nửa thời gian đi-về (thường vài chục ms). Mọi giờ đo collector gắn (EDGE_ASSIGNED) dùng đồng hồ đã hiệu chỉnh,
/// nên giờ máy tính hiện trường sai cũng không làm sai giờ số liệu. Chưa đo được lần nào → dùng giờ máy tính (IsVerified = false).
/// </summary>
public sealed class ServerSyncedClock(TimeProvider inner) : TimeProvider
{
    public const string HeaderName = "X-Aito-Server-Time";
    private const int Keep = 8;
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan MaxRtt = TimeSpan.FromSeconds(5);

    private readonly object _gate = new();
    private readonly List<(TimeSpan Offset, TimeSpan Rtt, DateTimeOffset At)> _samples = [];
    private TimeSpan _offset;

    /// <summary>Giờ máy tính (chưa hiệu chỉnh) – dùng để đo độ lệch.</summary>
    public DateTimeOffset SystemUtcNow() => inner.GetUtcNow();

    public override DateTimeOffset GetUtcNow() => inner.GetUtcNow() + Offset;
    public override TimeZoneInfo LocalTimeZone => inner.LocalTimeZone;
    public override long TimestampFrequency => inner.TimestampFrequency;
    public override long GetTimestamp() => inner.GetTimestamp();
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => inner.CreateTimer(callback, state, dueTime, period);

    public TimeSpan Offset { get { lock (_gate) return _offset; } }
    public bool IsVerified { get { lock (_gate) return _samples.Count > 0; } }

    /// <summary>Trạng thái đưa vào heartbeat (offsetMs dương = máy tính chạy CHẬM hơn máy chủ).</summary>
    public object Snapshot()
    {
        lock (_gate)
        {
            if (_samples.Count == 0) return new { verified = false };
            var best = _samples.MinBy(s => s.Rtt);
            return new
            {
                verified = true, corrected = true,
                offsetMs = Math.Round(_offset.TotalMilliseconds), rttMs = Math.Round(best.Rtt.TotalMilliseconds),
                measuredAt = _samples[^1].At, samples = _samples.Count,
            };
        }
    }

    /// <summary>Ghi nhận một lần hỏi máy chủ: gửi/nhận theo giờ máy tính, giờ máy chủ trong phản hồi.</summary>
    public void Observe(DateTimeOffset sentLocal, DateTimeOffset receivedLocal, DateTimeOffset server)
    {
        var rtt = receivedLocal - sentLocal;
        if (rtt < TimeSpan.Zero || rtt > MaxRtt) return;
        var offset = server - (sentLocal + rtt / 2);
        lock (_gate)
        {
            _samples.Add((offset, rtt, receivedLocal));
            _samples.RemoveAll(s => receivedLocal - s.At > MaxAge);
            if (_samples.Count > Keep) _samples.RemoveRange(0, _samples.Count - Keep);
            _offset = _samples.MinBy(s => s.Rtt).Offset;
        }
    }

    public static bool TryParseHeader(string? value, out DateTimeOffset server) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out server);
}

/// <summary>Lịch đo đúng mốc tròn theo giờ dự án (QĐ 25/11): chu kỳ 60 s → 10:00:00, 10:01:00…; 1 ngày → 00:00 giờ dự án.</summary>
public static class MarkSchedule
{
    /// <summary>Mốc kế tiếp SAU thời điểm <paramref name="nowUtc"/>.</summary>
    public static DateTimeOffset Next(DateTimeOffset nowUtc, int periodSeconds, TimeZoneInfo? tz)
    {
        if (periodSeconds < 1) throw new ArgumentOutOfRangeException(nameof(periodSeconds));
        var off = tz?.GetUtcOffset(nowUtc) ?? TimeSpan.Zero;
        var localTicks = (nowUtc.UtcTicks + off.Ticks);
        var p = TimeSpan.TicksPerSecond * periodSeconds;
        var next = (localTicks / p + 1) * p;
        return new DateTimeOffset(next - off.Ticks, TimeSpan.Zero);
    }

    public static TimeZoneInfo? Zone(string? id) => id is not null && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var z) ? z : null;
}
