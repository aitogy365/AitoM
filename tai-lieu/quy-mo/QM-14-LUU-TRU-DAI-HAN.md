# QM-14 – Lưu trữ dài hạn PostgreSQL và sao lưu (quy mô 1000 cảm biến)

> Trạng thái: **CHUẨN BỊ** – tài liệu + kịch bản mẫu. Chưa thay đổi CSDL thật, chưa đổi cấu hình VPS.
> Mọi bước đụng tới số đo gốc (C1) hoặc bản tin gốc được đánh dấu **«cần chủ dự án duyệt»**.
> Nguyên tắc: chỉ **DI CHUYỂN / PHÂN VÙNG / LƯU TRỮ LẠNH**, không xóa số gốc. Chỉ dọn dữ liệu phụ (hàng đợi đã xong, bản sao).

Ngày lập: 21/12/2026. Liên quan: QM-13 (tính lại nền), sự cố đĩa VPS 99 % (28/11), PG hết bộ nhớ khi xóa dự án lớn (30/11, 19/12).

---

## 1. Hiện trạng

| Hạng mục | Hiện tại |
|---|---|
| Máy chủ | VPS 4 GB RAM chạy chung: PostgreSQL 18.7 + PostGIS 3.7 (không giới hạn RAM), ClickHouse (1,5 GB), API (512 MB), thu-nhan (384 MB), geoconvert (1,5 GB), damsafe (768 MB), mediamtx… → tổng giới hạn các container đã > 4 GB |
| Cấu hình PG | mặc định ảnh Docker: `shared_buffers = 128MB`, `work_mem = 4MB`, `max_wal_size = 1GB`, không lưu trữ WAL |
| Phân vùng | **không có** bảng nào được phân vùng; không có chính sách giữ/dọn |
| Sao lưu PG | `trien-khai/sao-luu/aito-sao-luu-pg`: `pg_dump -Fc` toàn bộ mỗi đêm, giữ 7 bản **trên cùng VPS** (máy phát triển kéo về) → mất VPS = mất cả CSDL lẫn bản sao lưu; RPO tới 24 giờ |
| Diễn tập khôi phục | `dien-tap-khoi-phuc.sh` (khôi phục bản `pg_dump` mới nhất vào CSDL tạm, kiểm lineage) – chạy tay |
| Số liệu kỹ thuật | `raw_reading`, `engineering_result` nằm ở **ClickHouse** (không thuộc phạm vi tài liệu này, trừ phần sao lưu) |

### 1.1. Các bảng PostgreSQL tăng theo số mẫu / số lần tính

| Bảng | Tăng theo | Vai trò | Có phải số gốc? |
|---|---|---|---|
| `ingest.sample_ledger` (sổ mẫu, 4 chỉ mục) | mỗi mẫu | sổ cái tiếp nhận: chống trùng (`ux_sample_identity`), trạng thái ACCEPTED/QUARANTINED, liên kết lô | **Có** – bằng chứng tiếp nhận (C1) |
| `ingest.batch_journal` (`payload`, `receipt` JSONB) | mỗi lô | nguyên văn lô gửi lên + biên nhận | **Có** – bản tin gốc |
| `ingest.raw_artifact` (`content` bytea) | mỗi bản tin thô (MQTT/tệp) | bản tin gốc theo SHA-256 trước khi phân tích | **Có** – bản tin gốc |
| `ingest.outbox` | mỗi lô | hàng đợi ghi sang ClickHouse; DONE = đã ghi và kiểm | Không – sổ hàng đợi |
| `alm.evaluation` | mỗi lần đánh giá ngưỡng | nhật ký quyết định cảnh báo (ALM-SRS-23) | Không phải số đo, nhưng là **hồ sơ quyết định** – giữ |
| `eng.calculation_run` | mỗi lần tính (AUTO/RECALC) | truy vết lần tính | Không – nhật ký kỹ thuật |
| `ops.audit_event` | mỗi thao tác người dùng | nhật ký kiểm toán | Giữ (kiểm toán) |
| `eng.recalc_job` (QM-13) | mỗi lần sửa hệ số | hàng đợi tính lại | Không – nhỏ |

---

## 2. Ước tính dung lượng

### 2.1. Cách tính cỡ dòng (từ mô hình EF – `Persistence/Entities*.cs`, `AitoDbContext.cs`)

Quy ước PostgreSQL: đầu dòng 23–24 byte + con trỏ 4 byte; `uuid` 16; `timestamptz` 8; `int` 4; `double` 8; `char(64)` 65; `text` = độ dài + 1 (ngắn). Chỉ mục B-tree ≈ (tổng cột khóa + 8 byte đầu mục) / 0,9 (độ đầy). Cộng 15–20 % phình (bloat) giữa các lượt autovacuum.

| Bảng | Cột (ước) | Dòng heap | Chỉ mục | **Tổng / dòng** |
|---|---|---|---|---|
| `sample_ledger` | 6 uuid (96) + `source_sample_id` ~40 + 2 timestamptz (16) + `payload_hash` 65 + `status` 9 + `mapping_revision` 4 | ~260 B | PK ~30 + `ux_sample_identity` ~100 + (project, measured_at) ~35 + `ix_sample_ledger_measurement` (+include) ~50 | **≈ 0,55 KB / mẫu** |
| `batch_journal` | 4 uuid + hash + `payload` JSONB (≈ 150–250 B mỗi mẫu trong lô, TOAST nén ~2×) + `receipt` | — | PK + (source, accepted_at) | **≈ 0,1–0,15 KB / mẫu** |
| `raw_artifact` | 3 uuid + sha + `content` (bản tin thô 0,2–2 KB, ~ chia cho số mẫu trong bản tin) | — | 2 chỉ mục | **≈ 0,05–0,5 KB / mẫu** (phụ thuộc thiết bị) |
| `outbox` | 2 uuid + action + status + 3 timestamptz + int | ~120 B | PK + (status, next_attempt_at) | **≈ 0,2 KB / lô** |
| `alm.evaluation` | 4 uuid + `reading_key` ~50 + 3 timestamptz + 3 double + chữ (unit, quality, state, level, reason ~60) | ~330 B | PK + unique (rule, reading_key, version) ~80 + (measurement, measured_at) ~35 | **≈ 0,47 KB / lần đánh giá** |
| `eng.calculation_run` | 3 uuid + 4 timestamptz + 3 int + chữ ngắn | ~180 B | PK + (project, started_at) | **≈ 0,25 KB / lần tính** |

### 2.2. Kịch bản 1000 cảm biến

Giả thiết: 1000 cảm biến × 2 phép đo gốc (tần số + nhiệt độ) = 2000 chuỗi mẫu; 1000 chuỗi có ngưỡng; một lô ~ 16 cảm biến (một datalogger); một lần tính AUTO / công thức / chu kỳ (trước khi nhóm QM gộp lần tính).

| Chu kỳ đo | Mẫu / năm | sample_ledger | batch_journal + raw_artifact | alm.evaluation | calculation_run | outbox | **Cộng / năm** |
|---|---|---|---|---|---|---|---|
| 60 phút | 17,5 triệu | ~10 GB | 3–11 GB | ~4 GB | ~2 GB | < 0,1 GB | **≈ 20–27 GB** |
| 10 phút | 105 triệu | ~58 GB | 16–68 GB | ~25 GB | ~13 GB | ~0,6 GB | **≈ 110–165 GB** |
| 5 phút | 210 triệu | ~115 GB | 32–135 GB | ~50 GB | ~26 GB | ~1,2 GB | **≈ 225–330 GB** |
| 1 phút (cảnh báo nhanh) | 1,05 tỷ | ~580 GB | … | … | … | … | **> 600 GB** (không khả thi trên một VPS – cần quyết định riêng) |

→ Khớp khoảng 50–600 GB/năm nêu trong phát hiện. Ở chu kỳ 10 phút, VPS hiện tại (đĩa đã từng đầy 99 %) **chỉ chịu được vài tháng**.

### 2.3. Đo thật trên VPS (chỉ đọc)

Chạy `trien-khai/luu-tru/do-dung-luong.sql` (chỉ `SELECT`, không khóa bảng) để có cỡ thật từng bảng / chỉ mục / cỡ dòng trung bình, rồi thay giả thiết ở mục 2.2. Ghi kết quả vào phiếu triển khai.

---

## 3. Phân vùng theo tháng

### 3.1. Nguyên tắc chung (PostgreSQL 18)

- Phân vùng khai báo `PARTITION BY RANGE (<cột thời gian>)`, mỗi tháng một phân vùng + một phân vùng `DEFAULT` hứng số về muộn/sai giờ.
- **Khóa chính và mọi chỉ mục duy nhất phải chứa khóa phân vùng.** Đây là điểm phải duyệt cho từng bảng (mục 3.2).
- **Khóa ngoại trỏ TỚI bảng phân vùng** phải trỏ vào khóa duy nhất có chứa khóa phân vùng → bảng con phải có thêm cột thời gian, hoặc bỏ khóa ngoại và thay bằng truy vấn kiểm định kỳ.
- Khóa ngoại TỪ bảng phân vùng ra bảng thường: được (PG ≥ 12).
- Phân vùng tháng mới tạo trước 3 tháng (tác vụ hằng tháng; chưa làm trong mã – mục 9).
- EF Core không biết phân vùng: migration tạo phân vùng là `migrationBuilder.Sql(...)` viết tay; mô hình EF giữ nguyên (khóa EF là `SampleId`…, khóa CSDL là `(sample_id, measured_at)`). Migration EF sau này đụng các bảng này phải viết tay và kiểm trên bản sao CSDL.
- **Không chép dữ liệu:** chuyển bảng đang chạy bằng cách **gắn bảng cũ làm một phân vùng lịch sử** (`ATTACH PARTITION`) – không di chuyển dòng nào, khóa ngắn (mục 3.3).

### 3.2. Từng bảng

| Bảng | Khóa phân vùng | Ảnh hưởng khóa / chỉ mục duy nhất | Khóa ngoại | Đề xuất |
|---|---|---|---|---|
| `ingest.sample_ledger` | `measured_at` (truy vấn đều lọc theo phép đo + thời gian đo) | PK `sample_id` → `(sample_id, measured_at)`. **`ux_sample_identity` (source, source_sample_id, signal_source, measurement) → phải thêm `measured_at`**: hai mẫu cùng mã nguồn nhưng khác thời điểm đo sẽ không còn bị chặn ở CSDL → `IngestionService` phải tự kiểm (tra theo khóa nhận dạng trong cửa sổ thời gian) và ghi `sample_conflict`. **Đổi ngữ nghĩa chống trùng → cần chủ dự án duyệt + mục mã riêng.** | ra `batch_journal` (giữ được) | Giai đoạn 2 (sau khi đổi chống trùng) |
| `ingest.batch_journal` | `accepted_at` | PK → `(batch_id, accepted_at)` | **được trỏ tới** bởi `sample_ledger`, `sample_conflict`, `outbox` (`batch_id`) → phải bỏ 3 khóa ngoại này (thay bằng truy vấn kiểm hằng ngày) hoặc thêm `accepted_at` vào 3 bảng con | Không phân vùng giai đoạn 1; xử lý **cột `payload`** bằng lưu trữ lạnh (mục 4.3) – **cần chủ dự án duyệt** |
| `ingest.raw_artifact` | `received_at` | unique `(source_identity_id, sha256)` → phải thêm `received_at`: cùng bản tin gửi lại ở tháng khác sẽ không bị chặn ở CSDL → kiểm trùng bằng tra cứu ở mã | ra `source_identity`, `project` | Thay vì phân vùng: chuyển `content` sang kho tệp gốc SHA-256 (`ingest.source_file`, Kiến trúc R01 tầng ①), PG chỉ giữ siêu dữ liệu – **cần chủ dự án duyệt** |
| `alm.evaluation` | `measured_at` | PK → `(evaluation_id, measured_at)`; unique `(rule_id, reading_key, result_version)` → thêm `measured_at` (không làm yếu: một số đọc có đúng một thời điểm đo) | không có khóa ngoại trỏ tới | **Giai đoạn 1** |
| `eng.calculation_run` | `started_at` | PK → `(run_id, started_at)` | ra `formula_version`; không bảng nào trỏ tới (ClickHouse lưu `run_id` không có khóa ngoại) | **Giai đoạn 1** |
| `ingest.outbox` | — | — | — | Không phân vùng: dọn DONE (mục 4.1) giữ bảng nhỏ |
| `ops.audit_event` | `at` | PK → `(audit_id, at)` | không | Giai đoạn 2 nếu > 5 GB |

### 3.3. Chuyển bảng đang chạy sang phân vùng – từng bước (ví dụ `eng.calculation_run`)

Làm trên **bản sao CSDL** (khôi phục từ sao lưu) trước, đo thời gian; trên VPS làm giờ thấp điểm, sau `sao-luu-truoc-trien-khai.sh`. Mọi lệnh có `SET lock_timeout = '5s'` – quá hạn thì dừng, thử lại, **không** chờ khóa vô hạn.

1. **Chuẩn bị (không khóa đọc/ghi):**
   ```sql
   -- ràng buộc thời gian cho bảng cũ: NOT VALID (tức thì) rồi VALIDATE (chỉ SHARE UPDATE EXCLUSIVE – vẫn đọc/ghi được)
   ALTER TABLE eng.calculation_run ADD CONSTRAINT ck_run_lich_su CHECK (started_at < '2027-02-01') NOT VALID;
   ALTER TABLE eng.calculation_run VALIDATE CONSTRAINT ck_run_lich_su;
   -- khóa duy nhất mới có khóa phân vùng, dựng song song
   CREATE UNIQUE INDEX CONCURRENTLY ux_run_lich_su ON eng.calculation_run (run_id, started_at);
   ```
   Mốc `2027-02-01` = đầu tháng sau ngày chuyển (bảng cũ sẽ nhận nốt số đến mốc này).
2. **Đổi bảng (khóa ngắn, ACCESS EXCLUSIVE vài trăm ms):** trong một giao dịch:
   ```sql
   BEGIN; SET LOCAL lock_timeout = '5s';
   -- phân vùng không được có khóa chính riêng khác bảng cha → đổi PK (run_id) sang chỉ mục (run_id, started_at) đã dựng ở bước 1 (chỉ đổi siêu dữ liệu)
   ALTER TABLE eng.calculation_run DROP CONSTRAINT pk_calculation_run,
     ADD CONSTRAINT pk_run_lich_su PRIMARY KEY USING INDEX ux_run_lich_su;
   ALTER TABLE eng.calculation_run RENAME TO calculation_run_lich_su;
   CREATE TABLE eng.calculation_run (LIKE eng.calculation_run_lich_su INCLUDING DEFAULTS INCLUDING CONSTRAINTS)
     PARTITION BY RANGE (started_at);
   ALTER TABLE eng.calculation_run DROP CONSTRAINT ck_run_lich_su;
   ALTER TABLE eng.calculation_run ADD CONSTRAINT pk_calculation_run_p PRIMARY KEY (run_id, started_at);
   -- gắn bảng cũ: có CHECK hợp lệ → KHÔNG quét bảng
   ALTER TABLE eng.calculation_run ATTACH PARTITION eng.calculation_run_lich_su FOR VALUES FROM (MINVALUE) TO ('2027-02-01');
   CREATE TABLE eng.calculation_run_2027_02 PARTITION OF eng.calculation_run FOR VALUES FROM ('2027-02-01') TO ('2027-03-01');
   CREATE TABLE eng.calculation_run_2027_03 PARTITION OF eng.calculation_run FOR VALUES FROM ('2027-03-01') TO ('2027-04-01');
   CREATE TABLE eng.calculation_run_2027_04 PARTITION OF eng.calculation_run FOR VALUES FROM ('2027-04-01') TO ('2027-05-01');
   CREATE TABLE eng.calculation_run_mac_dinh PARTITION OF eng.calculation_run DEFAULT;
   -- chỉ mục, khóa ngoại, GRANT cho aito_app (schema eng không có quyền mặc định)
   CREATE INDEX ix_calculation_run_project_id_started_at_p ON eng.calculation_run (project_id, started_at);
   ALTER TABLE eng.calculation_run ADD CONSTRAINT fk_calculation_run_formula_p FOREIGN KEY (formula_id)
     REFERENCES eng.formula_version (formula_id) NOT VALID;
   GRANT SELECT, INSERT, UPDATE ON eng.calculation_run TO aito_app;
   COMMIT;
   ```
   Chỉ mục trên bảng cha tự gắn với chỉ mục tương ứng đã có ở bảng cũ (cùng định nghĩa) – không dựng lại. Khóa ngoại `NOT VALID` rồi `VALIDATE CONSTRAINT` ngoài giờ.
3. **Kiểm:** `SELECT count(*)` trước/sau bằng nhau; `EXPLAIN` truy vấn màn hình có loại phân vùng (partition pruning); API/thu-nhan ghi được (nhật ký không lỗi quyền).
4. **Thời gian khóa dự kiến:** bước 1 không chặn đọc/ghi (VALIDATE quét bảng nhưng chỉ giữ SHARE UPDATE EXCLUSIVE; `CREATE INDEX CONCURRENTLY` tốn 2 lần quét); bước 2 < 1 giây nếu không có giao dịch dài đang mở (kiểm `pg_stat_activity` trước).
5. **Hoàn tác:** bảng cũ còn nguyên vẹn (chỉ đổi tên):
   ```sql
   BEGIN; SET LOCAL lock_timeout = '5s';
   ALTER TABLE eng.calculation_run DETACH PARTITION eng.calculation_run_lich_su;
   -- số ghi sau khi chuyển nằm ở phân vùng tháng mới → chuyển về bảng cũ trước khi bỏ bảng cha
   ALTER TABLE eng.calculation_run_lich_su DROP CONSTRAINT ck_run_lich_su;
   INSERT INTO eng.calculation_run_lich_su SELECT * FROM eng.calculation_run;  -- chỉ còn các phân vùng mới
   ALTER TABLE eng.calculation_run RENAME TO calculation_run_huy;
   ALTER TABLE eng.calculation_run_lich_su RENAME TO calculation_run;
   COMMIT;
   -- trả khóa chính cũ (dựng chỉ mục – làm ngoài giờ)
   ALTER TABLE eng.calculation_run DROP CONSTRAINT pk_run_lich_su, ADD CONSTRAINT pk_calculation_run PRIMARY KEY (run_id);
   ```
   `calculation_run_huy` giữ BẢN SAO các dòng ghi sau khi chuyển; chỉ bỏ nó sau khi đếm khớp (`calculation_run` = số trước khi chuyển + số dòng của `calculation_run_huy`) – không mất số.

   *Đã chạy thử toàn bộ bước 1 → 2 → kiểm → hoàn tác trên PostgreSQL 18 tạm (CSDL áp đủ migration, 1 000 dòng giả, 21/12/2026): đổi bảng không lỗi, số dòng giữ nguyên, dòng mới vào đúng phân vùng tháng / DEFAULT, truy vấn theo thời gian bỏ qua phân vùng lịch sử (partition pruning), hoàn tác trả đủ số.*
6. **Về sau:** phân vùng tháng cũ có thể **tách ra** (`DETACH PARTITION … CONCURRENTLY`) rồi xuất ra kho lạnh (`pg_dump -t`, kiểm SHA-256, khôi phục thử) – việc này giảm đĩa VPS nhưng **đưa số ra khỏi CSDL đang chạy → cần chủ dự án duyệt** cho từng bảng; không bao giờ `DROP` mà không có bản lưu trữ đã khôi phục thử.

Ghi chú: sau khi đổi, CSDL chỉ bảo đảm duy nhất `(run_id, started_at)`; `run_id` là UUID v7 do máy chủ sinh nên trùng là không thực tế.

`alm.evaluation` làm y hệt (khóa `measured_at`): ở bước 1 dựng song song thêm `CREATE UNIQUE INDEX CONCURRENTLY … (rule_id, reading_key, result_version, measured_at)`, ở bước 2 bỏ unique cũ trên bảng lịch sử rồi tạo unique tương ứng trên bảng cha (gắn với chỉ mục vừa dựng). Mã `AlarmService` dựa vào lỗi trùng của unique này để «gửi lặp không đánh giá hai lần» – vẫn đúng vì một số đọc luôn cùng `measured_at`; phải chạy lại `AlarmApiTests` trên bản sao trước khi làm thật. `sample_ledger` chỉ làm sau khi có mục mã đổi chống trùng (mục 3.2) được duyệt.

---

## 4. Chính sách dọn – chỉ dữ liệu phụ

| Dữ liệu | Hành động | Điều kiện an toàn | Duyệt |
|---|---|---|---|
| `ingest.outbox` trạng thái **DONE** | xóa theo lô nhỏ (5 000 dòng / giao dịch) | quá **N ngày** (đề xuất 30; tối thiểu 2) – đối soát `ReconcileAsync` chỉ xét lô DONE trong **24 giờ**; dòng PENDING/FAILED **không** đụng; lô, mẫu, bản tin gốc không đụng | Kịch bản sẵn (mục 4.1) – chạy khi chủ dự án cho phép |
| `eng.recalc_job` DONE (QM-13) | xóa > 90 ngày | nhỏ, không gấp | sau |
| `ingest.reconciliation_run`, `ops.assistant_usage`… | xóa > 1 năm | nhật ký vận hành | sau |
| `batch_journal.payload` cũ | **lưu trữ lạnh** (xuất tháng ra tệp `.jsonl.zst` + SHA-256, khôi phục thử) rồi mới để trống cột | là **bản tin gốc** | **cần chủ dự án duyệt** |
| `raw_artifact.content` | chuyển sang kho tệp gốc SHA-256 (đĩa riêng / lưu trữ đối tượng), PG giữ siêu dữ liệu + SHA | là **bản tin gốc** | **cần chủ dự án duyệt** |
| bản tin trùng đã có trong ClickHouse | không xóa ở PG – ClickHouse là kho phái sinh đối soát được từ PG, không ngược lại | — | — |
| `sample_ledger`, `alm.evaluation`, `ops.audit_event` | **không xóa**; chỉ phân vùng / tách phân vùng cũ ra kho lạnh | số gốc / hồ sơ quyết định / kiểm toán | **cần chủ dự án duyệt** nếu tách khỏi CSDL |

### 4.1. Kịch bản dọn outbox DONE

`trien-khai/luu-tru/don-outbox-done.sh` (+ `don-outbox-done.sql`) – **không tự chạy**, không cài timer:
- mặc định chế độ `xem`: chỉ đếm số dòng sẽ dọn; muốn xóa phải gõ `don`;
- xóa theo lô `LO` dòng (mặc định 5 000), **mỗi lô một giao dịch** (`COMMIT` trong vòng lặp) – tránh lỗi hết bộ nhớ như sự cố xóa dự án (xóa hàng triệu dòng trong một giao dịch tích sự kiện trigger khóa ngoại trong RAM);
- `lock_timeout` 5 giây, `statement_timeout` 60 giây mỗi lô, nghỉ 0,2 giây giữa các lô;
- không xóa dòng PENDING/FAILED; tối thiểu `SO_NGAY ≥ 2` (lớn hơn cửa sổ đối soát 24 giờ).

Chưa thêm tác vụ dọn tự động trong mã. Nếu sau này thêm: phải có test và công tắc cấu hình **mặc định TẮT** (vd. `Retention:OutboxDoneDays`, rỗng = tắt).

### 4.2. Bài học xóa lớn (sự cố PG hết bộ nhớ)

- Không `DELETE` hàng triệu dòng trong một giao dịch có khóa ngoại: chia lô theo khóa chính, `COMMIT` từng lô.
- `VACUUM (ANALYZE)` bảng sau đợt dọn lớn; không `VACUUM FULL` trên VPS đang chạy (khóa bảng, cần thêm chỗ đĩa bằng cỡ bảng) – dùng `pg_repack` nếu cần thu hồi đĩa (cần cài thêm).
- Giới hạn RAM container PG (mục 5) để PG không kéo sập cả máy.

### 4.3. Lưu trữ lạnh bản tin gốc (đề xuất – cần chủ dự án duyệt)

Mỗi tháng: `COPY (SELECT … WHERE accepted_at trong tháng) TO STDOUT` → nén zstd → SHA-256 → tải lên kho ngoài VPS (cùng nơi với sao lưu, mục 6) → khôi phục thử một tệp ngẫu nhiên → ghi sổ `ops.cold_archive` (tháng, bảng, số dòng, SHA, nơi lưu) → chỉ khi đó mới để trống cột lớn. Hoàn tác = nạp lại từ tệp theo sổ.

---

## 5. Cấu hình PostgreSQL đề xuất

Tệp gợi ý: `trien-khai/luu-tru/postgresql.4gb.conf.mau` và `postgresql.16gb.conf.mau` (chỉ những dòng khác mặc định; nạp bằng `include` hoặc `-c config_file=`). **Chưa áp** – áp cần khởi động lại PG (`shared_buffers`, `wal_level`, `archive_mode`), làm trong cửa sổ bảo trì.

| Tham số | 4 GB (VPS hiện tại, chạy chung) | 16 GB (đề xuất) | Lý do |
|---|---|---|---|
| giới hạn RAM container `postgis` | `mem_limit: 1280m` | `mem_limit: 6g` (máy chung) | không để PG kéo sập máy |
| `shared_buffers` | 320MB | 4GB | ~25 % RAM dành cho PG |
| `effective_cache_size` | 1GB | 10GB | ước lượng bộ đệm hệ điều hành |
| `work_mem` | 4MB | 16MB | nhân với số phép sắp xếp × kết nối |
| `maintenance_work_mem` / `autovacuum_work_mem` | 128MB / 64MB | 1GB / 256MB | dựng chỉ mục, vacuum |
| `max_connections` | 60 | 100 | các tiến trình .NET dùng pool |
| `max_wal_size` / `min_wal_size` | 2GB / 256MB | 8GB / 1GB | giảm checkpoint dồn dập khi nạp lịch sử |
| `checkpoint_timeout` / `checkpoint_completion_target` | 15min / 0.9 | 15min / 0.9 | |
| `random_page_cost` / `effective_io_concurrency` | 1.1 / 200 | 1.1 / 200 | đĩa SSD/NVMe |
| `autovacuum_vacuum_scale_factor` / `analyze_scale_factor` | 0.05 / 0.02 | 0.02 / 0.01 | bảng lớn vacuum sớm hơn |
| `autovacuum_max_workers` | 2 | 4 | |
| `jit` | off | off | tiết kiệm RAM, truy vấn ngắn |
| `idle_in_transaction_session_timeout` | 10min | 10min | giao dịch treo chặn vacuum và đổi bảng |
| `log_min_duration_statement` / `log_autovacuum_min_duration` | 1s / 10s | 500ms / 10s | phát hiện truy vấn chậm |
| `wal_level` / `archive_mode` / `archive_command` / `archive_timeout` | replica / on / pgBackRest / 60s | như bên trái | sao lưu WAL liên tục (mục 6) |

---

## 6. Sao lưu: WAL liên tục + bản sao ngoài VPS

### 6.1. Đề xuất

- **pgBackRest** (khuyến nghị; wal-g là phương án thay thế một tệp chạy): sao lưu đầy đủ hằng tuần + khác biệt hằng ngày + **lưu trữ WAL liên tục** → khôi phục về thời điểm bất kỳ (PITR), RPO ≈ 1 phút (`archive_timeout = 60s`), song song + nén zstd.
- **Hai kho:** `repo1` trên đĩa/volume riêng của VPS (khôi phục nhanh) và `repo2` **ngoài VPS** – lưu trữ đối tượng tương thích S3 (hoặc SFTP tới máy khác), **mã hóa AES-256** phía máy chủ trước khi gửi. Khóa mã hóa giữ ngoài kho mã và ngoài VPS (két của chủ dự án) – mất khóa = mất bản sao lưu.
- Giữ: `repo1` 2 bản đầy đủ; `repo2` 4 bản đầy đủ (≈ 1 tháng) + WAL tương ứng.
- **Giữ song song `pg_dump` hằng đêm** trong giai đoạn chuyển (sao lưu logic chống hỏng vật lý), đưa bản ra ngoài VPS; tắt khi pgBackRest đã diễn tập đạt 2 tháng liền.
- **ClickHouse** (`aito-sao-luu-ch`) cũng phải có bản ngoài VPS – cùng kho `repo2`, thư mục riêng.

Tệp mẫu: `trien-khai/luu-tru/pgbackrest.conf.mau` (cấu hình, không bí mật) và `pgbackrest.env.mau` (biến bí mật để trống – bản thật `pgbackrest.env` chỉ nằm trên VPS, quyền 600).

### 6.2. Triển khai trong Docker (cần chủ dự án cho phép – làm sau)

Ảnh `postgis/postgis` không có pgBackRest → dựng ảnh nhỏ `FROM postgis/postgis@<digest>` + `apt-get install pgbackrest`, ghim phiên bản; gắn `pgbackrest.conf` (chỉ đọc), volume `pg_sao_luu` cho `repo1`; nạp `pgbackrest.env` bằng `env_file`. Thứ tự: dựng ảnh → `stanza-create` → bật `archive_mode` (khởi động lại PG) → `check` → sao lưu đầy đủ đầu tiên → diễn tập khôi phục.

### 6.3. Kiểm thử khôi phục định kỳ

- **Hằng tháng** (giờ thấp điểm): `pgbackrest restore --type=time --target=<giờ>` vào thư mục tạm → chạy một container PG tạm ở cổng khác → chạy các kiểm của `dien-tap-khoi-phuc.sh` (đếm bảng cấu hình, lineage sổ mẫu ↔ ClickHouse) → ghi RPO/RTO thực → xóa.
- **Hằng quý:** khôi phục từ `repo2` (ngoài VPS) lên **máy khác** – chứng minh mất trắng VPS vẫn dựng lại được.
- Cảnh báo khi: lưu trữ WAL lỗi (`pg_stat_archiver.failed_count` tăng), bản sao lưu đầy đủ quá 8 ngày, kho ngoài VPS không cập nhật quá 26 giờ.

---

## 7. Khuyến nghị cấu hình VPS cho 1000 cảm biến

| Phương án | Cấu hình | Ghi chú |
|---|---|---|
| **A – một máy (tối thiểu)** | 8 vCPU, **16 GB RAM**, NVMe 500 GB cho dữ liệu + volume riêng 300 GB cho `repo1`/WAL | PG 6 GB, ClickHouse 4 GB, các tiến trình .NET ~3 GB, hệ điều hành + bộ đệm phần còn lại; chu kỳ ≥ 10 phút |
| **B – tách CSDL (khuyến nghị khi > 10 phút/1000 cảm biến hoặc nhiều dự án)** | máy CSDL 8 vCPU / 16–32 GB / NVMe 1 TB (PG + ClickHouse); máy ứng dụng 4 vCPU / 8 GB | sao lưu, nâng cấp, phục hồi độc lập |
| Kho ngoài VPS | lưu trữ đối tượng ~ 2–3 × cỡ CSDL | chi phí theo GB/tháng |

Ngưỡng theo dõi: đĩa > 70 % cảnh báo, > 85 % dừng nạp lịch sử; `pg_stat_archiver`; tuổi bản sao lưu; cỡ từng bảng hằng tuần (`do-dung-luong.sql`).

---

## 8. Kịch bản mẫu trong kho (KHÔNG tự chạy)

| Tệp | Nội dung |
|---|---|
| `trien-khai/luu-tru/do-dung-luong.sql` | đo cỡ bảng/chỉ mục/cỡ dòng (chỉ đọc) |
| `trien-khai/luu-tru/don-outbox-done.sql` | dọn `ingest.outbox` DONE quá N ngày theo lô nhỏ, COMMIT từng lô |
| `trien-khai/luu-tru/don-outbox-done.sh` | gói chạy trên VPS: `xem` (mặc định) / `don`; kiểm cú pháp `bash -n` trong CI job `kich-ban` |
| `trien-khai/luu-tru/postgresql.4gb.conf.mau`, `postgresql.16gb.conf.mau` | cấu hình PG gợi ý |
| `trien-khai/luu-tru/pgbackrest.conf.mau`, `pgbackrest.env.mau` | cấu hình pgBackRest mẫu (bí mật để trống) |

---

## 9. Những quyết định cần chủ dự án

1. **Dọn `ingest.outbox` DONE**: duyệt N ngày (đề xuất 30) và cho phép chạy kịch bản lần đầu trên VPS.
2. **Phân vùng giai đoạn 1** (`alm.evaluation`, `eng.calculation_run`): duyệt cửa sổ bảo trì (khóa < 1 giây/bảng) và việc thêm `measured_at` vào khóa duy nhất của `alm.evaluation`.
3. **`sample_ledger`**: duyệt đổi chống trùng (khóa duy nhất thêm `measured_at`, kiểm trùng chuyển sang mã) – mở mục mã riêng trước khi phân vùng.
4. **Bản tin gốc** (`batch_journal.payload`, `raw_artifact.content`): có cho phép **lưu trữ lạnh ngoài CSDL** (vẫn giữ đủ, khôi phục được) hay giữ nguyên trong PG.
5. **Sao lưu ngoài VPS**: chọn nhà cung cấp lưu trữ đối tượng / máy nhận, ngân sách; người giữ khóa mã hóa.
6. **Nâng VPS**: phương án A (16 GB) hay B (tách CSDL); thời điểm.
7. **Chu kỳ đo** tối thiểu cho 1000 cảm biến (1 phút là không khả thi trên một VPS).
8. Tác vụ hằng tháng tạo phân vùng tới + cảnh báo đĩa/sao lưu: làm thành tiến trình nền trong mã (công tắc mặc định tắt) hay kịch bản cron trên VPS.
