using System.Security.Cryptography;
using System.Text;

namespace AitoMonitoring.Domain.Access;

/// <summary>
/// TOTP theo RFC 6238 (HMAC-SHA1, 6 chữ số, bước 30 giây) – tương thích Google/Microsoft Authenticator.
/// Xác thực chấp nhận lệch ±1 bước đồng hồ và CHẶN dùng lại bước đã dùng (chống phát lại).
/// </summary>
public static class Totp
{
    public const int Digits = 6;
    public const int StepSeconds = 30;

    public static long Step(DateTimeOffset t) => t.ToUnixTimeSeconds() / StepSeconds;

    /// <summary>Mã HOTP tại bước (RFC 4226 §5.3, cắt động). digits = 6 hoặc 8.</summary>
    public static string Code(byte[] key, long step, int digits = Digits)
    {
        Span<byte> counter = stackalloc byte[8];
        for (var i = 7; i >= 0; i--) { counter[i] = (byte)(step & 0xFF); step >>= 8; }
        var hash = HMACSHA1.HashData(key, counter);
        var offset = hash[^1] & 0x0F;
        var bin = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        var mod = digits == 8 ? 100_000_000 : 1_000_000;
        return (bin % mod).ToString(new string('0', digits), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Trả bước khớp (&gt; lastUsedStep) hoặc null. So sánh hằng thời gian.</summary>
    public static long? Verify(byte[] key, string? code, DateTimeOffset now, long lastUsedStep, int window = 1)
    {
        if (code is null) return null;
        code = code.Replace(" ", "", StringComparison.Ordinal);
        if (code.Length != Digits || !code.All(char.IsAsciiDigit)) return null;
        var current = Step(now);
        for (var s = current - window; s <= current + window; s++)
        {
            if (s <= lastUsedStep) continue;
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Code(key, s)), Encoding.ASCII.GetBytes(code))) return s;
        }
        return null;
    }

    /// <summary>Base32 (RFC 4648, không đệm) – định dạng khóa của ứng dụng xác thực.</summary>
    public static string Base32(byte[] data)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var sb = new StringBuilder();
        int buffer = 0, bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b; bits += 8;
            while (bits >= 5) { sb.Append(alphabet[(buffer >> (bits - 5)) & 31]); bits -= 5; }
        }
        if (bits > 0) sb.Append(alphabet[(buffer << (5 - bits)) & 31]);
        return sb.ToString();
    }

    /// <summary>URI otpauth:// để quét mã QR.</summary>
    public static string OtpAuthUri(string issuer, string account, byte[] key) =>
        $"otpauth://totp/{Uri.EscapeDataString(issuer)}:{Uri.EscapeDataString(account)}?secret={Base32(key)}&issuer={Uri.EscapeDataString(issuer)}&algorithm=SHA1&digits={Digits}&period={StepSeconds}";
}
