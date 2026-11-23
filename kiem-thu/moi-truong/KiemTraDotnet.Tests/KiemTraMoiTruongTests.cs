// Kiểm thử MÔI TRƯỜNG – xác nhận bộ chạy kiểm thử xUnit hoạt động trên .NET 10.
namespace KiemTraDotnet.Tests;

public class KiemTraMoiTruongTests
{
    [Fact]
    public void ChayTrenDotnet10() => Assert.Equal(10, Environment.Version.Major);
}
