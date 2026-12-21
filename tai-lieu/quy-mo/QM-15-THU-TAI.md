# QM-15 – Bộ thử tải 1000 cảm biến

Mã mục: **QM-15** (lộ trình sửa lỗi quy mô 1000 cảm biến, chủ dự án duyệt «làm ngay» 21/12/2026).
Công cụ: `aito-gia-lap` (dự án `src/CongCu/AitoGSM.GiaLap`), các lệnh `thu-tai-dang-ky`, `xuat-du-an-thu-tai`, `thu-tai`.

> **CẤM chạy thử tải vào máy chủ thật** (`monitoring.aitogy.vn` hoặc mọi tên miền `*.aitogy.vn`) và vào broker MQTT đang chạy.
> Công cụ tự từ chối các địa chỉ này. Chỉ khi **chủ dự án cho phép rõ ràng cho từng lần chạy** mới được thêm cờ `--cho-phep-may-chu-that`.
> Cho phép lần trước không có giá trị cho lần sau. Không dùng gateway M100-DFCA9D8C hay topic MQTT thật. Thử tải không đi qua MQTT.

## 1. Bộ thử tải làm gì

Công cụ đóng vai **một máy thu thập ảo** tên `THU-TAI-GIALAP`. Máy này phục vụ **G gateway Huasi DCT20S ảo** (mặc định 100 gateway, serial `GLTT0000000001` …) với **N cảm biến dây rung** (mặc định 1000, tên `TT-0001` … `TT-1000`, chia đều 10 cảm biến cho mỗi gateway).

Số liệu đi qua **đường tiếp nhận chính thức**, giống máy thu thập thật:

```
aito-gia-lap thu-tai ──GET /api/v1/edge/configuration (khóa máy)──▶ AitoGSM API
                     ──POST /api/v1/ingestion/batches (lô canonical v1)──▶ sổ mẫu + outbox ──▶ ClickHouse raw_reading
                                                                          ──▶ tính kỹ thuật (kPa) ──▶ cảnh báo
```

- **Mỗi cảm biến có 3 kênh.** Hai kênh thô do bộ thử tải gửi: tần số (Hz) và nhiệt độ (°C). Kênh thứ ba là giá trị kỹ thuật (áp lực, kPa), do máy chủ tự tính bằng công thức Geokon 4500S tuyến tính.
- **Giá trị là xác định.** Mỗi giá trị chỉ phụ thuộc vào cảm biến và thời điểm. Mã mẫu có dạng `TT-0001-F@20261221T080000Z`, mã lô cũng xác định. Vì vậy gửi lại một lô thì máy chủ trả «đã nhận» và không ghi trùng.
- **Cảm biến cảnh báo.** Cứ 100 cảm biến có một cảm biến cảnh báo, gồm `TT-0050`, `TT-0150` … Các cảm biến này có ngưỡng MẪU 30 / 40 / 50 kPa, không phải ngưỡng thiết kế. Mỗi giờ, từ phút 20 đến phút 24 theo giờ Việt Nam, áp lực của chúng lên 62 kPa, vượt ngưỡng đỏ. Ngoài khoảng đó áp lực khoảng 3–17 kPa. Cảm biến thường không bao giờ chạm ngưỡng vàng.
- **Chỉ chạy cho dự án mã `GIALAP…`.** Mọi nguồn thuộc dự án khác trên cùng máy thu thập đều bị bỏ qua và in ra màn hình.
- **429 – máy chủ báo gửi quá dày.** Công cụ chờ đúng thời gian `Retry-After` rồi gửi lại chính lô đó.
- **503 – máy chủ tạm không nhận.** Công cụ chờ 5 giây rồi gửi lại.
- **Lỗi 4xx khác.** Lỗi được ghi vào báo cáo, công cụ không gửi lại lô đó.

## 2. Dựng môi trường thử

Có thể chọn một trong hai cách dưới đây. **Không** dùng VPS `monitoring.aitogy.vn`.

**Cách A – bản sao compose kiểm thử trên máy riêng hoặc VPS thử riêng** (nên dùng, vì cấu hình giống thật nhất).
1. Chép `trien-khai/compose/compose.kiem-thu.yaml` vào thư mục mới, ví dụ `/opt/thu-tai/compose.yaml`. Tạo `.env` từ mẫu `trien-khai/mau-cau-hinh/kiem-thu.env.mau`, mật khẩu tự sinh và không đưa vào Git. Đổi `name:` của compose để không trùng tên với môi trường thật.
2. `docker compose up -d postgis clickhouse api thu-nhan`. Thử tải không cần nginx/mosquitto; API nghe tại `127.0.0.1:8080`.
3. Chạy bộ thử tải **trên chính máy đó**. Đích mặc định `http://localhost:8080` dùng được ngay.
4. Nên ghi lại cấu hình máy (CPU, RAM, ổ đĩa), `mem_limit` của từng dịch vụ và commit đang chạy. Kết quả chỉ so sánh được khi cùng cấu hình.

**Cách B – chạy API từ mã nguồn** (dùng khi phát triển). Cách này cần PostgreSQL/PostGIS và ClickHouse cục bộ, đã cấu hình `ConnectionStrings__Postgres` và `ClickHouse__*`.
- `dotnet run --project src/MayChu/AitoGSM.Api -c Release`: API nghe tại `http://localhost:5161`.
- Chạy thêm tiến trình thu nhận nếu đặt `Acquisition:Mode=Api`.
- Khi chạy bộ thử tải, thêm `--may-chu http://localhost:5161` hoặc đặt `AITO_THU_TAI_MAY_CHU`.

**Giới hạn tốc độ.** `RateLimit:IngestionPerMinute` mặc định là 600 yêu cầu/phút cho **mỗi khóa máy**. Cả 100 gateway ảo dùng chung khóa của máy `THU-TAI-GIALAP`.
- Kịch bản thường xuyên 1 phút chỉ cần khoảng 100 yêu cầu/phút.
- Khi nạp lịch sử, đặt `--toc-do 8` (lô/giây) để không vượt giới hạn. Nếu muốn đo chính đường 429, để trống `--toc-do`.
- Nếu thay đổi giới hạn trong môi trường thử, phải ghi lại giá trị đã dùng trong bảng kết quả.

## 3. Chuẩn bị dự án thử tải (một lần)

Gõ lệnh từ thư mục gốc kho mã. `GL` là viết tắt của `dotnet run --project src/CongCu/AitoGSM.GiaLap -c Release --`.

```bash
# 1) đăng ký máy thu thập ảo – khóa máy tự sinh, lưu tại %USERPROFILE%/aito-gia-lap/thu-tai/khoa-may.txt (bí mật, KHÔNG đưa vào Git)
GL thu-tai-dang-ky

# 2) gói nhập dự án GIALAP-THU-TAI (1000 cảm biến / 100 gateway / 1 phút; hiệu lực từ 400 ngày trước để nạp được 1 năm)
GL xuat-du-an-thu-tai --cam-bien 1000 --gateway 100 --chu-ky 1 > goi-thu-tai.json

# 3) nhập trên máy chủ thử (cùng đường lưu với trình thiết lập; dự án đã có thì lệnh không làm gì)
docker compose run --rm -T -e AITO_LY_DO="QM-15 thử tải" api nhap-du-an - < goi-thu-tai.json

# 4) kiểm tra máy ảo đã được gán: lệnh in số nguồn tín hiệu
GL thu-tai-dang-ky
```

- **Đo độ trễ và đối chiếu.** Phần này cần đăng nhập tài khoản quản trị của **máy chủ thử**. Lệnh hỏi mật khẩu và mã xác thực khi chạy; email có thể đặt sẵn bằng `AITO_GIA_LAP_EMAIL`. Thêm `--khong-dang-nhap` nếu chỉ đo tốc độ gửi.
- **Ước lượng trước khi chạy.** Thêm `--chay-kho` vào bất kỳ lệnh `thu-tai` nào: công cụ chỉ in số mốc, số giá trị và số lô, không gửi gì.

## 4. Các kịch bản

| # | Kịch bản | Lệnh | Đo |
|---|---|---|---|
| K1 | **Thường xuyên 1 phút** – 1000 cảm biến, 100 gateway, chạy 2 giờ | `GL thu-tai --che-do thuong-xuyen --chu-ky 1 --gio 2` | tốc độ, 429/lỗi, trễ đo → API, trễ đo → cảnh báo, cảnh báo nhầm |
| K1b | Thường xuyên 5 / 10 phút | `… --chu-ky 5` hoặc `--chu-ky 10` | như K1 |
| K2 | **Gửi bù 10 giờ × 100 gateway** – mọi gateway «kết nối lại» cùng lúc, mỗi gateway gửi tuần tự theo thời gian (cũ trước) | `GL thu-tai --che-do gui-bu --gio-bu 10 --chu-ky 1` | thời gian gửi xong, **thời gian máy chủ xử lý xong**, 429, không mất mẫu |
| K3 | **Nạp 1 năm lịch sử** rồi đo mở đồ thị / Bản đồ / Tổng quan | `GL thu-tai --che-do lich-su --chu-ky 10 --toc-do 8` | tốc độ ghi, thời gian truy vấn API dài hạn; đo tay trên trình duyệt |

**Gửi bù (K2).**
- Khoảng mặc định là 10 giờ, kết thúc tại mốc hiện tại.
- Dùng `--den 2026-12-21T06:00` để chọn khoảng chưa có số liệu, nếu không phần trùng sẽ được máy chủ báo «trùng».
- Thời điểm «xử lý xong» là lúc mọi chuỗi mẫu (`--mau-do-tre`, mặc định 5) đã có đủ số mốc trong khoảng khi hỏi qua API.

**Nạp lịch sử (K3).**
- Khoảng mặc định là 365 ngày, kết thúc tại hiện tại; đổi bằng `--tu` / `--den`.
- Theo mặc định công cụ bỏ các cảm biến cảnh báo, để tránh tạo hàng chục nghìn hồ sơ cảnh báo. Thêm `--gom-canh-bao` nếu muốn gồm cả chúng.
- Khối lượng ở chu kỳ 10 phút là khoảng 156 triệu giá trị thô, xem bằng `--chay-kho`. Chu kỳ 1 phút trong 1 năm gấp 10 lần, chỉ chạy khi máy thử đủ đĩa.
- Sau khi nạp xong, công cụ tự đo thời gian API của: danh sách phép đo, đồ thị 1 năm cho 1 cảm biến, 10 cảm biến, 10 cảm biến theo ngày, Tổng quan dự án, trạng thái cảnh báo, Tổng quan chung.
- Thời gian **hiển thị trên trình duyệt** phải đo tay. Mở công cụ phát triển (F12 › Network), tải lại trang, ghi thời gian đến khi trang vẽ xong. Đo các màn: Dữ liệu (đồ thị 1 năm, 10 cảm biến), Bản đồ (1000 điểm), Tổng quan.

**Tham số chung.**

| Tham số | Ý nghĩa |
|---|---|
| `--cam-bien` | Số cảm biến, mặc định 1000. Chỉ gửi cho TT-0001 … TT-N có trong dự án. |
| `--gateway` | Số gateway, mặc định 100. |
| `--chu-ky` | Chu kỳ đo, 1 / 5 / 10 / 15 / 30 / 60 phút. |
| `--song-song` | Số gateway gửi đồng thời. Mặc định: mọi gateway ở chế độ thường xuyên và gửi bù, 8 gateway khi nạp lịch sử. |
| `--lo-toi-da` | Số giá trị tối đa mỗi lô, mặc định 5000, tối đa 10 000. |
| `--lech-giay` | Gateway gửi lệch ngẫu nhiên sau mốc đo trong khoảng này, mặc định 5 giây. |
| `--toc-do` | Giới hạn số lô/giây cho toàn bộ công cụ. |
| `--cho-toi-da` | Số phút tối đa chờ máy chủ xử lý xong, mặc định 60. |
| `--thu-muc` | Thư mục lưu khóa máy và báo cáo. |

**Kết quả mỗi lần chạy** nằm ở `%USERPROFILE%/aito-gia-lap/thu-tai/lan-<ngày-giờ>-<chế độ>/`, gồm:
- `bao-cao.md`: bảng chỉ tiêu;
- `bao-cao.csv`: cột `chi_tieu,gia_tri`;
- `nhat-ky.txt`: nhật ký chạy.

**Ý nghĩa các chỉ tiêu trong báo cáo.**

| Chỉ tiêu | Ý nghĩa |
|---|---|
| `toc_do_mau_moi_giay`, `toc_do_lo_moi_giay` | Tốc độ gửi. |
| `so_429`, `ty_le_429_phan_tram` | Số lần và tỷ lệ máy chủ báo gửi quá dày. |
| `so_loi`, `ty_le_loi_phan_tram` | Mã khác 2xx/429, hoặc lỗi mạng. |
| `so_mau_may_chu_nhan_moi`, `so_mau_trung_da_co`, `so_mau_bi_tu_choi` | Đọc từ biên nhận lô. |
| `thoi_gian_lo_ms_p50/p95/max` | Thời gian một yêu cầu gửi lô. |
| `tre_gui-xong-moc_*` | Từ mốc đo đến lúc cả 100 gateway gửi xong mốc đó. |
| `tre_do-api_*` | Từ mốc đo đến lúc giá trị đọc được qua `GET /data/readings`. Đo trên N chuỗi mẫu rải đều các gateway. |
| `tre_do-canh-bao_*` | `DetectedAt − OpenedAt` của hồ sơ cảnh báo các cảm biến TT-xx50, trong đó `OpenedAt` là thời điểm đo của giá trị vượt ngưỡng. |
| `canh_bao_nham` | Số cảnh báo ở cảm biến thường. Phải bằng 0. |
| `gui_xong_giay`, `xu_ly_xong_giay`, `doi_chieu_mau` | Chỉ có ở gửi bù và lịch sử. |
| `truy_van_*_ms` | Chỉ có ở lịch sử. |

## 5. Chỉ tiêu đạt đề xuất

Các chỉ tiêu dưới đây chỉ là **đề xuất**. Chủ dự án chốt sau lần đo đầu tiên.

| Mã | Chỉ tiêu | Đạt khi |
|---|---|---|
| C1 | Trễ đo → cảnh báo (K1) | p95 `tre_do-canh-bao` **< 1 chu kỳ đo** (1 phút với K1) |
| C2 | Trễ đo → có trong API (K1) | p95 `tre_do-api` < 1 chu kỳ đo |
| C3 | Thường xuyên không quá tải | `so_loi` = 0; `ty_le_429_phan_tram` = 0 ở chu kỳ 1 phút |
| C4 | Gửi bù 10 giờ × 100 gateway (K2) | `xu_ly_xong_giay` **< 1800** (30 phút), `doi_chieu_mau` ĐẠT |
| C5 | Không mất mẫu | Số đã gửi = số trong kho cho mọi chuỗi mẫu (`doi_chieu_mau` ĐẠT), `so_mau_bi_tu_choi` = 0 |
| C6 | Mở đồ thị 1 năm (K3) | `truy_van_do_thi_1_nam_10_cam_bien_ms` **< 3000**, và trên trình duyệt < 3 s |
| C7 | Bản đồ / Tổng quan với 1000 điểm (K3) | `truy_van_tong_quan_du_an_ms` < 2000; trên trình duyệt < 3 s |
| C8 | Không cảnh báo nhầm | `canh_bao_nham` = 0 |

## 6. Mẫu bảng ghi kết quả (trước / sau khi gộp các PR QM-xx)

Ghi một dòng cho mỗi lần chạy. Ghi đủ commit, cấu hình máy thử và giới hạn tốc độ đã dùng. Chỉ so sánh các dòng cùng cấu hình.

| Ngày | Commit | Các PR QM đã gộp | Máy thử (CPU/RAM/đĩa) | Kịch bản | Chu kỳ | Tốc độ (giá trị/s) | 429 % | Lỗi % | Trễ API p95 (s) | Trễ cảnh báo p95 (s) | Gửi bù xử lý xong (s) | Đồ thị 1 năm 10 CB (ms) | Tổng quan (ms) | Mất mẫu | Cảnh báo nhầm | Đạt C1–C8 | Người chạy |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| | (trước QM) | – | | K1 | 1' | | | | | | – | – | – | | | | |
| | (trước QM) | – | | K2 | 1' | | | | – | – | | – | – | | | | |
| | (trước QM) | – | | K3 | 10' | | | | – | – | – | | | | | | |
| | (sau QM) | QM-01…QM-xx | | K1 | 1' | | | | | | – | – | – | | | | |
| | (sau QM) | QM-01…QM-xx | | K2 | 1' | | | | – | – | | – | – | | | | |
| | (sau QM) | QM-01…QM-xx | | K3 | 10' | | | | – | – | – | | | | | | |

## 7. Dọn sau khi thử

- Đưa dự án `GIALAP-THU-TAI` vào Thùng rác trên máy chủ thử.
- Hoặc xóa luôn bản sao môi trường thử (cách A).
- Có thể xóa thư mục `%USERPROFILE%/aito-gia-lap/thu-tai`. Khóa máy cũ sẽ hết dùng được khi dự án bị xóa.

**Không áp dụng cách dọn này cho máy chủ thật.** Số liệu đo gốc không được xóa (C1). Trên máy chủ thật, thử tải chỉ được chạy khi đã có sự cho phép theo mục đầu tài liệu.
