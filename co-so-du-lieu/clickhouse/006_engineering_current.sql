-- QM-11 (quy mô 1 000 cảm biến, 21/12/2026): bảng PHỤ «giá trị kỹ thuật hiện hành» cho đồ thị khoảng dài (Giờ/Ngày/Tuần nhiều năm).
-- Nguồn gốc vẫn là engineering_result (bất biến theo lần tính – C1, REQ-ENG-013); bảng này chỉ là bản sao gọn, xóa đi dựng lại được bất cứ lúc nào.
-- Hiện hành = bản có computed_at lớn nhất cho mỗi (project_id, measurement_id, measured_at) → ReplacingMergeTree(computed_at): tính lại (RECALC)
-- ghi bản mới qua MV 007, ClickHouse giữ bản mới nhất khi gộp; đọc bằng FINAL nên đúng cả trước khi gộp xong.
-- Chỉ giữ cột cần cho gộp (value, quality) – không có input_sample_ids/reason: chế độ Từng lần đo luôn đọc engineering_result.
-- Số 006 (không 005): 005 dành cho tệp chỉ mục minmax của nhóm khác đang làm song song – gộp trùng số thì đánh lại số.
CREATE TABLE IF NOT EXISTS {db}.engineering_current
(
    project_id      UUID,
    measurement_id  UUID,
    measured_at     DateTime64(3, 'UTC'),
    computed_at     DateTime64(3, 'UTC'),
    value           Nullable(Float64),
    quality         LowCardinality(String)
)
ENGINE = ReplacingMergeTree(computed_at)
PARTITION BY toYYYYMM(measured_at)
ORDER BY (project_id, measurement_id, measured_at)
