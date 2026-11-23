using AitoMonitoring.Domain.Access;

namespace AitoMonitoring.UnitTests.Access;

/// <summary>Quyết định chủ dự án 23/11/2026 (HN-08): chỉ 2 loại quyền – AITOGY toàn quyền; khách hàng chỉ xem + tải dự án được cấp.</summary>
public class CapabilitiesTests
{
    private static readonly Guid P1 = Guid.NewGuid();
    private static readonly Guid P2 = Guid.NewGuid();

    [Fact]
    public void Aitogy_ToanQuyenMoiDuAn()
    {
        var s = new AccessScope(Guid.NewGuid(), Roles.AitogyAdmin, new HashSet<Guid>());
        Assert.True(s.CanRead(P2));
        Assert.All(Capabilities.Aitogy, c => Assert.True(s.Has(P2, c)));
    }

    [Fact]
    public void KhachHang_ChiXemVaTaiDuAnDuocCap()
    {
        var s = new AccessScope(Guid.NewGuid(), Roles.CustomerViewer, new HashSet<Guid> { P1 });
        Assert.True(s.Has(P1, Capabilities.ProjectRead));
        Assert.True(s.Has(P1, Capabilities.DataDownload));
        Assert.False(s.Has(P1, Capabilities.ConfigWrite));
        Assert.False(s.Has(P1, Capabilities.CredentialWrite));
        Assert.False(s.Has(P1, Capabilities.GrantWrite));
        Assert.False(s.CanRead(P2));
        Assert.Empty(s.CapabilitiesFor(P2));
    }

    [Fact]
    public void ChiCoHaiVaiTro() => Assert.Equal(2, Roles.All.Count);

    [Fact]
    public void KhongConQuyenHep() =>
        Assert.Equal(new HashSet<string> { Capabilities.ProjectRead, Capabilities.DataDownload }, Capabilities.Viewer);
}
