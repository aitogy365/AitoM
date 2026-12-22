# USR-M300 – hướng dẫn cài đặt và danh sách thử trên thiết bị thật

QĐ chủ dự án 26/11/2026: dùng **USR-M300** (Ethernet + 4G, Node-RED) thay USR-M100, theo "cách 1": **M300 tự đo, tự gửi** bằng chương trình
Node-RED do AITOGY lập (`src/Edge/M300NodeRed`). Tài liệu hãng: datasheet USR-M300-VN; "Node-RED of USR-M300"
(github.com/May-Liu1/PUSRDoc, nhánh May-Liu1-M300).

## Chương trình làm gì
- Tải cấu hình từ AitoGSM qua HTTPS (`/api/v1/gateway-ingestion/config?gatewayId=…`) mỗi phút: thiết bị, cổng, ID/slave, chu kỳ dự án, giờ máy chủ.
- **RS-04 (22/12/2026):** mọi yêu cầu HTTPS (cấu hình, số liệu, nhịp tim) kèm **token riêng của gateway** (`Authorization: Bearer …`).
  Máy chủ từ chối (401) yêu cầu chỉ có mã gateway. Token có sẵn trong chương trình tải từ website; xem lại ở Kết nối › gateway › Cấu hình (`ingestToken`).
- Đo **đúng mốc tròn** theo giờ dự án (vd. 1 giờ: 08:00, 09:00…). COM1 và COM2 chạy song song; trên một cổng hỏi lần lượt từng thiết bị.
  - ACE ADL-200A: `>>?1,ID,MEA;` – gửi nguyên văn dòng MES; không trả lời → hỏi lại 1 lần. Mỗi ngày đọc giờ (GDD/GTT), lệch > 2 s thì chỉnh (SDD/STT + SVE).
  - Seneca Z-8AI: Modbus RTU FC03 (chỉ đọc) – trạng thái, 8 kênh, thang đo (6 thanh ghi/lần), lỗi; sai CRC/hết giờ → hỏi lại; lỗi → không gửi số (không thay bằng 0).
- Gửi bản tin qua **HTTPS có xác nhận** (máy chủ trả 200/202). Chưa xác nhận thì bản tin **nằm trong hàng đợi tệp** `aito-m300-queue.json`
  (tối đa 5 000 bản tin), có mạng lại thì gửi bù đúng thứ tự – máy chủ chống trùng theo messageId. M300 tự chuyển Ethernet ↔ 4G.
- Nhịp tim mỗi 5 phút (hàng đợi, bộ đếm lỗi, lệch giờ) – hiện ở trang thiết bị.

## Khai báo trên website
Cài đặt › Dự án › mở dự án → **Truyền tin**: "+ Thêm USR-M300"; mỗi ADL-200A / Z-8AI chọn "USR-M300", cổng COM1/COM2, ID (ADL: 1–7, DIP 3–5) hoặc slave
(Z-8AI), baud. Mỗi cổng **một loại** datalogger, **một** baud rate (ADL-200A: 38 400). → **Lưu**. Sau khi lưu, ở ô USR-M300 bấm **"Tải chương trình Node-RED"**.

## Cài trên M300
1. Trang web M300: chuyển sang chế độ **lập trình đồ họa (Node-RED)** → khởi động lại M300.
2. Mở Node-RED → Menu › **Import** → chọn tệp `aito-m300-<mã>.json` vừa tải. Tab "AitoGSM – USR-M300" đã có sẵn mã gateway và máy chủ
   (biến môi trường của tab: `AITO_GATEWAY_ID`, `AITO_SERVER`, `AITO_GATEWAY_TOKEN`).
   **M300 đã cài chương trình trước 22/12/2026 (chưa có token): phải tải lại chương trình và Import lại**, nếu không máy chủ từ chối mọi bản tin (401) –
   bản tin vẫn nằm trong hàng đợi tệp, cài lại xong sẽ gửi bù.
3. Theo 3 ghi chú trong tab:
   - Kéo 2 nút **serial config** (COM1, COM2: 8 bit, không parity, 1 stop bit, baud theo website) – nối nút "Cấu hình cổng (1 lần)" vào cả hai.
   - Kéo 2 nút **serial send** (COM1, COM2) – nối từ "→ gửi COM1" / "→ gửi COM2".
   - Kéo 2 nút **serial receive** (COM1, COM2) – nối "Bật nhận (1 lần)" vào; nối đầu ra vào "nhận COM1" / "nhận COM2".
4. **Deploy**. Nút "AitoGSM M300" hiện xanh "cấu hình vN · chờ gửi 0" là đã chạy; nhật ký ở tab Debug.

## Thử trên M300 thật (tài liệu hãng chưa nêu rõ – ghi kết quả vào đây)
| Mã | Việc thử | Đạt khi |
|---|---|---|
| C1 | Nút serial config/send/receive: chọn cổng COM1/COM2 thế nào, có ô baud/parity | Đặt được 38400 8N1 cho từng cổng |
| C2 | **serial receive giữ nguyên byte nhị phân** (Modbus Z-8AI) – tài liệu ghi đầu ra "string" | Z-8AI báo GOOD trên trang thiết bị. Nếu ADL đạt mà Z-8AI luôn MODBUS_CRC/MODBUS_FRAME → byte bị đổi khi chuyển chuỗi: báo AITOGY (phương án dự phòng: Z-8AI đọc bằng chế độ thu thập Edge của M300) |
| C3 | ADL-200A trả lời MEA qua COM1/COM2 | Hz + °C hiện ở kênh; thời gian đo (measureMs) hợp lý |
| C4 | HTTPS tới monitoring.aitogy.vn (chứng chỉ Let's Encrypt) | Nút xanh "cấu hình vN" |
| C5 | Rút cáp Ethernet (còn 4G) rồi cắm lại | Số liệu vẫn về, không mất mốc |
| C6 | Tắt mạng 30 phút rồi bật; khởi động lại M300 khi đang mất mạng | Hàng đợi > 0 rồi về 0; mốc đo trong lúc mất mạng có đủ trên website |
| C7 | Chỉnh giờ ADL-200A (cho logger lệch giờ vài phút) | Nhật ký "SET", ACK ngày/giờ = true; lần sau "OK" |
| C8 | Chu kỳ 5 phút với 7 ADL-200A trên một cổng | Không có "chu kỳ trước chưa xong – bỏ mốc" |

## Sửa chương trình
Sửa `src/Edge/M300NodeRed/aito-m300-engine.js` → `node --test kiem-thu/m300-nodered` → `node src/Edge/M300NodeRed/build-flow.js` (dựng lại
`aito-m300-flow.json`, máy chủ nhúng tệp này) → kiểm thử .NET → triển khai. Trên M300: tải lại chương trình, Import (thay tab cũ), nối lại nút serial, Deploy.
