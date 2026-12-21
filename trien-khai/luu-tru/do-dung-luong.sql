-- QM-14 – Đo dung lượng PostgreSQL theo bảng (CHỈ ĐỌC: chỉ SELECT, không khóa ghi). Chạy trên VPS:
--   docker compose exec -T postgis sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -X -f -' < do-dung-luong.sql
-- Ghi kết quả vào phiếu triển khai để thay giả thiết ở tai-lieu/quy-mo/QM-14-LUU-TRU-DAI-HAN.md mục 2.

\echo '== 1. Tổng CSDL'
SELECT pg_size_pretty(pg_database_size(current_database())) AS tong_csdl;

\echo '== 2. 25 bảng lớn nhất (heap + TOAST + chỉ mục)'
SELECT n.nspname || '.' || c.relname                         AS bang,
       pg_size_pretty(pg_total_relation_size(c.oid))         AS tong,
       pg_size_pretty(pg_relation_size(c.oid))               AS heap,
       pg_size_pretty(pg_total_relation_size(c.oid) - pg_relation_size(c.oid) - pg_indexes_size(c.oid)) AS toast,
       pg_size_pretty(pg_indexes_size(c.oid))                AS chi_muc,
       c.reltuples::bigint                                   AS so_dong_uoc,
       CASE WHEN c.reltuples > 0 THEN round(pg_total_relation_size(c.oid) / c.reltuples) END AS byte_moi_dong
FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
WHERE c.relkind IN ('r', 'p') AND n.nspname NOT IN ('pg_catalog', 'information_schema')
ORDER BY pg_total_relation_size(c.oid) DESC
LIMIT 25;

\echo '== 3. Chỉ mục các bảng tăng theo số mẫu'
SELECT schemaname || '.' || relname AS bang, indexrelname AS chi_muc, pg_size_pretty(pg_relation_size(indexrelid)) AS co, idx_scan AS so_lan_dung
FROM pg_stat_user_indexes
WHERE schemaname || '.' || relname IN ('ingest.sample_ledger', 'ingest.batch_journal', 'ingest.raw_artifact', 'ingest.outbox',
                                       'alm.evaluation', 'eng.calculation_run', 'ops.audit_event')
ORDER BY pg_relation_size(indexrelid) DESC;

\echo '== 4. Cỡ dòng trung bình thực (mẫu 10 000 dòng gần nhất)'
SELECT 'ingest.sample_ledger' AS bang, round(avg(pg_column_size(t.*))) AS byte_trung_binh FROM (SELECT * FROM ingest.sample_ledger ORDER BY server_received_at DESC LIMIT 10000) t
UNION ALL SELECT 'ingest.batch_journal', round(avg(pg_column_size(t.*))) FROM (SELECT * FROM ingest.batch_journal ORDER BY accepted_at DESC LIMIT 10000) t
UNION ALL SELECT 'ingest.raw_artifact', round(avg(pg_column_size(t.*))) FROM (SELECT * FROM ingest.raw_artifact ORDER BY received_at DESC LIMIT 10000) t
UNION ALL SELECT 'alm.evaluation', round(avg(pg_column_size(t.*))) FROM (SELECT * FROM alm.evaluation ORDER BY evaluated_at DESC LIMIT 10000) t
UNION ALL SELECT 'eng.calculation_run', round(avg(pg_column_size(t.*))) FROM (SELECT * FROM eng.calculation_run ORDER BY started_at DESC LIMIT 10000) t;

\echo '== 5. Tốc độ tăng: số dòng 30 ngày gần nhất'
SELECT 'ingest.sample_ledger' AS bang, count(*) AS dong_30_ngay FROM ingest.sample_ledger WHERE server_received_at > now() - interval '30 days'
UNION ALL SELECT 'ingest.batch_journal', count(*) FROM ingest.batch_journal WHERE accepted_at > now() - interval '30 days'
UNION ALL SELECT 'ingest.raw_artifact', count(*) FROM ingest.raw_artifact WHERE received_at > now() - interval '30 days'
UNION ALL SELECT 'alm.evaluation', count(*) FROM alm.evaluation WHERE evaluated_at > now() - interval '30 days'
UNION ALL SELECT 'eng.calculation_run', count(*) FROM eng.calculation_run WHERE started_at > now() - interval '30 days';

\echo '== 6. Hàng đợi outbox theo trạng thái / tuổi'
SELECT status, count(*) AS so_dong, min(created_at) AS cu_nhat,
       count(*) FILTER (WHERE created_at < now() - interval '30 days') AS qua_30_ngay
FROM ingest.outbox GROUP BY status ORDER BY status;

\echo '== 7. Phình bảng / vacuum'
SELECT schemaname || '.' || relname AS bang, n_live_tup, n_dead_tup, last_autovacuum, last_autoanalyze
FROM pg_stat_user_tables ORDER BY n_dead_tup DESC LIMIT 15;

\echo '== 8. Cấu hình đang chạy'
SELECT name, setting, unit FROM pg_settings
WHERE name IN ('shared_buffers', 'effective_cache_size', 'work_mem', 'maintenance_work_mem', 'max_connections', 'max_wal_size',
               'wal_level', 'archive_mode', 'autovacuum_vacuum_scale_factor', 'jit')
ORDER BY name;
