-- AitoMonitoring – ClickHouse schema 002: kết quả kỹ thuật (lớp ENGINEERING – ICD-R01-05 §7; REQ-DAT-001).
-- BẤT BIẾN theo lần tính: tính lại tạo run mới; đọc "hiện hành" = bản có computed_at mới nhất cho mỗi (measurement, measured_at).
-- value NULL khi không tính được (thiếu hiệu chuẩn/zero/đầu vào) – không bao giờ thay bằng 0 (ICD05-T01, SE-T14).
CREATE TABLE IF NOT EXISTS {db}.engineering_result
(
    project_id             UUID,
    measurement_id         UUID,
    measured_at            DateTime64(3, 'UTC'),
    run_id                 UUID,
    formula_id             UUID,
    calibration_id         Nullable(UUID),
    zero_id                Nullable(UUID),
    method                 LowCardinality(String),
    value                  Nullable(Float64),
    unit                   LowCardinality(String),
    quality                LowCardinality(String),
    reason                 Nullable(String),
    qa_rule_version        LowCardinality(String),
    input_sample_ids       Array(UUID),
    engine_version         LowCardinality(String),
    computed_at            DateTime64(3, 'UTC')
)
ENGINE = MergeTree
PARTITION BY toYYYYMM(measured_at)
ORDER BY (project_id, measurement_id, measured_at, computed_at, run_id)
SETTINGS non_replicated_deduplication_window = 10000;
