using System.Security.Cryptography;
using System.Text;
using AitoMonitoring.Domain.Access;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;

namespace AitoMonitoring.Infrastructure.Access;

/// <summary>
/// Xác thực hai lớp (REQ-SYS-008). Khóa TOTP mã hóa AES-256-GCM bằng khóa cấu hình Security:MfaKey (base64, 32 byte) – không nằm trong CSDL;
/// dữ liệu liên kết = AccountId (khóa của tài khoản này không giải mã được cho tài khoản khác). Thiếu khóa cấu hình → MFA "chưa cấu hình",
/// KHÔNG bỏ qua bước kiểm tra cho tài khoản đã bật MFA.
/// </summary>
public sealed class MfaService(IConfiguration config, TimeProvider clock)
{
    public const string Issuer = "AitoMonitoring";
    public const int RecoveryCodeCount = 10;
    private readonly byte[]? _key = config["Security:MfaKey"] is { Length: > 0 } k ? System.Convert.FromBase64String(k) : null;

    public bool Configured => _key is { Length: 32 };
    /// <summary>Bắt buộc AITOGY dùng MFA (mặc định bật; chỉ tắt khi kiểm thử các phần khác).</summary>
    public bool RequireAdminMfa => Configured && config.GetValue("Security:RequireAdminMfa", true);

    public byte[] NewSecret() => RandomNumberGenerator.GetBytes(20);

    public byte[] Protect(Guid accountId, byte[] secret)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var cipher = new byte[secret.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(_key!, 16);
        aes.Encrypt(nonce, secret, cipher, tag, accountId.ToByteArray());
        return [.. nonce, .. tag, .. cipher];
    }

    public byte[] Unprotect(Guid accountId, byte[] blob)
    {
        var plain = new byte[blob.Length - 28];
        using var aes = new AesGcm(_key!, 16);
        aes.Decrypt(blob.AsSpan(0, 12), blob.AsSpan(28), blob.AsSpan(12, 16), plain, accountId.ToByteArray());
        return plain;
    }

    /// <summary>Kiểm mã TOTP hoặc mã khôi phục cho tài khoản đã bật MFA; cập nhật bước đã dùng / tiêu mã khôi phục (gọi SaveChanges sau).</summary>
    public bool VerifyLogin(Account acc, string? code)
    {
        if (acc.MfaSecretProtected is null || code is null) return false;
        var secret = Unprotect(acc.AccountId, acc.MfaSecretProtected);
        if (Totp.Verify(secret, code, clock.GetUtcNow(), acc.MfaLastStep) is { } step) { acc.MfaLastStep = step; return true; }
        var h = HashRecovery(code);
        if (acc.MfaRecoveryHashes.Contains(h)) { acc.MfaRecoveryHashes = acc.MfaRecoveryHashes.Where(x => x != h).ToArray(); return true; }
        return false;
    }

    public long? VerifyPending(Account acc, string? code) =>
        acc.MfaPendingSecretProtected is null ? null : Totp.Verify(Unprotect(acc.AccountId, acc.MfaPendingSecretProtected), code, clock.GetUtcNow(), 0);

    /// <summary>10 mã khôi phục dạng XXXXX-XXXXX (chỉ hiện một lần); trả mã thô + danh sách băm để lưu.</summary>
    public static (string[] Codes, string[] Hashes) NewRecoveryCodes()
    {
        var codes = Enumerable.Range(0, RecoveryCodeCount).Select(_ =>
        {
            var b = Totp.Base32(RandomNumberGenerator.GetBytes(7))[..10];
            return $"{b[..5]}-{b[5..]}";
        }).ToArray();
        return (codes, codes.Select(HashRecovery).ToArray());
    }

    public static string HashRecovery(string code) =>
        System.Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(code.Trim().ToUpperInvariant().Replace(" ", "", StringComparison.Ordinal))));
}
