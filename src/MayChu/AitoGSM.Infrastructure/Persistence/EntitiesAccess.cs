using System.Text.Json;

namespace AitoMonitoring.Infrastructure.Persistence;

// G1-4 – Tài khoản, quyền theo dự án, kiểm toán (ICD-06 §3–4, §6; ICD-08 §3; SRS Ch.19; HN-08, HN-10).

public sealed class Account
{
    /// <summary>Thùng rác (QĐ 24/11/2026): khác null = đã xóa – ẩn khỏi mọi truy vấn (bộ lọc toàn cục), khôi phục được trong 30 ngày.</summary>
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid AccountId { get; set; }
    /// <summary>Email chuẩn hóa chữ thường – định danh đăng nhập, duy nhất.</summary>
    public required string Email { get; set; }
    public required string DisplayName { get; set; }
    /// <summary>Băm mật khẩu bằng PasswordHasher của ASP.NET Core (PBKDF2); không lưu mật khẩu thô.</summary>
    public required string PasswordHash { get; set; }
    /// <summary>AITOGY_ADMIN / CUSTOMER_VIEWER.</summary>
    public required string Role { get; set; }
    /// <summary>Khách hàng sở hữu tài khoản – bắt buộc với CUSTOMER_VIEWER, rỗng với AITOGY_ADMIN.</summary>
    public Guid? CustomerId { get; set; }
    public string PreferredLanguage { get; set; } = "vi";
    public string Status { get; set; } = "active";
    public DateTimeOffset CreatedAt { get; set; }
    /// <summary>Tăng khi đổi mật khẩu/khóa tài khoản để vô hiệu cookie cũ.</summary>
    public int SecurityStamp { get; set; } = 1;
    /// <summary>Số lần đăng nhập sai liên tiếp (G1-5 chống dò mật khẩu).</summary>
    public int FailedLoginCount { get; set; }
    /// <summary>Khóa tạm đến thời điểm này (UTC); rỗng = không khóa.</summary>
    public DateTimeOffset? LockoutUntil { get; set; }
    /// <summary>G4 MFA: khóa TOTP đã MÃ HÓA (AES-GCM, khóa ngoài CSDL – Security:MfaKey); null = chưa bật.</summary>
    public byte[]? MfaSecretProtected { get; set; }
    /// <summary>Khóa đang chờ xác nhận khi đăng ký (chưa có hiệu lực).</summary>
    public byte[]? MfaPendingSecretProtected { get; set; }
    public DateTimeOffset? MfaEnabledAt { get; set; }
    /// <summary>Bước TOTP đã dùng gần nhất – chặn dùng lại mã.</summary>
    public long MfaLastStep { get; set; }
    /// <summary>Băm SHA-256 của mã khôi phục còn dùng được (mỗi mã một lần).</summary>
    public string[] MfaRecoveryHashes { get; set; } = [];
}

/// <summary>
/// Cấp quyền XEM + TẢI một dự án cho tài khoản khách hàng, có hiệu lực thời gian; thu hồi = đóng hiệu lực (DMD-34).
/// Chỉ cho CUSTOMER_VIEWER và chỉ dự án của chính khách hàng đó (trigger CSDL). Không có danh sách quyền hẹp.
/// </summary>
public sealed class ProjectGrant
{
    public Guid GrantId { get; set; }
    public Guid AccountId { get; set; }
    public Guid ProjectId { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveTo { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public DateTimeOffset? SupersededAt { get; set; }
    public required string GrantedBy { get; set; }
    public required string ChangeReason { get; set; }
}

/// <summary>Nhật ký kiểm toán chỉ ghi thêm (ICD-08 §3; DMD-36). before/after đã loại bí mật.</summary>
public sealed class AuditEvent
{
    public Guid AuditId { get; set; }
    public DateTimeOffset At { get; set; }
    public required string Actor { get; set; }
    public required string Action { get; set; }
    public required string TargetKind { get; set; }
    public Guid? TargetId { get; set; }
    public Guid? ProjectId { get; set; }
    public JsonDocument? Detail { get; set; }
    public required string CorrelationId { get; set; }
}
