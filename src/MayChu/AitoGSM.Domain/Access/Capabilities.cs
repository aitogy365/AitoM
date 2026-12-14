namespace AitoMonitoring.Domain.Access;

/// <summary>
/// Hai nhóm quyền duy nhất (MIA-R02 §4; SRS-07; quyết định chủ dự án 23/11/2026 – HN-08: KHÔNG có quyền hẹp):
/// AITOGY_ADMIN toàn quyền mọi dự án; CUSTOMER_VIEWER chỉ xem + tải trong các dự án được cấp của chính khách hàng mình.
/// </summary>
public static class Roles
{
    public const string AitogyAdmin = "AITOGY_ADMIN";
    public const string CustomerViewer = "CUSTOMER_VIEWER";
    public static readonly IReadOnlySet<string> All = new HashSet<string> { AitogyAdmin, CustomerViewer };
}

/// <summary>Các thao tác được kiểm tra ở backend. Viewer chỉ có ProjectRead + DataDownload (MIA-04; SANFR-09).</summary>
public static class Capabilities
{
    public const string ProjectRead = "project:read";
    public const string DataDownload = "data:download";
    public const string ConfigWrite = "config:write";
    public const string CredentialWrite = "credential:write";
    public const string GrantWrite = "grant:write";

    public static readonly IReadOnlySet<string> Viewer = new HashSet<string> { ProjectRead, DataDownload };
    public static readonly IReadOnlySet<string> Aitogy = new HashSet<string> { ProjectRead, DataDownload, ConfigWrite, CredentialWrite, GrantWrite };
}

/// <summary>Phạm vi truy cập hiệu lực của một tài khoản tại thời điểm hiện tại.</summary>
public sealed record AccessScope(Guid AccountId, string Role, IReadOnlySet<Guid> ViewerProjects)
{
    public bool IsAitogy => Role == Roles.AitogyAdmin;

    public bool CanRead(Guid projectId) => IsAitogy || ViewerProjects.Contains(projectId);

    public bool Has(Guid projectId, string capability) =>
        IsAitogy ? Capabilities.Aitogy.Contains(capability)
                 : ViewerProjects.Contains(projectId) && Capabilities.Viewer.Contains(capability);

    public IReadOnlySet<string> CapabilitiesFor(Guid projectId) =>
        IsAitogy ? Capabilities.Aitogy : ViewerProjects.Contains(projectId) ? Capabilities.Viewer : new HashSet<string>();
}
