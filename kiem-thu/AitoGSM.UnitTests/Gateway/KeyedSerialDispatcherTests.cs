using System.Collections.Concurrent;
using AitoGSM.Infrastructure.Gateway;

namespace AitoGSM.UnitTests.Gateway;

/// <summary>
/// QM-07 (21/12/2026, quy mô 1000 cảm biến): cầu nối MQTT không xử lý tuần tự từng bản tin nữa – mỗi gateway một làn (giữ đúng thứ tự trong
/// cùng gateway), nhiều gateway chạy song song có giới hạn số luồng; một bản tin lỗi không làm dừng làn.
/// </summary>
public sealed class KeyedSerialDispatcherTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task CungGateway_GiuDungThuTu_KhongChongLan()
    {
        var d = new KeyedSerialDispatcher(8);
        var order = new ConcurrentQueue<int>();
        var running = 0; var overlap = false;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        for (var i = 0; i < 50; i++)
        {
            var n = i;
            d.Enqueue("aitomonitoring/v1/DA/ST/GW1", async () =>
            {
                if (Interlocked.Increment(ref running) > 1) overlap = true;
                await Task.Delay(n % 3);
                order.Enqueue(n);
                Interlocked.Decrement(ref running);
                if (n == 49) done.SetResult();
            });
        }
        await done.Task.WaitAsync(Wait);
        Assert.Equal(Enumerable.Range(0, 50), order);
        Assert.False(overlap);
    }

    [Fact]
    public async Task NhieuGateway_ChaySongSong()
    {
        var d = new KeyedSerialDispatcher(4);
        var started = 0;
        var allStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        for (var g = 0; g < 4; g++)
            d.Enqueue($"GW{g}", async () =>
            {
                if (Interlocked.Increment(ref started) == 4) allStarted.SetResult();
                await release.Task; // chỉ xong khi cả 4 đã chạy cùng lúc – tuần tự thì treo
            });
        await allStarted.Task.WaitAsync(Wait);
        release.SetResult();
    }

    [Fact]
    public async Task GioiHanSoLuong()
    {
        var d = new KeyedSerialDispatcher(3);
        var running = 0; var max = 0; var finished = 0;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        for (var g = 0; g < 12; g++)
            d.Enqueue($"GW{g}", async () =>
            {
                var now = Interlocked.Increment(ref running);
                int m; while (now > (m = Volatile.Read(ref max)) && Interlocked.CompareExchange(ref max, now, m) != m) { }
                await Task.Delay(30);
                Interlocked.Decrement(ref running);
                if (Interlocked.Increment(ref finished) == 12) done.SetResult();
            });
        await done.Task.WaitAsync(Wait);
        Assert.Equal(3, max);
    }

    [Fact]
    public async Task BanTinLoi_KhongDungLan()
    {
        var d = new KeyedSerialDispatcher(2);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        d.Enqueue("GW1", () => throw new InvalidOperationException("hỏng"));
        d.Enqueue("GW1", () => Task.FromException(new InvalidOperationException("hỏng bất đồng bộ")));
        d.Enqueue("GW1", () => { done.SetResult(); return Task.CompletedTask; });
        await done.Task.WaitAsync(Wait);
    }

    [Fact]
    public async Task GatewayCham_KhongChanGatewayKhac()
    {
        var d = new KeyedSerialDispatcher(4);
        var slow = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fast = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        d.Enqueue("GW-CHAM", () => slow.Task);          // làn này treo
        d.Enqueue("GW-CHAM", () => Task.CompletedTask);
        d.Enqueue("GW-NHANH", () => { fast.SetResult(); return Task.CompletedTask; });
        await fast.Task.WaitAsync(Wait);
        slow.SetResult();
    }
}
