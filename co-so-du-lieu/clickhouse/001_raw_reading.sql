-- AitoMonitoring – ClickHouse schema 001: dữ liệu gốc (raw) – ICD-R01-02 §4; DMD-R01 §9.1.
-- Áp bằng ClickHouseSchema (mã .NET) theo thứ tự số; idempotent (IF NOT EXISTS). Không chứa bí mật.
-- PARTITION/ORDER BY là định hướng G1; chốt lại sau benchmark (SANFR §25, HN-04).
-- TTL 12 tháng / giữ hợp pháp CHƯA đặt (DD-OI-02 / QA-05): purge sẽ là tác vụ chủ động có nhật ký.
-- MergeTree KHÔNG bảo đảm duy nhất: chống trùng dựa trên sổ mẫu PostgreSQL + insert_deduplication_token + đối soát.
CREATE TABLE IF NOT EXISTS {db}.raw_reading
(
    project_id               UUID,
    sample_id                UUID,
    source_identity_id       UUID,
    signal_source_id         UUID,
    measurement_id           UUID,
    source_sample_id         String,
    measured_at              DateTime64(3, 'UTC'),
    raw_kind                 LowCardinality(String),
    raw_number               Nullable(Float64),
    raw_text                 Nullable(String),
    raw_bool                 Nullable(Bool),
    source_unit              LowCardinality(String),
    source_timestamp_quality LowCardinality(String),
    quality_source           Nullable(String),
    payload_hash             FixedString(64),
    batch_id                 UUID,
    schema_version           LowCardinality(String),
    mapping_revision         Nullable(Int32),
    server_received_at       DateTime64(3, 'UTC'),
    persisted_at             DateTime64(3, 'UTC') DEFAULT now64(3)
)
ENGINE = MergeTree
PARTITION BY toYYYYMM(measured_at)
ORDER BY (project_id, measurement_id, measured_at, sample_id)
SETTINGS non_replicated_deduplication_window = 10000;
