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

    /// <summary>
    /// RS-22: datalogger / kênh vừa thêm ở tiến trình API – bản đệm (≤ 30 s) chưa có → trước: số đọc bị bỏ mà bản tin vẫn ACK, gửi lại cùng messageId
    /// thì bị coi là trùng → mất hẳn. Nay: bản đệm «thiếu» thì nạp lại ngay (mỗi khóa tối đa 1 lần / 5 s – gateway khai sai lâu dài không hỏi CSDL mọi bản tin).
    /// </summary>
    [Fact]
    public async Task BanDemThieu_NapLaiNgay_GioiHanTanSuat()
    {
        var clock = new Clock();
        var c = new GatewayLookupCache(clock, TimeSpan.FromSeconds(30));
        var db = new List<string> { "Z8-1" };
        var loads = 0;
        Task<List<string>> Load() { loads++; return Task.FromResult(db.ToList()); }

        Assert.Single(await c.GetAsync("dl:G", Load));
        db.Add("ADL-2");                                   // thêm datalogger ở tiến trình khác
        var got = await c.GetAsync("dl:G", Load, v => !v.Contains("ADL-2"));
        Assert.Contains("ADL-2", got);                     // không chờ hết 30 s
        Assert.Equal(2, loads);

        // thiết bị chưa khai thật sự: nạp lại tối đa 1 lần / 5 s
        await c.GetAsync("dl:G", Load, v => !v.Contains("KHONG-CO"));
        await c.GetAsync("dl:G", Load, v => !v.Contains("KHONG-CO"));
        Assert.Equal(2, loads);
        clock.Now += TimeSpan.FromSeconds(6);
        await c.GetAsync("dl:G", Load, v => !v.Contains("KHONG-CO"));
        Assert.Equal(3, loads);
    }
}
