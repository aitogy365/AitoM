-- QM-14 – Dọn hàng đợi ingest.outbox trạng thái DONE quá N ngày. KHÔNG tự chạy (không cài timer).
-- Chỉ xóa dòng hàng đợi ĐÃ XONG (lô đã ghi + đã kiểm trong ClickHouse). KHÔNG đụng lô (batch_journal), sổ mẫu (sample_ledger),
-- bản tin gốc (raw_artifact), dòng PENDING / FAILED. Đối soát ReconcileAsync chỉ xét lô DONE trong 24 giờ → N tối thiểu 2 ngày.
--
-- Xóa theo LÔ NHỎ, mỗi lô một giao dịch (COMMIT trong vòng lặp – PostgreSQL ≥ 11, chạy ở mức cao nhất, KHÔNG bọc trong BEGIN):
-- tránh hết bộ nhớ như sự cố xóa dự án lớn (một giao dịch xóa hàng triệu dòng có khóa ngoại tích sự kiện trigger trong RAM).
--
-- Chạy (qua don-outbox-done.sh):
--   psql -v ON_ERROR_STOP=1 -v so_ngay=30 -v lo=5000 -v che_do=xem -f don-outbox-done.sql
--   che_do = xem (chỉ đếm, mặc định trong .sh) | don (xóa)

\set ON_ERROR_STOP on
SET lock_timeout = '5s';
-- không đặt statement_timeout: cả khối DO là MỘT câu lệnh (chạy nhiều lô) – lock_timeout áp cho từng lần xin khóa
SET application_name = 'aito-don-outbox';

SELECT set_config('aito.so_ngay', :'so_ngay', false), set_config('aito.lo', :'lo', false), set_config('aito.che_do', :'che_do', false);

DO $$
DECLARE
  so_ngay int := current_setting('aito.so_ngay')::int;
  lo      int := current_setting('aito.lo')::int;
  che_do  text := current_setting('aito.che_do');
  moc     timestamptz;
  n       int;
  tong    bigint := 0;
  du_kien bigint;
BEGIN
  IF so_ngay < 2 THEN RAISE EXCEPTION 'so_ngay phải ≥ 2 (cửa sổ đối soát 24 giờ)'; END IF;
  IF lo < 100 OR lo > 20000 THEN RAISE EXCEPTION 'lo phải trong 100..20000'; END IF;
  moc := now() - make_interval(days => so_ngay);
  SELECT count(*) INTO du_kien FROM ingest.outbox WHERE status = 'DONE' AND created_at < moc;
  RAISE NOTICE 'Mốc: % – dòng DONE sẽ dọn: % (PENDING/FAILED không đụng)', moc, du_kien;
  IF che_do <> 'don' THEN RAISE NOTICE 'Chế độ xem – chưa xóa.'; RETURN; END IF;

  LOOP
    DELETE FROM ingest.outbox
    WHERE job_id IN (SELECT job_id FROM ingest.outbox WHERE status = 'DONE' AND created_at < moc ORDER BY created_at LIMIT lo);
    GET DIAGNOSTICS n = ROW_COUNT;
    EXIT WHEN n = 0;
    tong := tong + n;
    COMMIT;                       -- mỗi lô một giao dịch: không tích bộ nhớ, không giữ khóa lâu
    PERFORM pg_sleep(0.2);        -- nhường máy cho tiến trình thu nhận
    IF tong % (lo * 20) = 0 THEN RAISE NOTICE 'Đã dọn % / % dòng', tong, du_kien; END IF;
  END LOOP;
  RAISE NOTICE 'Xong: đã dọn % dòng DONE trước %', tong, moc;
END $$;

-- Cập nhật thống kê sau đợt dọn (không VACUUM FULL – khóa bảng). Chế độ xem: không làm gì.
SELECT :'che_do' = 'don' AS lam_vacuum \gset
\if :lam_vacuum
VACUUM (ANALYZE) ingest.outbox;
\endif
