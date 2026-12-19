# Kế hoạch lập trình – Hồ sơ giao diện v3 + Màn hình Đồ họa (chuẩn bị 19/12/2026)

Nguồn: `Desktop\Cập nhật AitoGSM\AitoGSM Ho so duyet giao dien 2026-12-16 v3.pdf` (56 trang, 14 màn hình, 484 phần tử) và
`AitoGSM Do hoa bo ban ve 2026-12-16.pdf` (23 trang, 6 artboard 7.1–7.6). Canvas: claude.ai/artifact/BkB9sgSPdGE9uFVng9piQi.
Trạng thái nguồn: v3 «khuyến nghị đã duyệt 16/12 – chờ duyệt mockup cuối»; Đồ họa «CHỜ DUYỆT».
Trạng thái kế hoạch: PREPARED (Claude) – chưa lập trình. Mỗi đợt = 1 PR có test, không tự merge / triển khai.

## 1. Đối chiếu với mã hiện hành (tóm tắt)

| Vùng | Đã có | Thiếu chính | Cỡ |
|---|---|---|---|
| Khung chung 01–16 | Trợ lý Ctrl+/, VI/EN, dấu phẩy thập phân | Ô chọn dự án ở khung (mỗi trang tự có ô riêng), Tìm nhanh Ctrl+K (cần API), chuông + ngăn thông báo, mục **Cảnh báo cấp 1** (nay nằm trong Cài đặt, chỉ quản trị), badge đỏ, Dam Safe ẩn khi không có đập, menu tài khoản thiếu Hồ sơ, Hotline trên máy tính hiện số để chép | L |
| Mã màu / cỡ chữ | — | styles.css dùng #1684e8 #1f3a52 #f5f7fa #d3e3f2 → đổi #0C1E33 #1667D9 #14C4B4 #F3F5F8 #DCE3EC; cỡ 28/16/14/32 | S |
| Biểu tượng | 15 biểu tượng vẽ tay (ui.tsx `Ico`) + ~20 chỗ emoji/ký tự | Thêm `lucide-react`, nét 1,75, gắn đúng bảng trang 4–6 | M |
| Độ phân giải số | `soDo()` đúng (so.ts) nhưng chỉ Tổng quan dùng | Thay `so3` ở DataHub, DataChart, MapPage, Reports, TimeChart, ProjectSetup, DrawingView | S |
| Bảng dùng chung | — | Tiêu đề cột sắp xếp tăng → giảm → mặc định (2.1, 3.2, 4.1, 5.2) | S |
| 2.1 Tổng quan | Ô chỉ số, thẻ dự án | Chip lọc 4/3/1, bảng cần xử lý có hạn/còn lại + Tiếp nhận, Xuất bản tin PDF, link Cảnh báo | M |
| 2.2 Bản đồ | Lớp, cụm, phóng, toàn màn hình | Đổi nền (vệ tinh/trắng), thước đo, tìm theo tọa độ VN-2000/WGS84, đồng mức lún, Tiếp nhận trong ngăn điểm | M |
| 3.1 Biểu đồ | Tối đa 6 chuỗi, trục phải, phóng, nghi vấn không nối | Chip Cảnh báo/Mất dữ liệu, khoảng 1 năm (trung bình ngày), chọn Từng lần đo / TB giờ / TB ngày, bật/tắt hiện ngưỡng | M |
| 3.2 Bảng + Xuất | Cột Hz/°C | Sắp xếp/lọc chất lượng, «chỉ dòng có vấn đề», **Xem xét từng số** (Chấp nhận/Loại/Ghi chú, giữ số gốc), phân trang, **ngăn Xuất** xlsx mỗi cảm biến 1 trang / CSV / PNG + hệ số hiệu chuẩn + múi giờ + **ghi nhật ký người xuất** (CSV hiện không ghi) | L |
| 3.3 Phân tích + Báo cáo | Theil–Sen, Mann–Kendall, trình lập báo cáo | Chọn phương pháp (→ HST Dam Safe), 4 nút phân loại lưu người chọn, ngôn ngữ báo cáo VI/EN/song ngữ, **bản nháp «BẢN NHÁP» + phê duyệt** | M |
| 4.1 Đang vượt | Danh sách, đỉnh | **Tiếp nhận / Đóng (bắt buộc kết quả + nguyên nhân, chỉ khi hồi phục hoặc có lý do) / Ghi kiểm tra hiện trường, hạn tiếp nhận, bậc leo thang** cho cảnh báo thường (nay chỉ Dam Safe có – tái dùng `AckEscalation`), chip Đỏ/Vàng/Quá hạn, ngăn bên phải | L |
| 4.2 Cài ngưỡng | Lưới cấp, báo ngay, hạn | Loại ngưỡng (tốc độ / theo mực hồ), chặn khi Vàng<Cam<Đỏ sai, căn cứ bắt buộc, hiệu lực từ, áp nhiều cảm biến, xem trước 30 ngày, **Lưu nháp + Gửi phê duyệt người khác** (nay tự duyệt `ApprovedBy = CreatedBy`) | L |
| 4.3 Dam Safe tổng quan | Vai trò xem, các thẻ | Tiếp nhận / Ghi hiện trường ngay ở tổng quan, mặt cắt đẩy nổi trên tổng quan, bấm đầu đo → chuỗi số | S–M |
| 5.1 Kết nối | Phiếu, chép, xem mật khẩu 30 s có nhật ký, dò ADL | Nút «Thêm thiết bị» luôn có, tờ thông số kỹ thuật viên, Đo ngay khóa 60 s (cả máy chủ), «Gán ngay» tới đúng kênh | S |
| 5.2 Cảm biến & kênh | Trường công thức, hệ số, cao độ, dải đo | Thẻ «Cảm biến & kênh» (chọn datalogger → bảng kênh → ngăn Gán), **Lưu và gửi duyệt → «Chờ duyệt»** | L |
| 6.1 / 6.2 Tools | Thẻ công cụ, bình sai, dán Excel, Word/PDF | Ô tìm công cụ, nhãn «Đã kiểm số học» + lưu ý T01–T03, tải tệp mẫu, Chép kết quả | S |
| 7.x Đồ họa | Vẽ DWG/DXF (ACadSharp → vector JSON, Canvas2D), nắn ảnh 2 điểm, đặt cảm biến kéo-thả, vẽ thêm, in PNG | Cây bộ bản vẽ TMB/MCD/MCN theo lý trình, thẻ bản vẽ, thanh trạng thái, ngăn Thuộc tính, tuyến quan trắc + đường cắt tự sinh, PgUp/PgDn giữ tỷ lệ, phóng vùng, bắt điểm giao/tuyến, mực nước MNTL→áp kế→MNHL theo cao độ hồ sơ, nhập tọa độ, Gỡ hoàn tác 10 s, hồ sơ tọa độ chờ người thứ hai (nay tự duyệt), thay tệp giữ vị trí, xóa vào Thùng rác (nay không khôi phục được), in PDF thật cả bộ, bỏ prompt/confirm, chỉ Đỏ có quầng | L+ |

## 2. Thứ tự đề xuất (mỗi đợt 1 PR)

1. **GD-1 Nền tảng**: mã màu + cỡ chữ, `lucide-react` + bảng biểu tượng, `soDo` khắp nơi, tiêu đề cột sắp xếp dùng chung, hộp xác nhận trong trang thay `window.confirm/prompt`.
2. **GD-2 Vòng đời cảnh báo (máy chủ trước)**: Tiếp nhận / Đóng / Kiểm tra hiện trường / hạn / bậc cho `alarm_episode` (migration + test), mục Cảnh báo cấp 1 cho mọi vai trò, badge + chuông. Mở khóa 2.1, 2.2, 4.1.
3. **GD-3 Khung chung**: ô chọn dự án ở khung, Tìm nhanh Ctrl+K (API tìm theo quyền), menu tài khoản, Dam Safe ẩn theo cấu hình.
4. **GD-4 Duyệt hai người**: ngưỡng nháp → phê duyệt (4.2), cảm biến «Chờ duyệt» (5.2), bản nháp báo cáo (3.3).
5. **GD-5 Dữ liệu**: 3.1 + 3.2 (xuất xlsx/CSV/PNG có nhật ký, xem xét từng số) + 3.3.
6. **GD-6 Màn hình còn lại**: 2.1, 2.2, 4.3, 5.1, 6.1, 6.2.
7. **DH-1…3 Đồ họa** (sau khi duyệt bản vẽ): DH-1 mô hình dữ liệu (migration DRW_002: nhóm/mã/tuyến/lý trình/khối/tỷ lệ ngang-đứng/thứ tự/trạng thái duyệt, bảng `monitoring_line`, DRAWING vào Thùng rác) + API; DH-2 giao diện kiểu AutoCAD (cây, thẻ, thanh lệnh, trạng thái, thuộc tính, phím tắt); DH-3 biên tập + in PDF máy chủ (PDFsharp) + mực nước.

## 3. Cần chủ dự án quyết định trước khi lập trình

1. Duyệt mockup cuối v3 và bản vẽ Đồ họa (hai hồ sơ còn ghi «chờ duyệt»).
2. Các số «Cần xác nhận»: Hotline +84 867 751 331; giới hạn Tools miễn phí 20 000 dòng · 1 000 lượt/giờ; tọa độ VN-2000 mẫu.
3. Bậc leo thang cảnh báo thường (Bậc 2 = quá hạn, Bậc 3 = quá hạn + 1 giờ – như Dam Safe?) và ai được Đóng hồ sơ.
4. «Duyệt hai người» khi dự án chỉ có 1 quản trị: chặn hay cho tự duyệt có ghi nhật ký (nay hệ thống bỏ qua kiểm tra khi < 2 quản trị).
5. Nền ảnh vệ tinh cho Bản đồ: nguồn nào (cần khóa / giấy phép).
6. Hai vai trò mới (C4) có ảnh hưởng «Công nhân / Kỹ sư / Quản lý» và «Chỉ AITOGY» không.

## 4. Rủi ro kỹ thuật
- Canvas2D vẽ lại toàn bộ (tới 200 nghìn nét) mỗi khung + nhấp nháy 600 ms → cần chỉ mục không gian trước khi thêm bắt điểm giao/tuyến.
- ACadSharp thiếu một số đối tượng DWG (proxy, Civil 3D); chưa có ODA.
- Cao độ đầu đo trong hồ sơ vị trí còn thiếu nhiều (7.6: 0/35 có tọa độ) → mặt cắt sẽ trống nếu không nhập bổ sung.
- Đổi mã màu toàn cục ảnh hưởng mọi màn hình → cần chụp ảnh so sánh trước/sau.

## 5. Trạng thái 20/12/2026 – PR #29 «GD-v3 hoàn thiện» (chủ dự án: «hoàn thiện tiếp để website đạt 100 % mọi tính năng»)

| Mục | Đã làm (mỗi mục 1 commit, có test) |
|---|---|
| 4.2 Cài ngưỡng | Xem trước 30 ngày (số lần vượt / sẽ báo / lần đầu) |
| 3.2 Bảng | Xem xét từng số: Chấp nhận / Loại (bắt buộc lý do) / Ghi chú, số gốc giữ nguyên, lọc «Chỉ dòng có vấn đề» – migration GD5_003 |
| 3.3 Báo cáo | Gửi phê duyệt bản nháp → người khác duyệt / trả lại – migration GD4_002; ngôn ngữ VI / EN / song ngữ |
| 5.2 Cảm biến & kênh | «Lưu và gửi duyệt» → Chờ duyệt, người khác duyệt mới áp – migration GD4_003 |
| 5.1 Kết nối | «Gán ngay» từ ADL dò thấy |
| 6.1 / 6.2 Tools | «Chép kết quả» mọi thẻ (Tải mẫu đã có ở bảng nhập) |
| Khung 01 | Bỏ ô chọn dự án riêng ở mọi trang (test hồi quy) |
| 7.4 / 7.5 Đồ họa | In PDF cả bộ (A3, khung tên); phóng vùng; bắt điểm đầu mút / giao điểm / trên nét có chỉ mục không gian |
| 2.2 Bản đồ | Đồng mức theo giá trị (IDW + marching squares) – **KHÓA theo QĐ-GIS04-03, chờ kỹ sư duyệt điều kiện nội suy** |

Quy tắc duyệt hai người dùng chung (`TwoPersonRule`): chặn tự duyệt khi có ≥ 2 quản trị đang hoạt động; chỉ 1 quản trị → cho tự duyệt, có nhật ký (mục 3.4 – chủ dự án chưa quyết, dùng mặc định như ngưỡng cảnh báo).
