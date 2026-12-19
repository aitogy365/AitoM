using System.Text.Json;

namespace AitoGSM.Infrastructure.Persistence;

/// <summary>
/// Thùng rác (QĐ chủ dự án 24/11/2026): mỗi lần Xóa một đối tượng là một mục; Khôi phục trong 30 ngày hoặc Xóa vĩnh viễn (AITOGY, tự sao lưu trước).
/// Snapshot lưu đủ để khôi phục về đúng trạng thái trước khi xóa (vd. kênh, công thức, ngưỡng của cảm biến).
/// </summary>
public sealed class TrashItem
{
    public Guid TrashId { get; set; }
    public Guid? ProjectId { get; set; }
    /// <summary>CUSTOMER / PROJECT / ACCOUNT / DATALOGGER / SENSOR / CHANNEL (số đọc thô trên một kênh) / WORK_ORDER / MAINTENANCE_PLAN / ANALYSIS_RUN.</summary>
    public required string Kind { get; set; }
    public Guid ObjectId { get; set; }
    public required string Label { get; set; }
    /// <summary>Mục cha khi bị xóa kèm (vd. cảm biến xóa theo datalogger) – khôi phục/xóa vĩnh viễn đi theo mục cha.</summary>
    public Guid? ParentTrashId { get; set; }
    public JsonDocument? Snapshot { get; set; }
    public DateTimeOffset DeletedAt { get; set; }
    public required string DeletedBy { get; set; }
    public DateTimeOffset? RestoredAt { get; set; }
    public string? RestoredBy { get; set; }
    public DateTimeOffset? PurgedAt { get; set; }
    public string? PurgedBy { get; set; }
    /// <summary>C1 phần 2 (R04): xóa vĩnh viễn cần 2 người – người đề nghị (bước 1); người duyệt phải khác người đề nghị.</summary>
    public string? PurgeRequestedBy { get; set; }
    public DateTimeOffset? PurgeRequestedAt { get; set; }
    /// <summary>Tệp sao lưu tạo ngay trước khi xóa vĩnh viễn.</summary>
    public string? BackupFile { get; set; }
}

public static class TrashKinds
{
    public const string Customer = "CUSTOMER", Project = "PROJECT", Account = "ACCOUNT", Datalogger = "DATALOGGER", Sensor = "SENSOR",
        WorkOrder = "WORK_ORDER", Plan = "MAINTENANCE_PLAN", AnalysisRun = "ANALYSIS_RUN", Channel = "CHANNEL", Gateway = "GATEWAY",
        Drawing = "DRAWING"; // DH-3 (bộ bản vẽ 7.4 – 39): xóa bản vẽ vào Thùng rác 30 ngày
    public static readonly string[] All = [Customer, Project, Account, Datalogger, Sensor, Channel, Gateway, WorkOrder, Plan, AnalysisRun, Drawing];
}
