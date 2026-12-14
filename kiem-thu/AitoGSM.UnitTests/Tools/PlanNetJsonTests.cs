using System.Text.Json;
using AitoGSM.Domain.Tools;

namespace AitoGSM.UnitTests.Tools;

/// <summary>
/// 15/12/2026 (chủ dự án: "bình sai lưới hiện tại trên AitoGSM thiếu và sai"): trị đo KHÔNG được kiểm tra (số thừa r = 0 – điểm treo 1 góc + 1 cạnh,
/// phương vị duy nhất định hướng lưới) có MDB = +∞ (chuẩn Baarda, trùng AitoMap). JSON mặc định không ghi được ∞ → API Tools trả lỗi 500 thay vì kết quả.
/// API trả kết quả bình sai bằng <see cref="ToolJson.Options"/> (∞ → chuỗi "Infinity", giao diện hiện "∞").
/// </summary>
public sealed class PlanNetJsonTests
{
    // tam giác A–B–C đo đủ góc + cạnh, thêm điểm treo P chỉ có 1 góc + 1 cạnh từ B → trị đo của P có r = 0
    private static PnResult SpurNet() => PlanNet.Adjust(
        [new PnPoint("A", 1000, 1000), new PnPoint("B", 1000, 1500)],
        [new PnAngle("B", "A", "C", 60.0005), new PnAngle("C", "B", "A", 59.9998), new PnAngle("A", "C", "B", 60.0001), new PnAngle("A", "B", "P", 120)],
        [new PnDist("A", "C", 500.003), new PnDist("B", "C", 499.998), new PnDist("B", "P", 300)],
        [], new PnOptions());

    [Fact]
    public void Plan_UncheckedObservation_HasInfiniteMdb_AndSerializes()
    {
        var r = SpurNet();
        Assert.True(r.Standard);
        Assert.Contains(r.Tests!, t => double.IsPositiveInfinity(t.Mdb));
        // cách cũ của API (tùy chọn Web mặc định) – ném lỗi khi gặp ∞
        Assert.ThrowsAny<ArgumentException>(() => JsonSerializer.Serialize(r, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        var json = JsonSerializer.Serialize(r, ToolJson.Options);
        Assert.Contains("\"mdb\":\"Infinity\"", json);
        Assert.Contains("\"global\":", json);
        Assert.Contains("\"ea\":", json);
        // tên trường giao diện đọc (PlanNetTool.tsx / NetTests.tsx) – camelCase
        foreach (var f in new[] { "standard", "azimuthGeodetic", "tests", "eb", "eaz", "known", "corrSec", "outlier", "variance", "lo", "hi", "stat" })
            Assert.Contains($"\"{f}\":", json);
        var az = JsonSerializer.Serialize(new PnAzimuthRes(1, "A", "B", 10, 0.5, 10, 1, 2.5, 0.1), ToolJson.Options);
        Assert.Contains("\"convSec\":2.5", az);
    }

    [Fact]
    public void Level_SpurBenchmarkLeg_Serializes()
    {
        // BM1–P1–P2–BM1 khép + nhánh treo P2→P3 (r = 0)
        var r = LevelNet.Adjust(
            [new LnObs("BM1", "P1", 1.2345, 4), new LnObs("P1", "P2", -0.5120, 3), new LnObs("P2", "BM1", -0.7231, 5), new LnObs("P2", "P3", 0.250, 2)],
            [new LnBenchmark("BM1", 10)], null, new LnOptions());
        Assert.Contains(r.Tests!, t => double.IsPositiveInfinity(t.Mdb));
        var json = JsonSerializer.Serialize(r, ToolJson.Options);
        Assert.Contains("\"Infinity\"", json);
    }
}
