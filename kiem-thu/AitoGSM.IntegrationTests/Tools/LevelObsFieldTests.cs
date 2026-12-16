using AitoGSM.Api.Tools;

namespace AitoGSM.IntegrationTests.Tools;

/// <summary>KT3 (R04, 16/12/2026): trường "weight" của bình sai độ cao thực chất là số trạm / chiều dài → đổi tên stations / lengthKm, giữ "weight" một phiên bản.</summary>
public sealed class LevelObsFieldTests
{
    [Fact]
    public void TenMoi_UuTienHonTenCu_ThieuCaHaiThiBaoLoi()
    {
        Assert.Equal(3, new LnObsIn("A", "B", 1.0, Stations: 3).Measure);
        Assert.Equal(1.2, new LnObsIn("A", "B", 1.0, LengthKm: 1.2).Measure);
        Assert.Equal(2, new LnObsIn("A", "B", 1.0, Weight: 2).Measure); // tên cũ vẫn nhận
        Assert.Equal(4, new LnObsIn("A", "B", 1.0, Weight: 2, Stations: 4).Measure);
        var e = Assert.Throws<ArgumentException>(() => new LnObsIn("A", "B", 1.0).Measure);
        Assert.Contains("stations", e.Message);
    }
}
