namespace AitoMonitoring.Domain.Access;

/// <summary>
/// Hai nhóm vai trò ứng dụng (MIA-R02 §4; SRS-07; ICD-06 §4). Không thêm vai trò khác.
/// </summary>
public static class Roles
{
    public const string AitogyAdmin = "AITOGY_ADMIN";
    public const string CustomerViewer = "CUSTOMER_VIEWER";
    public static readonly IReadOnlySet<string> All = new HashSet<string> { AitogyAdmin, CustomerViewer };
}

/// <summary>
/// Quyền thao tác (capability) theo dự án – ICD-06 §4, phương án HN-08 (G0-GAP-11, tạm áp dụng chờ chủ dự án duyệt):
/// nhân viên hiện trường thuộc nhóm AITOGY_ADMIN nhưng chỉ nhận capability hẹp, không có system:admin.
/// </summary>
public static class Capabilities
{
    public const string ProjectRead = "project:read";
    public const string DataDownload = "data:download";
    public const string ConfigWrite = "config:write";
    public const string FieldWrite = "field:write";
    public const string WorkOrderRead = "workorder:read";
    public const string WorkOrderUpdate = "workorder:update";
    public const string CredentialWrite = "credential:write";
    public const string GrantWrite = "grant:write";

    /// <summary>Customer Viewer chỉ View + Download (MIA-04; SANFR-09).</summary>
    public static readonly IReadOnlySet<string> ViewerAllowed = new HashSet<string> { ProjectRead, DataDownload };

    public static readonly IReadOnlySet<string> All = new HashSet<string>
        { ProjectRead, DataDownload, ConfigWrite, FieldWrite, WorkOrderRead, WorkOrderUpdate, CredentialWrite, GrantWrite };

    /// <summary>
    /// Kiểm tra bộ capability của một lần cấp quyền: chỉ mã đã biết; Viewer không được nhận quyền ghi;
    /// grant:write chỉ dành cho quản trị hệ thống (không cấp qua project grant).
    /// </summary>
    public static IReadOnlyList<string> Validate(string role, IReadOnlyCollection<string> caps)
    {
        var errors = new List<string>();
        foreach (var c in caps)
        {
            if (!All.Contains(c)) errors.Add($"Capability không tồn tại: {c}");
            else if (role == Roles.CustomerViewer && !ViewerAllowed.Contains(c)) errors.Add($"Customer Viewer không được nhận {c}");
            else if (c == GrantWrite) errors.Add("grant:write chỉ thuộc quản trị hệ thống, không cấp theo dự án");
        }
        if (!caps.Contains(ProjectRead)) errors.Add("Mọi lần cấp quyền phải có project:read");
        return errors;
    }
}

/// <summary>Phạm vi truy cập hiệu lực của một tài khoản tại thời điểm hiện tại.</summary>
public sealed record AccessScope(Guid AccountId, string Role, bool IsSystemAdmin, IReadOnlyDictionary<Guid, IReadOnlySet<string>> Projects)
{
    public bool CanRead(Guid projectId) => IsSystemAdmin || Projects.ContainsKey(projectId);

    public bool Has(Guid projectId, string capability) =>
        IsSystemAdmin || (Projects.TryGetValue(projectId, out var caps) && caps.Contains(capability));
}
