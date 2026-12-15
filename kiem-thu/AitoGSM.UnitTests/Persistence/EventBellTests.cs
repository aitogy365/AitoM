using System.Diagnostics;
using AitoGSM.Infrastructure.Events;

namespace AitoGSM.UnitTests.Persistence;

/// <summary>Chuông sự kiện (Kiến trúc R01 tầng ②, 15/12/2026): đánh thức ngay; không chuông thì vòng quét an toàn; nhiều chuông dồn = một lượt.</summary>
public sealed class EventBellTests
{
    [Fact]
    public async Task Signal_WakesWaiterImmediately()
    {
        var bell = new EventBell(null);
        var sw = Stopwatch.StartNew();
        var wait = bell.WaitAsync(EventBell.Engineering, TimeSpan.FromSeconds(30), CancellationToken.None);
        bell.Signal(EventBell.Engineering);
        Assert.True(await wait);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task NoSignal_FallsBackToPollInterval()
    {
        var bell = new EventBell(null);
        Assert.False(await bell.WaitAsync(EventBell.Alarm, TimeSpan.FromMilliseconds(50), CancellationToken.None));
    }

    [Fact]
    public async Task ManySignals_CoalesceIntoOneWakeup_AndChannelsAreIndependent()
    {
        var bell = new EventBell(null);
        for (var i = 0; i < 10; i++) bell.Signal(EventBell.Raw);
        Assert.True(await bell.WaitAsync(EventBell.Raw, TimeSpan.FromSeconds(1), CancellationToken.None));
        Assert.False(await bell.WaitAsync(EventBell.Raw, TimeSpan.FromMilliseconds(50), CancellationToken.None));
        Assert.False(await bell.WaitAsync(EventBell.Alarm, TimeSpan.FromMilliseconds(50), CancellationToken.None));
    }

    [Fact]
    public async Task RingAsync_WithoutDatabase_StillSignalsLocally()
    {
        var bell = new EventBell(null);
        await bell.RingAsync(EventBell.Alarm, CancellationToken.None);
        Assert.True(await bell.WaitAsync(EventBell.Alarm, TimeSpan.FromSeconds(1), CancellationToken.None));
    }
}
