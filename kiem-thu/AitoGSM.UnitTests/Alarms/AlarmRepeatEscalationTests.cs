using AitoGSM.Domain.Alarms;

namespace AitoGSM.UnitTests.Alarms;

/// <summary>
/// GD-v3 4.1 / 4.2: «Mỗi cảm biến một hồ sơ cảnh báo cho tới khi đóng» – vượt lặp lại ghi vào chính hồ sơ, đếm «Lần vượt lặp lại»;
/// hạn tiếp nhận không tự lùi; mốc bậc leo thang (bậc 1 khi mở · bậc 2 khi quá hạn · bậc 3 quá hạn + 1 giờ · nhắc 24 giờ tối đa 7 lần).
/// Số liệu theo hồ sơ: PZ-B3 mở 14/11 10:00, Đỏ hạn 30 phút → bậc 2 14/11 10:30, bậc 3 14/11 11:30.
/// </summary>
public sealed class AlarmRepeatEscalationTests
{
    private static DateTimeOffset T(int month, int day, int h, int m) => new(2026, month, day, h, m, 0, TimeSpan.FromHours(7));

    [Fact]
    public void HoSoHetVuotChuaDong_MoLai_KhongTaoMoi()
    {
        Assert.True(AlarmHandling.ReopenInsteadOfNew("CLEARED", null));
        Assert.False(AlarmHandling.ReopenInsteadOfNew("CLEARED", T(12, 1, 8, 0))); // đã đóng → hồ sơ mới
        Assert.False(AlarmHandling.ReopenInsteadOfNew("ACTIVE", null));
    }

    [Theory] // 4.1: «Lần vượt lặp lại 0» khi chỉ mở một lần (liên tục trên ngưỡng); mỗi lần 0 → cấp sau lần đầu là một lần lặp
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(10, 9)] // 4.3: DT-2 «9 lần vượt lặp lại»
    public void LanVuotLapLai(int raises, int repeat) => Assert.Equal(repeat, AlarmHandling.RepeatCount(raises));

    [Fact] // vượt lặp lại cùng cấp: giữ mốc 14/11 10:00 và hạn 14/11 10:30 (hạn không tự lùi)
    public void VuotLapLai_CungCap_GiuHanCu()
    {
        var (since, due) = AlarmHandling.OnRaise(true, 3, 3, T(11, 14, 10, 0), T(11, 14, 10, 30), T(11, 20, 9, 0), 30);
        Assert.Equal((T(11, 14, 10, 0), T(11, 14, 10, 30)), (since, (DateTimeOffset)due!));
    }

    [Fact] // vượt lặp lại lên cấp cao hơn cấp cũ (Vàng → Đỏ): tính hạn mới theo cấp Đỏ
    public void VuotLapLai_CapCaoHon_TinhHanMoi()
    {
        var (since, due) = AlarmHandling.OnRaise(true, 1, 3, T(11, 14, 10, 0), T(11, 15, 10, 0), T(11, 20, 9, 0), 30);
        Assert.Equal((T(11, 20, 9, 0), T(11, 20, 9, 30)), (since, (DateTimeOffset)due!));
    }

    [Fact] // mở mới / lên cấp thường: mốc = lúc lên cấp
    public void MoMoi_TinhHan()
    {
        var (since, due) = AlarmHandling.OnRaise(false, 0, 3, null, null, T(11, 14, 10, 0), 30);
        Assert.Equal((T(11, 14, 10, 0), T(11, 14, 10, 30)), (since, (DateTimeOffset)due!));
    }

    [Fact] // 4.1 Diễn biến: Báo bậc 1 14/11 10:00 · Quá hạn → bậc 2 14/11 10:30 · Bậc 3 14/11 11:30
    public void MocBacLeoThang()
    {
        var since = T(11, 14, 10, 0); var due = T(11, 14, 10, 30);
        Assert.Equal(since, AlarmEscalation.TierStart(1, since, due));
        Assert.Equal(T(11, 14, 10, 30), AlarmEscalation.TierStart(2, since, due));
        Assert.Equal(T(11, 14, 11, 30), AlarmEscalation.TierStart(3, since, due));
        Assert.Null(AlarmEscalation.TierStart(2, since, null)); // cấp không đặt hạn → không leo thang
    }

    [Fact] // sau bậc 3: nhắc lại mỗi 24 giờ, tối đa 7 lần
    public void NhacLai24Gio_ToiDa7Lan()
    {
        var due = T(11, 14, 10, 30); var p = AlarmEscalation.Default;
        Assert.Equal(0, AlarmEscalation.RemindersDue(due, T(11, 15, 11, 29), p));
        Assert.Equal(1, AlarmEscalation.RemindersDue(due, T(11, 15, 11, 30), p));
        Assert.Equal(7, AlarmEscalation.RemindersDue(due, T(12, 16, 7, 27), p)); // 31 ngày sau – không quá 7
    }

    [Fact]
    public void CauHinhLeoThang_KiemTra_ChuanHoa()
    {
        Assert.Empty(AlarmEscalation.Validate(null));
        var ok = new EscalationPolicy([new(1, "Kỹ sư trực ca", ["TELEGRAM", "EMAIL"]), new(2, "Chủ nhiệm dự án", ["TELEGRAM", "CALL"]), new(3, "Lãnh đạo, Chủ đầu tư", ["EMAIL"])]);
        Assert.Empty(AlarmEscalation.Validate(ok));
        Assert.NotEmpty(AlarmEscalation.Validate(ok with { RepeatHours = 0 }));
        Assert.NotEmpty(AlarmEscalation.Validate(ok with { Tiers = [new(4, null, [])] }));
        Assert.NotEmpty(AlarmEscalation.Validate(ok with { Tiers = [new(1, null, ["FAX"])] }));
        var n = AlarmEscalation.Normalize(new EscalationPolicy([new(2, "  Chủ nhiệm  ", ["CALL"])]));
        Assert.Equal([1, 2, 3], n.Tiers.Select(t => t.Tier));
        Assert.Equal("Chủ nhiệm", n.Tiers[1].Recipients);
        Assert.Null(n.Tiers[0].Recipients);
    }
}
