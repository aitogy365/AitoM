using AitoGSM.Contracts.Devices;

namespace AitoGSM.UnitTests.Gateway;

/// <summary>
/// N5 (R04, 16/12/2026): bộ đọc giao thức ACE kiểm tra chặt khung tin (giao thức ASCII không có checksum → kiểm định dạng, số trường,
/// ký tự kết thúc ';'). Khung bị cắt / nhiễu bị loại và ghi vào Unknown (ACE_UNKNOWN_LINES), KHÔNG sinh số đo sai; khung ghép đôi được tách đúng.
/// </summary>
public sealed class AceFrameIntegrityTests
{
    private const string Ok1 = "<<!01,01,MES:01,1,26/11/26,10:05:02,0000240000;";
    private const string Ok5 = "<<!01,01,MES:05,1,26/11/26,10:05:02,0000003000;";

    [Fact]
    public void KhungBiCat_KhongSinhSoDo()
    {
        var p = AceAdl200a.Parse(["<<!01,01,MES:01,1,26/11/26,10:05:02,00002"], 1); // mất phần cuối + ';'
        Assert.Empty(p.Readings);
        Assert.Single(p.Unknown);
    }

    [Fact]
    public void KhungNhieu_KyTuLa_BiLoai()
    {
        var p = AceAdl200a.Parse(["<<!01,01,MES:01,1,26/1ÿ/26,10:05:02,0000240000;", "<<!01,01,MES:0#,1,26/11/26,10:05:02,0000240000;", "\u0000\u0013garbage"], 1);
        Assert.Empty(p.Readings);
        Assert.Equal(3, p.Unknown.Count);
    }

    [Fact]
    public void KhungGhepDoi_TrenMotDong_TachDung()
    {
        var p = AceAdl200a.Parse([Ok1 + Ok5], 1);
        Assert.Equal([1, 5], p.Readings.Select(r => r.Channel));
        Assert.Empty(p.Unknown);
    }

    [Fact]
    public void KhungGhepDoi_MotNuaBiCat_ChiGiuKhungDu()
    {
        var p = AceAdl200a.Parse([Ok1 + "<<!01,01,MES:05,1,26/11/26,10:05"], 1);
        Assert.Equal([1], p.Readings.Select(r => r.Channel));
        Assert.Single(p.Unknown);
    }

    [Fact]
    public void NakThieuKetThuc_KhongCoiLaNak()
    {
        Assert.Null(AceAdl200a.Parse(["<<!01,01,NAK:0"], 1).Nak);
        Assert.Equal("04", AceAdl200a.Parse(["<<!01,01,NAK:04;"], 1).Nak);
    }
}
