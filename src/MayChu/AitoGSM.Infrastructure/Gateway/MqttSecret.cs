using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace AitoGSM.Infrastructure.Gateway;

/// <summary>
/// C2 (R04, 19/12/2026) – mã hóa mật khẩu MQTT của gateway khi lưu trong cấu hình (core.gateway.config.mqttPassword).
/// AES-256-GCM; khóa dẫn xuất HKDF-SHA256 từ Security:MfaKey với nhãn riêng → không nằm trong CSDL, không cần bí mật mới trên máy chủ,
/// và tách biệt với khóa TOTP. Dạng lưu: "enc:v1:" + base64(nonce 12 | tag 16 | bản mã).
/// Giá trị không có tiền tố = dữ liệu cũ chưa mã hóa → vẫn đọc được (MqttSecretMigration mã hóa lại lúc khởi động).
/// Chưa cấu hình khóa (máy phát triển) → giữ nguyên dạng rõ; máy chủ ghi cảnh báo khi khởi động.
/// </summary>
public sealed class MqttSecret
{
    public const string Prefix = "enc:v1:";
    private static readonly byte[] Info = Encoding.ASCII.GetBytes("AitoGSM/gateway-mqtt-password/v1");
    private readonly byte[]? _key;

    public MqttSecret(IConfiguration config)
    {
        if (config["Security:MfaKey"] is { Length: > 0 } k)
            _key = HKDF.DeriveKey(HashAlgorithmName.SHA256, Convert.FromBase64String(k), 32, salt: null, info: Info);
    }

    public bool Configured => _key is not null;

    public static bool IsProtected(string? value) => value is not null && value.StartsWith(Prefix, StringComparison.Ordinal);

    public string Protect(string plain)
    {
        if (_key is null || IsProtected(plain)) return plain;
        var data = Encoding.UTF8.GetBytes(plain);
        var buf = new byte[12 + 16 + data.Length];
        RandomNumberGenerator.Fill(buf.AsSpan(0, 12));
        using var aes = new AesGcm(_key, 16);
        aes.Encrypt(buf.AsSpan(0, 12), data, buf.AsSpan(28), buf.AsSpan(12, 16));
        return Prefix + Convert.ToBase64String(buf);
    }

    /// <summary>Giải mã; giá trị cũ chưa mã hóa trả nguyên. Sai khóa / bị sửa → CryptographicException.</summary>
    public string Unprotect(string stored)
    {
        if (!IsProtected(stored)) return stored;
        if (_key is null) throw new CryptographicException("Mật khẩu MQTT đã mã hóa nhưng máy chủ chưa cấu hình Security:MfaKey.");
        byte[] buf;
        try { buf = Convert.FromBase64String(stored[Prefix.Length..]); }
        catch (FormatException ex) { throw new CryptographicException("Mật khẩu MQTT mã hóa sai định dạng.", ex); }
        if (buf.Length < 28) throw new CryptographicException("Mật khẩu MQTT mã hóa sai định dạng.");
        var plain = new byte[buf.Length - 28];
        using var aes = new AesGcm(_key, 16);
        aes.Decrypt(buf.AsSpan(0, 12), buf.AsSpan(28), buf.AsSpan(12, 16), plain);
        return Encoding.UTF8.GetString(plain);
    }
}
