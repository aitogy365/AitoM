using AitoGSM.Infrastructure.Events;

namespace AitoGSM.UnitTests.Persistence;

/// <summary>Phân phối sự kiện SSE (Kiến trúc R01 tầng ④, 15/12/2026): đúng dự án, phát chung, hủy đăng ký, hàng đợi đầy bỏ sự kiện cũ.</summary>
public sealed class ProjectEventHubTests
{
    [Fact]
    public void Publish_DeliversOnlyToSameProject_AndBroadcastReachesAll()
    {
        var hub = new ProjectEventHub();
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        var (_, ra) = hub.Subscribe(a);
        var (_, rb) = hub.Subscribe(b);
        hub.Publish(new ProjectEvent("value", a));
        Assert.True(ra.TryRead(out var e1) && e1.Kind == "value");
        Assert.False(rb.TryRead(out _));
        hub.Publish(new ProjectEvent("alarm", null));
        Assert.True(ra.TryRead(out var e2) && e2.Kind == "alarm");
        Assert.True(rb.TryRead(out var e3) && e3.Kind == "alarm");
    }

    [Fact]
    public void Unsubscribe_CompletesReader_AndFullQueueDropsOldest()
    {
        var hub = new ProjectEventHub();
        var p = Guid.NewGuid();
        var (id, r) = hub.Subscribe(p);
        for (var i = 0; i < 50; i++) hub.Publish(new ProjectEvent("value", p));
        var n = 0; while (r.TryRead(out _)) n++;
        Assert.InRange(n, 1, 8);
        hub.Unsubscribe(id);
        Assert.Equal(0, hub.Count);
        Assert.True(r.Completion.IsCompleted);
    }

    [Fact]
    public void SubscribeMany_OnlyProjectsTheViewerCanRead()
    {
        var hub = new ProjectEventHub();
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        var (_, r) = hub.Subscribe(p => p == a);
        hub.Publish(new ProjectEvent("value", b));
        Assert.False(r.TryRead(out _));
        hub.Publish(new ProjectEvent("value", a));
        Assert.True(r.TryRead(out var e) && e.ProjectId == a);
        hub.Publish(new ProjectEvent("alarm", null)); // mọi dự án
        Assert.True(r.TryRead(out var e2) && e2.Kind == "alarm");
    }
}
