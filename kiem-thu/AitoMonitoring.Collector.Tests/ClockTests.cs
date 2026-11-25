using AitoMonitoring.Collector.Core.Clock;

namespace AitoMonitoring.Collector.Tests;

/// <summary>QĐ 25/11/2026: đồng bộ thời gian (đồng hồ bộ thu hiệu chỉnh theo máy chủ) + đo đúng mốc tròn theo giờ dự án.</summary>
public sealed class ClockTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 25, 3, 48, 18, 400, TimeSpan.Zero);

    [Fact]
    public void ChuaDoDuoc_DungGioMayTinh_ChuaXacMinh()
    {
        var c = new ServerSyncedClock(new ManualClock(T0));
        Assert.False(c.IsVerified);
        Assert.Equal(T0, c.GetUtcNow());
    }

    [Fact]
    public void MayTinhCham90Giay_HieuChinhTheoMayChu_ChonMauDiVeNhanhNhat()
    {
        var pc = new ManualClock(T0);
        var c = new ServerSyncedClock(pc);
        // máy chủ nhanh hơn máy tính đúng 90 s; mẫu 1 đi-về 800 ms nhưng lệch đường đi (đo ra sai 300 ms), mẫu 2 đi-về 40 ms
        c.Observe(T0, T0.AddMilliseconds(800), T0.AddSeconds(90).AddMilliseconds(100));
        c.Observe(T0.AddSeconds(10), T0.AddSeconds(10).AddMilliseconds(40), T0.AddSeconds(100).AddMilliseconds(20));
        Assert.True(c.IsVerified);
        Assert.Equal(90_000, c.Offset.TotalMilliseconds, 1);
        Assert.Equal(T0.AddSeconds(90), c.GetUtcNow());
        Assert.Equal(T0, c.SystemUtcNow());
    }

    [Fact]
    public void BoMauDiVeQuaLau_HoacAm()
    {
        var c = new ServerSyncedClock(new ManualClock(T0));
        c.Observe(T0, T0.AddSeconds(6), T0.AddHours(1));
        c.Observe(T0, T0.AddSeconds(-1), T0.AddHours(1));
        Assert.False(c.IsVerified);
    }

    [Fact]
    public void DocGioMayChuTrongHeader()
    {
        Assert.True(ServerSyncedClock.TryParseHeader("2026-11-25T04:18:25.814Z", out var t));
        Assert.Equal(new DateTimeOffset(2026, 11, 25, 4, 18, 25, 814, TimeSpan.Zero), t);
        Assert.False(ServerSyncedClock.TryParseHeader("abc", out _));
    }

    [Theory]
    [InlineData(60, "2026-11-25T03:49:00Z")]     // 1 phút → hh:mm:00
    [InlineData(300, "2026-11-25T03:50:00Z")]    // 5 phút → 10:50 giờ VN
    [InlineData(3600, "2026-11-25T04:00:00Z")]   // 1 giờ → 11:00 giờ VN
    [InlineData(86400, "2026-11-25T17:00:00Z")]  // 1 ngày → 00:00 ngày 26/11 giờ VN (không phải 00:00 UTC)
    public void MocTronKeTiep_TheoGioDuAn(int period, string expected)
    {
        var vn = MarkSchedule.Zone("Asia/Ho_Chi_Minh") ?? MarkSchedule.Zone("SE Asia Standard Time");
        Assert.NotNull(vn);
        Assert.Equal(DateTimeOffset.Parse(expected), MarkSchedule.Next(T0, period, vn));
    }

    [Fact]
    public void DungMoc_ChuyenSangMocSau_KhongDoHaiLan()
    {
        var mark = new DateTimeOffset(2026, 11, 25, 3, 49, 0, TimeSpan.Zero);
        Assert.Equal(mark.AddMinutes(1), MarkSchedule.Next(mark, 60, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => MarkSchedule.Next(mark, 0, null));
    }
}
