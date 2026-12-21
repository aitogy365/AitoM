-- QM-04 (21/12/2026, quy mô 1000 cảm biến): chỉ mục phụ minmax trên persisted_at – bộ đánh giá cảnh báo và lõi tính AUTO đọc số đo MỚI ĐƯỢC LƯU
-- (persisted_at > mốc), cột này NGOÀI khóa sắp xếp (project_id, measurement_id, measured_at) và phân vùng tháng theo measured_at → trước đây quét
-- toàn lịch sử của các phép đo. minmax mỗi khối (granule) cho phép bỏ qua khối có persisted_at lớn nhất ≤ mốc. Phần dữ liệu mới / gộp lại có chỉ mục ngay;
-- phần cũ được dựng bằng 007 (chạy một lần). Chạy lại an toàn (IF NOT EXISTS).
ALTER TABLE {db}.raw_reading ADD INDEX IF NOT EXISTS ix_persisted_at persisted_at TYPE minmax GRANULARITY 1
