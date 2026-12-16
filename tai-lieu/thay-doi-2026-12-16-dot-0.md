# Bảng thay đổi 16/12/2026 – R04 Đợt 0 (phần mã) và báo cáo kiểm tra độc lập 16/12

Trạng thái: **PREPARED** (Claude) – chưa CHECKED bởi kỹ sư chuyên ngành, chưa APPROVED. Chưa commit, chưa PR, chưa triển khai.
Các tệp đã ghi thẳng vào thư mục làm việc E:\AitoMonitoring (phiên này không truy cập được kho aitogy365/AitoM).
Phiên Claude Code cần tách theo bảng dưới thành **một nhánh / một PR cho mỗi mã** (CLAUDE.md).

Kiểm tra đã chạy trong môi trường của Claude: `dotnet build` AitoGSM.Api – 0 cảnh báo, 0 lỗi; `tsc -b` giao diện – đạt;
`kiem-chuyen-ngu.mjs` – đạt; 49 test đơn vị (gồm test mới và ThresholdEngineTests cũ) – đạt. **Chưa chạy** bộ test đầy đủ của kho
(thiếu AitoGSM.GiaLap và IntegrationTests trong bản sao), chưa chạy trên PostgreSQL/ClickHouse thật.

| Mã | Nhánh đề xuất | Tệp | Nội dung | Test |
|---|---|---|---|---|
| A1 (BC 16/12) – độ mới | fix/A1-freshness | Domain/Alarms/DataFreshness.cs (mới); Infrastructure/TimeSeries/MarkSpecs.cs; Infrastructure/Alarms/AlarmService.cs; Api/CanhBao/AlarmEndpoints.cs; Api/BanDo/PointHealth.cs; Api/TongQuan/OverviewEndpoints.cs; Api/KetNoi/ConnectEndpoints.cs | Một hàm độ mới; chu kỳ = thiết bị → tần suất dự án → 300 s; STALE khi > 3 chu kỳ | DataFreshnessTests.cs |
| B1 (R04) / A3 (BC 16/12) – quá hạn, leo thang | fix/B1-ack-due | Domain/DamSafe/DamStatus.cs (AckEscalation); Infrastructure/DamSafe/DamSafeEvents.cs; Api/DamSafe/DamSafeEndpoints.cs; Domain/Alarms/ThresholdEngine.cs (AckMinutes); giao diện pages/Alarms.tsx (ô Hạn tiếp nhận) | Hạn cố định từ lúc phát hiện, theo hạn của cấp; bậc 2 khi quá hạn, bậc 3 khi quá hạn + 1 h, tối đa bậc 3; mỗi bậc gửi 1 lần; tự hiệu chỉnh hồ sơ cũ (CORRECTION) | AckEscalationTests.cs |
| B2 (R04) / A2 (BC 16/12) – gộp hồ sơ | fix/B2-dedup-events | Infrastructure/DamSafe/DamSafeEvents.cs; Api/DamSafe/DamSafeEndpoints.cs (repeats, clearedAwaiting) | Một hồ sơ mở cho mỗi phép đo; đợt mới → REPEAT; hồ sơ lặp cũ → DUPLICATE_LINKED có lưu vết | Chưa có test tích hợp (cần CSDL) |
| TT1 (R04) | fix/TT1-deadband-hint | pages/Alarms.tsx; lang/en.ts | Bộ máy ngưỡng ĐÃ có dải trễ (Clear) và N lần xác nhận; thêm nhắc trên form khi thiếu. Không đặt giá trị mặc định (ALM-SRS-15) | – |
| B3 (R04) / A4 (BC 16/12) | fix/B3-project-status | Domain/Alarms/ProjectStatus.cs (mới); Api/KetNoi/ConnectEndpoints.cs; pages/Overview.tsx; api.ts | Trạng thái dự án tính ở máy chủ: Cảnh báo > Mất kết nối > Trễ > Chưa có số > Bình thường | ProjectStatusTests.cs |
| C1 (R04) – không xóa số liệu gốc | fix/C1-keep-raw | Infrastructure/Setup/TrashService.cs; TrashWorker.cs; pages/TrashPage.tsx; actions.tsx; lang/en.ts | Xóa vĩnh viễn không còn xóa raw_reading / engineering_result; tắt tự xóa sau 30 ngày | Chưa có test |
| N1 (R04) | fix/N1-waiting-gateway | Infrastructure/Gateway/UsrM100Poller.cs; GatewayService.cs; Api/BanDo/PointHealth.cs; Api/ThietLap/ConnectionCheckEndpoints.cs; Api/TongQuan/OverviewEndpoints.cs | Gateway chưa từng nối / đã báo will: chỉ thăm dò 1 lần, trạng thái "Chờ gateway", không ACE_DEVICE_ERROR; gợi ý riêng ADL-200A, bỏ "địa chỉ slave" | Chưa có test |
| B1 (BC 16/12) / C2 (R04) – mật khẩu MQTT | fix/C2-mqtt-password | Api/Gateway/GatewayEndpoints.cs; Api/Gateway/VendorIngestEndpoints.cs; Infrastructure/Gateway/GatewayService.cs; pages/ConnectPage.tsx; api.ts | Bỏ mật khẩu khỏi API danh sách và phiếu; GET …/mqtt-password có nhật ký; nút Xem 30 s | – |
| C1/D6 (BC 16/12, R04) – định dạng số | fix/D6-number-format | so.ts; pages/Overview.tsx; pages/OverviewRail.tsx; styles.css | Định dạng theo ngôn ngữ giao diện và độ phân giải đơn vị (soDo); bỏ nhấp nháy; màu theo cấp | – |
| A4 (R04) | docs/A4-pr-only | CLAUDE.md (mới) | Quy định chỉ mở PR, không tự merge/triển khai | – |

## Lưu ý triển khai
- **Không triển khai lên monitoring.aitogy.vn trước 22/12/2026** (đợt chạy thử DEMO6). N1 có sửa bộ hỏi USR-M100; với gateway đang chạy tốt hành vi không đổi, nhưng vẫn là thay đổi trên đường truyền DEMO6.
- Không có migration CSDL mới. AckMinutes nằm trong JSON cấp ngưỡng (tương thích ngược).
- B1 của R02 đề nghị tách AckDueAt / NextNotifyAt và người nhận riêng từng bậc TARP: bản này giữ DueAt cố định + bậc 1–3, chưa có danh sách người nhận theo bậc.
- B2 của R02 đề nghị một hồ sơ cho mỗi (điểm đo, quy tắc, cấp); bản này gộp theo phép đo (cấp chỉ tăng trong một hồ sơ).

## Chưa làm trong Đợt 0
A1, A2, AR1 (CI chặn, tách môi trường, gỡ giả lập – cần GitHub/VPS); AR2 (tách tiến trình thu nhận); TT2 (cần phiếu hiệu chuẩn thật của hãng để làm test); C1 phần 2 người duyệt xóa vĩnh viễn.

## Cập nhật 16/12/2026 chiều – gộp một nhánh `fix/R04-tong-hop` (theo chỉ đạo chủ dự án: «làm ngay, không chia nhỏ»)
Một PR, mỗi mã một commit (kèm commit test đỏ trước). Trạng thái: PREPARED – chưa CHECKED, chưa APPROVED; không merge, không triển khai.

| Mã | Đã làm thêm | Test |
|---|---|---|
| A5 | CI job `web`: npm ci, build (chuyển ngữ + tsc + vite), Vitest; quét lỗ hổng npm + .NET (High/Critical → đỏ) | so.test.ts (5 ca) |
| A1 (3) + (2) | /health và Cài đặt › Hệ thống › Thiết lập hiện mã commit (AITO_COMMIT gắn lúc build); doi-tag.sh từ chối commit chưa có CI dotnet + web xanh | AuditLogApiTests.Health_TraMaCommit |
| C1 (1) | Màn hình Nhật ký thao tác (chỉ AITOGY, lọc dự án/người/thao tác/thời gian, tên người, chi tiết JSON) | AuditLogApiTests |
| F2 | Bỏ câu nội bộ «17/7 menu», «G2–G5» | – |
| C3 (BC) + D4 | Biểu đồ mặc định gấp khúc, làm trơn có nhãn «đã làm trơn»; chuỗi 1 điểm luôn có chấm | – |
| E1 | Bỏ «độ lún cuối trung bình» (giao diện + báo cáo), in điều kiện áp dụng từng phương pháp – CẦN kỹ sư địa kỹ thuật xác nhận câu chữ | SettlementNoMeanTests |
| D5, C5 | Mô tả ADL-200A theo USR-M100; Permissions-Policy (nginx); không lộ tên biến Assistant__ApiKey | – |
| KT3 | stations / lengthKm thay weight (giữ weight một phiên bản) | LevelObsFieldTests |

### Không làm trong phiên này – lý do
- **Bị khóa bởi đợt chạy thử DEMO6 (15–22/12)**: AR2 (tách thu nhận – dời MQTT bridge + poller USR-M100 khỏi API, đổi đường truyền DEMO6); N2, N4 (khóa health/trạng thái M100 đang chạy thử); G0–G2 kênh thiết bị của hãng (thêm topic MQTT `…/data`) – đã commit ở nhánh cục bộ `feat/G-vendor-ingest`, chưa đẩy.
- **Cần quyền/hạ tầng ngoài kho**: A1 (1) ruleset GitHub; A2/AR1 tách môi trường test./chính thức trên VPS; A3 lấy cấu hình Mosquitto đang chạy từ VPS; C3 nạp CA vào USR-M100 (thiết bị).
- **Cần tài liệu/xác nhận chuyên môn**: TT2 (phiếu hiệu chuẩn thật của hãng); TT1 phần N-trong-M và RATE hồi quy, TT3, TT4 (cần kỹ sư chuyên ngành duyệt bộ dữ liệu kiểm thử).
- **Hồ sơ giao diện v3 (14 màn hình, 484 phần tử) và bộ bản vẽ Đồ họa**: hồ sơ giao diện ghi «chờ duyệt mockup cuối», bộ bản vẽ ghi «CHỜ DUYỆT»; theo R04 mục 3 chưa làm tính năng mới khi Đợt 0 chưa nghiệm thu. Các mục sửa lỗi trùng với hồ sơ (định dạng số 1.1, trạng thái dự án 2.1, hạn tiếp nhận 4.1/4.2, mật khẩu 30 s 5.1, làm trơn 3.1) đã nằm trong nhánh này.
- **Đợt 1–2 còn lại** (AR3–AR6, B4, C2 mã hóa lưu, C4, D1, D3, F3, F4, N3, N5, KT1, KT2, KT4, D7, F5, C1 phần 2 người duyệt): chưa làm.

### Kiểm tra đã chạy (máy phát triển, 16/12)
`dotnet build` 0 lỗi; 778 test đơn vị + 112 test collector đạt; `tsc -b`, kiểm chuyển ngữ, Vitest 5/5 đạt; npm audit 0, .NET không gói lỗ hổng.
Test tích hợp (PostgreSQL/ClickHouse thật) **chưa chạy được trên máy này (không có Docker)** – chờ CI của PR.
