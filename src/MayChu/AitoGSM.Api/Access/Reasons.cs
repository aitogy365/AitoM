namespace AitoMonitoring.Api.Access;

/// <summary>
/// QĐ đơn giản hóa 24/11/2026: lý do chỉ bắt buộc với thao tác làm đổi kết quả đo (hệ số, zero, công thức, đổi phép đo, tính lại)
/// và thao tác bảo mật (khóa tài khoản, đặt lại MFA). Các thao tác khác: lý do tùy chọn; nhật ký vẫn tự ghi ai, làm gì, lúc nào.
/// </summary>
public static class Reasons
{
    public const string NotGiven = "(không ghi lý do)";
    public static string Or(string? reason) => string.IsNullOrWhiteSpace(reason) ? NotGiven : reason.Trim();
}
