using AitoGSM.Infrastructure.Gateway;

namespace AitoGSM.UnitTests.Gateway;

/// <summary>QM-07: bộ đệm tra cứu ngắn hạn – trúng đệm không gọi CSDL; hết hạn / xóa đệm thì nạp lại; TTL 0 = tắt đệm.</summary>
public sealed class GatewayLookupCacheTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 21, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public async Task TrungDem_HetHan_XoaDem()
    {
        var clock = new Clock();
        var c = new GatewayLookupCache(clock, TimeSpan.FromSeconds(30));
        var loads = 0;
        Task<string> Load() { loads++; return Task.FromResult($"v{loads}"); }

        Assert.Equal("v1", await c.GetAsync("dl:A", Load));
        Assert.Equal("v1", await c.GetAsync("dl:A", Load));
        Assert.Equal(1, loads);
        Assert.Equal("v2", await c.GetAsync("dl:B", Load)); // khóa khác
        clock.Now += TimeSpan.FromSeconds(31);
        Assert.Equal("v3", await c.GetAsync("dl:A", Load)); // hết hạn → nạp lại
        c.Invalidate("dl:");
        Assert.Equal("v4", await c.GetAsync("dl:A", Load));
        Assert.Equal((1L, 4L), (c.Hits, c.Misses));
    }

    [Fact]
    public async Task Ttl0_TatDem()
    {
        var c = new GatewayLookupCache(new Clock(), TimeSpan.Zero);
        var loads = 0;
        await c.GetAsync("k", () => Task.FromResult(++loads));
        await c.GetAsync("k", () => Task.FromResult(++loads));
        Assert.Equal(2, loads);
    }
}
