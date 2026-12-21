-- @chay-mot-lan
-- QM-04: dựng chỉ mục ix_computed_at (006) cho các phần dữ liệu ĐÃ CÓ – mutation chạy nền, một lần (xem 007).
ALTER TABLE {db}.engineering_result MATERIALIZE INDEX ix_computed_at
