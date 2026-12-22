using System.Collections.Concurrent;
using Microsoft.Extensions.Configuration;

namespace AitoGSM.Infrastructure.Gateway;

/// <summary>
/// QM-07 (21/12/2026): bộ đệm tra cứu dùng chung (singleton) cho đường thu nhận gateway – danh tính nguồn, mã dự án, danh sách datalogger của
/// gateway, kênh vật lý của datalogger. Thời hạn ngắn (mặc định 30 s, Gateway:LookupCacheSeconds) vì thiết lập có thể đổi ở TIẾN TRÌNH KHÁC
/// (chế độ tách API / thu-nhan – không có kênh báo xóa đệm giữa hai tiến trình); trong cùng tiến trình, chỗ tự tạo datalogger/kênh gọi
/// <see cref="Invalidate"/>. Giá trị lưu là bản AsNoTracking chỉ đọc – không được sửa/attach vào DbContext.
/// Ánh xạ (kênh, thứ nguyên) → nguồn/phép đo KHÔNG đệm qua bản tin (xem GatewayService.PreloadMapsAsync): ánh xạ cũ sau khi đổi cảm biến sẽ
/// làm số đọc bị cách ly SOURCE_NOT_MAPPED mà lô tất định không nhận lại được.
/// </summary>
public sealed class GatewayLookupCache(TimeProvider clock, TimeSpan ttl)
{
    public GatewayLookupCache(TimeProvider clock, IConfiguration cfg)
        : this(clock, TimeSpan.FromSeconds(Math.Clamp(cfg.GetValue("Gateway:LookupCacheSeconds", 30), 0, 600))) { }

    private readonly ConcurrentDictionary<string, (DateTimeOffset Until, object? Value)> _items = new(StringComparer.Ordinal);
    private long _hits, _misses;
    public TimeSpan Ttl => ttl;
    public long Hits => Interlocked.Read(ref _hits);
    public long Misses => Interlocked.Read(ref _misses);

    /// <summary>Lấy từ đệm nếu còn hạn; không thì gọi <paramref name="load"/> và lưu. Hai luồng cùng trượt có thể cùng nạp – vô hại (kết quả như nhau).</summary>
    public async Task<T> GetAsync<T>(string key, Func<Task<T>> load)
    {
        var now = clock.GetUtcNow();
        if (ttl > TimeSpan.Zero && _items.TryGetValue(key, out var it) && it.Until > now && it.Value is T hit)
        {
            Interlocked.Increment(ref _hits);
            return hit;
        }
        Interlocked.Increment(ref _misses);
        var v = await load();
        if (ttl > TimeSpan.Zero && v is not null)
        {
            if (_items.Count > 50_000) _items.Clear(); // chặn phình bộ nhớ (≫ số gateway + datalogger thực tế)
            _items[key] = (now + ttl, v);
        }
        return v;
    }

    /// <summary>Giãn cách tối thiểu giữa hai lần nạp lại cưỡng bức của cùng một khóa (RS-22).</summary>
    public static readonly TimeSpan RefreshGap = TimeSpan.FromSeconds(5);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _forced = new(StringComparer.Ordinal);

    /// <summary>
    /// RS-22: như <see cref="GetAsync{T}(string, Func{Task{T}})"/>, nhưng nếu bản đệm «thiếu» (<paramref name="stale"/> = true – vd. chưa có datalogger /
    /// kênh vừa thêm ở tiến trình khác) thì nạp lại ngay thay vì bỏ số đọc tới khi hết hạn; mỗi khóa tối đa một lần mỗi <see cref="RefreshGap"/>.
    /// </summary>
    public async Task<T> GetAsync<T>(string key, Func<Task<T>> load, Func<T, bool> stale)
    {
        var v = await GetAsync(key, load);
        if (!stale(v)) return v;
        var now = clock.GetUtcNow();
        if (_forced.TryGetValue(key, out var last) && now - last < RefreshGap) return v;
        if (_forced.Count > 50_000) _forced.Clear();
        _forced[key] = now;
        _items.TryRemove(key, out _);
        return await GetAsync(key, load);
    }

    /// <summary>Xóa mọi khóa bắt đầu bằng <paramref name="prefix"/> (rỗng = xóa hết).</summary>
    public void Invalidate(string prefix = "")
    {
        foreach (var k in _items.Keys)
            if (k.StartsWith(prefix, StringComparison.Ordinal)) _items.TryRemove(k, out _);
    }
}
