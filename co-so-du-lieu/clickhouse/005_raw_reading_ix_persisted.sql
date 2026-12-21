-- QM-09 (quy mô 1000 cảm biến, 21/12/2026): chỉ mục phụ minmax trên persisted_at – lõi tính AUTO hỏi MỘT lần "phép đo nào có số mới" theo persisted_at
-- (cột NGOÀI khóa sắp xếp). Số thô chèn theo thời gian nên mỗi phần/khối có khoảng persisted_at hẹp → bỏ qua phần cũ. Phần mới / gộp lại có chỉ mục ngay;
-- phần cũ có dần khi ClickHouse gộp (KHÔNG chạy MATERIALIZE – tránh tác vụ nặng trên VPS). Chạy lại an toàn (IF NOT EXISTS).
ALTER TABLE {db}.raw_reading ADD INDEX IF NOT EXISTS ix_persisted_at persisted_at TYPE minmax GRANULARITY 1
