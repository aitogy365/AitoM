# Hướng dẫn cài USR-M100 4G cho ACE ADL-200A

Quyết định của chủ dự án ngày 26/11/2026: không dùng Lua trên WECON. **Máy chủ AitoGSM gửi lệnh ACE**, còn USR-M100 chỉ chuyển nguyên văn byte giữa RS-485 và MQTT (truyền trong suốt). Tại công trình không cần máy tính và không cần script.

Tài liệu gốc: USR-M100 User Manual V1.0.1 (§3.1.3 cổng nối tiếp, §3.1.5 MQTT gateway, §7.1 gom gói, §8.2–8.3 truyền trong suốt) và ADL-200A Specifications, Commands / Protocol (Documents/rfcode/ACE).

```
ADL-200A (ID 1–7) ─RS-485─┐
ADL-200A (ID 1–7) ─RS-485─┴─ USR-M100 4G ══ MQTT TLS 1.2 (cổng 8883) ══ máy chủ AITOGY
                     COM1 / COM2              ↑ lệnh MEA/GDD/GTT/SDD/STT/SVE do máy chủ gửi
```

## 1. Trên website (làm trước) – cập nhật 15/12/2026 theo trình thiết lập

1. **Cài đặt › Dự án** → mở dự án (hoặc tạo mới). Bước **Datalogger**: thêm **ADL-200A**, nhập **serial** in trên logger.
2. Bước **Truyền tin**: chọn ADL-200A → thẻ **Bộ truyền tin USR-M100** → **+ Thêm USR-M100** → chọn **cổng COM1/COM2** và **ID 1–7**
   (đúng công tắc DIP 3–5 của logger). Nhiều ADL-200A: hệ thống tự chia lần lượt COM1, COM2, mỗi cổng tối đa 7, ID 1–7.
3. Bấm **Lưu**. Máy chủ cấp **mã gateway** (dạng `M100-xxxxxxxx`) và **tài khoản + mật khẩu MQTT**; mật khẩu được lưu, AITOGY luôn xem lại được
   trong bảng gateway. Quên/lộ mật khẩu: ⋯ → **Cấp lại mật khẩu** (mật khẩu cũ hết hiệu lực ngay – phải nhập lại vào M100).
4. Bấm **Thông số cài đặt** của gateway: hiện đủ máy chủ, cổng 8883, Client ID, tài khoản, mật khẩu, topic từng cổng (up/down), will,
   thông số cổng nối tiếp – mục 2 dưới đây nhập đúng các giá trị này.
5. Chu kỳ đo theo **tần suất quan trắc của dự án** (bước Dự án); có ADL-200A thì ít nhất 5 phút.
6. Bước **Cảm biến**: trên kênh ADL-200A đã nối áp kế → **Lắp cảm biến** → loại **Áp kế dây rung** → hãng **ACE Instrument** → model
   **1510 / 1560 – VW Piezometer** → mở tờ phiếu hiệu chuẩn, nhập đúng như phiếu:
   - **Đa thức (ABC Factor – Hz):** A, B, C, Tct; hoặc **Tuyến tính (Gage Factor – 10³Hz²):** Gage Factor, Zero Reading;
   - **Ti** = nhiệt độ ban đầu lúc lấy số đọc ban đầu; bảng **Check** phải khớp phiếu trước khi lưu.

## 2. Trên trang web của USR-M100

Nối máy tính vào cổng mạng RJ45 của M100 bằng cáp mạng. IP mặc định của M100 là **`192.168.0.7`** (sổ tay §2.7 – 192.168.0.1 chỉ là gateway mạng): đặt IP tĩnh cho máy tính `192.168.0.10`, mặt nạ `255.255.255.0` (§2.8.3), rồi mở `http://192.168.0.7`. Tài khoản mặc định `admin` / `admin`; hãy đổi mật khẩu quản trị. Nguồn M100: 9–36 V DC (khuyến nghị 12 V / 1 A), đèn POW sáng, WORK nhấp nháy là đã khởi động.

### 2.1 Mạng 4G
- Lắp SIM data (khuyến nghị gói ≥ 1 GB/tháng). Nhập APN của nhà mạng nếu thiết bị không tự nhận.
- Đèn **NET sáng liên tục** nghĩa là đã nối 4G LTE (§2.6).

### 2.2 Cổng nối tiếp – làm cho cả Port1 (COM1) và Port2 (COM2)

| Mục | Giá trị |
|---|---|
| Loại cổng | **RS485**. Port1 là cổng RS232/485 nên phải chọn RS485 |
| Baud rate | **38400** (tài liệu ACE) |
| Data bits / Parity / Stop bits | **8 / None / 1** |
| Flow control | None |
| Packing time (§7.1) | Để tự động. Nếu một dòng bị cắt quá vụn, tăng dần (tối đa 255 ms). Máy chủ tự ghép dòng nên không bắt buộc |
| RS485 bus detection – idle time (§7.5) | Để mặc định 10 ms |

### 2.3 MQTT gateway (§3.1.5)

| Mục | Giá trị |
|---|---|
| Enable MQTT | Bật |
| MQTT Version | 3.1.1 |
| Client ID | **mã gateway** (ví dụ `M100A`) |
| Server address / Remote port | theo "Thông số cài đặt USR-M100" (máy chủ MQTT của AITOGY, cổng **8883**) |
| User name / Password | tài khoản ở mục 1.2 |
| Keep alive | 60 giây |
| Clean session | Bật |
| SSL/TLS | **Bật, TLSv1.2**, không xác thực chứng chỉ (None) |
| Last will | Topic `.../will` (theo thông số), nội dung `offline`, QoS 1, không retain |

**Publish topic** (mỗi cổng một topic):
- Topic 1: `.../com1/up` → **Binding port: Port1**, **Transmission mode: Transparent transmission**, QoS 1, Retain tắt.
- Topic 2: `.../com2/up` → Port2, các mục còn lại như trên.

**Subscribe topic**:
- Topic 1: `.../com1/down` → **Binding port: Port1**, QoS 1, **không kèm topic khi in ra cổng nối tiếp** (tắt tùy chọn mang Topic).
- Topic 2: `.../com2/down` → Port2, các mục còn lại như trên.

Bấm **Save & Apply** rồi khởi động lại M100 (§3: cấu hình có hiệu lực sau khi khởi động lại).

## 3. Đấu nối ADL-200A
- Mỗi cổng là một đường RS-485 nối tiếp nhau: A nối A, B nối B, dùng cáp xoắn đôi có chống nhiễu.
- Tối đa **7 logger mỗi đường**, tổng chiều dài dây ≤ 1 000 m (tài liệu ACE).
- Trên logger: **DIP 2 = OFF** (chế độ RS-485), **bật DIP 1 (điện trở cuối 120 Ω) ở logger cuối dây**, ID theo DIP 3–5 (gạt xuống = ON):
  ID1 = 3 ON·4 OFF·5 OFF · ID2 = OFF·ON·OFF · ID3 = ON·ON·OFF · ID4 = OFF·OFF·ON · ID5 = ON·OFF·ON · ID6 = OFF·ON·ON · ID7 = ON·ON·ON.
- M100: dây A vào chân **A** (COM1 RS485 A), dây B vào chân **B** của cụm đầu nối 1; COM2 ở cụm đầu nối 2 (chân A, B). Nếu cổng RS-485 của logger
  là loại 4 dây (TXD+, TXD−, RXD+, RXD−) thì nối tắt TXD+ với RXD+ (→ A) và TXD− với RXD− (→ B) như tài liệu ACE.
- ADL-200A cấp nguồn 12 V DC qua giắc Ø5,5 × Ø2,5 mm, bật công tắc ON/OFF. Áp kế dây rung: 2 dây cuộn dây vào cổng **A, B** của kênh; 2 dây
  nhiệt điện trở vào cổng **C, D** (màu dây theo phiếu ACE).
- Nên lắp chống sét cho đường RS-485 và anten 4G.

## 4. Kiểm tra sau khi lắp
1. Đợi tới mốc chu kỳ kế tiếp. Gateway trên website chuyển **Trực tuyến**.
2. ⋯ → **Sự kiện**:
   - `ACE_CLOCK_OK` hoặc `ACE_CLOCK_SET`: máy chủ đã đọc giờ logger và chỉnh nếu lệch quá 2 giây; sự kiện ghi giờ cũ, giờ mới và phản hồi ACK.
   - `ACE_DEVICE_ERROR` nếu logger không trả lời (`TIMEOUT`) hoặc báo lỗi (`NAK:xx`).
   - `GATEWAY_OFFLINE` khi M100 mất kết nối (bản tin will).
3. Trạng thái kết nối của từng datalogger hiện **thời gian đo thực tế** (measureMs). Dựa vào đó chỉnh "thời gian chờ" và "chu kỳ đo" cho phù hợp.
4. Kênh có cảm biến hiện tần số (Hz) và nhiệt độ (°C) ở trang Thiết lập. Sau đó lắp cảm biến lên kênh như bình thường.

## 5. Ba điểm phải thử trên thiết bị thật
1. Tắt **"kèm Topic"** ở Subscribe. Nếu còn bật, M100 in cả tên topic ra RS-485 và ADL-200A sẽ báo `NAK`.
2. M100 phải giữ nguyên ký tự **CR** cuối lệnh. Máy chủ gửi `>>?1,ID,MEA;` + CR; nếu logger không trả lời, kiểm tra mục này trước.
3. **Packing time:** máy chủ tự ghép các mẩu bị cắt. Chỉ cần chỉnh nếu thấy sự kiện `ACE_UNKNOWN_LINES`.

## Ghi chú
- Khi mất 4G, máy chủ không hỏi được nên mốc đó trống số liệu. ADL-200A vẫn tự đo và lưu trong bộ nhớ (60 000 bản ghi). Phần đọc bù bằng `LSD` chưa làm ở đợt này.
- Máy chủ chỉ gửi các lệnh: `MEA` (đo), `GDD`/`GTT` (đọc giờ), `SDD`/`STT` + `SVE` (chỉnh giờ, theo QĐ 25/11 về đồng bộ thời gian). Không gửi lệnh xóa bộ nhớ, đổi kênh hay khởi động lại.

## Bổ sung theo firmware V2.0.31 (phiên cài đặt 15/12/2026 – R04 F3)
- Cấu hình MQTT ở **Gateway › MQTT Gateway**, 3 thẻ **Basic / Publish / Subscribe** dùng chung **một** nút Save&Apply.
- Ô «Server Address (IP)» nhận cả tên miền (`mqtt.aitogy.vn`).
- Phải tích **User Credentials** thì mới hiện ô Username / Password.
- Thẻ Subscribe: **Transmission Mode = Without Topic** (nếu không ADL-200A báo NAK).
- **Uart1 › Socket A** mặc định là TCP Server cổng 23, nghe trên đường 4G → chuyển **None** để đóng cổng.
- Khởi động lại: **System › Management › Restart**.
- Đấu nối: A↔A, B↔B; ADL-200A DIP 3–5 = ID logger, DIP 2 = OFF, 38400-8-N-1.
- 3 điểm phải thử: Status M100 = MQTT CONNECTED; trang Kết nối «Gateway trực tuyến»; «Đo ngay» có số mới trong 30 giây.
- Phiếu trên website có nút **In phiếu (PDF)**.
