namespace AitoGSM.Infrastructure.Persistence;

/// <summary>
/// WEB-05 (AITOGY-GSM-WEB-R01): khách liên hệ từ trang công khai (crm.lead). Không lưu địa chỉ IP (giới hạn tần suất đếm trong bộ nhớ).
/// Tệp đính kèm lưu NGOÀI web root (Web:LeadUploadDir), tên tệp = mã ngẫu nhiên + đuôi theo NỘI DUNG; tên gốc chỉ lưu làm thông tin.
/// </summary>
public sealed class Lead
{
    public Guid LeadId { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public required string FullName { get; set; }
    public required string Phone { get; set; }
    public string? Email { get; set; }
    public string? Organization { get; set; }
    /// <summary>trinh-dien | bao-gia | thiet-bi | khac</summary>
    public required string Need { get; set; }
    /// <summary>Công trình quan tâm: dap-ho-chua | nen-dap | bon-chua | khac</summary>
    public string? Project { get; set; }
    public string? PreferredTime { get; set; }
    public string? Message { get; set; }
    public bool Consent { get; set; }
    public string? FileOriginalName { get; set; }
    public string? FileStoredName { get; set; }
    /// <summary>xlsx | pdf | png | jpg (theo nội dung)</summary>
    public string? FileType { get; set; }
    public long? FileSize { get; set; }
    public string? UtmSource { get; set; }
    public string? UtmMedium { get; set; }
    public string? UtmCampaign { get; set; }
    /// <summary>Mã video nguồn.</summary>
    public string? UtmContent { get; set; }
    public string? SourcePage { get; set; }
    /// <summary>SENT | FAILED | NOT_CONFIGURED</summary>
    public string EmailStatus { get; set; } = "PENDING";
    public string TelegramStatus { get; set; } = "PENDING";
    public string? NotifyError { get; set; }
}
