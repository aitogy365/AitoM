namespace AitoMonitoring.Collector.Core;

/// <summary>Thời gian của mẫu lấy từ đâu (ICD-03 §5 bước 4).</summary>
public static class TimeBases
{
    /// <summary>Đồng hồ thiết bị – cần múi giờ đã xác minh nếu thiết bị chỉ có giờ địa phương.</summary>
    public const string SourceClock = "SOURCE_CLOCK";
    /// <summary>Collector gắn giờ lúc đọc được (thiết bị không có đồng hồ mẫu, vd. Seneca Z-8AI).</summary>
    public const string EdgeAssigned = "EDGE_ASSIGNED";
}

/// <summary>Thứ nguyên chuẩn – khớp QuantityDefinition.Dimension và UnitSeed phía máy chủ.</summary>
public static class Dimensions
{
    public const string Frequency = "frequency";
    public const string Temperature = "temperature";
    public const string Voltage = "voltage";
    public const string Current = "current";
    public const string Dimensionless = "dimensionless";
}

/// <summary>
/// Một giá trị nguồn do adapter giải mã – CHƯA ánh xạ, CHƯA quy đổi kỹ thuật. Định danh bằng
/// (hãng, serial, kênh, thứ nguyên, sourceSampleId) – gửi lại giữ nguyên định danh (SENECA-SRS-48).
/// </summary>
public sealed record Observation(
    string Manufacturer,
    string DeviceSerial,
    string ChannelCode,
    string Dimension,
    string Unit,
    double? Number,
    string? Text,
    string TimeBasis,
    DateTimeOffset? MeasuredAtUtc,
    DateTime? DeviceLocalTime,
    string SourceSampleId,
    string? QualityNote = null);

/// <summary>Bản tin/tệp gốc nhận từ thiết bị – lưu nguyên byte trước khi xác nhận với thiết bị.</summary>
public sealed record RawFrame(
    byte[] Content,
    string ContentType,
    string Adapter,
    string ParserVersion,
    string? Manufacturer,
    string? DeviceSerial,
    DateTimeOffset CapturedAt,
    string ParseStatus,
    string? ParseNote = null);

public sealed class CollectorOptions
{
    /// <summary>Địa chỉ nền tảng, vd. https://monitoring.aitogy.vn</summary>
    public string ServerUrl { get; set; } = "";
    /// <summary>Tệp chứa token máy (chỉ người chạy collector đọc được). Không đặt token trong appsettings.</summary>
    public string TokenFile { get; set; } = "";
    public string SpoolPath { get; set; } = "spool/aito-collector.db";
    public long SpoolMaxBytes { get; set; } = 2L * 1024 * 1024 * 1024;
    public int BatchMaxReadings { get; set; } = 500;
    public int UploadIntervalSeconds { get; set; } = 10;
    public int ConfigRefreshSeconds { get; set; } = 60; // 60 s: máy chủ tự gán datalogger (28/11/2026) → máy đọc ngay trong vòng 1 phút
    public int HeartbeatSeconds { get; set; } = 60;
    public int RetentionDays { get; set; } = 7;
    public int MaxBackoffSeconds { get; set; } = 900;
}

public sealed class SpoolFullException(string message) : Exception(message);
