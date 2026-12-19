using AitoGSM.Domain.Drawing;

namespace AitoGSM.UnitTests.Drawing;

/// <summary>DH-3 (bộ bản vẽ Đồ họa – 7.5 «In»): in PDF cả bộ – khổ A3 ngang, khung bản vẽ + khung tên; ảnh giữ tỷ lệ, căn giữa trong khung.</summary>
public sealed class DrawingPrintTests
{
    [Fact]
    public void KhoA3Ngang_KhungTenDuoiCung()
    {
        var l = DrawingPrint.Layout("A3");
        Assert.Equal(420, l.PageW, 6); Assert.Equal(297, l.PageH, 6);
        Assert.Equal(10, l.Frame.X, 6); Assert.Equal(10, l.Frame.Y, 6);
        Assert.Equal(400, l.Frame.W, 6);
        Assert.Equal(297 - 20 - DrawingPrint.TitleBlockMm, l.Frame.H, 6);
        Assert.Equal(l.Frame.Y + l.Frame.H, l.TitleBlock.Y, 6);
    }

    [Fact]
    public void KhoA4_A1() { Assert.Equal(297, DrawingPrint.Layout("A4").PageW, 6); Assert.Equal(841, DrawingPrint.Layout("A1").PageW, 6); }

    [Theory]
    [InlineData(2000, 1000)]  // ảnh dẹt – vừa chiều ngang
    [InlineData(1000, 1000)]  // ảnh vuông – vừa chiều cao
    public void AnhGiuTyLe_CanGiua(int pxW, int pxH)
    {
        var f = DrawingPrint.Layout("A3").Frame;
        var r = DrawingPrint.FitImage(f, pxW, pxH);
        Assert.Equal((double)pxW / pxH, r.W / r.H, 6);
        Assert.True(r.W <= f.W + 1e-9 && r.H <= f.H + 1e-9);
        Assert.Equal(f.X + f.W / 2, r.X + r.W / 2, 6);
        Assert.Equal(f.Y + f.H / 2, r.Y + r.H / 2, 6);
    }

    [Fact]
    public void KhungTen_DuNoiDung()
    {
        var t = DrawingPrint.TitleLines("MC-2 – Mặt cắt ngang 0+072", "MCN-02", "DEMO – Đập thử", "1:200", "Mặt cắt", new DateTimeOffset(2026, 12, 20, 8, 0, 0, TimeSpan.FromHours(7)), 2, 5);
        Assert.Equal(["MC-2 – Mặt cắt ngang 0+072", "MCN-02 · DEMO – Đập thử"], t.Left);
        Assert.Equal(["Tỷ lệ 1:200 · Mặt cắt", "Tờ 2/5 · 20/12/2026"], t.Right);
    }

    [Fact]
    public void KhoKhongHoTro_VeA3() => Assert.Equal(420, DrawingPrint.Layout("B5").PageW, 6);
}
