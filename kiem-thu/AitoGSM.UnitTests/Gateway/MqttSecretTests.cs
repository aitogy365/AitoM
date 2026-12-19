using AitoGSM.Infrastructure.Gateway;
using Microsoft.Extensions.Configuration;

namespace AitoGSM.UnitTests.Gateway;

/// <summary>
/// C2 (R04) – mật khẩu MQTT của gateway mã hóa khi lưu. AES-256-GCM, khóa dẫn xuất (HKDF-SHA256, nhãn riêng) từ Security:MfaKey – không nằm trong CSDL,
/// tách biệt khóa TOTP. Dữ liệu cũ (chưa mã hóa) vẫn đọc được để chuyển dần. Khóa dùng trong test là khóa HƯ CẤU.
/// </summary>
public sealed class MqttSecretTests
{
    private const string Key = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=";
    private static MqttSecret S(string? key = Key) => new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Security:MfaKey"] = key }).Build());

    [Fact]
    public void MaHoa_GiaiMa_KhuHoi()
    {
        var s = S();
        var enc = s.Protect("mat-khau-thu-123");
        Assert.StartsWith(MqttSecret.Prefix, enc);
        Assert.DoesNotContain("mat-khau-thu-123", enc);
        Assert.Equal("mat-khau-thu-123", s.Unprotect(enc));
        Assert.NotEqual(enc, s.Protect("mat-khau-thu-123")); // nonce ngẫu nhiên mỗi lần
    }

    [Fact]
    public void DuLieuCu_ChuaMaHoa_VanDocDuoc() => Assert.Equal("cu-chua-ma-hoa", S().Unprotect("cu-chua-ma-hoa"));

    [Fact]
    public void BiSua_HoacSaiKhoa_ThiNemLoi()
    {
        var enc = S().Protect("abc");
        var i = MqttSecret.Prefix.Length + 20; // giữa bản tin (ký tự cuối base64 có bit đệm – sửa ở đó có thể không đổi dữ liệu)
        var tampered = enc[..i] + (enc[i] == 'A' ? "B" : "A") + enc[(i + 1)..];
        Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => S().Unprotect(tampered));
        Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => S("HwAeHRwbGhkYFxYVFBMSERAPDg0MCwoJCAcGBQQDAgE=").Unprotect(enc));
    }

    [Fact]
    public void KhongCoKhoa_GiuNguyen_VaBaoChuaCauHinh()
    {
        var s = S(null);
        Assert.False(s.Configured);
        Assert.Equal("abc", s.Protect("abc")); // môi trường phát triển chưa có khóa: không mã hóa được thì giữ nguyên (máy chủ ghi cảnh báo khi khởi động)
    }

    [Fact]
    public void KhoaDanXuat_KhacKhoaMfa()
    {
        // cùng khóa gốc nhưng HKDF nhãn riêng: bản mã không giải được bằng chính khóa gốc
        var enc = S().Protect("abc");
        var raw = Convert.FromBase64String(enc[MqttSecret.Prefix.Length..]);
        using var aes = new System.Security.Cryptography.AesGcm(Convert.FromBase64String(Key), 16);
        var plain = new byte[raw.Length - 28];
        Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => aes.Decrypt(raw[..12], raw[28..], raw[12..28], plain));
    }
}
