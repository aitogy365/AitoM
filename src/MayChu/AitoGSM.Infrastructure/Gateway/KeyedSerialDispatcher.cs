using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace AitoGSM.Infrastructure.Gateway;

/// <summary>
/// QM-07 (21/12/2026): hàng đợi theo khóa – mỗi khóa (gateway) một làn xử lý TUẦN TỰ đúng thứ tự nhận, các làn chạy SONG SONG với tổng số việc
/// đang chạy không quá <see cref="MaxParallel"/> (giữ số kết nối PostgreSQL trong giới hạn). Việc lỗi chỉ ghi nhật ký, làn chạy tiếp.
/// Không tự giới hạn độ dài hàng đợi: với cầu nối MQTT, môi giới chỉ giao tối đa max_inflight_messages bản tin QoS 1 chưa ACK, và cầu nối chỉ
/// ACK sau khi xử lý xong – đó là cơ chế chặn tràn tự nhiên.
/// </summary>
public sealed class KeyedSerialDispatcher(int maxParallel, ILogger? log = null)
{
    private readonly SemaphoreSlim _slots = new(Math.Max(1, maxParallel));
    private readonly Dictionary<string, Channel<Func<Task>>> _lanes = new(StringComparer.Ordinal);
    public int MaxParallel { get; } = Math.Max(1, maxParallel);

    public void Enqueue(string key, Func<Task> work)
    {
        Channel<Func<Task>> lane;
        lock (_lanes)
        {
            if (!_lanes.TryGetValue(key, out lane!))
            {
                lane = Channel.CreateUnbounded<Func<Task>>(new UnboundedChannelOptions { SingleReader = true });
                _lanes[key] = lane;
                var reader = lane.Reader;
                _ = Task.Run(() => RunAsync(key, reader));
            }
        }
        lane.Writer.TryWrite(work);
    }

    /// <summary>Số làn đã mở (mỗi gateway từng gửi một làn – số gateway có hạn nên không dọn).</summary>
    public int Lanes { get { lock (_lanes) return _lanes.Count; } }

    private async Task RunAsync(string key, ChannelReader<Func<Task>> reader)
    {
        await foreach (var work in reader.ReadAllAsync())
        {
            await _slots.WaitAsync();
            try { await work(); }
            catch (Exception ex) { log?.LogWarning(ex, "Làn xử lý {Key}: lỗi (bỏ qua, chạy tiếp)", key); }
            finally { _slots.Release(); }
        }
    }
}
