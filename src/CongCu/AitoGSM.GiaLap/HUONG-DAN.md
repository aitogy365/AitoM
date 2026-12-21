# aito-gia-lap – Giả lập Phase 1: 30 cảm biến Z-8AI, chạy thật 8 giờ

Thiết kế đã duyệt ngày 26/11/2026, chọn cách A (Ethernet / Modbus TCP).

Chương trình đóng vai **phần cứng**: 4 bộ Seneca Z-8AI nối qua bộ chuyển Ethernet. **Máy thu thập thật** trên máy Windows này đọc các bộ đó mỗi 5 phút, đúng mốc giờ, rồi gửi số liệu lên AitoGSM trên VPS.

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
dotnet run --project src\Edge\AitoGSM.Collector -c Release
```
- Lần đầu chạy, máy thu thập tự đăng ký lên website theo tên máy Windows.
- Thư mục dữ liệu riêng giữ máy thu thập dùng cho giả lập tách biệt với máy thu thập thật sau này.
- Đặt `Discovery__Enabled=false` để máy thu thập không dò các cổng COM.

**2. Cửa sổ thứ hai: tạo dự án.** Chỉ làm một lần. Lệnh hỏi email, mật khẩu và mã xác thực của tài khoản quản trị; mật khẩu và mã không được lưu.
```powershell
dotnet run --project src\CongCu\AitoGSM.GiaLap -c Release -- tao-du-an
```
Lệnh tạo dự án **"GIẢ LẬP – Z-8AI (Phase 1)"** (mã `GIALAP-Z8AI`) gồm:
- 4 Z-8AI, nối qua Ethernet tới `127.0.0.1:5502`;
- máy thu thập là máy Windows này;
- 30 cảm biến, chu kỳ 5 phút, không truyền về cơ quan.

**3. Chạy giả lập 8 giờ** trong cửa sổ thứ hai.
```powershell
dotnet run --project src\CongCu\AitoGSM.GiaLap -c Release -- chay
```
- Muốn thử nhanh trước thì thêm `--gio 1`.
- Mỗi lần chạy có một thư mục riêng: `%USERPROFILE%\aito-gia-lap\lan-chay-<ngày-giờ>\`, gồm `kich-ban.json`, `dap-an.csv` và `nhat-ky.txt`.

**4. Lập báo cáo.** Chờ khoảng 5 phút sau khi kết thúc để máy thu thập gửi hết số liệu, rồi chạy:
```powershell
dotnet run --project src\CongCu\AitoGSM.GiaLap -c Release -- bao-cao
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

---

# Phase 2 – 150 cảm biến dây rung, chạy thật 8 giờ

Thiết kế đã duyệt ngày 27/11/2026, chọn cách B: VW-RTU và DCT20S, không cài thêm gì vào Windows.

Chương trình đóng vai **10 datalogger dây rung** gửi số qua 4G như thiết bị thật: 5 bộ Geositer VW-RTU (bản tin SL651) và 5 bộ Huasi DCT20S. Mỗi bộ tự nối TCP tới **máy thu thập trên máy Windows này**, cứ đúng mốc 5 phút theo **đồng hồ của chính thiết bị** thì gửi một bản tin. Máy thu thập nhận số rồi đẩy lên AitoGSM trên VPS. Thiết bị ảo cũng trả lời hai lệnh của máy thu thập (chỉnh giờ, đặt chu kỳ) như thiết bị thật.

```
aito-gia-lap chay-vw (10 datalogger ảo) ──TCP 5601 (VW-RTU) / 5602 (DCT20S)──▶ aito-collector (máy này) ──HTTPS──▶ monitoring.aitogy.vn
        └── dap-an.csv + lenh.csv ───────────────────────────────────────────────────────────────▶ aito-gia-lap bao-cao → ĐẠT / KHÔNG ĐẠT
```

| Datalogger | Số hiệu | Đồng hồ | Cảm biến |
|---|---|---|---|
| VW-RTU #1–5 | trạm 0000000201 … 0000000205 | giờ Bắc Kinh | SG-01…25, CR-01…20, PZ-01…35 |
| DCT20S #1–5 | SN GLDCT20S000001 … 05 | giờ Việt Nam | PZ-36…60, EP-01…15, LU-01…10, TL-01…05 (2 trục), LC-01…05, NK-01…10 |

| Cảm biến | Số lượng | Công thức theo hãng |
|---|---|---|
| PZ – piezometer | 60 | GINTEC XTP (PZ-01…20, chiều ngược), Geokon 4500 (21…40), ACE 1510 kg/cm² (41…60) |
| EP – áp lực đất | 15 | Geokon 4800 |
| SG – biến dạng | 25 | Geokon 4200 |
| CR – khe nứt | 20 | Geokon 4400 (50 mm) |
| LU – lún | 10 | công thức chung G·(R1 − R0) + K·ΔT |
| TL – tiltmeter 2 trục | 5 (10 kênh) | Geokon 6350 |
| LC – load cell | 5 | công thức chung |
| NK – nhiệt kế dây rung | 10 | Geokon 4700 (NK-01…05), ACE 1010 (NK-06…10) |

**Cách tạo đáp án.** Với mỗi lần đo, chương trình chọn trước **giá trị kỹ thuật thật** (kPa, mm, µε…) và nhiệt độ. Từ đó nó tính ngược ra tần số theo hệ số của cảm biến, rồi làm tròn 0,1 Hz như thiết bị thật. Thiết bị ảo chỉ gửi Hz và °C. Báo cáo tính lại giá trị kỹ thuật từ đúng Hz/°C đã gửi, theo công thức của hãng được viết riêng trong chương trình giả lập, không dùng mã của máy chủ, rồi so với máy chủ.

## Kịch bản lỗi (khi chạy 8 giờ)

| Thời điểm | Sự kiện | Hệ thống phải |
|---|---|---|
| Giờ 1 | Đồng hồ VW-RTU #2 nhảy nhanh 2 phút | Máy thu thập phát hiện lệch giờ và gửi lệnh 4AH chỉnh giờ trong vòng 10 phút |
| Giờ 2, 30 phút | PZ-07 (GINTEC) lên 380 kPa | Bật cảnh báo đỏ (ngưỡng 250 / 300 / 350), hết vượt thì tự tắt |
| Giờ 3, 20 phút | DCT20S #3 mất kết nối, có lại thì gửi bù | Không mất số, không trùng số, giá trị kỹ thuật đủ |
| Giờ 4 | VW-RTU #4 gửi một bản tin hỏng CRC | Không tạo số liệu từ bản tin hỏng |
| Giờ 4 | DCT20S #1 gửi một bản tin hai lần | Chỉ ghi nhận một lần |
| Giờ 5, 15 phút | CR-12 đứt dây (tần số "M") | Không công bố giá trị kỹ thuật |
| Giờ 6, 15 phút | Nhiệt điện trở SG-05 lỗi (nhiệt độ "M") | Không công bố giá trị kỹ thuật; không tự gán nhiệt độ |
| Giờ 7, 45 phút | EP-03 tăng dần tới 270 kPa rồi giảm | Cảnh báo vàng rồi cam (ngưỡng 200 / 250 / 300), không lên đỏ, sau đó tự tắt |

Khi chạy ngắn hơn (`--gio`), các mốc giữ đúng tỉ lệ. Mỗi sự kiện kéo dài ít nhất 10 phút (EP-03 ít nhất 30 phút) và kết thúc trước giờ dừng ít nhất 5 phút.

## Cách chạy

Gõ lệnh trong PowerShell, từ thư mục `E:\AitoMonitoring`. Chạy Phase 2 **sau khi Phase 1 đã xong**: tắt máy thu thập của Phase 1 (Ctrl+C) trước.

**1. Cửa sổ thứ nhất: máy thu thập Phase 2.** Dùng thư mục dữ liệu RIÊNG `collector-vw`. Lần đầu chạy, nó đăng ký lên website thành một máy thu thập mới chưa gán dự án. Máy thu thập của Phase 1 đã gán vào dự án GIALAP-Z8AI nên không dùng lại được.
```powershell
$env:Collector__TokenFile = "$env:USERPROFILE\aito-gia-lap\collector-vw\token"
$env:Collector__SpoolPath = "$env:USERPROFILE\aito-gia-lap\collector-vw\spool.db"
$env:Discovery__Enabled = "false"
dotnet run --project src\Edge\AitoGSM.Collector -c Release
```
- Máy thu thập mở cổng nhận 5601 và 5602. Nếu Windows hỏi về tường lửa, chọn **Allow** hay **Cancel** đều được, vì thiết bị ảo nối qua 127.0.0.1 ngay trên máy này.

**2. Cửa sổ thứ hai: tạo dự án.** Chỉ làm một lần. Lệnh hỏi email, mật khẩu và mã xác thực.
```powershell
dotnet run --project src\CongCu\AitoGSM.GiaLap -c Release -- tao-du-an-vw
```
Lệnh tạo dự án **"GIẢ LẬP – Dây rung (Phase 2)"** (mã `GIALAP-VW`). Sau khi tạo, **chờ khoảng 5 phút** để máy thu thập lấy cấu hình mới và mở cổng nhận.

**3. Chạy giả lập 8 giờ** trong cửa sổ thứ hai.
```powershell
dotnet run --project src\CongCu\AitoGSM.GiaLap -c Release -- chay-vw
```
- Muốn thử nhanh trước thì thêm `--gio 1`.
- Nếu máy thu thập chưa mở cổng, thiết bị ảo giữ bản tin rồi tự gửi lại sau mỗi 10 giây, đúng như thiết bị 4G thật.
- Mỗi lần chạy có một thư mục riêng: `%USERPROFILE%\aito-gia-lap\lan-chay-vw-<ngày-giờ>\`, gồm `kich-ban.json`, `dap-an.csv`, `lenh.csv` và `nhat-ky.txt`.

**4. Lập báo cáo.** Chờ khoảng 5 phút sau khi kết thúc, rồi chạy:
```powershell
dotnet run --project src\CongCu\AitoGSM.GiaLap -c Release -- bao-cao
```
Lệnh tự nhận ra lần chạy mới nhất là Phase 2. Báo cáo gồm `bao-cao.html` và `bao-cao.csv`.

## Tiêu chí ĐẠT (Phase 2)

1. Thiết bị ảo đo đủ mọi mốc 5 phút.
2. Máy chủ nhận đủ số đọc Hz, không thiếu.
3. Không trùng, không thừa.
4. Đúng mốc giờ, sai lệch không quá 10 giây.
5. Đúng tần số, sai lệch không quá 0,01 Hz. Đúng nhiệt độ kênh, sai lệch không quá 0,005 °C.
6. Đúng giá trị kỹ thuật theo công thức từng hãng, sai lệch không quá 0,001 đơn vị đầu ra. Báo cáo có bảng riêng theo từng công thức.
7. Bản tin hỏng CRC không thành số liệu. Bản tin gửi lặp chỉ ghi một lần.
8. Mất kết nối rồi gửi bù: đủ số, đủ giá trị kỹ thuật.
9. Đứt dây CR-12 và lỗi nhiệt điện trở SG-05: không công bố giá trị kỹ thuật.
10. Máy thu thập chỉnh giờ VW-RTU #2 trong 10 phút, không chỉnh giờ nhầm bộ khác. Máy thu thập đặt chu kỳ 300 s cho 5 VW-RTU (lệnh 42H) và đọc giờ 5 DCT20S.
11. Cảnh báo PZ-07 bật/tắt đúng kịch bản. EP-03 lên vàng rồi cam, không tới đỏ. Không cảnh báo nhầm cảm biến khác.

## Sau khi thử xong

- Đưa dự án `GIALAP-VW` vào **Thùng rác** (Cài đặt › Dự án).
- Có thể xóa thư mục `%USERPROFILE%\aito-gia-lap\collector-vw` và các thư mục `lan-chay-vw-*`.

---

# Dự án MẪU để giới thiệu với khách hàng (chủ dự án duyệt 27/11/2026)

**Hồ chứa nước Suối Ngọc (dự án mẫu)** – đập đất hồ chứa, tên công trình là GIẢ ĐỊNH. 100 cảm biến dây rung trên 7 Huasi DCT20S, đo mỗi giờ tròn.
Có sẵn 10 tháng lịch sử, từ 27/01/2026, rồi chạy mãi trên VPS. Máy Windows không cần bật.

| Nhóm | Số lượng | Hãng / công thức |
|---|---|---|
| Áp lực nước lỗ rỗng PZ-01…40 (thượng lưu 1–10, lõi 11–25, hạ lưu 26–40) | 40 | GINTEC XTP 1–12, Geokon 4500 13–28, ACE 29–40 |
| Áp lực đất EP-01…15 | 15 | Geokon 4800 |
| Biến dạng bê tông tràn SG-01…15 | 15 | Geokon 4200 |
| Khe nối tràn KN-01…10 | 10 | Geokon 4400 |
| Nghiêng 2 trục NG-01…05 | 5 | Geokon 6350 |
| Lực neo LN-01…05 | 5 | Load cell (công thức chung) |
| Nhiệt kế NK-01…10 | 10 | Geokon 4700 (thân đập), ACE 1010 (tràn) |

**Số liệu.** Theo mùa và mực nước hồ: mùa khô hạ dần, mùa mưa lên, lũ 15–25/9 với đỉnh 36,6 m. Bê tông tràn chạy theo nhiệt độ ngày và đêm, lực neo chùng dần, áp lực đất cố kết.
Bộ giả lập gửi tần số Hz và nhiệt độ. Máy chủ tự tính ra giá trị kỹ thuật theo công thức từng hãng.

**Sự kiện để trưng bày:**
- Lũ tháng 9: PZ thượng lưu vượt ngưỡng vàng rồi cam, PZ lõi vượt vàng.
- PZ-17 đứt dây từ 12/5 đến 14/5.
- Bảo trì DCT20S #3 sáng 8/7, có phiếu bảo trì đã hoàn thành.
- Chỉ trong phần chạy thật:
  - PZ-05 vượt ngưỡng vàng mỗi thứ Ba từ 10 đến 13 giờ rồi tự về bình thường.
  - DCT20S #4 mất kết nối Chủ nhật đầu tháng từ 02 đến 08 giờ rồi gửi bù.

Số liệu gửi bù cho quá khứ chỉ được lưu làm lịch sử, máy chủ không bật cảnh báo cho chúng. Vì vậy cảnh báo trên website chỉ xuất hiện ở phần chạy thật.

## Cách dựng (một lần)

1. **Trên VPS, Claude làm sau khi chủ dự án đồng ý triển khai.**
   - Triển khai API có tùy chọn "hiệu lực từ ngày".
   - Build image `trien-khai/docker/gia-lap-mau.Dockerfile`.
   - Đặt `MAU_TAG` trong `.env` rồi chạy:
     ```bash
     docker compose --profile mau up -d mau-may-thu-thap mau-thiet-bi
     ```
   - Máy thu thập **GIA-LAP-DEMO** tự đăng ký lên website.
2. **Trên máy Windows, tạo dự án.** Đăng nhập tài khoản quản trị rồi chạy:
   ```powershell
   dotnet run --project src\CongCu\AitoGSM.GiaLap -c Release -- tao-du-an-mau
   ```
   - Lệnh tạo dự án có hiệu lực từ 27/01/2026, phiếu bảo trì, và tài khoản xem cho khách (`xem.mau@aitogy.vn`; đổi bằng `--email-khach`).
   - **Mật khẩu tạm chỉ hiện một lần.** Ghi lại ngay.
3. Trong vòng 30 giây, máy thu thập nhận cấu hình. Bộ giả lập bắt đầu gửi 10 tháng lịch sử, mất khoảng 1 giờ (2 bản tin/giây/datalogger), sau đó đo mỗi giờ tròn.
4. **Kiểm tra đáp án**, chạy được bất cứ lúc nào sau khi nạp xong:
   ```powershell
   dotnet run --project src\CongCu\AitoGSM.GiaLap -c Release -- kiem-tra-mau
   ```
   Lệnh kiểm tra các mục sau:
   - Đủ mốc giờ.
   - Khoảng đứt dây và bảo trì phải thiếu đúng.
   - Hz đúng từng mốc.
   - Giá trị kỹ thuật bằng công thức hãng.
   - Giá trị gần giá trị chọn trước.
   - Lũ tháng 9 vượt ngưỡng vàng.

## Theo dõi, dừng, làm lại (trên VPS)

- Xem nhật ký:
  ```bash
  docker logs --tail 50 aitomonitoring-kiem-thu-mau-thiet-bi-1
  ```
  Thay `mau-thiet-bi` bằng `mau-may-thu-thap` để xem nhật ký máy thu thập.
- Dừng:
  ```bash
  docker compose --profile mau stop mau-thiet-bi mau-may-thu-thap
  ```
  Chạy lại thì bộ giả lập tiếp tục đúng mốc đã gửi (`/data/mau/trang-thai.json`).
- Làm lại từ đầu, chỉ khi chủ dự án yêu cầu:
  1. Đưa dự án mẫu vào Thùng rác.
  2. Xóa 2 volume `mau-thiet-bi` và `mau-may-thu-thap`.
  3. Dựng lại từ bước 1.

## 30/11/2026 – Bộ thử nghiệm Dam Safe (thay dự án mẫu "đập 100 VW")
Chủ dự án quyết định (QĐ Q7): dự án mẫu MAU-HO-SUOI-NGOC được XÓA, thay bằng `MAU-DAP-THAC-BAC` – đập bê tông trọng lực giả định, 48 kênh trên 4 DCT20S,
13 tháng lịch sử (từ 01/11/2025 – giới hạn hiệu lực lùi 13 tháng) với dị thường cài sẵn (thoát nước mặt cắt B suy giảm, khe JM-4 mở dần, chuyển vị CL-B1 tăng tốc, thấm DT-2 tăng ở cùng cột nước,
PZ-A4 kẹt số, PZ-B6 đứt dây, PZ-A1 vượt ngưỡng mỗi thứ Ba khi chạy thật). Gói nhập (`xuat-du-an-mau`) có thêm phần `damSafe`: lệnh máy chủ `nhap-du-an`
tạo luôn hồ sơ đập + cấu hình Dam Safe (thông số sức kháng / hệ số yêu cầu là GIẢ ĐỊNH cho thử nghiệm). Chạy lại thiết bị ảo với `--bat-dau 2025-11-01`.

---

# Dự án MẪU 5 lỗ khoan (chủ dự án 04/12/2026)

Khu xử lý nền đất yếu dưới nền đắp, **giả định**. Số liệu do bộ giả lập tạo ra, không phải số liệu thật.

| Thành phần | Bố trí |
|---|---|
| Lỗ khoan | LK1 … LK5, sâu 30 m, thẳng hàng hướng Đông, cách nhau 5 m; miệng lỗ cao độ +3,50 m |
| Mỗi lỗ (5 cảm biến dây rung) | 3 piezometer Geokon 4500S ở 8 / 16 / 24 m (`LKn-PZ08`, `-PZ16`, `-PZ24`); 1 extensometer neo đáy 30 m (`LKn-LS30`, lún lớp 0–30 m, + là lún); 1 nhiệt kế Geokon 4700 ở 15 m (`LKn-NK15`) |
| Datalogger | 2 Huasi DCT20S: `MAULKDCT200001` (LK1–LK3, 15 kênh), `MAULKDCT200002` (LK4–LK5, 10 kênh) |
| Đường số liệu | DCT20S ảo → **cùng máy thu thập GIA-LAP-DEMO, cùng cổng 5021** với Thác Bạc (máy thu thập nhận theo số serial) → API |
| Lịch sử | từ 01/09/2026, đo mỗi giờ tròn, sau đó chạy mãi |

**Mô hình.**
- Mực nước ngầm sâu 1,2 m, dao động ± 0,4 m theo mùa.
- Nền được đắp 2 đợt:
  - đợt 1: ngày 3–13, lên 2 m;
  - đợt 2: ngày 33–43, lên 4 m (76 kPa).
- Tải tác dụng lên từng lỗ: LK3 ở giữa chịu đủ tải; LK2/LK4 chịu 0,9; LK1/LK5 ở mép chịu 0,75.
- Áp lực nước thặng dư tiêu tán theo hằng số thời gian 20 + 2,2·z ngày, nên càng sâu càng chậm.
- Lún cố kết cuối cùng của lỗ LK3 là 88 mm.
- Ngưỡng piezometer = thủy tĩnh khi mực nước ngầm cao nhất + 45 / 65 / 85 % áp lực thặng dư lớn nhất. Trong lúc đắp, các lỗ giữa vượt vàng/cam; đến 12/2026 đã về dưới vàng.
- Ngưỡng lún: 100 / 120 / 140 mm.
- Sự cố cài sẵn: `LK4-PZ16` đứt dây ngày 50–52 (20–22/10/2026), không có số.

**Dựng trên VPS** (Claude làm, sau khi chủ dự án đồng ý triển khai):
1. Build image `gia-lap-mau`, đặt `MAU_TAG`.
2. Chạy:
   ```bash
   docker compose --profile mau up -d mau-may-thu-thap mau-thiet-bi mau-lk-thiet-bi
   ```
3. Tạo dự án ngay trên VPS, không cần đăng nhập:
   ```bash
   docker run --rm aitomonitoring/gia-lap-mau:$MAU_TAG /app/gia-lap/aito-gia-lap.dll xuat-du-an-lo-khoan \
     | docker exec -i -e AITO_LY_DO="Dự án mẫu 5 lỗ khoan" <container api> dotnet AitoGSM.Api.dll nhap-du-an -
   ```
   Trong vòng 30 giây, máy thu thập nhận thêm 2 DCT20S. Bộ giả lập gửi khoảng 2 200 mốc lịch sử (mất chừng 20 phút), sau đó đo mỗi giờ tròn.
4. Theo dõi:
   ```bash
   docker logs --tail 30 aitomonitoring-kiem-thu-mau-lk-thiet-bi-1
   ```
   Làm lại từ đầu: đưa dự án `MAU-LO-KHOAN` vào Thùng rác rồi xóa volume `mau-lk-thiet-bi`. **Không** xóa volume `mau-may-thu-thap`, vì máy thu thập đó dùng chung với Thác Bạc.

---

# Bộ giả lập ĐẬP ĐẤT 150 cảm biến dây rung (chủ dự án duyệt 20/12/2026)

Thiết kế đầy đủ: `tai-lieu/gia-lap-dap-dat/THIET-KE.md`. Công trình, tọa độ và địa chất là **giả định**; số liệu do bộ giả lập tạo ra.

| Thành phần | Bố trí |
|---|---|
| Công trình | Đập đất lõi sét dài 600 m, cao 32 m; cống lấy nước K0+120; tràn xả lũ vai phải (ngưỡng +42) |
| Cảm biến | 150 đầu đo dây rung = 139 điểm đo = 153 kênh, đủ 20 / 28 thuật ngữ «Dữ liệu đo» |
| Datalogger | 11 Huasi DCT20S `MAUDDDCT200001…11` (DL-01…DL-11), giao thức như bản 4G, đo mỗi 5 phút |
| Bản vẽ | TMB-01 (VN-2000 / TM-3 107°45′, EPSG:5899), MCD-T1, MC-1…MC-5; tuyến quan trắc T1 = tim đập |
| Đường số liệu | DCT20S ảo → máy thu thập GIA-LAP-DEMO (cổng 5021, dùng chung với các dự án mẫu khác) → API |
| Lịch sử | từ 20/11/2026: lũ 25–28/11, đỉnh +44,0. Sau đó chạy mãi |

**Sự kiện cài sẵn:**
- MC4-DBH02 đứt dây 5–7/12.
- GN-05 kẹt số 10–12/12.
- Chạy thật:
  - MC3-PZ05 vượt ngưỡng vàng mỗi thứ Ba 10–13 giờ;
  - DL-07 mất 4G Chủ nhật đầu tháng 02–06 giờ rồi gửi bù;
  - Q-03 tăng 1 %/ngày.

**Dựng trên VPS.** Claude làm, sau khi chủ dự án đồng ý triển khai.
1. Triển khai bản API có `nhap-du-an` mở rộng. Build image `gia-lap-mau`, đặt `MAU_TAG`.
2. Chạy:
   ```bash
   docker compose --profile mau up -d mau-may-thu-thap mau-dd-thiet-bi
   ```
3. Tạo dự án ngay trên VPS. Lệnh tạo dự án, 7 bản vẽ, tuyến T1, vị trí cảm biến trên mặt cắt, vai trò mực nước và tài khoản xem cho khách:
   ```bash
   docker run --rm aitomonitoring/gia-lap-mau:$MAU_TAG /app/gia-lap/aito-gia-lap.dll xuat-du-an-dap-dat      | docker exec -i -e AITO_LY_DO="Bộ giả lập đập đất 150 VW" <container api> dotnet AitoGSM.Api.dll nhap-du-an -
   ```
   - Đổi email khách bằng `--email-khach <email>`; không tạo tài khoản khách thì thêm `--khong-khach`.
   - **Mật khẩu tạm chỉ in một lần.** Ghi lại ngay.
4. Trong vòng 30 giây, máy thu thập nhận thêm 11 DCT20S. Bộ giả lập gửi khoảng 8 640 mốc lịch sử mỗi bộ (mất chừng 75 phút), rồi đo mỗi 5 phút.
5. Kiểm tra đáp án, chạy từ máy quản trị sau khi nạp xong:
   ```powershell
   dotnet run --project src\CongCu\AitoGSM.GiaLap -c Release -- kiem-tra-dap-dat
   ```
   Lệnh kiểm tra các mục sau:
   - Đủ mốc 5 phút.
   - Khoảng đứt dây phải thiếu đúng.
   - Hz đúng từng mốc.
   - Giá trị kỹ thuật bằng công thức hãng (chuỗi nghiêng cộng dồn).
   - Giá trị gần giá trị chọn trước.
   - Lũ làm áp lực đẩy nổi dưới ngưỡng tràn vượt ngưỡng vàng.

**Theo dõi:**
```bash
docker logs --tail 30 aitomonitoring-kiem-thu-mau-dd-thiet-bi-1
```

**Làm lại từ đầu:** đưa dự án `GIALAP-DAP-DAT` vào Thùng rác, rồi xóa volume `mau-dd-thiet-bi`. **Không** xóa volume `mau-may-thu-thap`, vì đó là máy thu thập dùng chung.

---

# Thử tải 1000 cảm biến (QM-15)

Lệnh `thu-tai-dang-ky`, `xuat-du-an-thu-tai` và `thu-tai --che-do thuong-xuyen|gui-bu|lich-su` đóng vai máy thu thập ảo `THU-TAI-GIALAP`, gửi số liệu của 1000 cảm biến / 100 gateway qua đường tiếp nhận chính thức rồi đo tốc độ, 429, độ trễ và thời gian truy vấn. Chỉ dùng cho dự án mã `GIALAP…`. Đích mặc định `http://localhost:8080`; máy chủ `*.aitogy.vn` bị chặn trừ khi chủ dự án cho phép từng lần (`--cho-phep-may-chu-that`). Hướng dẫn đầy đủ: `tai-lieu/quy-mo/QM-15-THU-TAI.md`.
