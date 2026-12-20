# Thiết kế bộ số liệu giả lập – Đập đất 150 cảm biến dây rung (GIALAP-DAP-DAT)

Bản thiết kế: 20/12/2026. Trạng thái: **ĐÃ DUYỆT** (chủ dự án 20/12/2026: «đồng ý, có tài khoản cho khách»). Đã lập trình trên nhánh `feat/GL-DD-gia-lap-dap-dat`; các điều chỉnh khi lập trình ghi ở mục 11.

Công trình, tọa độ, địa chất và số liệu đều là **GIẢ ĐỊNH**. Số liệu do bộ giả lập tạo ra, không phải số liệu thật.

---

## 1. Tóm tắt

| Mục | Giá trị |
|---|---|
| Dự án | «Hồ chứa GIẢ LẬP – Đập đất 150 VW», mã `GIALAP-DAP-DAT` |
| Công trình | Đập đất có lõi sét, dài 600 m, cao lớn nhất 32 m, kèm cống lấy nước và tràn xả lũ |
| Cảm biến | **150 đầu đo dây rung**, gồm 139 điểm đo (chuỗi nghiêng và extensometer là một điểm nhiều đầu đo), 153 kênh |
| Datalogger | **11 Huasi DCT20S** (16 kênh), có 4G sẵn trong máy, tự gửi TCP về máy chủ |
| Chu kỳ đo | **5 phút**, đúng mốc :00, :05, :10… theo giờ Việt Nam |
| Đại lượng đo | **20 / 28** thuật ngữ «Dữ liệu đo», tức mọi đại lượng đo được bằng dây rung (xem mục 5) |
| Bản vẽ | 1 tổng mặt bằng (TMB-01), 1 mặt cắt dọc theo tim đập (MCD-T1), 5 mặt cắt ngang (MC-1 … MC-5) |
| Hiển thị | Bản đồ và Đồ họa **cùng lúc**: mặt bằng có hệ VN-2000, nên cảm biến tự khớp với Bản đồ. Trên mặt cắt, cảm biến đặt sẵn theo lý trình và cao độ |

---

## 2. Công trình giả định

### 2.1 Thông số chính

| Thông số | Giá trị |
|---|---|
| Cao trình đỉnh đập | +45,00 (tường chắn sóng +46,00), bề rộng đỉnh 8 m |
| MNDBT / MNLTK (P = 1 %) / MNC | +42,00 / +44,20 / +28,00 |
| Đáy lòng sông (K0+300) | +13,00, nên H<sub>max</sub> = 32 m |
| Mái thượng lưu | 1:3,0 từ +45 đến +32, cơ +32 rộng 4 m, rồi 1:3,5 xuống chân |
| Mái hạ lưu | 1:2,75 tới cơ +32; 1:3,0 tới cơ +22; 1:3,25 tới lăng trụ đá tiêu nước (đỉnh +18, rộng 5 m, mái 1:1,5) |
| Lõi sét | đỉnh +43,50, rộng đỉnh 4 m, mái lõi 1:0,4; chân khay cắm tới mặt đá |
| Nền | lòng sông có bồi tích dày 3–5 m trên đá phong hóa; hai vai là đá phong hóa |
| Cống lấy nước | cống hộp BTCT 2,0 × 2,0 m tại K0+120, đáy +27,00, dài khoảng 160 m; tháp van ở thượng lưu |
| Tràn xả lũ | ở vai phải, ngưỡng tự do +42,00, 3 khoang × 10 m, 2 trụ pin. Ngưỡng nằm trên tim đập kéo dài (K0+615 … K0+645), dốc nước dài 120 m, có bể tiêu năng |

### 2.2 Tuyến và tọa độ

- **Tuyến T1 = tim đập**, thẳng, đi từ vai trái K0+000 sang vai phải K0+650 (gồm cả tràn). Phương vị 60°, hạ lưu ở phía Đông Nam.
- Hệ tọa độ: **VN-2000 / TM-3 kinh tuyến trục 107°45′** (EPSG:5899, có trong danh mục máy chủ).
  - Điểm K0+000: X = 1 714 000,000, Y = 516 000,000 (giả định).
- Mỗi cảm biến khai theo 3 số: **lý trình**, **khoảng cách tới tim** (+ phía hạ lưu, − phía thượng lưu) và **cao độ**. Từ 3 số này, chương trình tính ra:
  - tọa độ VN-2000, dùng cho tổng mặt bằng;
  - kinh độ, vĩ độ WGS-84 cho Bản đồ, bằng **chính thư viện chuyển hệ của máy chủ**, nên Bản đồ và Đồ họa lệch nhau 0 m;
  - vị trí trên mặt cắt: mặt cắt ngang dùng (khoảng cách tới tim, cao độ); mặt cắt dọc dùng (lý trình, cao độ).

Mặt đất tự nhiên dọc tim đập (nội suy tuyến tính):

| Lý trình | 0 | 80 | 160 | 240 | 300 | 360 | 440 | 520 | 600 | 650 |
|---|---|---|---|---|---|---|---|---|---|---|
| Cao độ (m) | 45 | 36 | 24 | 15 | 13 | 15 | 24 | 36 | 45 | 47 |

### 2.3 Sơ đồ tổng mặt bằng (minh họa)

```
                    THƯỢNG LƯU (hồ, MNDBT +42,00)
        MNH-01/02 ● tháp van
                     \                                   T1 = tim đập (K0+000 → K0+650)
   VT ●●  K0+000 ════╪═══════╪═══════╪═══════╪═══════╪══════ K0+600 ══[TRÀN]══ VP ●●
         (vai trái) MC-1    MC-2    MC-3    MC-4    MC-5    (vai phải)  ║ dốc nước
                   K0+120  K0+200  K0+300  K0+400  K0+480               ║
                     ║cống                                              ▓ bể tiêu năng
          Q-01 ▽──────── rãnh tiêu chân đập ───Q-02▽──Q-03▽──Q-04▽
     GN-01..03 ○      ○ GN-04  ○ GN-05      ○ GN-06/07      ○ GN-08/09
                          MHL-01 ● (sông)   MHL-02 ● (cửa ra cống)
                    HẠ LƯU
```

---

## 3. Bộ bản vẽ (màn hình Đồ họa)

Bản vẽ do chương trình **sinh ra dưới dạng tệp DXF thật**, mở được bằng AutoCAD. Khi nhập, tệp đi qua **đúng bộ đổi DWG/DXF** mà nút «Thêm bản vẽ» trên web vẫn dùng.

| Mã | Nhóm | Nội dung | Tỷ lệ ngang/đứng | Cảm biến trên bản vẽ |
|---|---|---|---|---|
| TMB-01 | Tổng mặt bằng | Đường đồng mức 1 m, đỉnh đập, chân mái, cơ, lõi (nét đứt), cống, tràn, rãnh tiêu, sông, lưới tọa độ, mũi tên Bắc. Hệ EPSG:5899 | 1/1000 | **150 / 150**, tự đặt theo tọa độ |
| MCD-T1 | Mặt cắt dọc tuyến T1 | Mặt đất, mặt đá, đỉnh đập, lõi và chân khay, cống tại K0+120, ngưỡng tràn, MNDBT. Có vạch 5 mặt cắt ngang | 1/2000 / 1/500 | Cảm biến cách tim không quá 10 m, cùng hai vai: **38 đầu đo** |
| MC-1 | Mặt cắt ngang K0+120 | Mặt cắt đập và **cống dọc theo mặt cắt**, có tháp van | 1/500 / 1/250 | 21 + MNH-01/02 |
| MC-2 | Mặt cắt ngang K0+200 | Đập cao 25,5 m | 1/500 / 1/250 | 16 |
| MC-3 | Mặt cắt ngang K0+300 | **Mặt cắt chính** cao 32 m, có sông hạ lưu | 1/500 / 1/250 | 32 + MHL-01 |
| MC-4 | Mặt cắt ngang K0+400 | Đập cao 25,5 m | 1/500 / 1/250 | 16 |
| MC-5 | Mặt cắt ngang K0+480 | Đập cao 15 m | 1/500 / 1/250 | 10 |

- **Tuyến quan trắc T1** gắn với TMB-01. Mặt cắt ngang gắn T1 kèm lý trình, nên máy chủ **tự sinh đường cắt** trên TMB-01, kèm mũi tên hướng nhìn về hạ lưu.
- Lớp CAD: `DAP_DINH`, `DAP_MAI`, `LOI_SET`, `NEN_DA`, `DONG_MUC`, `CONG`, `TRAN`, `MUC_NUOC`, `LUOI`, `CHU`.

### Sơ đồ mặt cắt chính MC-3 (K0+300) – minh họa

```
 cao độ                       đỉnh +45 ▄▄▄▄
  +45                MNDBT ~~~~▲     /▓▓\    \                       (+ hạ lưu →)
  +40               ~~~~~~~~~ / ⊙PZ07 ⊙PZ08 ⊙PZ09 \
  +32          cơ ▬▬▬▬▬▬▬▬▬▬ /  ▓  ◆LS03      ▓  \▬▬▬▬ cơ +32  ║IN (4 đoạn)
  +28        ⊙PZ11         /  ▓⊙PZ04 ⊙PZ05 ⊙PZ06▓ \          ║
  +20       /             / ■EP ▓  ◆LS02  ■EP▓     \▬▬▬ cơ +22 ║
  +18  ⊙PZ10            / ⊙PZ01 ⊙PZ02 ⊙PZ03   ▓     ⊙DBH01 ⊙DBH02  ⊙DBH03  ⊙DBH04 [lăng trụ]
  +14  ◆LS04 ────◆LS05────────◆LS01─────◆LS06─────◆LS07 (lún ngang)         ●MHL-01 (sông)
  +13 ════════════ bồi tích ═══▓▓ chân khay ▓▓═══════════════════════════════════
  +10       ⊙TN01               ⊙TN02            ⊙TN03                         đá phong hóa
         −110        −40         0 (tim)          +40          +80          +150   (m)
```

---

## 4. Bố trí 150 đầu đo

Quy ước tên: `<khu vực>-<loại><số>`. Khu vực: MC1…MC5 (mặt cắt), CG (cống), TR (tràn), VT/VP (vai trái/vai phải). Riêng các cảm biến thủy văn và giếng đặt tên theo đại lượng: MNH, MHL, GN, Q.

Vị trí ghi theo dạng (khoảng cách tới tim m ; cao độ m). Lý trình là lý trình của mặt cắt nếu không ghi khác.

### 4.1 Mặt cắt chính MC-3 – K0+300 (32 đầu đo, DL-05 + DL-06)

| Mã | Đại lượng | Thiết bị | Vị trí |
|---|---|---|---|
| MC3-PZ01…03 | Áp lực nước lỗ rỗng (lõi, hàng dưới) | Geokon 4500S | (−7 ; +17), (0 ; +17), (+7 ; +17) |
| MC3-PZ04…06 | Áp lực nước lỗ rỗng (lõi, hàng giữa) | Geokon 4500S | (−7 ; +25), (0 ; +25), (+7 ; +25) |
| MC3-PZ07…09 | Áp lực nước lỗ rỗng (lõi, hàng trên) | Geokon 4500S | (−5 ; +33), (0 ; +33), (+5 ; +33) |
| MC3-PZ10…11 | Áp lực nước lỗ rỗng (vỏ thượng lưu, khi hạ nhanh mực nước) | Geokon 4500S | (−45 ; +18), (−30 ; +28) |
| MC3-DBH01…04 | Đường bão hòa (vỏ hạ lưu) | GINTEC XTP | (+20 ; +15), (+35 ; +15), (+55 ; +15), (+80 ; +15) |
| MC3-TN01…03 | Áp lực thấm qua nền đập | GINTEC XTP | (−20 ; +10), (0 ; +6) dưới chân khay, (+20 ; +10) |
| MC3-EP01…03 | Áp lực đất | Geokon 4800 | (0 ; +20), (0 ; +30), (+8 ; +20) mặt tiếp giáp lõi – tầng lọc |
| MC3-LS01…03 | Lún sâu (theo phương đứng, tại tim) | Geokon 4650 | (+2 ; +15), (+2 ; +27), (+2 ; +37) |
| MC3-LS04…07 | Lún sâu (tuyến ngang ở đáy đập) | Geokon 4650 | (−40 ; +14), (−15 ; +14), (+15 ; +14), (+40 ; +14) |
| MC3-IN (4 đoạn) | Chuyển vị nền đập (chuỗi nghiêng xuyên xuống nền) | Geokon 6300, chuỗi 4 đoạn | lỗ khoan tại cơ +32, cách tim +42. Đầu đo ở +29, +23, +17, +11 |

### 4.2 MC-2 (K0+200, DL-04) và MC-4 (K0+400, DL-07): mỗi mặt cắt 16 đầu đo, bố trí giống nhau

| Mã (n = 2 hoặc 4) | Đại lượng | Thiết bị | Vị trí |
|---|---|---|---|
| MCn-PZ01…04 | Áp lực nước lỗ rỗng (lõi) | Geokon 4500S | (−6 ; +23), (+6 ; +23), (−5 ; +33), (+5 ; +33) |
| MCn-DBH01…03 | Đường bão hòa | GINTEC XTP | (+20 ; +21), (+40 ; +21), (+60 ; +21) |
| MCn-TN01…02 | Áp lực thấm qua nền đập | GINTEC XTP | (−15 ; +17), (+15 ; +17) |
| MCn-EP01…02 | Áp lực đất | Geokon 4800 | (0 ; +25), (0 ; +35) |
| MCn-LS01…02 | Lún sâu | Geokon 4650 | (+2 ; +24), (+2 ; +34) |
| MCn-IN (3 đoạn) | Thiết bị đo nghiêng đa trục | Geokon 6300, chuỗi 3 đoạn | cơ +32, cách tim +42. Đầu đo ở +29, +23, +17 |

### 4.3 MC-1: K0+120, qua cống lấy nước (21 đầu đo, DL-02 + DL-03)

| Mã | Đại lượng | Thiết bị | Vị trí |
|---|---|---|---|
| MC1-DBH01…03 | Đường bão hòa | GINTEC XTP | (+12 ; +31), (+25 ; +31), (+38 ; +31) |
| MC1-PZ01…02 | Áp lực nước lỗ rỗng (lõi) | Geokon 4500S | (−4 ; +36), (+4 ; +36) |
| MC1-TN01 | Áp lực thấm qua nền đập | GINTEC XTP | (−10 ; +25) |
| MC1-LS01 | Lún sâu | Geokon 4650 | (+2 ; +38) |
| CG-EP01…03 | Áp lực đất lên nóc cống | Geokon 4800 | (−20 / 0 / +20 ; +29,8) |
| CG-SG01…03 | Ứng suất bê tông (bản nóc) | Geokon 4200 | (−20 / 0 / +20 ; +29,6) |
| CG-CT01…03 | Ứng suất cốt thép (bản đáy) | Geokon 4911 | (−20 / 0 / +20 ; +27,2) |
| CG-KN01…02 | Chuyển vị khe nhiệt (khe nối đốt cống) | Geokon 4400 | (−10 / +10 ; +28,4) |
| CG-NK01…03 | Nhiệt độ bê tông | Geokon 4700 | (−20 / 0 / +20 ; +28,4) |

### 4.4 MC-5: K0+480 (10 đầu đo, DL-08)

| Mã | Đại lượng | Thiết bị | Vị trí |
|---|---|---|---|
| MC5-DBH01…03 | Đường bão hòa | GINTEC XTP | (+12 ; +31), (+25 ; +31), (+38 ; +31) |
| MC5-PZ01…03 | Áp lực nước lỗ rỗng (lõi) | Geokon 4500S | (−4 ; +35), (+4 ; +35), (0 ; +41) |
| MC5-PZ04 | Áp lực nước lỗ rỗng (vỏ thượng lưu) | Geokon 4500S | (−25 ; +34) |
| MC5-TN01 | Áp lực thấm qua nền đập | GINTEC XTP | (0 ; +25) |
| MC5-LS01 | Lún sâu | Geokon 4650 | (+2 ; +38) |
| MC5-EP01 | Áp lực đất | Geokon 4800 | (0 ; +33) |

### 4.5 Hai vai đập (hiện trên MCD-T1 và TMB-01)

| Mã | Đại lượng | Thiết bị | Vị trí |
|---|---|---|---|
| VT-TV01…04 | Áp lực thấm qua vai đập | ACE 1510 | lỗ K0+020: +35 và +25; lỗ K0+060: +30 và +20 |
| VT-BD (3 điểm) | Biến dạng nền đá | Extensometer 3 điểm Geokon A-6 + 4450 | K0+040, khoan từ mặt nền. Neo ở độ sâu 10, 20, 30 m |
| VP-TV01…06 | Áp lực thấm qua vai đập | ACE 1510 | lỗ K0+540, K0+580 và lỗ sát tường tràn K0+610; mỗi lỗ 2 độ sâu |
| VP-BD (3 điểm) | Biến dạng nền đá | Extensometer 3 điểm Geokon A-6 + 4450 | K0+560, neo ở độ sâu 10, 20, 30 m |

### 4.6 Tràn xả lũ (22 đầu đo, 25 kênh, DL-10 + DL-11; hiện trên TMB-01 và Bản đồ)

| Mã | Đại lượng | Thiết bị | Vị trí |
|---|---|---|---|
| TR-AD01…04 | Áp lực đẩy nổi | Geokon 4500S | dưới ngưỡng tràn (2 điểm), dưới bản dốc nước (2 điểm) |
| TR-KN01…04 | Chuyển vị khe nhiệt | Geokon 4400 | khe ngưỡng – dốc nước (2), khe giữa dốc nước (2) |
| TR-NK01…03 | Nhiệt độ bê tông | ACE 1010 | trụ pin, ngưỡng, tường bên |
| TR-MD01…02 | Áp lực mạch động | Geokon 4500S | đáy bể tiêu năng |
| TR-NG01…03 | Đo góc nghiêng (2 trục, 2 kênh) | Geokon 6350 | tường hướng dòng trái, tường hướng dòng phải, trụ pin |
| TR-SG01…02 | Ứng suất bê tông | Geokon 4200 | chân 2 trụ pin |
| TR-CT01…02 | Ứng suất cốt thép | Geokon 4911 | chân tường hướng dòng |
| TR-EP01…02 | Áp lực đất sau tường | Geokon 4800 | đất đắp sau 2 tường hướng dòng |

### 4.7 Thủy văn, nước ngầm, lưu lượng thấm (TMB-01, Bản đồ; MNH trên MC-1, MHL-01 trên MC-3)

| Mã | Đại lượng | Thiết bị | Vị trí |
|---|---|---|---|
| MNH-01…02 | Mực nước hồ | Geokon 4500S trong giếng đo (2 cái dự phòng nhau) | tháp van K0+120, cách tim −120 m, đầu đo +26,5 |
| MHL-01 | Mực nước hạ lưu | Geokon 4500S | lòng sông K0+300, cách tim +150 m, đầu đo +11 |
| MHL-02 | Mực nước hạ lưu | Geokon 4500S | bể tiêu năng cửa ra cống, K0+120, cách tim +110 m |
| GN-01…09 | Mực nước ngầm | Geokon 4500S trong giếng | 3 giếng hạ lưu vai trái, 2 giếng chân đập K0+250/K0+350, 2 giếng gần MC-5, 2 giếng hạ lưu vai phải |
| Q-01…04 | Lưu lượng nước (thấm) | đập tràn chữ V 90° + cảm biến mực nước dây rung | rãnh tiêu chân đập tại K0+150, K0+250, K0+350, K0+450 |

### 4.8 Datalogger (11 Huasi DCT20S, 4G)

| Datalogger | Khu vực | Đầu đo | Kênh |
|---|---|---|---|
| DL-01 | Vai trái + thủy văn thượng lưu (VT-TV, VT-BD, GN-01…03, MNH) | 12 | 12 |
| DL-02 | MC-1 thân đập + cống phần 1 (CG-EP, CG-SG, CG-KN, CG-NK01) | 16 | 16 |
| DL-03 | Cống phần 2 (CG-CT, CG-NK02…03) + hạ lưu (MHL, Q-01…04, GN-04…05) | 13 | 13 |
| DL-04 | MC-2 | 16 | 16 |
| DL-05, DL-06 | MC-3 | 32 | 32 |
| DL-07 | MC-4 | 16 | 16 |
| DL-08 | MC-5 + GN-06…07 | 12 | 12 |
| DL-09 | Vai phải (VP-TV, VP-BD, GN-08…09) | 11 | 11 |
| DL-10 | Tràn: AD, KN, NK, MD | 13 | 13 |
| DL-11 | Tràn: NG (2 trục), SG, CT, EP | 9 | 12 |
| **Tổng** | | **150** | **153** (còn trống 23 kênh) |

---

## 5. Đủ các đại lượng đo

| Thuật ngữ «Dữ liệu đo» | Số đầu đo | Thuật ngữ | Số đầu đo |
|---|---|---|---|
| Mực nước hồ | 2 | Ứng suất bê tông | 5 |
| Mực nước hạ lưu | 2 | Ứng suất cốt thép | 5 |
| Mực nước ngầm | 9 | Áp lực mạch động | 2 |
| Đường bão hòa | 16 | Áp lực đất | 13 |
| Áp lực thấm qua vai đập | 10 | Lún sâu | 13 |
| Áp lực thấm qua nền đập | 9 | Nhiệt độ bê tông | 6 |
| Áp lực nước lỗ rỗng | 25 | Thiết bị đo nghiêng đa trục | 6 |
| Áp lực đẩy nổi | 4 | Đo góc nghiêng | 3 |
| Lưu lượng nước | 4 | Biến dạng nền đá | 6 |
| Chuyển vị khe nhiệt | 6 | Chuyển vị nền đập | 4 |
| | | **Tổng** | **150** |

**Không đưa vào**, vì không đo bằng cảm biến dây rung (đúng yêu cầu «toàn bộ dây rung»): Lượng mưa, Khoảng cách, Áp suất, Lưu lượng (Analog), Đo góc nghiêng (Analog), Inclinometer (Analog), GNSS, Total Station.

---

## 6. Mô hình số liệu

Bộ giả lập chọn trước **giá trị kỹ thuật thật** cho mỗi lần đo, rồi tính ngược ra **tần số (Hz, làm tròn 0,1) và nhiệt độ (°C, làm tròn 0,01)** theo công thức của từng hãng. Thiết bị ảo chỉ gửi Hz và °C, giống như các dự án mẫu trước. Máy chủ tự tính lại giá trị kỹ thuật.

| Nhóm | Diễn biến |
|---|---|
| Mực nước hồ | 20/11 khoảng +41,2. **Lũ 25–28/11** lên đỉnh +44,0, nước tràn qua ngưỡng. Sau lũ rút về +42,0 rồi hạ dần khoảng 3 cm/ngày (đầu mùa khô). MNH-01 và MNH-02 lệch nhau không quá 2 cm |
| Mực nước hạ lưu | Nền +13,5. Lên theo lưu lượng xả tràn, đỉnh khoảng +16 trong lũ |
| Áp lực nước lỗ rỗng, đường bão hòa, thấm nền, thấm vai | Cột nước nội suy giữa mực nước hồ và mực nước hạ lưu theo vị trí (đường bão hòa hạ dần qua lõi), cộng phần trễ: vỏ thượng lưu 1–2 ngày, lõi 5–15 ngày, nền và vai 3–6 ngày. Thêm dao động mùa và nhiễu nhỏ |
| Áp lực đẩy nổi, áp lực mạch động | Theo mực nước trên ngưỡng tràn. Chỉ tăng rõ khi nước tràn qua (đợt lũ). Áp lực mạch động đo 5 phút một lần nên chỉ cho **giá trị trung bình** |
| Mực nước ngầm | Theo mùa, cộng phần nhỏ theo mực nước hồ (trễ 7 ngày) |
| Lưu lượng thấm Q | Tăng theo cột nước hồ: 0,5–3 l/s mỗi đập tràn đo |
| Áp lực đất | γh của lớp đất phía trên, tăng nhẹ theo thời gian (cố kết), dao động nhỏ theo mực nước hồ |
| Lún sâu | Lún cố kết dạng log theo thời gian: vài mm/tháng ở MC-3, ít hơn ở mặt cắt thấp |
| Chuỗi nghiêng (IN) | Chuyển vị cộng dồn về hạ lưu, tăng chậm khoảng 0,1 mm/tháng, nhích thêm trong lũ |
| Biến dạng nền đá (MPBX) | Nén rất nhỏ, khoảng 0,01–0,05 mm, ổn định |
| Bê tông (ứng suất, cốt thép, khe nhiệt, nhiệt độ, góc nghiêng) | Theo nhiệt độ ngày và đêm (tràn ± 3 °C, trong cống ± 0,5 °C) và theo mùa: khe mở khi lạnh; ứng suất, cốt thép và góc nghiêng thay đổi theo nhiệt và mực nước |

---

## 7. Kịch bản sự kiện (để thử cảnh báo)

| Thời điểm | Sự kiện | Hệ thống phải |
|---|---|---|
| Lịch sử, lũ 25–28/11 | DBH ở MC-3 và TR-AD vượt ngưỡng vàng, TR-AD01 lên cam | Lưu đúng số liệu lịch sử. Số gửi bù cho quá khứ **không** bật cảnh báo (đúng quy tắc hiện hành) |
| Lịch sử, 5–7/12 | MC4-DBH02 đứt dây (không có số) | Mất số đúng khoảng; không có giá trị giả |
| Lịch sử, 10–12/12 | GN-05 kẹt số (giá trị không đổi) | Có số, giá trị phẳng (để thử phát hiện kẹt số) |
| Chạy thật, mỗi thứ Ba 10–13 giờ | MC3-PZ05 vượt ngưỡng vàng | Bật cảnh báo vàng rồi tự tắt |
| Chạy thật, Chủ nhật đầu tháng 02–06 giờ | DL-07 (MC-4) mất 4G | Thiết bị gửi bù khi có lại: không mất số, không trùng số |
| Chạy thật, liên tục | Q-03 tăng dần 1 %/ngày. Vì mực nước hồ hạ dần nên lên vàng sau khoảng 2–3 tuần | Thử cảnh báo theo xu thế thấm tăng |

Ngưỡng vàng / cam / đỏ của từng cảm biến lấy theo giá trị lớn nhất mà mô hình cho ở MNLTK, nhân 1,10 / 1,25 / 1,40, rồi làm tròn. Chương trình in ra bảng ngưỡng để kỹ sư xem lại.

---

## 8. Cách đưa lên hệ thống (theo khuôn các dự án mẫu trước)

```
[VPS] 11 DCT20S ảo (container mau-dd-thiet-bi) ──TCP, đúng giao thức DCT20S qua 4G──▶ máy thu thập GIA-LAP-DEMO (cổng 5021, dùng chung) ──▶ API
[VPS] aito-gia-lap xuat-du-an-dap-dat  |  AitoGSM.Api nhap-du-an -   → dự án + 11 datalogger + 139 điểm đo + 7 bản vẽ + tuyến T1 + vị trí trên mặt cắt
```

Phần cần lập trình, làm trên một nhánh và một PR (`feat/GL-DD-gia-lap-dap-dat`), mỗi phần một commit:

1. **Mô hình** `DapDatModel.cs` trong bộ giả lập: 150 đầu đo, vị trí, công thức hãng, diễn biến, kịch bản. Chạy bằng `demo-thiet-bi --du-an dap-dat`.
2. **Bản vẽ**: sinh 7 tệp DXF (TMB-01, MCD-T1, MC-1…5).
3. **Mở rộng lệnh máy chủ `nhap-du-an`**: gói nhập thêm phần `drawings` (tệp DXF + nhóm, mã, tuyến, lý trình, tỷ lệ, hướng nhìn), `lines` (tuyến T1) và vị trí cảm biến trên mặt cắt (theo tên cảm biến). Đây là phần **duy nhất đổi mã máy chủ**, không cần migration.
4. Dịch vụ compose `mau-dd-thiet-bi`, lệnh `kiem-tra-dap-dat` và mục trong HUONG-DAN.md.

Test viết trước:
- Mô hình: đủ 150 đầu đo / 153 kênh; mã không trùng; mỗi DCT20S không quá 16 kênh; đủ 20 thuật ngữ; tính Hz rồi tính ngược ra giá trị khớp; mọi vị trí nằm trong thân đập hoặc nền, không nằm ngoài mặt đất.
- Bản vẽ: DXF đọc được bằng `DrawingConverter`; mỗi cảm biến trong mặt cắt nằm trong khung bao của bản vẽ.
- Nhập dự án: test tích hợp tạo đủ 7 bản vẽ, 1 tuyến và đủ vị trí; chạy lại lần hai thì không làm gì.

## 9. Tiêu chí nghiệm thu

1. Dự án có 11 datalogger, 139 điểm đo, 150 đầu đo, 153 kênh, chu kỳ 300 s.
2. Đồ họa:
   - Cây bản vẽ có TMB-01 → MCD-T1 → MC-1…MC-5, xếp đúng thứ tự lý trình.
   - TMB-01 có đủ 5 đường cắt tự sinh và tuyến T1.
   - TMB-01 không còn cảm biến «Chưa đặt».
   - Mỗi mặt cắt có đúng số cảm biến như mục 3.
3. Bản đồ: 150 đầu đo hiện đúng vị trí, khớp TMB-01 (lệch không quá 0,1 m). Bấm vào một điểm trên Bản đồ hay trên Đồ họa đều mở cùng một cảm biến.
4. Đủ mốc 5 phút (trừ các khoảng của kịch bản). Hz và °C đúng. Giá trị kỹ thuật đúng công thức hãng, sai không quá 0,001 đơn vị.
5. Menu Dữ liệu có đủ 20 thuật ngữ, mỗi thuật ngữ đều có số.
6. Cảnh báo đúng kịch bản mục 7; không cảnh báo nhầm ở cảm biến khác.
7. CI `dotnet` và `web` xanh.

Bố trí và mô hình là giả định cho thử nghiệm. Theo CLAUDE.md, đề nghị **kỹ sư chuyên ngành xem bố trí mục 4 và ngưỡng mục 7** trước khi đưa cho khách hàng xem.

---

## 10. Cần chủ dự án chốt

| # | Câu hỏi | Đề xuất |
|---|---|---|
| 1 | Lịch sử nạp sẵn bao lâu? | **30 ngày** (từ 20/11/2026, có đợt lũ), khoảng 1,3 triệu số đọc, nạp mất khoảng 75 phút. 3 tháng thì khoảng 4 triệu số đọc và nặng CSDL hơn |
| 2 | Chạy ở đâu, bao lâu? | **Chạy mãi trên VPS** như các dự án mẫu trước, mỗi ngày khoảng 44 000 số đọc. Cách khác: chạy N giờ trên máy Windows rồi lập báo cáo ĐẠT/KHÔNG ĐẠT |
| 3 | Tên dự án | «Hồ chứa GIẢ LẬP – Đập đất 150 VW» |
| 4 | Có tạo tài khoản xem cho khách không? | Không (dự án dùng để thử nghiệm) |

**Chủ dự án đã chốt ngày 20/12/2026:** (1) 30 ngày; (2) chạy mãi trên VPS; (3) tên như đề xuất; (4) **có** tài khoản xem cho khách (mặc định `xem.dapdat@aitogy.vn`).

---

## 11. Điều chỉnh khi lập trình (20/12/2026)

Các điều chỉnh dưới đây là để khớp danh mục loại cảm biến và màn hình Đồ họa sẵn có. Số lượng cảm biến, vị trí và đại lượng đo không đổi.

| Mục | Thiết kế ban đầu | Khi lập trình | Lý do |
|---|---|---|---|
| Giếng nước ngầm GN | ACE 1510 | Geokon 4500S, đầu ra mực nước (m) | Mực nước = cao độ đầu đo + P/γ, giống cảm biến mực nước của dự án mẫu Thác Bạc |
| Biến dạng nền đá VT-BD, VP-BD | ACE 1380 MPBX | Extensometer 3 điểm, Geokon A-6 + 4450, công thức tuyến tính | Mỗi điểm neo tính riêng, đáp án kiểm được trực tiếp |
| Ứng suất cốt thép CG-CT, TR-CT | Geokon 4911 | Loại «Rebar Stress Meter», công thức tuyến tính, đầu ra kN | Đúng loại cảm biến trong thư viện thiết lập |
| Trục x mặt cắt ngang | khoảng cách tới tim | khoảng cách từ mép nước thượng lưu ở MNDBT (= khoảng cách tới tim + 13 m) | Màn hình Đồ họa vẽ đường MNTL từ x = 0 về thượng lưu |
| Hướng nhìn mặt cắt ngang | về hạ lưu | «Sang phải» (nhìn về vai phải) | Để thượng lưu nằm bên trái, hạ lưu bên phải |
| Mặt cắt dọc | 64 đầu đo | 38 đầu đo: cảm biến cách tim không quá 2 m (ngoài cống) và hai vai | Cảm biến ở ±5…7 m cùng cao độ sẽ chồng nhau khi chiếu lên mặt cắt dọc |
| Đường MNTL / MNHL trên mặt cắt | — | MNH-01 gán vai trò «mực nước thượng lưu», MHL-01 gán «mực nước hạ lưu» | Màn hình Đồ họa lấy mực nước theo vai trò chuỗi số |
| Ngưỡng Q-03 | vàng 1,25 lần | vàng 1,12 lần mức lúc bắt đầu chạy thật | Mực nước hồ hạ làm lưu lượng thấm giảm dần |

**Lệnh máy chủ `nhap-du-an` được mở rộng.** Gói nhập có thêm các phần sau:
- `coordinates`: tọa độ VN-2000 của từng điểm. Máy chủ tự đổi sang WGS-84 bằng thư viện chuyển hệ của mình.
- `lines`: tuyến quan trắc.
- `drawings`: tệp DXF, thuộc tính bộ bản vẽ và vị trí cảm biến. Tệp đi qua đúng bộ đổi DXF của nút «Thêm bản vẽ»; tệp gốc được lưu vào kho tệp gốc.
- `roles`: vai trò chuỗi số.
- `viewer`: tài khoản xem cho khách. Mật khẩu tạm chỉ in ra một lần.

Phần mở rộng này không cần migration.
