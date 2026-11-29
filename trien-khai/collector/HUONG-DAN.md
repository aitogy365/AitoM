# Hướng dẫn cài đặt và vận hành aito-collector

Collector thu dữ liệu từ datalogger, **lưu bền tại chỗ** rồi gửi về AitoMonitoring qua HTTPS. Mất mạng vẫn thu và lưu; có mạng lại thì gửi bù đúng thứ tự, không trùng.

## 1. Khai báo trên AitoMonitoring (Menu 05 – Trạm & Thiết bị)
1. **Trạm**: thêm trạm cho dự án.
2. **Thiết bị**: "Khai báo thiết bị" → chọn hồ sơ (Seneca Z-8AI / Huasi DCT20S / Geositer VW-RTU / Huasi C2000) → nhập **số serial**:
   - Seneca: số serial ghi trên nhãn (MachineID không dùng làm serial).
   - Huasi DCT20S: mã SN 14 ký tự bắt đầu "HS".
   - Geositer VW RTU: **địa chỉ trạm 10 ký tự** cài trong RTU (vd. 0000000001).
   - Huasi C2000: tên thư mục mà thiết bị đổ tệp vào.
3. Gán thiết bị vào trạm; thêm **kênh** (mã kênh đúng số kênh trên thiết bị: 1, 2, 3…).
4. **Kết nối**: chỉ điền giá trị đã xác minh tại hiện trường.
   - Seneca RS485: `port` (vd. /dev/ttyUSB0 hoặc COM3), `baudRate`, `parity` (None/Even/Odd), `stopBits` (1/2), `unitId`, `pollSeconds`, `timeoutMs`.
   - Seneca qua Z-KEY: `host`, `tcpPort`, `unitId`, `pollSeconds`, `timeoutMs` (chỉ trong LAN/VPN).
   - DCT20S / Geositer: điền **múi giờ đồng hồ thiết bị** sau khi kiểm tra trên thiết bị. Để trống thì dữ liệu sẽ **chờ**, không bị đoán giờ.
5. **Máy thu thập**: KHÔNG còn mã kết nối (QĐ 25/11). Chạy `aito-collector` lần đầu → tự sinh khóa máy, tự đăng ký. Trên website: **Cài đặt › Thiết lập › Phát hiện thiết bị** → **Gán vào <serial>** hoặc **Thêm**.
6. **Kênh & Tín hiệu**: "Nối kênh → phép đo" cho từng kênh (dây rung: một nguồn tần số Hz và một nguồn nhiệt độ °C).

## 2. Cài trên máy trạm Linux
```bash
sudo useradd --system --home /opt/aito-collector aito-collector
sudo mkdir -p /opt/aito-collector /etc/aito-collector /var/lib/aito-collector
# chép bản build: dotnet publish src/Edge/AitoMonitoring.Collector -c Release -r linux-x64 --self-contained -o /opt/aito-collector
sudo cp appsettings.mau.json /opt/aito-collector/appsettings.json      # bật/tắt adapter cần dùng
sudo chown -R aito-collector: /var/lib/aito-collector /etc/aito-collector # khóa máy tự sinh ở /etc/aito-collector/token lần chạy đầu (quyền 600)
sudo usermod -aG dialout aito-collector                                # quyền cổng USB-RS485
sudo cp aito-collector.service /etc/systemd/system/ && sudo systemctl enable --now aito-collector
journalctl -u aito-collector -f                                         # xem nhật ký
```
Windows (máy thu thập công trường – **bắt buộc chạy dạng dịch vụ** để tự đo lại sau mất điện/tắt máy, chủ dự án 29/11/2026):
- **Lấy chương trình**: website › Cài đặt › Thiết lập › bước Truyền tin › khung "Máy thu thập (PC tại công trường)" › **Tải chương trình máy thu thập (Windows)** (hoặc https://monitoring.aitogy.vn/tai-ve/aito-collector.exe). Một tệp, không cần cài .NET; mỗi lần triển khai website tự phát hành bản mới khớp máy chủ.
- Mở `aito-collector.exe` lần đầu → tự hỏi quyền quản trị (bấm **Yes**) → tự chép vào `C:\Program Files\AitoCollector`, cài dịch vụ `aito-collector` (tự chạy khi Windows khởi động, không cần đăng nhập; tự khởi động lại sau 10/30/60 s khi lỗi).
- Không bấm Yes (không có quyền quản trị) → collector tự đặt **chạy khi đăng nhập Windows** (chép vào `%LOCALAPPDATA%\AitoCollector`, chạy ngầm); bật máy + đăng nhập là đo tiếp. Đặt thủ công: `aito-collector tu-chay-khi-dang-nhap`. Khi đã có dịch vụ, lối này tự gỡ.
- Từ máy có mã nguồn: `powershell -ExecutionPolicy Bypass -File cong-cu\cai-collector-dich-vu.ps1` (publish bản tự chứa + cài dịch vụ).
- Khóa máy, kho đệm ở `C:\ProgramData\AitoCollector` (giữ nguyên khi cài lại). Chạy tay để gỡ lỗi: dừng dịch vụ, `aito-collector --chay-tay`.
- Mất điện thật: vào BIOS bật **Restore on AC Power Loss = Power On** để máy tự bật khi có điện; nên cắm UPS.

## 3. Kiểm tra
- Menu 05 → Thiết bị → Collector → **Sức khỏe**: heartbeat, số mẫu chờ gửi, lần xác nhận cuối, chẩn đoán, thiết bị chưa đăng ký.
- `UNREGISTERED_DEVICE`: serial gửi tới chưa khai báo. `CLOCK_TIMEZONE_UNVERIFIED`: chưa điền múi giờ thiết bị. `UNMAPPED_CHANNEL`: kênh chưa nối phép đo. `CONFIG_INVALID`: thiếu tham số kết nối.

## 3a. Tự dò thiết bị RS485 (QĐ đơn giản hóa 24/11 điểm 4)
- Collector tự liệt kê cổng COM. Cổng mới cắm vào được dò ngay; mọi cổng được dò lại mỗi 10 phút. Mỗi lần dò chỉ đọc 40001–40002 (FC03), với baud 38400/9600/19200/57600/115200/4800, parity None/Even/Odd, slave 1–10.
- **Không dò** cổng đã khai cho thiết bị và cổng collector đang mở. Cổng bị phần mềm khác giữ (vd. Easy Setup) thì bỏ qua, không tranh.
- Kết quả gửi kèm heartbeat. Website hiện ở **Cài đặt › Thiết lập › Phát hiện thiết bị**:
  - **Thêm**: mở hộp Thêm datalogger đã điền sẵn loại, cổng, baud và slave; chỉ cần nhập serial ghi trên tem.
  - **Chuyển … sang COMx**: hiện khi datalogger đã khai đang mất cổng (rút cắm USB làm đổi tên cổng).
- Tắt tự dò: `Discovery__Enabled=false`.

## 4. An toàn
- Không mở cổng Modbus 502 hay cổng cấu hình thiết bị ra Internet. Bộ thu DCT20S/Geositer chỉ mở cổng trên VPS khi có thiết bị thật cần thử, và chỉ nhận serial đã đăng ký.
- Collector **không gửi lệnh ghi/reset** tới thiết bị. Lấy bù lịch sử từ thiết bị (DCT20S D0/D2/D3, Geositer 38H) đang khóa chờ tài liệu hãng.
- Máy trạm bị mất/thay thế: thu hồi máy thu thập ở Nâng cao › Trạm & Thiết bị (máy cũ thành "chưa gán", không gửi được số liệu); máy mới tự đăng ký rồi Gán lại.
