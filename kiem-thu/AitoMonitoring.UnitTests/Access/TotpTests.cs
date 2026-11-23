using System.Text;
using AitoMonitoring.Domain.Access;

namespace AitoMonitoring.UnitTests.Access;

/// <summary>TOTP – vector chuẩn RFC 6238 Phụ lục B (SHA1, khóa "12345678901234567890").</summary>
public sealed class TotpTests
{
    private static readonly byte[] Key = Encoding.ASCII.GetBytes("12345678901234567890");

    [Theory]
    [InlineData(59L, "94287082")]
    [InlineData(1111111109L, "07081804")]
    [InlineData(1111111111L, "14050471")]
    [InlineData(1234567890L, "89005924")]
    [InlineData(2000000000L, "69279037")]
    [InlineData(20000000000L, "65353130")]
    public void Rfc6238_8ChuSo(long unix, string expected) =>
        Assert.Equal(expected, Totp.Code(Key, Totp.Step(DateTimeOffset.FromUnixTimeSeconds(unix)), 8));

    [Fact] public void SauChuSo_La6SoCuoi() => Assert.Equal("287082", Totp.Code(Key, Totp.Step(DateTimeOffset.FromUnixTimeSeconds(59))));

    [Fact]
    public void XacThuc_LechMotBuoc_VaChongPhatLai()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1234567890);
        var step = Totp.Step(now);
        var prev = Totp.Code(Key, step - 1);
        Assert.Equal(step - 1, Totp.Verify(Key, prev, now, lastUsedStep: 0));
        Assert.Null(Totp.Verify(Key, prev, now, lastUsedStep: step - 1));          // đã dùng → chặn
        Assert.Null(Totp.Verify(Key, Totp.Code(Key, step - 2), now, 0));            // lệch 2 bước → từ chối
        Assert.Equal(step, Totp.Verify(Key, Totp.Code(Key, step)[..3] + " " + Totp.Code(Key, step)[3..], now, 0)); // cho phép dấu cách
        Assert.Null(Totp.Verify(Key, "12345", now, 0));
        Assert.Null(Totp.Verify(Key, "abcdef", now, 0));
        Assert.Null(Totp.Verify(Key, null, now, 0));
    }

    [Fact] // RFC 4648 §10
    public void Base32_ViDuChuan()
    {
        Assert.Equal("MZXW6YTBOI", Totp.Base32(Encoding.ASCII.GetBytes("foobar")));
        Assert.Equal("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", Totp.Base32(Key));
    }

    [Fact]
    public void OtpAuthUri_DungDinhDang() =>
        Assert.Equal("otpauth://totp/AitoMonitoring:a%40b.c?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&issuer=AitoMonitoring&algorithm=SHA1&digits=6&period=30",
            Totp.OtpAuthUri("AitoMonitoring", "a@b.c", Key));
}
