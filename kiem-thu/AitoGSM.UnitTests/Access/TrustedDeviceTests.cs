using AitoMonitoring.Infrastructure.Access;
using AitoMonitoring.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;

namespace AitoMonitoring.UnitTests.Access;

/// <summary>Máy tính tin cậy (chủ dự án quyết 24/11/2026): mã chỉ hợp lệ đúng tài khoản, còn hạn, mật khẩu/MFA chưa đổi, không sửa được.</summary>
public sealed class TrustedDeviceTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static readonly DateTimeOffset T0 = new(2026, 11, 24, 0, 0, 0, TimeSpan.Zero);

    private static (MfaService Svc, Clock Clock) Make(string? days = null)
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Security:MfaKey"] = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=", // khóa HƯ CẤU
            ["Security:TrustedDeviceDays"] = days,
        }).Build();
        var clock = new Clock(T0);
        return (new MfaService(cfg, clock), clock);
    }

    private static Account Acc(MfaService svc, string pwdHash = "bam-mat-khau-hu-cau")
    {
        var a = new Account
        {
            AccountId = Guid.CreateVersion7(), Email = "a@hu-cau.test", DisplayName = "A", Role = "AITOGY_ADMIN", PasswordHash = pwdHash,
            PreferredLanguage = "vi", Status = "active", CreatedAt = T0,
        };
        a.MfaSecretProtected = svc.Protect(a.AccountId, svc.NewSecret());
        a.MfaEnabledAt = T0;
        return a;
    }

    [Fact]
    public void HopLe_DungTaiKhoan_TrongHan()
    {
        var (svc, clock) = Make();
        var a = Acc(svc);
        var (token, exp) = svc.IssueTrustToken(a);
        Assert.Equal(T0.AddDays(30), exp);
        Assert.True(svc.VerifyTrustToken(a, token));
        clock.Now = T0.AddDays(29.9);
        Assert.True(svc.VerifyTrustToken(a, token));
        clock.Now = T0.AddDays(30);
        Assert.False(svc.VerifyTrustToken(a, token)); // hết hạn
    }

    [Fact]
    public void TaiKhoanKhac_HoacSuaMa_KhongHopLe()
    {
        var (svc, _) = Make();
        var a = Acc(svc); var b = Acc(svc);
        var (token, _) = svc.IssueTrustToken(a);
        Assert.False(svc.VerifyTrustToken(b, token));
        var chars = token.ToCharArray();
        chars[^3] = chars[^3] == 'A' ? 'B' : 'A';
        Assert.False(svc.VerifyTrustToken(a, new string(chars)));
        foreach (var bad in new[] { null, "", "khong-phai-base64!!", new string('A', 500) })
            Assert.False(svc.VerifyTrustToken(a, bad));
    }

    [Fact]
    public void DoiMatKhau_HoacDatLaiMfa_LamMatHieuLuc()
    {
        var (svc, _) = Make();
        var a = Acc(svc);
        var (token, _) = svc.IssueTrustToken(a);
        a.PasswordHash = "bam-mat-khau-moi";
        Assert.False(svc.VerifyTrustToken(a, token));

        a = Acc(svc);
        (token, _) = svc.IssueTrustToken(a);
        a.SecurityStamp++; // khóa tài khoản / đặt lại mật khẩu bởi quản trị
        Assert.False(svc.VerifyTrustToken(a, token));

        a = Acc(svc);
        (token, _) = svc.IssueTrustToken(a);
        a.MfaSecretProtected = svc.Protect(a.AccountId, svc.NewSecret()); // bật lại MFA với khóa mới
        Assert.False(svc.VerifyTrustToken(a, token));

        a = Acc(svc);
        (token, _) = svc.IssueTrustToken(a);
        a.MfaSecretProtected = null; a.MfaEnabledAt = null; // tắt MFA
        Assert.False(svc.VerifyTrustToken(a, token));
        Assert.Throws<InvalidOperationException>(() => svc.IssueTrustToken(a)); // không cấp khi chưa bật MFA
    }

    [Fact]
    public void SoNgay_GioiHan_1Den90()
    {
        Assert.Equal(90, Make("365").Svc.TrustedDeviceDays);
        Assert.Equal(1, Make("0").Svc.TrustedDeviceDays);
        Assert.Equal(30, Make().Svc.TrustedDeviceDays);
    }
}
