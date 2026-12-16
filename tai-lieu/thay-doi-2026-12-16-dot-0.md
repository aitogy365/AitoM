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
