# AitoGSM – Kiến trúc tổng thể R01 (khung cố định, tầm nhìn 20 năm)

> Chủ dự án chốt 15/12/2026: «Đồng ý và bổ sung kiến trúc 5 tầng 7 nguyên tắc», «làm ngay cùng một đợt: thêm CSV, 3D bản sao số».
> Tài liệu này là KHUNG CỐ ĐỊNH: mọi tính năng về sau phải đặt được vào một tầng dưới đây. Đổi khung = phát hành R02 có phê duyệt.

## 1. Mục tiêu

AitoGSM là **máy chủ quan trắc**: có địa chỉ, cổng và API để thiết bị hiện trường gửi dữ liệu về; lưu dữ liệu gốc vĩnh viễn;
tính toán, cảnh báo; hiển thị cho khách hàng **liên tục** (trang đang mở tự cập nhật, nhấn F5 luôn có số hiện thời) và **mượt**.

Chỉ tiêu:

| Chỉ tiêu | Hiện tại (15/12/2026) | Đích |
|---|---|---|
| Số liệu về máy chủ → hiện trên web | 30–45 s (quét định kỳ) + 30–60 s tải lại trang | ≤ 3 s, tự đẩy lên trang đang mở |
| Mở trang đầu (lần đầu / lần sau) | Bản đồ 1,2 MB JS | ≤ 1 s / tức thì (gói tải tách nhỏ, bộ đệm) |
| Biểu đồ 1 năm, 1 cảm biến | tính gộp lúc xem | ≤ 300 ms (tổng hợp tính sẵn) |
| Mất số liệu khi máy chủ/ClickHouse lỗi | không (outbox) | không |

## 2. Năm tầng (+ tầng thu nhận)

```
⑤ TRÌNH BÀY   Web nhẹ – mỗi mô-đun tải khi cần, cập nhật trực tiếp:
                Tổng quan · Bản đồ 2D ⇄ Đồ họa CAD ⇄ 3D bản sao số · Dữ liệu · Kết nối · Cài đặt · Tools · Dam Safe
④ PHỤC VỤ     API v1 có phiên bản · luồng sự kiện SSE · API mở theo chuẩn (OGC SensorThings) · xuất AGS / CSV / Excel
                · dịch vụ ô bản đồ, 3D Tiles, bản vẽ
③ HIỂN THỊ    Giá trị hiện thời (1 dòng / cảm biến) · tổng hợp phút / giờ / ngày tính sẵn        ─┐ dựng lại được
② XỬ LÝ       Theo sự kiện: kiểm tra → công thức → QA → cảnh báo → cập nhật ③ → phát sự kiện      ─┘ hoàn toàn từ ①
① KHO GỐC     BẤT BIẾN, giữ vĩnh viễn: gói tin nguyên bản · số đo thô (ClickHouse) · tệp gốc (CSV, IFC, DWG…)
                DANH MỤC (PostgreSQL): dự án, thiết bị, cảm biến, hệ số / zero có phiên bản, ngưỡng, nhật ký thay đổi
⓪ THU NHẬN    Mọi nguồn đổi về MỘT hợp đồng chuẩn (canonical-reading-batch v1):
                USR-M100 (MQTT TLS, máy chủ hỏi) · USR-M300 (Node-RED) · máy thu thập PC · datalogger tự gửi TCP
                · HTTP API · NHẬP TỆP CSV (tải lên, thư mục SFTP tự động, số đo tay, số liệu lịch sử)
```

### ⓪ Thu nhận
- Mỗi loại thiết bị là một **bộ chuyển đổi** (adapter) ra `canonical-reading-batch v1`. Thêm thiết bị = thêm bộ chuyển đổi, lõi không đổi.
- Chống trùng theo (nguồn, kênh, thời điểm) – sổ mẫu `ingest.sample_ledger`; ghi sổ + hàng đợi outbox **trong cùng một giao dịch**.
- **Nhập CSV** (mới): nhận diện định dạng (Campbell TOA5, CSV chung có cột thời gian, mẫu số đo tay AitoGSM), ánh xạ cột → kênh/cảm biến
  một lần rồi nhớ; xem trước – báo dòng lỗi – chỉ nhập phần đạt; tệp gốc giữ trong ① để truy nguồn. Thư mục SFTP: máy chủ quét theo lịch,
  tệp đã nhập chuyển sang thư mục «đã nhập». Số liệu lịch sử nhiều năm nhập theo lô, không làm chậm web (worker riêng).
- Chỉ đường truyền được chọn mới hiện trên web: M100, máy thu thập PC, M300, datalogger tự gửi TCP, nhập CSV. WECON ẩn (giữ mã).

### ① Kho gốc
- Không sửa, chỉ thêm. Đính chính hệ số/zero tạo **phiên bản kết quả mới**, bản cũ giữ nguyên, truy được nguồn.
- Giữ vĩnh viễn số đo thô + kết quả. Gói tin nguyên bản (byte thiết bị) giữ 1 năm trên VPS rồi chuyển vào bản sao lưu.
- Tệp gốc (CSV, IFC, DWG, ảnh) lưu theo mã băm SHA-256, không trùng.

### ② Xử lý theo sự kiện
- Chuông báo sự kiện: **PostgreSQL LISTEN/NOTIFY** (đi được giữa các tiến trình/container). Tiếp nhận xong → báo `raw`; ghi ClickHouse xong
  → báo `engineering`; tính xong → báo `alarm` + cập nhật ③ + phát sự kiện ra ④.
- Vòng quét định kỳ GIỮ LẠI làm lưới an toàn (chậm hơn), nên mất chuông không mất số.
- Worker tách được ra container riêng khi tải lớn (như Dam Safe, GeoConvert) mà không đổi mã.

### ③ Lớp hiển thị tính sẵn
- `latest_value`: mỗi cảm biến/giá trị một dòng (giá trị, đơn vị, thời điểm, chất lượng, mức cảnh báo). Tổng quan, Bản đồ, Đồ họa, 3D, F5 đọc bảng này.
- Tổng hợp phút/giờ/ngày (trung bình, nhỏ nhất, lớn nhất, số mẫu, giá trị đầu/cuối) bằng **materialized view ClickHouse** – tự cập nhật khi ghi.
- Dựng lại được toàn bộ từ ① (lệnh quản trị), nên an toàn khi đổi công thức.

### ④ Phục vụ
- API `/api/v1` giữ ổn định; thay đổi phá vỡ → `/api/v2` chạy song song.
- **SSE** `/api/v1/projects/{id}/stream`: sự kiện `value`, `alarm`, `device` (trực tuyến/mất kết nối); tự nối lại, gửi bù theo `Last-Event-ID`.
- API mở theo **OGC SensorThings** (giai đoạn E), xuất **AGS 4** (bảng quan trắc) + CSV/Excel.
- 3D: phục vụ **3D Tiles** (OGC) tự dựng trên VPS + địa hình (quantized-mesh) từ DEM sẵn có.

### ⑤ Trình bày
- Vỏ ứng dụng nhẹ; mô-đun nặng (bản đồ, CAD, 3D, camera, biểu đồ) **tải khi cần** và tải trước ở nền.
- Bộ đệm dữ liệu phía trình duyệt: chuyển trang tức thì, SSE cập nhật bộ đệm.
- Trang đầu: **Tổng quan nhẹ**.
- **Ba chế độ xem cùng một hệ tọa độ, chuyển qua lại giữ vùng + cảm biến đang chọn:**
  1. Bản đồ 2D (MapLibre – đang có).
  2. Đồ họa CAD 2D: nền DWG/DXF, PDF/ảnh nắn 2 điểm, sơ đồ tự dựng; mặt cắt (đập, lỗ khoan – lý trình/cao độ, đường mực nước từ áp kế);
     thao tác CAD (phóng, kéo, lớp, đo, bắt điểm, in tỷ lệ); vẽ thêm; kéo thả đặt cảm biến.
  3. **3D bản sao số** (CesiumJS – Apache 2.0, tự chủ, không Cesium ion): địa hình DEM + ảnh nền, BIM/IFC, DWG 3D; cảm biến đặt đúng cao độ
     (cả dưới đất trong lỗ khoan), màu theo ngưỡng, nhấp nháy khi vượt, bấm mở biểu đồ.
- **Quyền:** chỉ AITOGY tải bản vẽ/mô hình, đặt cảm biến, vẽ; khách hàng xem (số liệu trực tiếp, đo, in).

### Đường chuyển đổi mô hình 3D (trên VPS, mã nguồn mở)
| Nguồn | Đường xử lý | Kết quả |
|---|---|---|
| DEM – **chưa có trên VPS** (15/12/2026 kiểm: chỉ có bản đồ nền vector vn-lao.pmtiles) | bước 3D-2 (cần duyệt): tải Copernicus GLO-30 theo vùng dự án → lưới độ cao phục vụ CustomHeightmapTerrainProvider | địa hình 3D |
| IFC | IfcOpenShell → glTF (giữ thuộc tính phần tử) → 3D Tiles | mô hình BIM |
| DWG 3D | bộ đọc ODA sẵn có (GeoConvert) → lưới tam giác → glTF → 3D Tiles | khối 3D |
| Định vị | tọa độ VN-2000/VN-2000 địa phương ↔ WGS-84 (lõi GeoConvert, 7 tham số) | đặt đúng chỗ trên địa cầu |

## 3. Bảy nguyên tắc (bất biến)

1. **Dữ liệu gốc là tài sản vĩnh viễn** – không sửa, chỉ thêm; mọi thứ khác tính lại được.
2. **Một cổng vào chuẩn** – mọi thiết bị/tệp đổi về một hợp đồng; thiết bị đổi, lõi không đổi.
3. **Chuẩn mở, không khóa hãng** – MQTT, OGC SensorThings, 3D Tiles, AGS, PostgreSQL, ClickHouse, CesiumJS, MapLibre.
4. **Một khối mã gọn, nhiều worker** – không chia microservices; cần mở rộng thì tách worker ra container.
5. **API có phiên bản** – v1 ổn định; thay đổi phá vỡ ra v2 song song.
6. **Một mã nguồn cho đám mây và công trường** – bản không Internet chạy y hệt (3D tự chủ, không phụ thuộc dịch vụ ngoài).
7. **Lớp hiển thị thay được** – 2D → CAD → 3D → (VR/AR sau này) chỉ thay tầng ⑤.

Bổ sung vận hành: sao lưu 3-2-1 (hằng ngày trên VPS + kéo về máy AITOGY + bản ngoài), diễn tập khôi phục định kỳ, nhật ký thay đổi
không xóa được, chứng chỉ TLS tự gia hạn, giám sát đĩa (đang 73 %).

## 4. Lộ trình đợt này (chủ dự án: «làm ngay cùng một đợt»)

| Bước | Nội dung | Thay đổi CSDL |
|---|---|---|
| A1 | Kho gốc: lưu gói tin nguyên bản, kho tệp gốc theo SHA-256 | có |
| A2 | Xử lý theo sự kiện (LISTEN/NOTIFY + vòng quét an toàn) | không |
| A3 | Bảng giá trị hiện thời | có |
| A4 | Tổng hợp phút/giờ/ngày – **HOÃN có điều kiện** (đo 15/12/2026 trên 1,08 tr số thô / 0,55 tr kết quả: gộp ngày 400 ngày 87 ms, giờ 48 ms, số thô 137 ms – dưới đích 300 ms). Kích hoạt khi truy vấn biểu đồ > 300 ms: bảng `engineering_current` ReplacingMergeTree(computed_at) theo (phép đo, thời điểm) nhận từ MV → MV AggregatingMergeTree giờ/ngày đọc từ bảng đó (không cộng trùng phiên bản tính lại) | (ClickHouse, khi kích hoạt) |
| A5 | SSE + bộ đệm phía trình duyệt | không |
| CSV | Nhập CSV: tải lên, mẫu số đo tay, TOA5, lịch sử, SFTP | có |
| 3D | CesiumJS + địa hình DEM + IFC + DWG 3D, cảm biến theo cao độ | có |
| B | USR-M100 + ADL-200A (MQTT TLS, máy chủ hỏi, tự dò) – thử thật với áp kế dây rung | không |
| C | Giao diện: menu mới, Tổng quan nhẹ, Kết nối, tách gói tải, ẩn WECON | không |
| D | Đồ họa CAD 2D + mặt cắt + vẽ thêm + kéo thả | có |
| E (sau) | OGC SensorThings, xuất AGS, nhập toàn đạc/GNSS tự động, AI bất thường, bản cài công trường | – |

Mỗi bước: commit riêng, kiểm thử tự động; thay đổi CSDL trên VPS → sao lưu trước + báo chủ dự án.

## 5. Tham chiếu so sánh (15/12/2026)

Bentley iTwin IoT / Vista Data Vision / Cesium, Worldsensing CMT Cloud, Trimble 4D Control, Maxwell MissionOS, GEOvis, Sixense Beyond;
chuẩn OGC SensorThings, 3D Tiles, AGS 3.1/4, DIGGS; ICOLD Bulletin 118 (quan trắc tự động), 158 (giám sát đập).
Kết luận: lõi dữ liệu AitoGSM (kho thô bất biến, kết quả có phiên bản, outbox) đã đúng chuẩn quốc tế; phần thiếu là lớp hiển thị tính sẵn,
cập nhật trực tiếp, bản vẽ/3D và cửa mở ra ngoài – đúng các bước A–E trên.
