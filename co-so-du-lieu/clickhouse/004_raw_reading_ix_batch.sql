-- GL-HN2 (20/12/2026 – website đơ): chỉ mục phụ bloom-filter trên batch_id – kiểm lô sau khi lưu và đối soát lọc theo batch_id (cột NGOÀI khóa sắp xếp)
-- trước đây quét cả bảng raw_reading mỗi lần. Phần dữ liệu mới / gộp lại có chỉ mục ngay; phần cũ có dần khi ClickHouse gộp. Chạy lại an toàn (IF NOT EXISTS).
ALTER TABLE {db}.raw_reading ADD INDEX IF NOT EXISTS ix_batch_id batch_id TYPE bloom_filter(0.01) GRANULARITY 1
