using AitoGSM.Domain.Alarms;

namespace AitoGSM.UnitTests.Alarms;

/// <summary>
/// RS-02: duyệt bản quy tắc mới BỎ cấp đang mở (vd. đang Cấp 3, bản mới chỉ còn Vàng/Đỏ). Trước đây <c>levels.Single(rank == OpenRank)</c>
/// ném InvalidOperationException → rollback cả giao dịch đánh giá, lượt sau gặp lại → bộ đánh giá cảnh báo đứng cho MỌI phép đo.
/// Nay: cấp đang mở không còn trong quy tắc → đồng bộ ngay về cấp theo quy tắc mới (không có vùng trễ của cấp đã bỏ để chờ).
/// </summary>
public sealed class EpisodeTrackerRuleChangeTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 22, 3, 0, 0, TimeSpan.Zero);
    private static ThresholdLevel L(string code, int rank, double limit) => new(code, rank, code, ThresholdKinds.Absolute, [new(">", limit)]);
    private static readonly ThresholdLevel[] YR = [L("YELLOW", 1, 250), L("RED", 2, 300)];
    private static Verdict V(double v) => ThresholdEngine.Evaluate(new AlarmInput("k", 1, T0, T0.AddSeconds(4), v, "kPa", "VALID", true, null, null), "kPa", YR);

    [Theory]
    [InlineData(260, 1)] // vẫn vượt Vàng → về Vàng
    [InlineData(310, 2)] // vượt Đỏ → về Đỏ
    [InlineData(100, 0)] // dưới ngưỡng → hết vượt
    public void CapDangMoBiBo_DongBoTheoQuyTacMoi_KhongNem(double value, int expected)
    {
        var s = new EpisodeState { OpenRank = 3 };
        var t = EpisodeTracker.Step(s, V(value), YR, T0);
        Assert.Equal(new Transition(3, expected), t);
        Assert.Equal(expected, s.OpenRank);
    }

    [Fact]
    public void CapDangMoConTrongQuyTac_GiuVungTre()
    {
        var s = new EpisodeState { OpenRank = 2 };
        Assert.Equal(new Transition(2, 1), EpisodeTracker.Step(s, V(260), YR, T0)); // hành vi cũ không đổi
    }
}
