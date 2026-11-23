using AitoMonitoring.Domain.Ingestion;

namespace AitoMonitoring.UnitTests.Ingestion;

/// <summary>ICD-04 §6: lùi thời gian thử lại theo hàm mũ có trần và nhiễu.</summary>
public class RetryPolicyTests
{
    private static readonly RetryPolicy P = new(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(15), 50);

    [Fact]
    public void TangTheoHamMu() => Assert.True(P.NextDelay(3, 0.5) > P.NextDelay(2, 0.5));

    [Fact]
    public void KhongVuotTran() => Assert.True(P.NextDelay(40, 0.999) <= TimeSpan.FromMinutes(15));

    [Fact]
    public void NhieuTrongKhoang20PhanTram()
    {
        Assert.Equal(TimeSpan.FromSeconds(4), P.NextDelay(1, 0));
        Assert.Equal(TimeSpan.FromSeconds(6), P.NextDelay(1, 1));
    }

    [Fact]
    public void HetSoLanThu() { Assert.False(P.Exhausted(49)); Assert.True(P.Exhausted(50)); }
}
