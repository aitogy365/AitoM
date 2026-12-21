using AitoGSM.Domain.DamSafe;

namespace AitoGSM.UnitTests.DamSafe;

/// <summary>
/// WEB-10 (AITOGY-GSM-WEB-R01) – lỗi T01 của phụ lục kiểm tra số học 16/12/2026: hợp lực nằm NGOÀI đáy móng (|e| &gt; B/2, hoặc vùng nén tính ra ≤ 0)
/// trước đây vẫn trả «hợp lệ» (VALID) với chiều dài nén 0. Yêu cầu: trả KHÔNG HỢP LỆ kèm thông điệp rõ. [CHỜ KỸ SƯ] xác nhận câu chữ + ngưỡng biên.
/// </summary>
public sealed class StabilityT01Tests
{
    private static Stability.Section Block(double b, double h) => new([(0, 0), (b, 0), (b, h), (0, h)], 24);

    [Fact] // khối mảnh B = 2 m, cao 20 m, nước thượng lưu 20 m → mômen lật ≫ mômen giữ → hợp lực ra ngoài gót
    public void HopLucNgoaiDay_KhongHopLe_CoThongDiepRo()
    {
        var r = Stability.GravitySection(Block(2, 20), new("T01", "Hợp lực ngoài đáy", 20, 0, 0, 45));
        Assert.True(r.ResultantFromToe < 0 || r.ResultantFromToe > 2, $"xr = {r.ResultantFromToe}");
        Assert.True(Math.Abs(r.Eccentricity) > 1); // |e| > B/2
        Assert.NotEqual(ResultStatus.Valid, r.Status);
        Assert.Equal(ResultStatus.ModelInvalid, r.Status);
        Assert.Contains("ngoài đáy móng", r.Reason);
        Assert.Contains("KHÔNG HỢP LỆ", r.Reason);
        Assert.True(double.IsNaN(r.SlidingFs));      // không phát hành hệ số trượt
        Assert.Null(r.MeetsRequirement);
        Assert.Equal(0, r.CompressedLength);
        Assert.NotEmpty(r.Forces);                    // vẫn trả bảng lực để kỹ sư kiểm tra
    }

    [Theory] // biên |e| = B/2: vùng nén 3·xr = 0 → KHÔNG HỢP LỆ (cả phía gót và phía mũi)
    [InlineData(0.0)]
    [InlineData(10.0)]
    [InlineData(-0.5)]
    [InlineData(10.5)]
    public void BienVaNgoaiDay_VungNenBangKhong_KhongHopLe(double xr)
    {
        var c = Stability.BaseContact(10, 1000, xr);
        Assert.False(c.Valid);
        Assert.Equal(0, c.CompressedLength);
    }

    [Theory] // sát biên nhưng còn trong đáy → vẫn hợp lệ, vùng nén = 3·xr (phía mũi) / 3·(B − xr) (phía gót)
    [InlineData(0.01, 0.03)]
    [InlineData(9.99, 0.03)]
    [InlineData(2.0, 6.0)]
    public void TrongDay_NgoaiLoi_HopLe(double xr, double lc)
    {
        var c = Stability.BaseContact(10, 1000, xr);
        Assert.True(c.Valid);
        Assert.False(c.InMiddleThird);
        Assert.Equal(lc, c.CompressedLength, 9);
    }

    [Fact] // hồi quy: hợp lực trong lõi giữa giữ nguyên kết quả cũ (tính tay độc lập: B = 10, H = 20, nước 15 m, φ = 45°)
    public void TrongLoiGiua_GiuNguyenKetQuaCu()
    {
        var r = Stability.GravitySection(Block(10, 20), new("U1", "Bình thường", 15, 0, 0, 45));
        Assert.Equal(ResultStatus.Valid, r.Status);
        Assert.Null(r.Reason);
        Assert.True(r.InMiddleThird);
        Assert.Equal(1103.625, r.SumH, 6);
        Assert.Equal(735.75, r.Uplift, 6);
        Assert.Equal(4064.25, r.NEffective, 6);
        Assert.Equal(3.340560989112382, r.ResultantFromToe, 9);
        Assert.Equal(3.6826367652055727, r.SlidingFs, 9);
        Assert.Equal(1.7625, r.SigmaHeel, 6);
        Assert.Equal(811.0875, r.SigmaToe, 6);
        Assert.Equal(10, r.CompressedLength, 9);
    }

    [Fact] // hồi quy: ngoài lõi nhưng trong đáy (đáy nứt) vẫn hợp lệ như cũ
    public void NgoaiLoiTrongDay_DayNut_VanHopLe()
    {
        var r = Stability.GravitySection(Block(12, 30), new("C", "Nứt", 20, 0, 0, 45));
        Assert.Equal(ResultStatus.Valid, r.Status);
        Assert.True(r.CompressedLength > 0 && r.CompressedLength < 12);
    }
}
