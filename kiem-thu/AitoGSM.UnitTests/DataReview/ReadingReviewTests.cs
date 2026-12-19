using AitoGSM.Domain.DataReview;

namespace AitoGSM.UnitTests.DataReview;

/// <summary>
/// GD-5 (hồ sơ giao diện v3 – 3.2): «Xem xét từng số» – Chấp nhận / Loại / Ghi chú cho một lần đo; số gốc giữ nguyên (C1),
/// quyết định chỉ đổi chất lượng hiển thị và loại khỏi thống kê.
/// </summary>
public sealed class ReadingReviewTests
{
    [Theory]
    [InlineData("ACCEPTED", null, null)]
    [InlineData("REJECTED", "Đầu đo bị va chạm khi thi công", null)]
    [InlineData("NOTE", "Đo lại bằng tay cùng giờ", null)]
    [InlineData("REJECTED", "  ", "Loại số đo phải ghi lý do.")]
    [InlineData("NOTE", "", "Ghi chú không được để trống.")]
    [InlineData("DELETED", "x", "Quyết định: ACCEPTED, REJECTED hoặc NOTE.")]
    public void KiemTra(string decision, string? note, string? error) => Assert.Equal(error, ReadingReviewRules.Validate(decision, note));

    [Fact]
    public void GhiChuQuaDai() => Assert.Equal("Ghi chú tối đa 1000 ký tự.", ReadingReviewRules.Validate("NOTE", new string('a', 1001)));

    [Theory]
    [InlineData("VALID", "REJECTED", "REJECTED")]
    [InlineData("SUSPECT", "REJECTED", "REJECTED")]
    [InlineData("SUSPECT", "ACCEPTED", "VALID")]    // chấp nhận số nghi vấn → hợp lệ
    [InlineData("INVALID", "ACCEPTED", "INVALID")]  // số hỏng do thiết bị (không có giá trị) không «chấp nhận» thành hợp lệ được
    [InlineData("SUSPECT", "NOTE", "SUSPECT")]      // ghi chú không đổi chất lượng
    [InlineData("VALID", null, "VALID")]
    public void ChatLuongSauXemXet(string quality, string? decision, string expected) => Assert.Equal(expected, ReadingReviewRules.Apply(quality, decision));

    [Fact]
    public void SoBiLoaiKhongVaoThongKe()
    {
        Assert.False(ReadingReviewRules.CountsInStatistics("REJECTED"));
        Assert.False(ReadingReviewRules.CountsInStatistics("INVALID"));
        Assert.True(ReadingReviewRules.CountsInStatistics("SUSPECT"));
        Assert.True(ReadingReviewRules.CountsInStatistics("VALID"));
    }
}
