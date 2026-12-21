-- QM-04 (21/12/2026): chỉ mục phụ minmax trên computed_at của kết quả kỹ thuật – bộ đánh giá cảnh báo đọc kết quả MỚI TÍNH (computed_at > mốc),
-- computed_at không đứng đầu khóa sắp xếp (project_id, measurement_id, measured_at, computed_at, run_id). Phần cũ dựng bằng 008 (chạy một lần).
-- Chạy lại an toàn (IF NOT EXISTS).
ALTER TABLE {db}.engineering_result ADD INDEX IF NOT EXISTS ix_computed_at computed_at TYPE minmax GRANULARITY 1
