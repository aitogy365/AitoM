namespace AitoGSM.Domain.Reporting;

/// <summary>
/// GD-v3 3.3 (hồ sơ giao diện v3 trang 32–34): trình tự ký báo cáo «Lập › Kiểm tra › Phê duyệt».
/// DRAFT (Lập – vừa «Tạo bản nháp») → SUBMIT → PENDING (chờ kiểm tra) → CHECK → CHECKED (đã kiểm tra, chờ phê duyệt) → APPROVE → APPROVED.
/// Trả lại (REJECT, có lý do) được ở PENDING hoặc CHECKED → REJECTED → SUBMIT lại → PENDING. Bản chưa APPROVED xuất ra luôn mang dấu «BẢN NHÁP».
/// Tách khỏi <see cref="Access.ApprovalFlow"/> (vòng duyệt một bước của thiết lập dự án) để không đổi luồng đó.
/// </summary>
public static class ReportFlow
{
    public const string Draft = "DRAFT", Pending = "PENDING", Checked = "CHECKED", Approved = "APPROVED", Rejected = "REJECTED";
    public const string Submit = "SUBMIT", Check = "CHECK", Approve = "APPROVE", Reject = "REJECT";

    /// <summary>Trạng thái kế tiếp, null = không được phép.</summary>
    public static string? Next(string status, string action) => (status, action) switch
    {
        (Draft, Submit) => Pending,
        (Rejected, Submit) => Pending,
        (Pending, Check) => Checked,
        (Checked, Approve) => Approved,
        (Pending, Reject) => Rejected,
        (Checked, Reject) => Rejected,
        _ => null,
    };

    /// <summary>Bước của trình tự ký đang ở: 0 = Lập, 1 = Kiểm tra, 2 = Phê duyệt, 3 = xong (đã phê duyệt).</summary>
    public static int Step(string status) => status switch { Pending => 1, Checked => 2, Approved => 3, _ => 0 };

    /// <summary>
    /// Tách nhiệm vụ: người kiểm tra khác người lập; người phê duyệt khác người lập (khi có ≥ 2 quản trị đang hoạt động – như <see cref="Access.TwoPersonRule"/>);
    /// người phê duyệt khác người kiểm tra khi có ≥ 3 quản trị (ít hơn thì cho phép, có ghi nhật ký – không khóa cứng công việc).
    /// </summary>
    public static bool BlocksCheck(string createdBy, string checker, int activeAdmins) => createdBy == checker && activeAdmins >= 2;

    public static bool BlocksApprove(string createdBy, string? checkedBy, string approver, int activeAdmins) =>
        (createdBy == approver && activeAdmins >= 2) || (checkedBy == approver && activeAdmins >= 3);
}
