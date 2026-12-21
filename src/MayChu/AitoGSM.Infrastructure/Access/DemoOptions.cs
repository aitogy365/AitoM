namespace AitoGSM.Infrastructure.Access;

/// <summary>
/// WEB-16 (21/12/2026): tài khoản demo công khai cho khách xem dự án giả lập (chủ dự án chốt công khai email + mật khẩu).
/// Cấu hình mục «Demo» (biến môi trường Demo__Email, Demo__Password, Demo__ProjectCode, Demo__DisplayName). Thiếu một giá trị → tắt demo.
/// </summary>
public sealed class DemoOptions
{
    public string? Email { get; set; }
    public string? Password { get; set; }
    public string? ProjectCode { get; set; }
    public string DisplayName { get; set; } = "Khách tham quan (demo)";

    public bool Enabled => !string.IsNullOrWhiteSpace(Email) && !string.IsNullOrEmpty(Password) && !string.IsNullOrWhiteSpace(ProjectCode);

    /// <summary>Email (đã chuẩn hóa) có phải tài khoản demo đang bật không.</summary>
    public bool IsDemoEmail(string? email) => Enabled && email is not null && AccessService.NormalizeEmail(email) == AccessService.NormalizeEmail(Email!);
}
