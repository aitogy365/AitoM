# Huấn luyện Trợ lý AitoMonitoring – lộ trình 3 giai đoạn

Ngày bắt đầu: 29/11/2026.
Yêu cầu của chủ dự án: tri thức phủ từng ngóc ngách, từng con số, từng nút bấm của phiên bản hiện tại. Huấn luyện chia làm nhiều giai đoạn, vì AitoMonitoring chưa hoàn thành 100 % các ứng dụng.

## Trợ lý ngoại tuyến được "huấn luyện" thế nào

Trợ lý ngoại tuyến không phải mạng nơ-ron. Nó tìm câu trả lời trong **bộ tri thức**, nên huấn luyện gồm ba việc:

1. **Viết thêm và sửa bộ tri thức**: các tệp `src/GiaoDien/AitoMonitoring.Web/kb/*.json`.
   Mỗi mục có các trường sau:

   | Trường | Nội dung |
   |---|---|
   | `id` | mã duy nhất của mục |
   | `kind` | loại mục |
   | `title` | tiêu đề vi/en |
   | `keys` | các cụm người dùng hay gõ, viết **không dấu** |
   | `answer` | câu trả lời vi/en |
   | `steps` | các bước thao tác |
   | `route` | màn hình để nút "Mở màn hình" đưa tới |
   | `tour` | các bước "Chỉ cho tôi" |
   | `related` | các mục liên quan |

   Các loại mục (`kind`):
   - `screen`: màn hình
   - `task`: thao tác
   - `flow`: quy trình
   - `trouble`: sự cố
   - `concept`: khái niệm
   - `model`: mô hình
   - `tool`: công cụ
   - `advisor`: tư vấn có hỏi lại
   - `term`: thuật ngữ
   - `ui`: nút/ô, sinh tự động
   - `note`: giải thích trên màn hình, sinh tự động

2. **Bộ câu hỏi kiểm tra**: `kb/tests/*.json`, mỗi câu ghi câu trả lời mong đợi (`want`).
   - Mỗi lần build, `scripts/build-kb.mjs` chạy toàn bộ.
   - Ngưỡng: **≥ 95 % đúng ngay câu đầu** và **100 % có trong 3 gợi ý**. Không đạt thì **không build được**, tức là không phát hành bản Trợ lý kém hơn.

3. **Vòng học từ người dùng thật**:
   - Câu Trợ lý không hiểu và câu bị bấm 👎 được ghi vào `ops.assistant_question`. Không lưu người hỏi, chỉ lưu vai trò và màn hình.
   - Mỗi tuần, AITOGY mở **Cài đặt › Hệ thống › Trợ lý AI**, xem bảng "Câu hỏi Trợ lý chưa hiểu / bị chê".
   - Với mỗi câu: thêm từ khóa hoặc mục mới, rồi đưa chính câu đó vào bộ kiểm tra.

Chế độ AI (trả phí) đọc **cùng** bộ tri thức (trừ phần nút/ô sinh tự động). Làm tốt phần ngoại tuyến thì AI cũng trả lời chính xác hơn.

## Hai lớp tri thức

| Lớp | Nguồn | Cập nhật |
|---|---|---|
| Tự động: mọi nút, ô nhập, thẻ, cột, thông báo, giải thích (≈ 1 200 nhãn, 23 màn hình), có vị trí màn hình và "Chỉ cho tôi" | `scripts/extract-ui.mjs` quét mã giao diện | **Mỗi lần build**, nên luôn khớp đúng phiên bản phát hành |
| Soạn tay: quy trình, bài toán, mô hình, cách đọc kết quả, con số giới hạn, sự cố, tư vấn | `kb/01…12-*.json`, `kb/03-he-thong.json`, `kb/04-tools-du-bao.json` | Theo giai đoạn; chuyên gia duyệt nội dung chuyên môn |

## Giai đoạn 1 (29/11/2026) – đã làm

- Bộ tri thức có **1 312 mục**:
  - ≈ 1 200 nút/ô sinh tự động;
  - giải thích của 23 màn hình;
  - ≈ 100 mục soạn tay: màn hình, quy trình, thiết bị (6 loại datalogger, ≈ 30 loại cảm biến, công thức hãng), cảnh báo, phân tích, báo cáo, bảo trì, tài khoản, mọi công cụ Tools, 17 mô hình dự báo, tham số dự báo, GeoConvert, sự cố, con số giới hạn.
- **3 mục tư vấn có hỏi lại**: chọn mô hình dự báo chuyển vị đập, chọn phương pháp lún nền đắp, chọn công cụ theo đại lượng đo.
- **Từ điển đồng nghĩa chuyên ngành**, ví dụ "đo áp" = piezometer = "áp lực nước lỗ rỗng"; "bộ ghi" = datalogger.
- **Bộ kiểm tra 241 câu**: đúng câu đầu 97,5 %, trong 3 gợi ý 100 %.
- **Vòng học**: nút 👍/👎, tự ghi câu chưa hiểu, bảng quản trị.

## Giai đoạn 2a (04/12/2026) – đã làm

Đợt huấn luyện theo hiện trạng sau các thay đổi trong ngày (API 653 còn 2 thẻ, gỡ nhóm Hố đào và «Lún quanh hố đào», DWG - KMZ không cần dự án, tải trang theo gói).

- **Sửa nội dung lỗi thời:**
  - Danh sách công cụ trong «Tools», bảng mốc không còn nhắc hố đào, kịch bản điều khiển không còn «độ sâu đào».
  - 5 mục từng trỏ tới thẻ `hst` / `fc-dam` đã không còn trên danh sách Tools. Chuyển sang `ds-hst` hoặc bỏ nút «Mở màn hình».
- **10 mục mới** (`kb/13-dot-04-12.json`):
  - API 653: nhập tọa độ các vòng, 6 phương pháp vòng tròn, đọc kết quả độ nghiêng, lồi lõm – ô-van, tiêu chí nghiêng, lún đáy bồn;
  - các công cụ đã gỡ, và công cụ thay thế;
  - DWG - KMZ không cần dự án;
  - sự cố dán cột ngày, sự cố trang tải chậm / dấu «…».
- **Bộ máy hiểu câu hỏi:**
  - nhãn nút/ô thuộc màn hình đang mở được cộng điểm;
  - từ điển đồng nghĩa tăng từ 26 lên 44 nhóm, ví dụ «bầu dục / méo» = ô-van, «phình / móp» = lồi lõm, «quét 3D» = tọa độ các vòng, «hố móng» = hố đào, «múi 3 độ» = kinh tuyến trục, «treo / quay mãi» = tải chậm, «vn2000» = «vn 2000».
- **Bộ kiểm tra tự chặn build** khi một mục trỏ tới công cụ không còn trên danh sách Tools (đọc danh sách từ mã giao diện).
- **Bộ kiểm tra tăng từ 284 lên 524 câu**, phủ mọi mục soạn tay. Kết quả: đúng câu đầu 97,1 %, trong 3 gợi ý 100 %.

Đo trung thực bằng hai bộ đối chứng. Mỗi bộ được chấm điểm **trước** khi chỉnh, sau đó mới đưa vào bộ kiểm tra cố định (`kb/tests/14-doi-chung-04-12.json`):

| Bộ đối chứng | Số câu | Đúng câu đầu | Trong 3 gợi ý |
|---|---|---|---|
| Bộ 1, trước khi chỉnh | 59 | 61,0 % | 88,1 % |
| Bộ 2, hoàn toàn mới (sau khi bổ sung đồng nghĩa) | 35 | 74,3 % | 94,3 % |

→ Với câu diễn đạt lạ, Trợ lý ngoại tuyến đúng ngay khoảng 3/4 và gợi ý đúng trong 3 mục khoảng 19/20. Nâng tiếp bằng vòng học từ câu hỏi thật (giai đoạn 2b).

Phát hiện ngoài Trợ lý: thẻ «Dự báo theo kịch bản – nhiều mô hình» (`fc-dam`: HTT, HST động, dầm công-xôn, so sánh mô hình) vẫn còn mã nhưng không còn đường vào trên danh sách Tools. Cần chủ dự án quyết định có hiển thị lại hay không.

## Giai đoạn 2b – khi các ứng dụng còn lại hoàn thành

- Viết tri thức cho ứng dụng mới; phần nút/ô tự cập nhật.
- **Trợ lý đọc tình trạng màn hình đang mở**:
  - các trang Tools và Dữ liệu gửi kết quả đang hiển thị (R², tỉ số RMSE/đối chứng, độ phủ, cảnh báo đang vượt…) qua `useAssist`;
  - Trợ lý tư vấn đúng tình huống, ví dụ: "tỉ số ≥ 1 ở thời hạn 30 ngày – giảm thời hạn hoặc thử ARX".
- Mở rộng bộ kiểm tra lên 500–800 câu từ câu hỏi thật (vòng học) và câu do kỹ sư AITOGY viết.
- Thêm mục tư vấn: chọn ngưỡng cảnh báo theo loại công trình, chẩn đoán "không có số" từng bước theo kết quả Kiểm tra kết nối.

## Giai đoạn 3 – hoàn thiện

- Chuyên gia duyệt toàn bộ nội dung chuyên môn (địa kỹ thuật, trắc địa, dự báo); ghi nguồn tiêu chuẩn cho từng mục.
- Viết đầy đủ tiếng Anh cho các bước (giai đoạn 1 mới đầy đủ tiếng Anh ở tiêu đề và câu trả lời).
- Đo trên câu hỏi thật 3 tháng liền: ≥ 95 % đúng; tỉ lệ 👎 < 5 %.

## Thêm tri thức – cách làm nhanh

1. Mở tệp `kb/*.json` theo chủ đề, thêm một mục theo mẫu các mục có sẵn. Từ khóa viết không dấu, ghi các cách hỏi thật.
2. Thêm 2–3 câu hỏi kiểm tra vào `kb/tests/*.json`.
3. `npm run build` trong `src/GiaoDien/AitoMonitoring.Web`, xem dòng "Bộ tri thức: … đúng câu đầu …".
   Đặt `KB_VERBOSE=1` để xem các câu còn trượt.
