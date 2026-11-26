# aito-gia-lap – Giả lập Phase 1: 30 cảm biến Z-8AI, chạy thật 8 giờ

Thiết kế đã duyệt ngày 26/11/2026, chọn cách A (Ethernet / Modbus TCP).

Chương trình đóng vai **phần cứng**: 4 bộ Seneca Z-8AI nối qua bộ chuyển Ethernet. **Máy thu thập thật** trên máy Windows này đọc các bộ đó mỗi 5 phút, đúng mốc giờ, rồi gửi số liệu lên AitoMonitoring trên VPS.

```
aito-gia-lap chay (Z-8AI ảo, 127.0.0.1:5502) ──Modbus TCP──▶ aito-collector (máy này) ──HTTPS──▶ monitoring.aitogy.vn
        └── dap-an.csv (mọi giá trị đã phát) ────────────────────────────────▶ aito-gia-lap bao-cao → ĐẠT / KHÔNG ĐẠT
```

| Bộ Z-8AI | Địa chỉ Modbus | Cảm biến |
|---|---|---|
| GL-Z8-01 | 1 | MN-01 … MN-08 |
| GL-Z8-02 | 2 | MN-09 … MN-16 |
| GL-Z8-03 | 3 | MN-17 … MN-24 |
| GL-Z8-04 | 4 | MN-25 … MN-30 (kênh 7–8 tắt) |

Mỗi cảm biến là cảm biến **mực nước 4–20 mA**, thang 0–10 m. Giá trị gồm phần nền, phần trôi chậm theo chu kỳ 6 giờ và một ít nhiễu nhỏ. Nhiễu có hạt giống cố định, nên chạy lại cho cùng kết quả.

## Kịch bản lỗi (khi chạy 8 giờ)

| Thời điểm | Sự kiện | Hệ thống phải |
|---|---|---|
| Giờ thứ 2, kéo dài 30 phút | MN-05 lên khoảng 19,2 mA (9,5 m) | Bật cảnh báo đỏ (ngưỡng 7 / 8 / 9 m), hết vượt thì tự tắt |
| Giờ thứ 4, kéo dài 15 phút | GL-Z8-03 không trả lời | Ghi lỗi hết thời gian chờ, không sinh số giả |
| Giờ thứ 6, kéo dài 10 phút | MN-11 tụt còn 3,5 mA (đứt dây) | Đánh dấu mất tín hiệu, không công bố giá trị kỹ thuật |

Khi chạy ngắn hơn (tham số `--gio`), các mốc trên giữ đúng tỉ lệ. Mỗi sự kiện kéo dài **tối thiểu 10 phút**.

## Cách chạy

Gõ lệnh trong PowerShell, từ thư mục `E:\AitoMonitoring`.

**0. Chuẩn bị.**
- Không để máy Windows ngủ hoặc tự khởi động lại trong 8 giờ.
- VPS phải đã chạy bản có lựa chọn "Z-8AI qua Ethernet".

**1. Cửa sổ thứ nhất: máy thu thập.** Để cửa sổ này mở suốt lần chạy.
```powershell
$env:Collector__TokenFile = "$env:USERPROFILE\aito-gia-lap\collector\token"
$env:Collector__SpoolPath = "$env:USERPROFILE\aito-gia-lap\collector\spool.db"
$env:Discovery__Enabled = "false"
dotnet run --project src\Edge\AitoMonitoring.Collector -c Release
```
- Lần đầu chạy, máy thu thập tự đăng ký lên website theo tên máy Windows.
- Thư mục dữ liệu riêng giữ máy thu thập dùng cho giả lập tách biệt với máy thu thập thật sau này.
- Đặt `Discovery__Enabled=false` để máy thu thập không dò các cổng COM.

**2. Cửa sổ thứ hai: tạo dự án.** Chỉ làm một lần. Lệnh hỏi email, mật khẩu và mã xác thực của tài khoản quản trị; mật khẩu và mã không được lưu.
```powershell
dotnet run --project src\CongCu\AitoMonitoring.GiaLap -c Release -- tao-du-an
```
Lệnh tạo dự án **"GIẢ LẬP – Z-8AI (Phase 1)"** (mã `GIALAP-Z8AI`) gồm:
- 4 Z-8AI, nối qua Ethernet tới `127.0.0.1:5502`;
- máy thu thập là máy Windows này;
- 30 cảm biến, chu kỳ 5 phút, không truyền về cơ quan.

**3. Chạy giả lập 8 giờ** trong cửa sổ thứ hai.
```powershell
dotnet run --project src\CongCu\AitoMonitoring.GiaLap -c Release -- chay
```
- Muốn thử nhanh trước thì thêm `--gio 1`.
- Mỗi lần chạy có một thư mục riêng: `%USERPROFILE%\aito-gia-lap\lan-chay-<ngày-giờ>\`, gồm `kich-ban.json`, `dap-an.csv` và `nhat-ky.txt`.

**4. Lập báo cáo.** Chờ khoảng 5 phút sau khi kết thúc để máy thu thập gửi hết số liệu, rồi chạy:
```powershell
dotnet run --project src\CongCu\AitoMonitoring.GiaLap -c Release -- bao-cao
```
Báo cáo ra hai tệp `bao-cao.html` và `bao-cao.csv` trong thư mục lần chạy.

## Tiêu chí ĐẠT

1. **Đủ lần đo.** Máy thu thập đọc đủ mọi mốc 5 phút, trừ các mốc thuộc khoảng "không trả lời" của kịch bản.
2. **Máy chủ không thiếu.** Mọi giá trị trong đáp án đều có trên máy chủ.
3. **Không trùng, không thừa.**
4. **Đúng mốc giờ**, sai lệch không quá 10 giây.
5. **Đúng giá trị mA**, sai lệch không quá 0,0005 mA.
6. **Đúng giá trị kỹ thuật** (m) theo công thức 4–20 mA, sai lệch không quá 0,001 m.
7. **Cảnh báo MN-05** bật và tắt đúng khoảng của kịch bản.
8. **Không cảnh báo nhầm** ở cảm biến khác.

## Sau khi thử xong

- Đưa dự án `GIALAP-Z8AI` vào **Thùng rác** (Cài đặt › Dự án).
- Có thể xóa thư mục `%USERPROFILE%\aito-gia-lap`.
