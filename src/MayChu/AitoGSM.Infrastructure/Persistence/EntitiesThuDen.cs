namespace AitoGSM.Infrastructure.Persistence;

/// <summary>
/// WEB-06 (21/12/2026): thư đến từ hộp Gmail (crm.thu_den). Chỉ đọc – hệ thống KHÔNG đánh dấu đã đọc, không xóa, không trả lời thư trên Gmail.
/// Khóa duy nhất theo mã thư Gmail nên chạy nhiều tiến trình đọc cùng lúc vẫn không lưu trùng.
/// </summary>
public sealed class ThuDen
{
    public Guid ThuDenId { get; set; }
    public required string GmailMessageId { get; set; }
    public string? GmailThreadId { get; set; }
    public required string FromAddress { get; set; }
    public string? FromName { get; set; }
    public required string Subject { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    /// <summary>Nội dung văn bản thuần, đã cắt bớt (tối đa 4000 ký tự).</summary>
    public string? BodyText { get; set; }
    public bool HasAttachments { get; set; }
    public DateTimeOffset FetchedAt { get; set; }
}
