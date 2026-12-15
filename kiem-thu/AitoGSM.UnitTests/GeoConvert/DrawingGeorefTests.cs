using AitoGSM.Infrastructure.Drawing;
using AitoGSM.Infrastructure.Persistence;

namespace AitoGSM.UnitTests.GeoConvert;

/// <summary>Nắn ảnh nền 2 điểm (giai đoạn D, 15/12/2026): phép đồng dạng đúng 2 điểm khớp, giữ góc, lật trục ảnh; đọc kích thước PNG/JPEG.</summary>
public sealed class DrawingGeorefTests
{
    [Fact]
    public void TwoPoints_MapExactly_AndThirdPointFollowsSimilarity()
    {
        // ảnh 1000×800 px: điểm (100,700) px ↔ (536500, 2197500) m; (900,700) px ↔ (536580, 2197500) m → 0,1 m/px, không xoay
        var g = new Georef(100, 700, 536500, 2197500, 900, 700, 536580, 2197500);
        var (x1, y1) = DrawingGeoref.Apply(g, 100, 700); Assert.Equal(536500, x1, 6); Assert.Equal(2197500, y1, 6);
        var (x2, y2) = DrawingGeoref.Apply(g, 900, 700); Assert.Equal(536580, x2, 6); Assert.Equal(2197500, y2, 6);
        var (x3, y3) = DrawingGeoref.Apply(g, 100, 100); // 600 px lên trên ảnh = +60 m Bắc
        Assert.Equal(536500, x3, 6); Assert.Equal(2197560, y3, 6);
        var d = new DrawingSheet { Name = "a", Kind = "PLAN", FileName = "a.png", Sha256 = "x", CreatedBy = "t", Vector = [] };
        DrawingGeoref.SetBbox(d, g, 1000, 800);
        Assert.Equal(536490, d.MinX, 6); Assert.Equal(536590, d.MaxX, 6); Assert.Equal(2197490, d.MinY, 6); Assert.Equal(2197570, d.MaxY, 6);
    }

    [Fact]
    public void Rotation90_IsHandled()
    {
        var g = new Georef(0, 0, 0, 0, 10, 0, 0, -10); // trục x ảnh → hướng Nam
        var (x, y) = DrawingGeoref.Apply(g, 0, 10);     // 10 px xuống dưới ảnh
        Assert.Equal(-10, x, 6); Assert.Equal(0, y, 6);
    }

    [Fact]
    public void ReadImageSize_PngAndJpeg()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 0x04, 0xB0, 0, 0, 0x03, 0x20, 8, 2, 0, 0, 0];
        Assert.Equal((1200.0, 800.0), DrawingGeoref.ReadImageSize(png));
        byte[] jpg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 0, 0, 0xFF, 0xC0, 0, 11, 8, 0x02, 0x58, 0x03, 0x20, 3, 0, 0, 0];
        Assert.Equal((800.0, 600.0), DrawingGeoref.ReadImageSize(jpg));
    }
}
