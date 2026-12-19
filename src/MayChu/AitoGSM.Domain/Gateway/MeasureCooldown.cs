using System.Collections.Concurrent;

namespace AitoGSM.Domain.Gateway;

/// <summary>
/// GD-6 (hồ sơ giao diện v3 – 5.1, 38): khóa «Đo ngay» theo từng gateway – sau mỗi lần gửi lệnh phải chờ <see cref="Window"/> mới gửi tiếp
/// (tránh bấm liên tiếp làm M100 / ADL quá tải). Lần bị từ chối không dời mốc.
/// </summary>
public sealed class MeasureCooldown(TimeSpan window)
{
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _last = new();
    public TimeSpan Window { get; } = window;

    /// <summary>Zero = được gửi (đã ghi mốc); khác 0 = còn phải chờ ngần ấy.</summary>
    public TimeSpan TryStart(Guid gatewayId, DateTimeOffset now)
    {
        while (true)
        {
            if (_last.TryGetValue(gatewayId, out var last))
            {
                var left = last + Window - now;
                if (left > TimeSpan.Zero) return left;
                if (_last.TryUpdate(gatewayId, now, last)) return TimeSpan.Zero;
            }
            else if (_last.TryAdd(gatewayId, now)) return TimeSpan.Zero;
        }
    }

    /// <summary>Lệnh không gửi được (gateway đang hỏi, MQTT lỗi) → bỏ mốc vừa ghi.</summary>
    public void Cancel(Guid gatewayId) => _last.TryRemove(gatewayId, out _);
}
