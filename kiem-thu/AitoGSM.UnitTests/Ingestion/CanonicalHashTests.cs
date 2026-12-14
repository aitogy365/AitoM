using System.Text.Json;
using AitoMonitoring.Domain.Ingestion;

namespace AitoMonitoring.UnitTests.Ingestion;

public class CanonicalHashTests
{
    private static string H(string json) => CanonicalHash.Of(JsonDocument.Parse(json).RootElement);

    [Fact]
    public void ThuTuKhoaVaKhoangTrang_KhongDoiHash() =>
        Assert.Equal(H("""{"b":1,"a":{"y":"x","x":[1,2]}}"""), H("""{ "a" : { "x":[1, 2], "y":"x" }, "b":1 }"""));

    [Fact]
    public void GiaTriKhac_HashKhac() => Assert.NotEqual(H("""{"a":1824.6}"""), H("""{"a":1824.7}"""));

    [Fact]
    public void ThuTuMang_CoNghia() => Assert.NotEqual(H("[1,2]"), H("[2,1]"));

    [Fact]
    public void BieuDienSoNguon_DuocGiuNguyen() =>
        // Không chuẩn hóa mù biểu diễn nguồn (ICD-02 §4): "1.0" và "1" là hai biểu diễn khác nhau.
        Assert.NotEqual(H("""{"n":1.0}"""), H("""{"n":1}"""));

    [Fact]
    public void Hash_La64KyTuHex() => Assert.Matches("^[0-9a-f]{64}$", H("{}"));
}
