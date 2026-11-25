using AitoMonitoring.Domain.Setup;
using AitoMonitoring.Infrastructure.Persistence;

namespace AitoMonitoring.UnitTests.Persistence;

/// <summary>Danh mục đơn vị: kg/cm² (kgf/cm²) theo định nghĩa 1 kgf = 9,80665 N – chủ dự án yêu cầu 25/11/2026.</summary>
public sealed class UnitSeedTests
{
    [Fact]
    public void KgCm2_DoiDung_VaChonDuocChoApLuc()
    {
        var kgcm2 = UnitSeed.All.Single(u => u.Code == "kg/cm²");
        var kpa = UnitSeed.All.Single(u => u.Code == "kPa");
        Assert.Equal(("pressure", 0.0), (kgcm2.Dimension, kgcm2.ToSiOffset));
        Assert.Equal(98.0665, kgcm2.ToSiFactor / kpa.ToSiFactor, 12);       // 1 kg/cm² = 98,0665 kPa
        Assert.Equal(0.980665, kgcm2.ToSiFactor / UnitSeed.All.Single(u => u.Code == "bar").ToSiFactor, 12);
        Assert.Contains("kg/cm²", SetupLibrary.Sensor("VW_PIEZOMETER")!.Quantities.Single(q => q.Code == "PRESSURE").Units);
        Assert.Contains("kg/cm²", SetupLibrary.Sensor("MA_PRESSURE")!.Quantities.Single().Units);
        Assert.All(SetupLibrary.SensorTypes.SelectMany(t => t.Quantities).SelectMany(q => q.Units).Distinct(),
            u => Assert.Contains(UnitSeed.All, x => x.Code == u)); // mọi đơn vị chọn được đều có trong danh mục
    }
}
