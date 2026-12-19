using System.Text.Json;

namespace AitoGSM.Infrastructure.Persistence;

/// <summary>
/// Gateway WECON V-BOX H-AG (R03): một thiết bị biên đọc Z-8AI qua RS485 và đẩy bản tin lên bằng 4 đường (P1–P4).
/// Mã kết nối = một danh tính máy (SourceIdentity) riêng của gateway – dùng chung cho HTTPS và MQTT (NFR-02: credential riêng từng gateway).
/// Config (chu kỳ đo/gửi, ưu tiên đường truyền…) do website điều khiển (QĐ 6, 24/11/2026); ConfigVersion tăng mỗi lần sửa để gateway biết tải lại.
/// </summary>
public sealed class Gateway
{
    public Guid GatewayId { get; set; }
    public Guid ProjectId { get; set; }
    /// <summary>gatewayId trong bản tin và chủ đề MQTT (vd. VBOX001).</summary>
    public required string Code { get; set; }
    public required string Name { get; set; }
    public required string Model { get; set; }
    /// <summary>stationId trong bản tin/chủ đề (mã trạm).</summary>
    public required string StationCode { get; set; }
    public Guid SourceIdentityId { get; set; }
    public required JsonDocument Config { get; set; }
    public int ConfigVersion { get; set; } = 1;
    public string Status { get; set; } = "active";
    public DateTimeOffset CreatedAt { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset? LastSeenAt { get; set; }
    public string? LastNetwork { get; set; }
    public string? LastTransport { get; set; }
    /// <summary>N2 (R04): lần cuối môi giới MQTT báo gateway kết nối / ngắt (nhật ký Mosquitto $SYS/broker/log/N) – «gateway trực tuyến», tách với LastSeenAt («datalogger trả lời»).</summary>
    public DateTimeOffset? MqttConnectedAt { get; set; }
    public DateTimeOffset? MqttDisconnectedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>Số thứ tự cuối cùng đã nhận trong một phiên khởi động (bootId) – phát hiện thiếu bản tin (FR-006, T10, T13).</summary>
public sealed class GatewaySequenceState
{
    public Guid GatewayId { get; set; }
    public required string BootId { get; set; }
    public long LastSequence { get; set; }
    public DateTimeOffset LastMessageAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
