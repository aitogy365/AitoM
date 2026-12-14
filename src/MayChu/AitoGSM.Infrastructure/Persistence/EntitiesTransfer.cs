namespace AitoMonitoring.Infrastructure.Persistence;

// =====================================================================================
// Truyền dữ liệu quan trắc về cơ quan quản lý (Cục Quản lý TNN / Sở TN&MT) – chủ dự án 25/11/2026.
// Căn cứ: TT 17/2021/TT-BTNMT Phụ lục III (FTP: tên tệp, FTP_01/02/03, ký hiệu trạm/thông số, GMT+7, trạng thái 00/01/02,
// truyền bù, không truyền trùng, gián đoạn > 12 giờ phải báo) – được thay bởi TT 64/2025/TT-BNNMT (hiệu lực 26/12/2025:
// công trình kết nối mới dùng Web Service RESTful/HTTPS + JSON; công trình đã truyền FTP được tiếp tục).
// =====================================================================================

/// <summary>Một nơi nhận dữ liệu (một công trình gửi về một cơ quan theo một cách truyền).</summary>
public sealed class TransferDestination
{
    public Guid DestinationId { get; set; }
    public Guid ProjectId { get; set; }
    public required string Name { get; set; }
    /// <summary>Cơ quan tiếp nhận (vd. Cục Quản lý tài nguyên nước, Sở TN&amp;MT Lào Cai).</summary>
    public required string Agency { get; set; }
    /// <summary>FTP | FTPS | SFTP | HTTPS | EMAIL</summary>
    public required string Protocol { get; set; }
    /// <summary>TT17_FTP_01 | TT17_FTP_02 | TT17_FTP_03 | TT17_JSON | CSV</summary>
    public required string Format { get; set; }
    /// <summary>MaTinh – ký hiệu tỉnh theo danh mục (*3) của Phụ lục III.</summary>
    public required string ProvinceCode { get; set; }
    /// <summary>KyHieuCongTrinh – viết liền không dấu, ≤ 16 ký tự, không đổi theo thời gian.</summary>
    public required string FacilityCode { get; set; }
    public string? Host { get; set; }
    public int? Port { get; set; }
    public string? RemotePath { get; set; }
    public string? Url { get; set; }
    /// <summary>NONE | BEARER | BASIC (HTTPS)</summary>
    public string? AuthMode { get; set; }
    public string? Username { get; set; }
    /// <summary>Mật khẩu/khóa API đã mã hóa AES-GCM (khóa máy chủ) – không bao giờ trả về giao diện.</summary>
    public byte[]? SecretEnc { get; set; }
    public string? EmailTo { get; set; }
    /// <summary>TAB | COMMA – ký tự phân cách trong tệp text.</summary>
    public string Separator { get; set; } = "TAB";
    public int IntervalMinutes { get; set; } = 5;
    public bool Enabled { get; set; }
    /// <summary>Đã gửi xong số liệu đo đến mốc này (không gửi lại phần trước – chống truyền trùng).</summary>
    public DateTimeOffset SentUntil { get; set; }
    public DateTimeOffset? LastRunAt { get; set; }
    public DateTimeOffset? LastSuccessAt { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>Một cảm biến (phép đo) gửi về nơi nhận với ký hiệu trạm/thông số/đơn vị theo quy định.</summary>
public sealed class TransferItem
{
    public Guid ItemId { get; set; }
    public Guid DestinationId { get; set; }
    public Guid MeasurementId { get; set; }
    /// <summary>KyHieuTram (vd. THUONGLUU, HALUU, DCTT, NHAMAY, QUATRAN, HM, HMKT, KH…) ≤ 16 ký tự.</summary>
    public required string StationCode { get; set; }
    /// <summary>ThongSoDo (vd. MUCNUOC, LUULUONG).</summary>
    public required string ParameterCode { get; set; }
    /// <summary>Đơn vị tính ghi trong tệp (vd. m, m3/s).</summary>
    public required string Unit { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>Nhật ký một lần truyền.</summary>
public sealed class TransferLog
{
    public Guid LogId { get; set; }
    public Guid DestinationId { get; set; }
    public Guid ProjectId { get; set; }
    /// <summary>AUTO | RESEND | TEST</summary>
    public required string Kind { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public DateTimeOffset? PeriodFrom { get; set; }
    public DateTimeOffset? PeriodTo { get; set; }
    public int Records { get; set; }
    /// <summary>OK | FAILED | EMPTY</summary>
    public required string Status { get; set; }
    public string? Files { get; set; }
    public string? Error { get; set; }
    public string? Actor { get; set; }
}
