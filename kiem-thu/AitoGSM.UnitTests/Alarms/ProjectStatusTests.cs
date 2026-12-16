using AitoGSM.Domain.Alarms;

namespace AitoGSM.UnitTests.Alarms;

/// <summary>
/// Hồi quy B3 (R04, S1): trạng thái dự án tính ở máy chủ theo thứ tự Cảnh báo > Mất kết nối > Trễ số liệu > Chưa có số > Bình thường.
/// Kịch bản gốc 15/12/2026: DEMO4 (0/6 mới, đo cuối 10 ngày trước) và GIALAP-Z8AI (0/35, 18 ngày, 1 mất kết nối) hiện "Bình thường".
/// </summary>
public sealed class ProjectStatusTests
{
    [Fact] public void Demo4_TreSoLieu_KhongPhaiBinhThuong()
    {
        var r = ProjectStatus.Of(null, null, null, devicesOffline: 0, sensorsWithData: 6, sensorsStale: 6);
        Assert.Equal(ProjectStatus.Stale, r.Status);
        Assert.Equal("Trễ số liệu · 6/6", r.LabelVi);
    }

    [Fact] public void GiaLap_MatKetNoi_UuTienHonTre() =>
        Assert.Equal(ProjectStatus.Offline, ProjectStatus.Of(null, null, null, devicesOffline: 1, sensorsWithData: 35, sensorsStale: 35).Status);

    [Fact] public void Demo6_ChuaCoSo() => Assert.Equal(ProjectStatus.NoData, ProjectStatus.Of(null, null, null, 0, 0, 0).Status);

    [Fact] public void CanhBao_UuTienCaoNhat()
    {
        var r = ProjectStatus.Of(2, "RED", "Đỏ", devicesOffline: 1, sensorsWithData: 48, sensorsStale: 3);
        Assert.Equal(ProjectStatus.Alarm, r.Status);
        Assert.Equal("RED", r.AlarmLevel);
    }

    [Fact] public void ChiKhiDuSoMoi_MoiBinhThuong() => Assert.Equal(ProjectStatus.Normal, ProjectStatus.Of(null, null, null, 0, 48, 0).Status);

    [Fact] public void ThuTuSapXep()
    {
        string[] order = [ProjectStatus.Alarm, ProjectStatus.Offline, ProjectStatus.Stale, ProjectStatus.NoData, ProjectStatus.Normal];
        Assert.Equal(order, order.OrderBy(ProjectStatus.Order).ToArray());
        Assert.False(ProjectStatus.NeedsAction(ProjectStatus.Normal));
        Assert.True(ProjectStatus.NeedsAction(ProjectStatus.NoData));
    }

    /// <summary>BC 16/12 B3 + R04 D3 + hồ sơ giao diện 1.1: DEMO6 có 191 mẫu thô từ ADL-200A nhưng chưa gắn cảm biến → «Chờ gán cảm biến», không phải «Chưa có số liệu».</summary>
    [Fact] public void Demo6_CoSoTho_ChuaGanCamBien()
    {
        var r = ProjectStatus.Of(null, null, null, 0, 0, 0, unassignedChannels: 2);
        Assert.Equal(ProjectStatus.AwaitingAssignment, r.Status);
        Assert.Contains("2", r.LabelVi);
        Assert.Equal(ProjectStatus.Offline, ProjectStatus.Of(null, null, null, 1, 0, 0, unassignedChannels: 2).Status); // mất kết nối vẫn ưu tiên hơn
        string[] order = [ProjectStatus.Stale, ProjectStatus.AwaitingAssignment, ProjectStatus.NoData, ProjectStatus.Normal];
        Assert.Equal(order, order.OrderBy(ProjectStatus.Order).ToArray());
    }
}
