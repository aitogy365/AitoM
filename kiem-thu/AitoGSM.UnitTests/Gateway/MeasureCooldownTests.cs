using AitoGSM.Domain.Gateway;

namespace AitoGSM.UnitTests.Gateway;

/// <summary>GD-6 (hồ sơ giao diện v3 – 5.1, 38): «Đo ngay» khóa 60 giây sau mỗi lần bấm – tính theo từng gateway, phía máy chủ.</summary>
public sealed class MeasureCooldownTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 19, 7, 0, 0, TimeSpan.Zero);

    [Fact]
    public void LanDau_DuocDo()
    {
        var c = new MeasureCooldown(TimeSpan.FromSeconds(60));
        Assert.Equal(TimeSpan.Zero, c.TryStart(Guid.NewGuid(), T0));
    }

    [Fact]
    public void Trong60Giay_BiKhoa_ConLaiDung()
    {
        var c = new MeasureCooldown(TimeSpan.FromSeconds(60));
        var g = Guid.NewGuid();
        c.TryStart(g, T0);
        Assert.Equal(TimeSpan.FromSeconds(45), c.TryStart(g, T0.AddSeconds(15)));
        Assert.Equal(TimeSpan.Zero, c.TryStart(g, T0.AddSeconds(60)));
    }

    [Fact]
    public void BiKhoa_KhongGiaHanMocCu()
    {
        var c = new MeasureCooldown(TimeSpan.FromSeconds(60));
        var g = Guid.NewGuid();
        c.TryStart(g, T0);
        c.TryStart(g, T0.AddSeconds(30)); // bị từ chối – không dời mốc
        Assert.Equal(TimeSpan.Zero, c.TryStart(g, T0.AddSeconds(61)));
    }

    [Fact]
    public void MoiGatewayDemRieng()
    {
        var c = new MeasureCooldown(TimeSpan.FromSeconds(60));
        c.TryStart(Guid.NewGuid(), T0);
        Assert.Equal(TimeSpan.Zero, c.TryStart(Guid.NewGuid(), T0.AddSeconds(1)));
    }

    [Fact]
    public void HoanTac_KhiKhongGuiDuoc() // lệnh bị từ chối (gateway đang hỏi) → không tính khóa
    {
        var c = new MeasureCooldown(TimeSpan.FromSeconds(60));
        var g = Guid.NewGuid();
        c.TryStart(g, T0);
        c.Cancel(g);
        Assert.Equal(TimeSpan.Zero, c.TryStart(g, T0.AddSeconds(5)));
    }
}
