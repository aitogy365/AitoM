using AitoGSM.Domain.Alarms;

namespace AitoGSM.UnitTests.Alarms;

/// <summary>
/// GD-2 (hồ sơ giao diện v3 – 2.1, 4.1; S09): vòng đời xử lý hồ sơ cảnh báo thường – hạn tiếp nhận, bậc leo thang, chờ tiếp nhận, điều kiện Đóng.
/// Ví dụ số lấy đúng từ hồ sơ (đã đối chiếu ở trang A): Đỏ hạn 30 phút; Vàng hạn 24 giờ; giờ chung của bộ mockup 16/12 07:27 (UTC+7).
/// </summary>
public sealed class AlarmHandlingTests
{
    private static DateTimeOffset T(int month, int day, int h, int m) => new(2026, month, day, h, m, 0, TimeSpan.FromHours(7));

    [Fact] // 4.1: PZ-B3 bắt đầu 14/11 10:00 · hạn 14/11 10:30 (Đỏ hạn 30 phút)
    public void HanTiepNhan_TuLucLenCap() => Assert.Equal(T(11, 14, 10, 30), AlarmHandling.DueAt(T(11, 14, 10, 0), 30));

    [Fact] public void CapKhongCoHan_KhongTinhHan() => Assert.Null(AlarmHandling.DueAt(T(11, 14, 10, 0), null));

    [Theory] // 4.1: Bậc 2 = khi quá hạn (14/11 10:30); Bậc 3 = quá hạn + 1 giờ (14/11 11:30) – cùng quy tắc với Dam Safe (AckEscalation)
    [InlineData(10, 29, 1)]
    [InlineData(10, 30, 2)]
    [InlineData(11, 29, 2)]
    [InlineData(11, 30, 3)]
    public void BacLeoThang(int h, int m, int bac) => Assert.Equal(bac, AlarmHandling.Tier(T(11, 14, 10, 30), T(11, 14, h, m)));

    [Fact] // 2.1: «Quá hạn · 31 ngày» – hạn 14/11 10:30 → 16/12 07:27 = 31 ngày 20 giờ 57 phút (làm tròn xuống)
    public void QuaHan31Ngay()
    {
        var r = AlarmHandling.Remaining(T(11, 14, 10, 30), T(12, 16, 7, 27));
        Assert.Equal((true, 31, 20, 57), (r.Overdue, r.Days, r.Hours, r.Minutes));
    }

    [Theory] // 2.1: DT-2 hạn 16/12 09:00 → «còn 1 giờ 33 phút»; JM-4 hạn 11:00 → «còn 3 giờ 33 phút»
    [InlineData(9, 1, 33)]
    [InlineData(11, 3, 33)]
    public void ConLai(int dueH, int h, int m)
    {
        var r = AlarmHandling.Remaining(T(12, 16, dueH, 0), T(12, 16, 7, 27));
        Assert.Equal((false, 0, h, m), (r.Overdue, r.Days, r.Hours, r.Minutes));
    }

    [Fact]
    public void ChoTiepNhan_TheoCapDaTiepNhan()
    {
        Assert.True(AlarmHandling.AwaitingAck(levelRank: 1, ackedRank: null, closed: false));
        Assert.False(AlarmHandling.AwaitingAck(1, 1, false));
        Assert.True(AlarmHandling.AwaitingAck(2, 1, false));   // đã tiếp nhận Vàng, lên Đỏ → phải tiếp nhận lại
        Assert.False(AlarmHandling.AwaitingAck(1, 2, false));  // hạ cấp sau khi tiếp nhận Đỏ → không hỏi lại
        Assert.False(AlarmHandling.AwaitingAck(2, null, true)); // đã đóng
    }

    [Fact] // 4.1 (35): Đóng bắt buộc ghi kết quả xử lý và nguyên nhân
    public void Dong_ThieuKetQuaHoacNguyenNhan_TuChoi()
    {
        Assert.NotNull(AlarmHandling.CloseError(recovered: true, result: " ", cause: "Mưa lớn", overrideReason: null));
        Assert.NotNull(AlarmHandling.CloseError(true, "Đã kiểm tra", "", null));
    }

    [Fact] // 4.1 (35): chỉ đóng được khi số liệu đã hồi phục, hoặc có lý do ghi rõ
    public void Dong_ChuaHoiPhuc_PhaiCoLyDo()
    {
        Assert.NotNull(AlarmHandling.CloseError(recovered: false, "Đã kiểm tra", "Đầu đo hỏng", overrideReason: null));
        Assert.Null(AlarmHandling.CloseError(false, "Đã kiểm tra", "Đầu đo hỏng", "Thay đầu đo 15/12, số cũ không còn ý nghĩa"));
        Assert.Null(AlarmHandling.CloseError(true, "Đã kiểm tra", "Mưa lớn", null));
    }
}
