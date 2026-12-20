using AitoGSM.Domain.Alarms;

namespace AitoGSM.UnitTests.Alarms;

/// <summary>
/// Hồi quy B3 (R04, S1): trạng thái dự án tính ở máy chủ theo thứ tự Cảnh báo > Mất kết nối > Mất dữ liệu > Chờ gán cảm biến > Chưa cấu hình ngưỡng
/// > Chưa có số > Không vượt ngưỡng.
/// Kịch bản gốc 15/12/2026: DEMO4 (0/6 mới, đo cuối 10 ngày trước) và GIALAP-Z8AI (0/35, 18 ngày, 1 mất kết nối) hiện "Bình thường".
/// GD-v3 1.x (20/12/2026): từ ngữ theo hồ sơ giao diện 1.1 + thẻ dự án 2.1.
/// </summary>
public sealed class ProjectStatusTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 0, 27, 0, TimeSpan.Zero); // 07:27 (UTC+7)

    [Fact] public void Demo4_MatDuLieu_KhongPhaiBinhThuong()
    {
        // DEMO4: 0/6 có số mới, lần đo cuối 05/12 → «Mất dữ liệu · 11 ngày»
        var r = ProjectStatus.Of(null, null, null, devicesOffline: 0, sensorsWithData: 6, sensorsStale: 6, lastMeasuredAt: Now.AddDays(-11).AddHours(-2), now: Now);
        Assert.Equal(ProjectStatus.Stale, r.Status);
        Assert.Equal("Mất dữ liệu · 11 ngày", r.LabelVi);
        Assert.Equal("Data lost · 11 days", r.LabelEn);
    }

    [Fact] public void MatDuLieuMotPhan_GhiSoCamBien()
    {
        var r = ProjectStatus.Of(null, null, null, 0, sensorsWithData: 48, sensorsStale: 3);
        Assert.Equal(ProjectStatus.Stale, r.Status);
        Assert.Equal("Mất dữ liệu · 3/48 cảm biến", r.LabelVi);
    }

    [Fact] public void GiaLap_MatKetNoi_UuTienHonTre()
    {
        // GIẢ LẬP: 0/35, máy thu thập mất kết nối, lần đo cuối 27/11 → «Mất dữ liệu · 19 ngày»
        var r = ProjectStatus.Of(null, null, null, devicesOffline: 1, sensorsWithData: 35, sensorsStale: 35, lastMeasuredAt: Now.AddDays(-19).AddMinutes(-30), now: Now);
        Assert.Equal(ProjectStatus.Offline, r.Status);
        Assert.Equal("Mất dữ liệu · 19 ngày", r.LabelVi);
    }

    [Fact] public void MatKetNoi_VanCoSoMoi_GhiMatKetNoi() =>
        Assert.Equal("Mất kết nối · 1 thiết bị", ProjectStatus.Of(null, null, null, 1, 48, 0).LabelVi);

    [Fact] public void Demo6_ChuaCoSo() => Assert.Equal(ProjectStatus.NoData, ProjectStatus.Of(null, null, null, 0, 0, 0).Status);

    [Fact] public void CanhBao_UuTienCaoNhat()
    {
        var r = ProjectStatus.Of(2, "RED", "Đỏ", devicesOffline: 1, sensorsWithData: 48, sensorsStale: 3, alarmSensors: 3);
        Assert.Equal(ProjectStatus.Alarm, r.Status);
        Assert.Equal("RED", r.AlarmLevel);
        Assert.Equal("Đỏ · 3 vượt ngưỡng", r.LabelVi);
        Assert.Equal("Red · 3 exceeding", r.LabelEn);
    }

    [Fact] public void DuSoMoi_CoNguong_KhongVuotNguong()
    {
        var r = ProjectStatus.Of(null, null, null, 0, 48, 0, sensorsWithRule: 48);
        Assert.Equal(ProjectStatus.Normal, r.Status);
        Assert.Equal("Không vượt ngưỡng", r.LabelVi);
        Assert.DoesNotContain("Bình thường", r.LabelVi);
    }

    [Fact] public void DuSoMoi_ChuaCoNguong_ChuaCauHinhNguong()
    {
        var r = ProjectStatus.Of(null, null, null, 0, 48, 0, sensorsWithRule: 0);
        Assert.Equal(ProjectStatus.NotConfigured, r.Status);
        Assert.Equal("Chưa cấu hình ngưỡng", r.LabelVi);
        Assert.True(ProjectStatus.NeedsAction(r.Status));
    }

    [Fact] public void ThuTuSapXep()
    {
        string[] order = [ProjectStatus.Alarm, ProjectStatus.Offline, ProjectStatus.Stale, ProjectStatus.AwaitingAssignment, ProjectStatus.NotConfigured,
            ProjectStatus.NoData, ProjectStatus.Normal];
        Assert.Equal(order, order.Reverse().OrderBy(ProjectStatus.Order).ToArray());
        Assert.False(ProjectStatus.NeedsAction(ProjectStatus.Normal));
        Assert.True(ProjectStatus.NeedsAction(ProjectStatus.NoData));
    }

    /// <summary>BC 16/12 B3 + R04 D3 + hồ sơ giao diện 1.1: DEMO6 có 191 mẫu thô từ ADL-200A nhưng chưa gắn cảm biến → «Chờ gán cảm biến», không phải «Chưa có số liệu».</summary>
    [Fact] public void Demo6_CoSoTho_ChuaGanCamBien()
    {
        var r = ProjectStatus.Of(null, null, null, 0, 0, 0, unassignedChannels: 2);
        Assert.Equal(ProjectStatus.AwaitingAssignment, r.Status);
        Assert.Equal("Chờ gán cảm biến", r.LabelVi);
        Assert.Equal(ProjectStatus.Offline, ProjectStatus.Of(null, null, null, 1, 0, 0, unassignedChannels: 2).Status); // mất kết nối vẫn ưu tiên hơn
    }

    [Theory]
    [InlineData(0, "0 phút")]
    [InlineData(59, "59 phút")]
    [InlineData(61, "1 giờ")]
    [InlineData(1439, "23 giờ")]
    [InlineData(1440 * 19 + 1257, "19 ngày")]
    public void TuoiSoLieu_LamTronXuong(int minutes, string vi) => Assert.Equal(vi, ProjectStatus.Age(Now.AddMinutes(-minutes), Now)!.Value.Vi);
}
