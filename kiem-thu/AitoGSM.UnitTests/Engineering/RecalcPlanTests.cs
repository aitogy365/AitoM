using AitoGSM.Domain.Engineering;

namespace AitoGSM.UnitTests.Engineering;

/// <summary>
/// QM-13 (quy mô 1000 cảm biến): tính lại khi sửa hệ số chạy NỀN theo từng khúc 30 ngày (giới hạn của lõi tính). Khúc phải phủ kín khoảng
/// [từ, đến) không chồng, không hở; tiến độ % đúng; thử lại có giãn cách và có giới hạn.
/// </summary>
public sealed class RecalcPlanTests
{
    private static readonly DateTimeOffset T0 = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void BaNam_ChiaKhuc30Ngay_PhuKinKhongChong()
    {
        var to = T0.AddYears(3);
        var n = RecalcPlan.ChunkCount(T0, to);
        Assert.Equal((int)Math.Ceiling((to - T0).TotalDays / 30), n);
        var prev = T0;
        for (var i = 0; i < n; i++)
        {
            var (f, t) = RecalcPlan.Chunk(T0, to, i);
            Assert.Equal(prev, f);
            Assert.True(t > f);
            Assert.True(t - f <= RecalcPlan.ChunkLength);
            prev = t;
        }
        Assert.Equal(to, prev);
    }

    [Fact]
    public void KhoangNganHonMotKhuc_MotKhuc()
    {
        Assert.Equal(1, RecalcPlan.ChunkCount(T0, T0.AddHours(5)));
        Assert.Equal((T0, T0.AddHours(5)), RecalcPlan.Chunk(T0, T0.AddHours(5), 0));
    }

    [Fact]
    public void KhoangRongHoacNguoc_KhongCoKhuc()
    {
        Assert.Equal(0, RecalcPlan.ChunkCount(T0, T0));
        Assert.Equal(0, RecalcPlan.ChunkCount(T0, T0.AddDays(-1)));
    }

    [Fact]
    public void ChiSoNgoaiKhoang_BaoLoi()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => RecalcPlan.Chunk(T0, T0.AddDays(40), 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => RecalcPlan.Chunk(T0, T0.AddDays(40), -1));
    }

    [Theory]
    [InlineData(0, 10, 0)]
    [InlineData(3, 10, 30)]
    [InlineData(10, 10, 100)]
    [InlineData(0, 0, 100)]
    [InlineData(1, 3, 33)]
    public void TienDo_PhanTram(int done, int total, int pct) => Assert.Equal(pct, RecalcPlan.Percent(done, total));

    [Fact]
    public void ThuLai_GianCachTangDan_CoTran_VaGioiHanSoLan()
    {
        Assert.Equal(TimeSpan.FromMinutes(1), RecalcPlan.RetryDelay(1));
        Assert.Equal(TimeSpan.FromMinutes(2), RecalcPlan.RetryDelay(2));
        Assert.Equal(TimeSpan.FromMinutes(30), RecalcPlan.RetryDelay(20));
        Assert.False(RecalcPlan.GiveUp(RecalcPlan.MaxFailures - 1));
        Assert.True(RecalcPlan.GiveUp(RecalcPlan.MaxFailures));
    }
}
