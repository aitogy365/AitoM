namespace AitoMonitoring.Infrastructure.Persistence;

/// <summary>
/// Người dùng Tools để lại email (bậc 2 – chủ dự án 27/11/2026): khách hàng tiềm năng. Chỉ lưu thông tin liên hệ + đồng ý,
/// KHÔNG lưu số liệu tính toán. Mã truy cập chỉ lưu bản băm SHA-256 (như khóa máy thu thập).
/// </summary>
public sealed class ToolLead
{
    public Guid LeadId { get; set; }
    public required string Email { get; set; }
    public string? Name { get; set; }
    public string? Organization { get; set; }
    public string? Phone { get; set; }
    public required string FirstTool { get; set; }
    public required string KeyHash { get; set; }
    public bool Consent { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public int Uses { get; set; }
}

/// <summary>Đếm lượt dùng Tools ẩn danh theo ngày / bài toán / bậc – không gắn người dùng, không địa chỉ IP.</summary>
public sealed class ToolUsage
{
    public DateOnly Day { get; set; }
    public required string Tool { get; set; }
    public required string Tier { get; set; }
    public int Count { get; set; }
}
