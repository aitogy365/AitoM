using AitoGSM.Domain.Alarms;

namespace AitoGSM.UnitTests.Alarms;

/// <summary>
/// RS-26 (rà soát 22/12/2026): cấu hình leo thang (bậc 1–3, kênh EMAIL / TELEGRAM / CALL / SMS) được lưu cùng quy tắc nhưng KHÔNG có bộ gửi –
/// hồ sơ quá hạn tiếp nhận mà không ai nhận được tin. Kế hoạch gửi: bậc 1 ngay khi mở · bậc 2 khi quá hạn · bậc 3 quá hạn + 1 giờ · sau đó nhắc lại
/// mỗi RepeatHours giờ (tối đa RepeatMax lần) tới kênh của bậc 3. IN_APP đã có (chuông), không gửi lại ở đây.
/// </summary>
public sealed class AlarmEscalationSendTests
{
    private static readonly DateTimeOffset Open = new(2026, 12, 22, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Due = Open.AddMinutes(30);
    private static readonly EscalationPolicy P = new([
        new(1, "truc-ban@vi-du.vn", ["IN_APP", "EMAIL"]),
        new(2, "-1001234567890; ky-su@vi-du.vn", ["EMAIL", "TELEGRAM"]),
        new(3, "giam-doc@vi-du.vn", ["EMAIL", "CALL"])], RepeatHours: 24, RepeatMax: 2);

    [Fact]
    public void Bac1_NgayKhiMo_KhongGomInApp() =>
        Assert.Equal([new EscalationSend(1, 0, "EMAIL")], AlarmEscalation.Due(P, Open, Due, Open.AddSeconds(5)));

    [Fact]
    public void QuaHan_Bac2_RoiBac3_RoiNhacLai()
    {
        Assert.Equal(3, AlarmEscalation.Due(P, Open, Due, Due.AddMinutes(1)).Count);                 // bậc 1 + bậc 2 (EMAIL, TELEGRAM)
        var t3 = AlarmEscalation.Due(P, Open, Due, Due.AddHours(1).AddMinutes(1));
        Assert.Contains(new EscalationSend(3, 0, "EMAIL"), t3);
        Assert.Contains(new EscalationSend(3, 0, "CALL"), t3);
        var later = AlarmEscalation.Due(P, Open, Due, Due.AddHours(1).AddDays(5));
        Assert.Contains(new EscalationSend(3, 2, "EMAIL"), later);
        Assert.DoesNotContain(later, s => s.Reminder > 2);                                           // tối đa RepeatMax lần
    }

    [Fact]
    public void CapKhongDatHan_ChiBac1() =>
        Assert.All(AlarmEscalation.Due(P, Open, null, Open.AddDays(3)), s => Assert.Equal(1, s.Tier));

    [Theory]
    [InlineData("truc-ban@vi-du.vn; Anh Tuấn, ky.su@vi-du.vn", "EMAIL", "truc-ban@vi-du.vn|ky.su@vi-du.vn")]
    [InlineData("-1001234567890 @kenh_canh_bao 12345 ky-su@vi-du.vn", "TELEGRAM", "-1001234567890|@kenh_canh_bao")]
    [InlineData("Trưởng ca trực", "EMAIL", "")]
    [InlineData(null, "TELEGRAM", "")]
    public void DiaChiNhan_TuONguoiNhan(string? recipients, string channel, string expected) =>
        Assert.Equal(expected, string.Join("|", AlarmEscalation.Targets(recipients, channel)));
}
