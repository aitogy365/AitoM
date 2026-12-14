using AitoMonitoring.Domain.Temporal;

namespace AitoMonitoring.UnitTests.Temporal;

/// <summary>DMD-R01 §15.2 [QA-06]: khoảng [from, to).</summary>
public class ValidityIntervalTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset T1 = new(2026, 6, 15, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset T2 = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void LienKe_KhongChongLan() =>
        Assert.False(new ValidityInterval(T0, T1).Overlaps(new ValidityInterval(T1, T2)));

    [Fact]
    public void GiaoNhau_ChongLan() =>
        Assert.True(new ValidityInterval(T0, T2).Overlaps(new ValidityInterval(T1, null)));

    [Fact]
    public void ConHieuLuc_ChongLanVoiMoiKhoangSau() =>
        Assert.True(new ValidityInterval(T0, null).Overlaps(new ValidityInterval(T2, null)));

    [Fact]
    public void BienTrai_Thuoc_BienPhai_KhongThuoc()
    {
        var i = new ValidityInterval(T0, T1);
        Assert.True(i.Contains(T0));
        Assert.False(i.Contains(T1));
    }

    [Fact]
    public void KetThucTruocBatDau_BiTuChoi() =>
        Assert.Throws<ArgumentException>(() => new ValidityInterval(T1, T0));

    [Fact]
    public void ChuanHoaVeUtc()
    {
        var local = new DateTimeOffset(2026, 1, 1, 7, 0, 0, TimeSpan.FromHours(7));
        Assert.Equal(TimeSpan.Zero, new ValidityInterval(local, null).From.Offset);
        Assert.True(new ValidityInterval(local, null).Contains(T0));
    }
}
