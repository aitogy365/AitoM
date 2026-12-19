namespace AitoGSM.Domain.Access;

/// <summary>
/// GD-4 (hồ sơ giao diện v3 – 3.3, 4.2, 5.2, 7.x): duyệt hai người. Người duyệt phải khác người lập khi hệ thống có ≥ 2 quản trị đang hoạt động;
/// chỉ 1 quản trị → cho tự duyệt (có ghi nhật ký) để không khóa cứng công việc – cùng quy tắc với ngưỡng cảnh báo.
/// </summary>
public static class TwoPersonRule
{
    public static bool Blocks(string createdBy, string approver, int activeAdmins) => createdBy == approver && activeAdmins >= 2;
}

/// <summary>Vòng duyệt dùng chung: PENDING (chờ duyệt) → APPROVED (đã duyệt) | REJECTED (trả lại, có lý do) → SUBMIT lại → PENDING.</summary>
public static class ApprovalFlow
{
    public const string Pending = "PENDING", Approved = "APPROVED", Rejected = "REJECTED";
    public const string Approve = "APPROVE", Reject = "REJECT", Submit = "SUBMIT";

    /// <summary>Trạng thái kế tiếp, null = không được phép.</summary>
    public static string? Next(string status, string action) => (status, action) switch
    {
        (Pending, Approve) => Approved,
        (Pending, Reject) => Rejected,
        (Rejected, Submit) => Pending,
        _ => null,
    };
}
