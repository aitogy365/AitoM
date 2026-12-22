using AitoGSM.Domain.Tools;

namespace AitoGSM.UnitTests.Tools;

/// <summary>
/// Các mục THẤP của rà soát lưới mặt bằng (22/12/2026): sai số cạnh dạng √(a² + (b·D)²); dị thường độ cao N khi quy cạnh về ellipsoid (h = H + N);
/// kiểm tra tọa độ Y kèm số hiệu múi khi có phép chiếu.
/// </summary>
public sealed class PlanNetBoSungTests
{
    private static readonly PnPoint[] Fixed = [new("A", 1000, 1000), new("B", 1150, 1900)];
    private static readonly PnAngle[] Ang = [new("B", "A", "E", 311.4677061), new("E", "A", "D", 298.249901465), new("A", "B", "E", 30.499680935), new("E", "B", "C", 37.354491955), new("B", "C", "E", 63.612632859), new("E", "C", "D", 51.653874131), new("C", "D", "E", 31.115365728), new("E", "D", "A", 35.480722698), new("A", "E", "B", 259.031854369), new("B", "E", "C", 280.967527474), new("C", "E", "D", 262.770029495)];
    private static readonly PnDist[] Dist = [new("A", "B", 912.41574), new("B", "C", 763.21725), new("C", "D", 905.53497), new("D", "A", 806.22567), new("A", "E", 471.7011), new("B", "E", 696.41485), new("C", "E", 471.69771), new("D", "E", 715.88453)];

    [Fact]
    public void SaiSoCanh_DangCanBacHai()
    {
        var o = new PnOptions(SigmaAngleSec: 2, DistAMm: 3, DistBPpm: 2);
        var lin = PlanNet.Adjust(Fixed, Ang, Dist, [], o);
        var quad = PlanNet.Adjust(Fixed, Ang, Dist, [], o with { DistQuadratic = true });
        var d0 = lin.DistRes[0]; var q0 = quad.DistRes[0];   // A–B ≈ 912,416 m
        Assert.Equal(3 + 2 * 0.91241574, d0.SigmaMm, 4);
        Assert.Equal(Math.Sqrt(9 + Math.Pow(2 * 0.91241574, 2)), q0.SigmaMm, 4);
        Assert.True(quad.DistQuadratic);
        Assert.False(lin.DistQuadratic);
    }

    [Fact]
    public void QuyVeEllipsoid_DungDoCaoEllipsoid_HcongN()
    {
        var o = new PnOptions(SigmaAngleSec: 2, DistAMm: 2, DistBPpm: 2, Surface: "ellipsoid", MeanHeightM: 100);
        var withN = PlanNet.Adjust(Fixed, Ang, Dist, [], o with { GeoidN = -30 });
        var h70 = PlanNet.Adjust(Fixed, Ang, Dist, [], o with { MeanHeightM = 70 });
        var h100 = PlanNet.Adjust(Fixed, Ang, Dist, [], o);
        for (var i = 0; i < Dist.Length; i++)
        {
            Assert.Equal(h70.DistRes[i].CorrEll!.Value, withN.DistRes[i].CorrEll!.Value, 9);
            Assert.NotEqual(h100.DistRes[i].CorrEll!.Value, withN.DistRes[i].CorrEll!.Value, 6);
        }
        Assert.Equal(-30, withN.GeoidN);
    }

    [Fact]
    public void ToaDoY_KemSoHieuMui_BaoLoiKhiCoPhepChieu()
    {
        PnPoint[] pts = [new("A", 1_429_644.546, 18_577_440.123), new("B", 1_430_047.671, 18_577_817.577)];
        PnDist[] d = [new("A", "B", 551.0), new("A", "C", 400), new("B", "C", 420)];
        PnAngle[] a = [new("B", "A", "C", 40), new("C", "B", "A", 60)];
        var ex = Assert.Throws<ToolException>(() => PlanNet.Adjust(pts, a, d, [], new PnOptions(Projection: "utm3")));
        Assert.Contains("múi", ex.Message);
        // không chọn phép chiếu: tọa độ cục bộ bất kỳ vẫn dùng được (không báo lỗi múi)
        var ex2 = Record.Exception(() => PlanNet.Adjust(pts, a, d, [], new PnOptions()));
        Assert.True(ex2 is null || !ex2.Message.Contains("múi"));
    }
}
