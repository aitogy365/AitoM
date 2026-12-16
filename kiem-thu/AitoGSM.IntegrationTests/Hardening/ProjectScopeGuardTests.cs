using AitoGSM.Api.Access;
using AitoGSM.Domain.Access;

namespace AitoGSM.IntegrationTests.Hardening;

/// <summary>N3 (R04, 16/12/2026): cổng phạm vi dự án mặc định từ chối – route quên kiểm tra quyền vẫn không lộ dự án khác.</summary>
public sealed class ProjectScopeGuardTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid();
    private static AccessScope Viewer => new(Guid.NewGuid(), Roles.CustomerViewer, new HashSet<Guid> { A });

    [Fact]
    public void KhachHangA_GoiDuAnB_BiChan_DuAnCuaMinh_Qua()
    {
        Assert.Equal(ProjectScopeGuard.Decision.NotFound, ProjectScopeGuard.Decide(B.ToString(), Viewer, bypass: false));
        Assert.Equal(ProjectScopeGuard.Decision.Pass, ProjectScopeGuard.Decide(A.ToString(), Viewer, bypass: false));
    }

    [Fact]
    public void QuanTriAitogy_Qua_NgoaiLeKhaiRo_Qua_DanhTinhMay_Qua()
    {
        var admin = new AccessScope(Guid.NewGuid(), Roles.AitogyAdmin, new HashSet<Guid>());
        Assert.Equal(ProjectScopeGuard.Decision.Pass, ProjectScopeGuard.Decide(B.ToString(), admin, bypass: false));
        Assert.Equal(ProjectScopeGuard.Decision.Pass, ProjectScopeGuard.Decide(B.ToString(), Viewer, bypass: true));
        Assert.Equal(ProjectScopeGuard.Decision.Pass, ProjectScopeGuard.Decide(B.ToString(), null, bypass: false)); // máy: endpoint tự xác thực
        Assert.Equal(ProjectScopeGuard.Decision.Pass, ProjectScopeGuard.Decide("khong-phai-guid", Viewer, bypass: false));
    }
}
