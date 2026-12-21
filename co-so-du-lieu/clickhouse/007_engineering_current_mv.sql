-- QM-11: mỗi lần chèn vào engineering_result (AUTO hay RECALC) cũng chép (khóa, computed_at, value, quality) sang bảng phụ engineering_current.
-- MV chỉ thấy dữ liệu chèn SAU khi tạo → dữ liệu cũ nạp ngược bằng lệnh quản trị `nap-nguoc-hien-hanh` (theo từng tháng, chạy lại an toàn).
-- Không đụng engineering_result. Chạy lại an toàn (IF NOT EXISTS).
CREATE MATERIALIZED VIEW IF NOT EXISTS {db}.engineering_current_mv TO {db}.engineering_current
AS SELECT project_id, measurement_id, measured_at, computed_at, value, quality
FROM {db}.engineering_result
