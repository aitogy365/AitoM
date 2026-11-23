namespace AitoMonitoring.Domain.Ingestion;

/// <summary>
/// Danh tính mẫu dùng chống trùng – ICD-04 §3: (source_identity_id, source_sample_id,
/// signal_source_id, measurement_id). Cùng timestamp KHÔNG phải tiêu chí trùng.
/// </summary>
public readonly record struct SampleIdentity(
    Guid SourceIdentityId,
    string SourceSampleId,
    Guid SignalSourceId,
    Guid MeasurementId);
