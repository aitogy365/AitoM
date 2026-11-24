-- G3-R02 (QĐ-SE-06; SE-SRS-036/037): giá trị trung gian (JSON, vd. R1/R0/dT/baro/h_m/z_tip) và dấu vân tay đầu vào của mỗi kết quả.
-- Chỉ THÊM cột (Nullable) – kết quả cũ giữ nguyên, đọc ra NULL.
ALTER TABLE {db}.engineering_result
    ADD COLUMN IF NOT EXISTS intermediate Nullable(String),
    ADD COLUMN IF NOT EXISTS input_fingerprint Nullable(String)
