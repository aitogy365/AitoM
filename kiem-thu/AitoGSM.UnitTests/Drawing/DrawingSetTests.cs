using AitoGSM.Domain.Drawing;

namespace AitoGSM.UnitTests.Drawing;

/// <summary>
/// DH-1 (bộ bản vẽ Đồ họa 16/12/2026 – trang 23): nhóm TMB / MCD / MCN, lý trình, thứ tự trong bộ, đường cắt tự sinh từ tuyến + lý trình.
/// Số mẫu theo bản vẽ 7.1: tuyến T1 dài 240 m (0+000 – 0+240), MC-1…MC-5 tại 0+024 · 0+072 · 0+120 · 0+168 · 0+216.
/// </summary>
public sealed class DrawingSetTests
{
    [Theory]
    [InlineData("0+072", 72.0)]
    [InlineData("0+024", 24.0)]
    [InlineData("1+250.5", 1250.5)]
    [InlineData("Km0+216", 216.0)]
    [InlineData(" 0 + 120 ", 120.0)]
    public void DocLyTrinh(string s, double m) => Assert.Equal(m, DrawingSet.ParseChainage(s)!.Value, 6);

    [Theory]
    [InlineData("72")]
    [InlineData("abc")]
    [InlineData("0+")]
    public void LyTrinhSai_Null(string s) => Assert.Null(DrawingSet.ParseChainage(s));

    [Theory]
    [InlineData(72.0, "0+072")]
    [InlineData(1250.5, "1+250.5")]
    [InlineData(0.0, "0+000")]
    public void GhiLyTrinh(double m, string s) => Assert.Equal(s, DrawingSet.FormatChainage(m));

    [Fact] // cây bên trái: Tổng mặt bằng → Mặt cắt dọc → Mặt cắt ngang theo lý trình
    public void ThuTuBoBanVe()
    {
        var sheets = new[]
        {
            new DrawingSet.SheetKey("MC-3", DrawingSet.Cross, 120, null), new DrawingSet.SheetKey("TMB-01", DrawingSet.Plan, null, null),
            new DrawingSet.SheetKey("MC-1", DrawingSet.Cross, 24, null), new DrawingSet.SheetKey("MCD-T1", DrawingSet.Longitudinal, null, null),
            new DrawingSet.SheetKey("MC-2", DrawingSet.Cross, 72, null),
        };
        Assert.Equal(["TMB-01", "MCD-T1", "MC-1", "MC-2", "MC-3"], DrawingSet.Order(sheets).Select(x => x.Code));
    }

    [Fact] // đường cắt MC-2 (0+072) trên tuyến thẳng hướng Đông: vuông góc tuyến, tâm tại x = 72
    public void DuongCat_TuyenThang()
    {
        var line = new[] { (0.0, 100.0), (240.0, 100.0) };
        var s = DrawingSet.SectionLine(line, 0, 72, 30)!.Value;
        Assert.Equal((72.0, 100.0), (Math.Round(s.Center.X, 6), Math.Round(s.Center.Y, 6)));
        Assert.Equal(72.0, s.A.X, 6); Assert.Equal(72.0, s.B.X, 6);
        Assert.Equal(60.0, Math.Abs(s.A.Y - s.B.Y), 6); // rộng 2 × 30 m
    }

    [Fact] // tuyến gãy khúc: lý trình đo dọc tuyến; gốc lý trình của tuyến cộng vào
    public void DuongCat_TuyenGay_VaGocLyTrinh()
    {
        var line = new[] { (0.0, 0.0), (100.0, 0.0), (100.0, 100.0) };
        var s = DrawingSet.SectionLine(line, origin: 1000, chainage: 1150, halfWidth: 10)!.Value; // 150 m dọc tuyến → đoạn thứ hai, y = 50
        Assert.Equal(100.0, s.Center.X, 6); Assert.Equal(50.0, s.Center.Y, 6);
        Assert.Equal(20.0, Math.Abs(s.A.X - s.B.X), 6); // vuông góc với đoạn hướng Bắc → nằm ngang
    }

    [Fact]
    public void DuongCat_NgoaiTuyen_Null() => Assert.Null(DrawingSet.SectionLine([(0.0, 0.0), (240.0, 0.0)], 0, 300, 10));

    [Theory]
    [InlineData("TMB", true)]
    [InlineData("MCD", true)]
    [InlineData("MCN", true)]
    [InlineData("XYZ", false)]
    public void NhomHopLe(string g, bool ok) => Assert.Equal(ok, DrawingSet.IsGroup(g));

    // GD-v3 7.1: cảm biến trên bản vẽ (đặt tay + hồ sơ tọa độ) và số cảnh báo theo bản vẽ
    private static readonly Guid A = Guid.Parse("00000000-0000-0000-0000-00000000000a"), B = Guid.Parse("00000000-0000-0000-0000-00000000000b"),
        C = Guid.Parse("00000000-0000-0000-0000-00000000000c"), D = Guid.Parse("00000000-0000-0000-0000-00000000000d");

    [Fact]
    public void CamBienTrenMatBang_GomHoSoToaDo()
    {
        var survey = new[] { new DrawingSet.SurveyPos(B, "VN2000-105-30", false), new DrawingSet.SurveyPos(C, "EPSG:32648", true), new DrawingSet.SurveyPos(D, "EPSG:32648", false) };
        var s = DrawingSet.PointsOnSheet("PLAN", "VN2000-105-30", [A], survey);
        Assert.Equal(new HashSet<Guid> { A, B, C }, s); // D: khác hệ, không có WGS-84 → không đổi được
        Assert.Equal(new HashSet<Guid> { A }, DrawingSet.PointsOnSheet("PLAN", null, [A], survey));     // chưa khai hệ tọa độ
        Assert.Equal(new HashSet<Guid> { A }, DrawingSet.PointsOnSheet("SECTION", null, [A, A], survey)); // mặt cắt: chỉ đặt tay, không trùng
    }

    [Fact]
    public void DemCanhBao_MoiCamBienMotLan_TheoCapCaoNhat()
    {
        var ranks = new Dictionary<Guid, int> { [A] = 3, [B] = 1, [C] = 2 };
        Assert.Equal(new DrawingSet.AlarmTally(1, 1, 1), DrawingSet.Tally([A, B, C, D, A], ranks));
        Assert.Equal(new DrawingSet.AlarmTally(0, 0, 0), DrawingSet.Tally([D], ranks));
    }

    [Theory]
    [InlineData("TMB", "PLAN")]
    [InlineData("MCD", "SECTION")]
    [InlineData("MCN", "SECTION")]
    public void NhomSuyRaLoai(string g, string kind) => Assert.Equal(kind, DrawingSet.KindOfGroup(g));
}
