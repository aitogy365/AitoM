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

    [Fact] // GD-v3 7.5: khung tên ghi giờ số đo + giờ in
    public void KhungTen_GhiGioSoDo()
    {
        var at = new DateTimeOffset(2026, 12, 16, 7, 27, 0, TimeSpan.FromHours(7));
        var t = DrawingPrint.TitleLines("MC-2 · Lý trình 0+072", "MC-2", "Đập Thác Bạc", "1:500", "Mặt cắt", at, 1, 1, new DateTimeOffset(2026, 12, 16, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal("Tờ 1/1 · số đo 07:00 16/12/2026 · in 07:27", t.Right[1]);
    }

    [Fact] // GD-v3 7.5: bảng cảm biến cuối trang – 4 cột trên A3, khung bản vẽ thu lại, tối đa 35 % chiều cao
    public void BangCamBien_CuoiTrang()
    {
        var f = DrawingPrint.Layout("A3").Frame;
        var t = DrawingPrint.SensorTable(f, 16);
        Assert.Equal((4, 4, 16), (t.Cols, t.RowsPerCol, t.Shown));
        Assert.Equal(f.H, t.Drawing.H + t.Table.H, 6);
        Assert.Equal(DrawingPrint.TableHeadMm + 4 * DrawingPrint.TableRowMm, t.Table.H, 6);
        var many = DrawingPrint.SensorTable(f, 500);
        Assert.True(many.Table.H <= f.H * 0.35 + 1e-9);
        Assert.True(many.Shown < 500 && many.Shown == many.Cols * many.RowsPerCol - 1); // chừa ô «… và n khác»
        Assert.Equal(0, DrawingPrint.SensorTable(f, 0).Table.H, 6);
        Assert.Equal(3, DrawingPrint.SensorTable(DrawingPrint.Layout("A4").Frame, 3).Cols); // A4 (277 mm) → 3 cột
    }
}
