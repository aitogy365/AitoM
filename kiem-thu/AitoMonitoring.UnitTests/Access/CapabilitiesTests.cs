using AitoMonitoring.Domain.Access;

namespace AitoMonitoring.UnitTests.Access;

/// <summary>MIA-04 (Viewer chỉ View+Download), HN-08 (nhân viên hiện trường không nhận quyền quản trị), ICD06-T10.</summary>
public class CapabilitiesTests
{
    [Fact]
    public void Viewer_ChiXemVaTai_HopLe() =>
        Assert.Empty(Capabilities.Validate(Roles.CustomerViewer, [Capabilities.ProjectRead, Capabilities.DataDownload]));

    [Theory]
    [InlineData(Capabilities.ConfigWrite)]
    [InlineData(Capabilities.FieldWrite)]
    [InlineData(Capabilities.CredentialWrite)]
    public void Viewer_KhongNhanQuyenGhi(string cap) =>
        Assert.NotEmpty(Capabilities.Validate(Roles.CustomerViewer, [Capabilities.ProjectRead, cap]));

    [Fact] // HN-08: capability hiện trường hợp lệ cho AITOGY_ADMIN không phải system admin
    public void NhanVienHienTruong_QuyenHep_HopLe() =>
        Assert.Empty(Capabilities.Validate(Roles.AitogyAdmin,
            [Capabilities.ProjectRead, Capabilities.FieldWrite, Capabilities.WorkOrderRead, Capabilities.WorkOrderUpdate]));

    [Fact] // ICD06-T10: không nâng thành quyền quản trị qua project grant
    public void GrantWrite_KhongCapTheoDuAn() =>
        Assert.NotEmpty(Capabilities.Validate(Roles.AitogyAdmin, [Capabilities.ProjectRead, Capabilities.GrantWrite]));

    [Fact]
    public void ThieuProjectRead_KhongHopLe() => Assert.NotEmpty(Capabilities.Validate(Roles.AitogyAdmin, [Capabilities.FieldWrite]));

    [Fact]
    public void CapabilityLa_KhongHopLe() => Assert.NotEmpty(Capabilities.Validate(Roles.AitogyAdmin, [Capabilities.ProjectRead, "system:admin"]));

    [Fact]
    public void PhamVi_DocVaQuyenTheoDuAn()
    {
        var p1 = Guid.NewGuid(); var p2 = Guid.NewGuid();
        var s = new AccessScope(Guid.NewGuid(), Roles.CustomerViewer, false,
            new Dictionary<Guid, IReadOnlySet<string>> { [p1] = new HashSet<string> { Capabilities.ProjectRead } });
        Assert.True(s.CanRead(p1));
        Assert.False(s.CanRead(p2));
        Assert.False(s.Has(p1, Capabilities.ConfigWrite));
        var admin = new AccessScope(Guid.NewGuid(), Roles.AitogyAdmin, true, new Dictionary<Guid, IReadOnlySet<string>>());
        Assert.True(admin.Has(p2, Capabilities.ConfigWrite));
    }
}
