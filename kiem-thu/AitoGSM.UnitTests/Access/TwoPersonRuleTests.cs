using AitoGSM.Domain.Access;

namespace AitoGSM.UnitTests.Access;

/// <summary>GD-4 (hồ sơ giao diện v3 – 3.3, 4.2, 5.2, 7.x): duyệt hai người – người duyệt phải khác người lập khi hệ thống có ≥ 2 quản trị đang hoạt động
/// (chỉ 1 quản trị → cho tự duyệt, có ghi nhật ký – như ngưỡng cảnh báo).</summary>
public sealed class TwoPersonRuleTests
{
    [Theory]
    [InlineData("a", "a", 2, true)]
    [InlineData("a", "a", 5, true)]
    [InlineData("a", "b", 2, false)]
    [InlineData("a", "a", 1, false)]
    [InlineData("a", "a", 0, false)]
    public void ChanTuDuyet(string createdBy, string approver, int admins, bool blocked) => Assert.Equal(blocked, TwoPersonRule.Blocks(createdBy, approver, admins));

    [Theory]
    [InlineData("PENDING", "APPROVE", "APPROVED")]
    [InlineData("PENDING", "REJECT", "REJECTED")]
    [InlineData("REJECTED", "SUBMIT", "PENDING")]
    public void ChuyenTrangThai(string from, string action, string to) => Assert.Equal(to, ApprovalFlow.Next(from, action));

    [Theory]
    [InlineData("APPROVED", "APPROVE")]
    [InlineData("APPROVED", "REJECT")]
    [InlineData("REJECTED", "APPROVE")]
    [InlineData("PENDING", "SUBMIT")]
    public void KhongHopLe(string from, string action) => Assert.Null(ApprovalFlow.Next(from, action));
}
