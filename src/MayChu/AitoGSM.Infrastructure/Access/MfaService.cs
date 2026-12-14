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

    // ------------------------------------------------------------------ máy tính tin cậy (chủ dự án quyết 24/11/2026)
    // Sau khi qua ĐỦ mật khẩu + mã MFA, người dùng có thể đánh dấu trình duyệt là tin cậy: trong N ngày máy đó chỉ cần mật khẩu.
    // Mã thông báo không trạng thái: accountId | hạn | HMAC-SHA256(khóa dẫn xuất từ Security:MfaKey, accountId|hạn|dấu tài khoản).
    // Dấu tài khoản = băm (mật khẩu đã băm + khóa TOTP đã mã hóa + SecurityStamp) → tự mất hiệu lực khi đổi/đặt lại mật khẩu, tắt/đặt lại/bật lại MFA.
    // Không bỏ qua mật khẩu, không bỏ qua khóa đăng nhập; chỉ thay bước nhập mã 6 số.
    public int TrustedDeviceDays => Math.Clamp(config.GetValue("Security:TrustedDeviceDays", 30), 1, 90);

    private byte[] TrustKey() => HKDF.DeriveKey(HashAlgorithmName.SHA256, _key!, 32, info: Encoding.UTF8.GetBytes("aito-may-tin-cay-v1"));

    private static byte[] Stamp(Account acc) => SHA256.HashData(Encoding.UTF8.GetBytes(acc.PasswordHash)
        .Concat(acc.MfaSecretProtected ?? []).Concat(BitConverter.GetBytes(acc.MfaEnabledAt?.UtcTicks ?? 0))
        .Concat(BitConverter.GetBytes(acc.SecurityStamp)).ToArray()); // SecurityStamp tăng khi khóa/đặt lại → thu hồi luôn máy tin cậy

    private byte[] TrustMac(Guid accountId, long expUnix, Account acc)
    {
        var msg = accountId.ToByteArray().Concat(BitConverter.GetBytes(expUnix)).Concat(Stamp(acc)).ToArray();
        return HMACSHA256.HashData(TrustKey(), msg);
    }

    /// <summary>Cấp mã tin cậy (chỉ gọi sau khi đã kiểm mã MFA thành công).</summary>
    public (string Token, DateTimeOffset Expires) IssueTrustToken(Account acc)
    {
        if (!Configured || acc.MfaSecretProtected is null) throw new InvalidOperationException("MFA chưa bật – không cấp máy tin cậy.");
        var exp = clock.GetUtcNow().AddDays(TrustedDeviceDays);
        var expUnix = exp.ToUnixTimeSeconds();
        var raw = acc.AccountId.ToByteArray().Concat(BitConverter.GetBytes(expUnix)).Concat(TrustMac(acc.AccountId, expUnix, acc)).ToArray();
        return (Base64UrlEncode(raw), exp);
    }

    /// <summary>Mã tin cậy hợp lệ cho đúng tài khoản này, chưa hết hạn, dấu tài khoản chưa đổi.</summary>
    public bool VerifyTrustToken(Account acc, string? token)
    {
        if (!Configured || acc.MfaSecretProtected is null || string.IsNullOrEmpty(token) || token.Length > 200) return false;
        byte[] raw;
        try { raw = Base64UrlDecode(token); } catch (FormatException) { return false; }
        if (raw.Length != 16 + 8 + 32) return false;
        if (new Guid(raw.AsSpan(0, 16)) != acc.AccountId) return false;
        var expUnix = BitConverter.ToInt64(raw, 16);
        if (expUnix is <= 0 or > 253402300799) return false;
        if (DateTimeOffset.FromUnixTimeSeconds(expUnix) <= clock.GetUtcNow()) return false;
        return CryptographicOperations.FixedTimeEquals(raw.AsSpan(24), TrustMac(acc.AccountId, expUnix, acc));
    }

    private static string Base64UrlEncode(byte[] b) => System.Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static byte[] Base64UrlDecode(string s)
    {
        var t = s.Replace('-', '+').Replace('_', '/');
        return System.Convert.FromBase64String(t.PadRight(t.Length + (4 - t.Length % 4) % 4, '='));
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
