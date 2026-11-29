# Báo cáo AitoGeoConvert R02 – trạng thái triển khai

AitoMonitoring / Tools · 29/11/2026 · người lập: Claude (bên triển khai)

> **Trạng thái: ĐANG HOÀN THIỆN – CHƯA đề nghị nghiệm thu (chưa phải READY_FOR_FINAL_REVIEW).**
> Mã nguồn chạy được và đã tự kiểm thử trên máy phát triển. Còn các việc sau trước khi đề nghị nghiệm thu một lần:
> - triển khai lên VPS (cần chủ dự án cho phép: migration GC_001 và thêm container `geoconvert-worker`);
> - chạy kiểm thử tích hợp trên PostgreSQL thật (CI);
> - mở thử DWG kết quả bằng AutoCAD;
> - đo hiệu năng trên dữ liệu 100 MB–5 GB, hiện **CHUA_KIEM_CHUNG** (xem Phần D, E).

---

## Phần A – Tổng quan phiên bản và phạm vi

**Vị trí.** Menu **Tools → thẻ "AitoGeoConvert – chuyển DWG, KML/KMZ, bảng tọa độ"** (`#/tools/geoconvert`).
- Dùng tài khoản AitoMonitoring, có quyền theo dự án; không có đăng nhập riêng (FR-001).
- Trang Tools công khai vẫn hiện thẻ này, nhưng phải đăng nhập mới dùng được (tệp được lưu tạm theo dự án).

**Luồng chuyển đổi (FR-002).**
| Từ | Sang |
|---|---|
| DWG/DXF | DWG/DXF giữa hai hệ tọa độ |
| DWG/DXF | KML/KMZ |
| KML/KMZ | DWG/DXF |
| DWG/DXF | bảng điểm CSV/XLSX |
| CSV/TXT/XLSX | CSV/XLSX đã chuyển tọa độ |
| CSV/TXT/XLSX | KML/KMZ |
| CSV/TXT/XLSX | DWG/DXF |

- Chuyển hàng loạt nhiều tệp, giữ cấu trúc thư mục; ZIP kết quả có báo cáo riêng từng tệp và báo cáo tổng hợp lô (FR-003).

**Hai chế độ tách biệt (CRS-003).**
- (A) **RIGID_2D / SIMILARITY_2D**: nhập tham số, hoặc tính từ cặp điểm bằng bình phương nhỏ nhất kèm điểm kiểm tra độc lập.
- (B) **CRS_OPERATION**: chuỗi biến đổi TM nghịch → Helmert 7 tham số → TM thuận.

**Hệ tọa độ hỗ trợ.**
- WGS 84 (4326), UTM 47/48/49N.
- VN-2000: địa lý 4756, UTM 3405/3406, TM-3 5896–5899.
- Lao 1997 (4678).
- VN-2000 / WGS 84 với kinh tuyến trục tùy chỉnh, TM-3 (k0 = 0,9999) hoặc TM-6 (k0 = 0,9996).
- Hệ địa phương đã duyệt (`geo.local_crs`).

**Phép chuyển datum chọn tường minh.**
- VN-2000 → WGS 84 có **hai phép EPSG**:
  - 6960 – toàn quốc, mặc định;
  - 5194 – vùng ĐBSCL.
- Hai phép lệch nhau khoảng 0,8 m. PROJ/PostGIS tự chọn 5194 trong vùng ĐBSCL.
- Module **không tự chọn**. Khi dữ liệu nằm trong vùng ĐBSCL, nó bắt người dùng xác nhận.
- Tham số trích từ EPSG v13.102 (proj.db của PROJ 9.9.0) và lưu thành tệp dữ liệu có ghi nguồn, không viết trong mã.

**Giao diện.** Một màn hình 6 bước, theo chuẩn biểu mẫu chung và có Trợ lý nhắc việc:
1. Chọn tệp
2. Hệ tọa độ
3. Hình học & cao độ
4. Xem trước (trước/sau)
5. Chuyển đổi (tiến độ theo giai đoạn, hủy, xác nhận)
6. Tải xuống (kết quả, kiểm chứng, lỗi có mã và cách khắc phục)

---

## Phần B – Truy vết yêu cầu → mã → kiểm thử

Mức: **IMPL** = đã cài đặt và có kiểm thử tự động đạt · **IMPL‑V** = đã cài đặt, chờ xác minh ngoài môi trường dev (VPS, AutoCAD, CI) · **PART** = cài đặt một phần · **CK** = chưa kiểm chứng.

| Mã | Nội dung | Mức | Mã nguồn | Bằng chứng |
|---|---|---|---|---|
| FR-001 | Tích hợp web, tiếng Việt, kế thừa quyền | IMPL‑V | `Api/Tools/GeoConvertEndpoints.cs` (RequireAuthorization, ScopeAsync.CanRead) | IT `Upload_inspect_convert…` (Outsider → 404) – chờ CI |
| FR-002 | Các luồng chuyển đổi | IMPL | `GcProcessor.RunFileAsync`, `CadTransformer`, `KmlIO`, `TableIO`, `Features` | UT `Dwg_rigid_to_dwg_dxf_csv…`, `Dwg_projection_change_to_kmz…`, `Kml_to_dwg…`, `Table_keeps_every_row…` |
| FR-003 | Hàng loạt, giữ thư mục, báo cáo tệp + lô | IMPL‑V | `GcWorker.RunOneAsync`, `GcStorage.SafeRelativeDir` | UT `Safe_relative_dir…`; IT kiểm tên ZIP "Du an/Mat bang/…" |
| FR-004 | Không tự đoán CRS; xác nhận trước khi chạy | IMPL | `GcProcessor.BuildAsync/EvaluateFile`, `GcService.EvaluateAsync` | UT `Missing_source_crs_blocks…`, `Dbscl_region_requires…`; IT 422 CRS_UNDEFINED |
| FR-005 | Đơn giản nhưng không bỏ kiểm soát | IMPL‑V | `GeoConvertTool.tsx` | Chờ chủ dự án đánh giá giao diện |
| UX-001 | Một màn hình 6 bước | IMPL‑V | `GeoConvertTool.tsx` | Build OK; chưa xem trên trình duyệt |
| UX-002 | Đọc metadata, gợi ý có nguồn, không tự chạy | IMPL | `GcProcessor.Inspect` (crsHints), `EvaluateFile` | UT các ca xác nhận |
| UX-003 | Xem trước nhẹ theo lớp/khung | IMPL‑V | `WritePreview` (Douglas–Peucker, ≤ 60 000 đỉnh), API `preview?bbox&layer&limit` | UT kiểm `preview.json` |
| UX-004 | Tiến độ, hủy, lỗi có mã/vị trí/cách sửa | IMPL‑V | `GcWorker` (stage/progress/heartbeat/cancel), `GcIssue(Code, Handle, Layer, Fix)` | IT chờ CI |
| UX-005 | So sánh trước/sau, thống kê, mức kiểm chứng | IMPL‑V | `preview-{i}.json`, báo cáo `verification` | UT |
| CRS-001 | Định nghĩa CRS đầy đủ | IMPL | `Domain/GeoConvert/Crs.cs` (CrsDefinition) | UT `ToProj4_roundtrips…` |
| CRS-002 | VN-2000/WGS84, 3°/6°, kinh tuyến tùy chỉnh | IMPL | `GcCatalog.ResolveAsync("CUSTOM")` | UT 80 điểm × 8 hệ so với PROJ, gồm L0 = 105°30' |
| CRS-003 | Hai chế độ tách biệt | IMPL | `Similarity2D`, `CrsOperation` | UT `Rigid_rotation_follows_ICD…` |
| CRS-004 | Rigid bảo toàn khoảng cách/góc; cập nhật Rotation | IMPL | `CadTransformer` (tự viết, **không** dùng ApplyTransform của ACadSharp vì đo thấy sai dấu góc) | UT `Rigid_rotation_updates_every_orientation…` (TEXT/MTEXT/INSERT/ATTRIB/ARC/−Z) |
| CRS-005 | X/Y vs E/N, chiều góc, tâm quay, thứ tự | IMPL | `Similarity2D` (CCW/CW), giao diện ghi "Đông (E) / Bắc (N)" | UT `Clockwise_convention_flips_sign` |
| CRS-006 | Kiểm chứng độc lập; điểm kiểm tra riêng | IMPL | `GcCatalog.CheckWithProjAsync` (PROJ trong PostGIS), `PlanarFit` (CHECK_POINTS_REQUIRED) | UT `GeodesyTests` (tham chiếu PROJ 9.9.0), `Fitted_rigid_parameters_require…` |
| CRS-007 | Không đổi cao độ khi chưa có dữ liệu | IMPL | Z giữ nguyên; KML absolute cần verticalDatum | UT kiểm Z; `CadVerifier` báo nếu Z đổi |
| CAD-001 | Kiểm kê + xử lý các loại đối tượng | IMPL / PART | `CadIO.Inspect`, `CadTransformer` | UT bản vẽ tổng hợp 17 loại. MLEADER: một phần (ma trận khối nội dung giữ nguyên, có cảnh báo) |
| CAD-002 | Giữ handle; bảng ánh xạ ID khi thay thế | IMPL | Handle giữ khi ghi; `anh-xa-id.csv` | UT `Tight_tolerance_densifies…`; Verifier đối chiếu theo handle |
| CAD-003 | Giữ lớp, màu, kiểu nét, khối, thuộc tính, chữ | IMPL | Chỉ đổi hình học; thuộc tính giữ nguyên | UT đếm lớp/khối trước–sau |
| CAD-004 | Khối lồng, scale không đều, mirror/−Z, xref | IMPL / PART | Không biến đổi định nghĩa khối (trừ *D của DIMENSION); OCS −Z xử lý đúng | UT. **Pháp tuyến xiên → báo CAD_UNSUPPORTED_ENTITY**; XREF chỉ biến đổi vị trí chèn |
| CAD-005 | DIMENSION: kiểm số đo thực, chữ ghi đè | IMPL | `CadTransformer.DimensionT` | UT (Measurement = 100 sau phép cứng) |
| CAD-006 | Xấp xỉ cung theo dung sai, lưu sai số + số đoạn | IMPL | `Densify` (thích nghi), `MaxDeviation`, `GeneratedSegments` | UT |
| CAD-007 | Phát hiện proxy/Civil 3D/xref, không bỏ âm thầm | IMPL | Gom thông báo thư viện → `CAD_PROXY_UNRESOLVED`; mặc định BLOCK_JOB | Đo trên 5 bản vẽ Civil 3D thật (AcDbStationPoint) |
| CAD-008 | Mở lại được, đối chiếu kiểm kê, bbox, tham chiếu | IMPL‑V | `CadVerifier` (đọc lại, đếm theo loại, lớp, khối, vị trí theo handle) | Đọc lại bằng ACadSharp. **Chưa mở bằng AutoCAD/ODA** |
| GIS-001 | KML lon,lat[,alt]; point/line/polygon/holes/thư mục | IMPL | `KmlIO.Write` | UT |
| GIS-002 | KMZ an toàn, style | IMPL | `KmlIO.WriteKmz/ReadKmz`, `SafeZip` | UT zip bomb, path traversal |
| GIS-003 | KML → DWG: lớp, nhãn, báo dữ liệu không tương đương | IMPL | `FeaturesToCad`, `thuoc-tinh.csv` | UT `Kml_to_dwg_with_folders_holes…` |
| TAB-001 | Sheet, tiêu đề, phân cách, encoding, thập phân, cột | IMPL | `TableIO` | UT |
| TAB-002 | Báo lỗi riêng, không xóa dữ liệu | IMPL | `TablePoints`, cột TRANG_THAI | UT `Table_keeps_every_row…` |
| NFR-001 | DWG 1–5 GB | **CK** | – | Xem Phần D: hiện không khả thi với kiến trúc nạp toàn bộ vào RAM |
| NFR-002 | Mục tiêu thời gian theo cỡ tệp | **CK** | – | Đo trên máy dev ≤ 62 MB (Phần D) |
| NFR-003 | Nhiều phần + tải tiếp, checksum, hạn mức, hàng đợi, nền, hủy, không nghẽn | IMPL‑V | `GcService`, `GcWorker`, container riêng | UT/IT; chờ VPS |
| NFR-004 | Zip bomb, traversal, giả định dạng, xref ngoài, không chạy macro | IMPL | `SafeZip`, `GcStorage.Sniff`, XML không DTD | UT `Sniff_rejects_fake_extension_and_zip_bomb_and_dtd` |
| NFR-005 | Lưu tạm, hết hạn, quyền dự án, nhật ký, không gửi bên thứ ba | IMPL‑V | Xóa sau 24 h, `Audit` (upload / tạo / hủy / tải), mọi xử lý nội bộ | IT kiểm nhật ký tải |
| NFR-006 | Thử lại khi lỗi tạm, idempotency, ghi tạm → xác minh → công bố | IMPL‑V | heartbeat + thử lại ≤ 2 lần, idempotencyKey, tmp → out | IT idempotency |
| ACC-001…005 | Nghiệm thu một lần | Chưa | – | Chưa đề nghị |
| ICD-001…003 | Đường dẫn, requestId/idempotency, tọa độ có trục/đơn vị | IMPL | `/api/v1/projects/{p}/geoconvert/*`, OpenAPI | `openapi-geoconvert-R02.yaml` |

**Kiểm thử tự động.**
- Unit: 187/187 ca GeoConvert đạt; toàn bộ dự án 569/569 đạt ở lần chạy trước khi thêm ca mới.
- Integration: 3 ca `[PostgresFact]` bị **bỏ qua** trên máy dev vì không có PostgreSQL; chưa chạy, chờ CI.

## Phần C – Tệp thay đổi, triển khai, quay lui

**Mã nguồn.**
- `src/MayChu/AitoMonitoring.Domain/GeoConvert/`: `Geodesy.cs`, `Crs.cs`, `Planar.cs`, `datum-operations.json`.
- `src/MayChu/AitoMonitoring.Infrastructure/GeoConvert/`: `CadTransformer`, `CadIO`, `Features`, `KmlIO`, `TableIO`, `GcSpec`, `GcCatalog`, `GcStorage`, `GcProcessor`, `GcService`, `GcWorker`.
- `Persistence/EntitiesGeoConvert.cs` cùng migration `GC_001_AitoGeoConvert` (schema `gc`: `file`, `job`; chỉ cấp SELECT/INSERT/UPDATE cho aito_app).
- `src/MayChu/AitoMonitoring.Api/Tools/GeoConvertEndpoints.cs`; `Program.cs` thêm chế độ `geoconvert-worker`.
- Web: `pages/GeoConvertTool.tsx`, `pages/sha256.ts`, thẻ Tools, Trợ lý (`assist.tsx`), `styles.css`.
- `trien-khai/compose/compose.kiem-thu.yaml`: thêm service `geoconvert-worker` (mem 1536 MB, 1,5 CPU) và thư mục `/var/lib/aitomonitoring/geoconvert`.
- Gói mới: **ACadSharp 3.8.35** (MIT).

**Triển khai** (cần chủ dự án cho phép):
1. Build image `aitomonitoring/api:<commit>` như mọi lần.
2. Sao lưu CSDL bằng `sao-luu.sh <commit>`.
3. `sudo install -d -o 1654 -g 1654 -m 750 /var/lib/aitomonitoring/geoconvert`
4. Áp migration GC_001 bằng script idempotent.
5. Cập nhật `compose.kiem-thu.yaml` trên VPS.
6. `doi-tag.sh <commit>`.
7. `docker compose up -d geoconvert-worker`.

**Quay lui.**
1. `doi-tag.sh <commit cũ>`.
2. `docker compose stop geoconvert-worker`.
- Schema `gc` độc lập, không đụng bảng khác; giữ lại vô hại, hoặc xóa bằng migration Down khi chủ dự án quyết định.

## Phần D – Hiệu năng đo thực

**Máy đo:** máy phát triển Intel i9‑14900KF, 128 GB RAM, Windows 11, .NET 10, một luồng xử lý. Đo ngày 29/11/2026. **Chưa đo trên VPS.**

| Tệp | Cỡ | Đối tượng | Chế độ | Kiểm tra | Chạy (đọc → biến đổi → ghi → đọc lại xác minh) | RAM đỉnh |
|---|---|---|---|---|---|---|
| TD Hua Na3.dwg (Civil 3D thật) | 0,48 MB | 109 + 537 proxy | RIGID | 0,31 s | 0,22 s | 86 MB |
| TD Hua Na3.dwg | 0,48 MB | | CRS + KMZ | 0,10 s | 0,25 s | 86 MB |
| TD Hua Na4–7.dwg | 0,18–0,26 MB | 18–87 | RIGID / CRS | ≤ 0,01 s | 0,03–0,08 s | 86 MB |
| Tổng hợp 100 000 đối tượng | 4,1 MB | 100 000 | RIGID | 1,6 s | 3,5 s | 579 MB |
| Tổng hợp 100 000 | 4,1 MB | | CRS + KMZ | 1,0 s | 12,7 s | 806 MB |
| Tổng hợp 500 000 | 20,6 MB | 500 000 | RIGID | 7,0 s | 16,3 s | 2 479 MB |
| Tổng hợp 500 000 | 20,6 MB | | CRS + KMZ | 5,8 s | 60,8 s | 3 675 MB |
| Tổng hợp 1 500 000 (trước tối ưu bộ nhớ) | 61,8 MB | 1 500 000 | RIGID / CRS | 15–19 s | 56 s / 191 s | 14,8 / 17,0 GB |

**Nhận xét.**
- Bộ nhớ khoảng 120–180 MB RAM cho mỗi MB DWG dày đặc, vì ACadSharp nạp toàn bộ bản vẽ thành đối tượng .NET.
- Trên VPS hiện tại, container xử lý giới hạn 1,5 GB, nên **giới hạn tệp đặt 50 MB**. Tệp có nguy cơ vượt bộ nhớ được cảnh báo trước khi chạy.
- Mục tiêu NFR-001/002 (100 MB–5 GB) **CHUA_KIEM_CHUNG**. Với kiến trúc hiện tại, DWG 5 GB sẽ cần hàng trăm GB RAM. Muốn đạt mục tiêu này cần SDK đọc/ghi theo luồng (xem Phần E).

## Phần E – Hạn chế, giấy phép, rủi ro, việc cần chủ dự án quyết định

1. **Thư viện DWG.** Hai phương án đã đánh giá:
   - **ACadSharp 3.8.35** (MIT, .NET, đã dùng):
     - đọc/ghi được DWG R13–2018 và DXF;
     - không đọc được đối tượng tùy biến Civil 3D (AcDbStationPoint…) và ACIS (3DSOLID/REGION/BODY);
     - nạp toàn bộ vào RAM;
     - `ApplyTransform` sai góc nên đã thay bằng mã tự viết.
   - **ODA Drawings SDK** (thương mại):
     - bảo toàn đối tượng tốt nhất (proxy, Civil 3D qua ODA Civil), có khả năng xử lý tệp lớn hơn;
     - cần mua thành viên ODA (phí hằng năm) và viết lớp C++/.NET;
     - **cần chủ dự án quyết định giấy phép** (LICENSE_UNAVAILABLE đến khi có quyết định).
   - **LibreDWG** (GPLv3): không chọn, vì ràng buộc mã nguồn khi phân phối bản cài tại công trường.
2. **Kiểm tra "mở lại được"** hiện chỉ bằng ACadSharp, tức cùng thư viện với bộ ghi. Cần chủ dự án hoặc kỹ sư mở thử trong AutoCAD lúc nghiệm thu, hoặc cho phép dùng ODA File Converter (miễn phí, có điều khoản riêng) để kiểm độc lập.
3. **Đối tượng chưa hỗ trợ đầy đủ:**
   - MLEADER: ma trận khối nội dung giữ nguyên;
   - pháp tuyến xiên (3D OCS);
   - SPLINE khi chuyển phép chiếu: biến đổi điểm điều khiển, xấp xỉ;
   - TABLE (ACAD_TABLE) và hình ảnh: đi theo điểm chèn.
   Tất cả đều được báo trong kết quả, không bỏ âm thầm.
4. **Phông chữ TCVN3 / bản vẽ trước 2007:** chuỗi được giữ như thư viện đọc. Chưa thử bộ dữ liệu mã cũ, cần đưa vào bộ dữ liệu nghiệm thu.
5. **Kiểm chứng PROJ** chỉ chạy khi có kết nối PostGIS (trên VPS có). Điểm kiểm tra thực địa do người dùng cung cấp là kiểm chứng độc lập về số liệu (CRS-006).
6. **Bộ dữ liệu chuẩn ACC-002** (tệp 100 MB–5 GB, xref, hatch phức tạp, dimension các loại, dữ liệu lỗi) chưa có. Cần chủ dự án cung cấp hoặc cho phép tạo bộ tổng hợp.
7. **Hạ tầng VPS:**
   - 4 vCPU / 3,8 GB RAM / còn ~10 GB đĩa;
   - worker chạy tuần tự một tác vụ một lúc;
   - mỗi dự án lưu tạm tối đa 2 GB, tự xóa sau 24 giờ.
