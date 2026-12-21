-- @chay-mot-lan
-- QM-04: dựng chỉ mục ix_persisted_at (005) cho các phần dữ liệu ĐÃ CÓ. MATERIALIZE INDEX là mutation chạy NỀN (không chặn khởi động, không đổi số liệu),
-- tốn đọc/ghi đĩa một lần theo dung lượng bảng → ClickHouseSchema chỉ chạy tệp có dấu @chay-mot-lan khi phiên bản CHƯA có trong schema_version.
-- Theo dõi: SELECT * FROM system.mutations WHERE table = 'raw_reading' AND NOT is_done.
ALTER TABLE {db}.raw_reading MATERIALIZE INDEX ix_persisted_at
