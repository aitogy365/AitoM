using AitoMonitoring.Collector.Core.Spool;
using AitoMonitoring.Contracts.Edge;
using AitoMonitoring.Contracts.Ingestion;

namespace AitoMonitoring.Collector.Core.Mapping;

/// <summary>
/// Ánh xạ giá trị nguồn → (SignalSource, Measurement) theo cấu hình máy chủ và thời điểm đo (ICD-01 §5; ICD03-T04).
/// Không đoán: thiếu đăng ký thiết bị, hồ sơ bị khóa, múi giờ chưa xác minh, kênh chưa ánh xạ hoặc ánh xạ mơ hồ → giữ PENDING kèm lý do.
/// </summary>
public static class ObservationMapper
{
    public sealed record Outcome(MappedFields? Map, string? Reason);

    public static Outcome Map(Observation o, EdgeConfiguration cfg)
    {
        var dev = cfg.Devices.FirstOrDefault(d => string.Equals(d.Manufacturer, o.Manufacturer, StringComparison.OrdinalIgnoreCase)
                                                  && string.Equals(d.SerialNumber, o.DeviceSerial, StringComparison.Ordinal));
        if (dev is null) return new(null, EdgeDiagnosticCodes.UnregisteredDevice);
        if (dev.ProfileApproval != "APPROVED") return new(null, EdgeDiagnosticCodes.ProfileBlocked);
        if (!string.Equals(dev.Status, "active", StringComparison.OrdinalIgnoreCase)) return new(null, "DEVICE_INACTIVE");

        // Thời điểm đo
        DateTimeOffset measuredAt; string quality;
        if (o.TimeBasis == TimeBases.EdgeAssigned)
        {
            if (o.MeasuredAtUtc is not { } t) return new(null, "EDGE_TIME_MISSING");
            measuredAt = t; quality = SourceTimestampQualities.EdgeAssigned;
        }
        else if (o.MeasuredAtUtc is { } src) { measuredAt = src; quality = SourceTimestampQualities.SourceClock; }
        else if (o.DeviceLocalTime is { } local)
        {
            if (dev.ClockTimezone is null || !TimeZoneInfo.TryFindSystemTimeZoneById(dev.ClockTimezone, out var tz))
                return new(null, EdgeDiagnosticCodes.ClockTimezoneUnverified);
            var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
            if (tz.IsInvalidTime(unspecified)) return new(null, EdgeDiagnosticCodes.ClockTimezoneUnverified);
            measuredAt = new DateTimeOffset(unspecified, tz.GetUtcOffset(unspecified)).ToUniversalTime();
            quality = SourceTimestampQualities.SourceClock;
        }
        else return new(null, "SOURCE_TIME_MISSING");

        var ch = dev.Channels.FirstOrDefault(c => string.Equals(c.ChannelCode, o.ChannelCode, StringComparison.Ordinal));
        if (ch is null) return new(null, EdgeDiagnosticCodes.UnmappedChannel);
        var candidates = cfg.Signals.Where(s => s.ChannelId == ch.ChannelId
                                                && string.Equals(s.Dimension, o.Dimension, StringComparison.Ordinal)
                                                && s.EffectiveFrom <= measuredAt && (s.EffectiveTo is null || measuredAt < s.EffectiveTo))
            .ToList();
        if (candidates.Count == 0) return new(null, EdgeDiagnosticCodes.UnmappedChannel);
        if (candidates.Select(c => c.SignalSourceId).Distinct().Count() > 1) return new(null, EdgeDiagnosticCodes.AmbiguousMapping);
        var s = candidates.OrderByDescending(c => c.MappingRevision).First();
        return new(new MappedFields(s.SignalSourceId, s.MeasurementId, s.MappingRevision, ch.ChannelId, dev.DataloggerId, measuredAt, quality), null);
    }
}
