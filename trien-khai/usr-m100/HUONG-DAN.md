# Hướng dẫn cài USR-M100 4G cho ACE ADL-200A

Quyết định của chủ dự án ngày 26/11/2026: không dùng Lua trên WECON. **Máy chủ AitoMonitoring gửi lệnh ACE**, còn USR-M100 chỉ chuyển nguyên văn byte giữa RS-485 và MQTT (truyền trong suốt). Tại công trình không cần máy tính và không cần script.

Tài liệu gốc: USR-M100 User Manual V1.0.1 (§3.1.3 cổng nối tiếp, §3.1.5 MQTT gateway, §7.1 gom gói, §8.2–8.3 truyền trong suốt) và ADL-200A Specifications, Commands / Protocol (Documents/rfcode/ACE).

```
ADL-200A (ID 1–7) ─RS-485─┐
ADL-200A (ID 1–7) ─RS-485─┴─ USR-M100 4G ══ MQTT TLS 1.2 (cổng 8883) ══ máy chủ AITOGY
                     COM1 / COM2              ↑ lệnh MEA/GDD/GTT/SDD/STT/SVE do máy chủ gửi
```

## 1. Trên website (làm trước)

1. **Cài đặt → Thiết lập → Gateway → + Thêm gateway**, chọn loại **USR-M100 4G**. Nhập mã gateway (ví dụ `M100A`), tên và mã trạm.
2. Website hiện **tên đăng nhập và mật khẩu MQTT**. **Mật khẩu chỉ hiện một lần**, hãy sao chép ngay. Nếu quên, dùng ⋯ → **Cấp lại mật khẩu MQTT**; mật khẩu cũ hết hiệu lực ngay.
3. Mở ⋯ → **Thông số cài đặt USR-M100** để xem máy chủ, cổng, topic của từng cổng và will. Mục 2 dưới đây nhập đúng các giá trị này.
4. Thêm từng ADL-200A (Thêm datalogger → ACE ADL-200A). Chọn kết nối qua gateway M100, **cổng COM1 hoặc COM2**, **ID logger 1–7** (đặt bằng công tắc DIP 3–5). Hai cổng được trùng ID; cùng một cổng thì không.
5. ⋯ → **Sửa chu kỳ & thời gian chờ**: chu kỳ đo (ít nhất 5 phút), thời gian chờ một lần đo (mặc định 120 giây), khoảng im lặng kết thúc phản hồi (mặc định 3 giây).

## 2. Trên trang web của USR-M100

Nối máy tính vào cổng LAN của M100, mở `http://192.168.0.1`. Tài khoản mặc định `admin` / `admin` (§2.7); hãy đổi mật khẩu quản trị.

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
- Trên logger: **DIP 2 = OFF** (chế độ RS-485), **bật DIP 1 (điện trở cuối) ở logger cuối dây**, ID theo DIP 3–5.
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
