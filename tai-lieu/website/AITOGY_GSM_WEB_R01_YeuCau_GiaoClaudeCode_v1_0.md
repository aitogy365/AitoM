<!-- Bản chuyển sang Markdown của tệp AITOGY_GSM_WEB_R01_YeuCau_GiaoClaudeCode_v1_0.docx (cùng thư mục) – chữ giữ nguyên văn; khi hai bản lệch nhau, bản .docx là gốc. -->

# AITOGY-GSM-WEB-R01 — Yêu cầu cập nhật website monitoring.aitogy.vn

Phiên bản 1.0, ngày 20/12/2026. Trạng thái: PREPARED (Claude) — chờ chủ dự án APPROVED trước khi lập trình. Chủ dự án: Dương Văn Tuấn. Phạm vi: phần công khai của monitoring.aitogy.vn phục vụ chiến dịch video AitoGSM; không thay đổi phần quan trắc đang vận hành. Căn cứ: tài liệu «Chiến dịch video quảng bá AitoGSM» 20/12/2026; CLAUDE.md của kho AitoGSM; KE-HOACH giao diện v3; bộ tri thức Trợ lý (kb 01–07); chính sách thương mại chủ dự án chốt 20/12/2026.

## 0. Nguyên tắc bắt buộc cho phiên Claude Code

- Phiên AI chỉ PREPARE / CHECK: soạn mã, viết test, mở PR. Không tự merge, không tự triển khai lên VPS (kiểm thử hoặc chính thức).
- Mỗi mã WEB-xx một nhánh feat/WEB-xx-ten-khong-dau và một PR; chủ dự án có thể yêu cầu gộp — khi đó mỗi mã một commit. Mô tả PR ghi mã mục và tiêu chí nghiệm thu. Viết test hỏng trước, sửa mã sau.
- Không đụng tài khoản gateway M100-DFCA9D8C, topic MQTT, dữ liệu đo, số liệu gốc (C1). Không đưa bí mật vào kho (*.env.mau).
- Nội dung chữ dùng đúng nguyên văn mục 5. Không tự thêm lời hứa, con số, tên khách hàng. Câu gắn nhãn [CHỜ KỸ SƯ] hoặc [CHỜ CHỦ DỰ ÁN] giữ nguyên trạng thái chờ, không tự điền.
- Danh sách CẤM NÓI (mục 6) áp dụng cho mọi chữ trên trang, meta, alt ảnh và nội dung OG.
- Báo cáo bằng tiếng Việt. Nhãn giao diện công khai: tiếng Việt trước; bản EN theo WEB-12 (chờ chủ dự án duyệt bản VI, lời EN do chủ dự án cấp).

## 1. Kiến trúc đề xuất và các quyết định cần chủ dự án xác nhận

Kiến trúc: tách phần công khai thành trang tĩnh có URL thật, Nginx phục vụ trực tiếp; ứng dụng SPA hiện tại chuyển về đường dẫn /app/. Lý do: SPA hiện dùng hash route (#/) và meta noindex nên Google không lập chỉ mục được từng trang; trang tĩnh nhẹ, an toàn, không đụng mã quan trắc.

- Gốc / phục vụ trang chủ giới thiệu. Nút «Đăng nhập» trỏ /app/.
- Giữ tương thích liên kết cũ: tại / có đoạn script nhỏ — nếu location.hash bắt đầu bằng #/ thì chuyển hướng sang /app/ kèm nguyên hash (bookmark /#/tools cũ vẫn chạy).
- Trang tĩnh đặt trong thư mục mới của kho (đề xuất src/TrangGioiThieu/, build tĩnh bằng Vite multi-page hoặc HTML thuần + CSS chung — Claude Code khảo sát kho và chọn phương án nhẹ nhất, không thêm framework mới); đầu ra copy vào cấu hình Nginx ở trien-khai/.
- Màu theo bảng v3: nền đậm #0C1E33, xanh chính #1667D9, xanh ngọc #14C4B4, nền sáng #F3F5F8, viền #DCE3EC. Giữ phông chữ hiện có của hệ thống. Logo: dùng logo hiện hành cho đến khi logo AitoGSM mới được duyệt (Cổng G4) — để một biến/asset dễ thay.

Bảng quyết định mở (Claude Code không tự quyết):

| Mã | Câu hỏi | Mặc định đề xuất |
|---|---|---|
| W-QĐ-01 | SPA chuyển /app/ có được duyệt không | Có |
| W-QĐ-02 | Công cụ đo lường: Umami tự cài trên VPS (không cần banner cookie) hay GA4 (cần banner đồng ý) | Umami tự cài |
| W-QĐ-03 | Giá trị γw thống nhất cho Tools (9,81 hay 9,80665) | 9,81 |
| W-QĐ-04 | Email nhận thông báo khách liên hệ | aitlgycoltd@gmail.com |
| W-QĐ-05 | Nút Zalo: dùng zalo.me theo số hotline hay chờ Zalo OA | zalo.me/0867751331 |
| W-QĐ-06 | Cam kết phản hồi ghi trên trang: báo nhận trong 4 giờ làm việc, báo giá sơ bộ trong 2 ngày làm việc | 4h |

## 2. Danh mục hạng mục

| Mã | Tên | Ưu tiên | Phụ thuộc |
|---|---|---|---|
| WEB-01 | Khung trang tĩnh, chuyển SPA về /app/, chuyển hướng hash cũ | P0 | W-QĐ-01 |
| WEB-02 | Trang chủ giới thiệu / | P0 | WEB-01 |
| WEB-03 | Trang «Thiết bị tương thích» /thiet-bi | P0 | Tất cả các hãng |
| WEB-04 | Trang «Dịch vụ và chi phí» /dich-vu | P0 | WEB-01 |
| WEB-05 | Trang «Liên hệ» /lien-he + API tiếp nhận khách (lead) | P0 | WEB-01 |
| WEB-06 | Trang «Điều khoản sử dụng» /dieu-khoan và «Bảo mật dữ liệu» /bao-mat | P0 | WEB-01 |
| WEB-07 | SEO: bỏ noindex trang công khai, meta + OG từng trang, sitemap.xml, robots.txt | P0 | WEB-02..06 |
| WEB-08 | Đo lường: Umami/GA4, nhận UTM, sự kiện chuyển đổi | P0 | W-QĐ-02 |
| WEB-09 | Tools: gỡ ghi chú nội bộ T01–T03 khỏi giao diện công khai | P0 | Gỡ |
| WEB-10 | Sửa lỗi T01: hợp lực ra ngoài đáy móng phải báo KHÔNG hợp lệ | P0 | Không hợp lệ |
| WEB-11 | Hằng số γw dùng chung mọi mô-đun | P1 | 9,81 |
| WEB-12 | Bản tiếng Anh các trang công khai | P1 | Có tiếng Anh |
| WEB-13 | Nút gọi hotline + Zalo nổi trên di động | P0 | W-QĐ-05 |
| WEB-14 | Trang «Giải pháp» theo bài toán (đập thủy điện; nền đắp giao thông; bồn chứa) | P1 | WEB-02 |
| WEB-15 | Thư viện video /video (nhúng video chiến dịch khi phát hành) | P1 | có video đầu tiên |

## 3. Yêu cầu từng hạng mục

### WEB-01 — Khung trang tĩnh

- Trang tĩnh build sẵn HTML, CSS chung một tệp, không JS nặng; mỗi trang < 300 KB chưa nén (không tính ảnh), ảnh WebP có kích thước khai báo.
- SPA giữ nguyên chức năng tại /app/; mọi đường dẫn nội bộ SPA không đổi phía sau /app/.
- Nginx: / và các đường dẫn công khai → thư mục tĩnh; /app/ → SPA; giữ nguyên proxy API, MQTT, SSE.
- Nghiệm thu: mở /#/tools theo liên kết cũ vẫn đến đúng trang Tools trong SPA; đăng nhập và mọi màn hình SPA hoạt động như trước; test tự động: kiểm tra chuyển hướng hash và các route tĩnh trả 200.

### WEB-02 — Trang chủ

Bố cục theo thứ tự, nội dung chữ ở mục 5.1: 1. Hero: câu chính, câu phụ, 3 nút CTA, 1 ảnh màn hình thật (Tổng quan hoặc Bản đồ, dự án DEMO có nhãn «Dữ liệu thử»). 2. 4 khối lợi ích, mỗi khối: tiêu đề lợi ích, 2 câu, 1 ảnh màn hình thật kèm chú thích. 3. Dải «Thiết bị tương thích» rút gọn (4 logo/tên dòng máy) → liên kết /thiet-bi. 4. Khối Tools miễn phí → nút «Dùng thử Tools» trỏ /app/#/tools. 5. Khối AITOGY: 3 câu giới thiệu đội ngũ và địa bàn, liên kết hồ sơ năng lực. 6. Chân trang: hotline, email, địa chỉ, liên kết pháp lý, © Aitogy Co., Ltd. - Nghiệm thu: đọc được trên màn 375 px không tràn ngang; mọi chữ đúng nguyên văn mục 5.1; ảnh có nhãn «Dữ liệu thử» khi chụp từ dự án giả lập.

### WEB-03 — Thiết bị tương thích

- Hai bảng: «Đã kết nối và kiểm chứng» và «Đang phát triển» (mục 5.2). Khối «2 đường truyền dữ liệu». Khối «Thiết bị ngoài danh sách» + nút gửi tài liệu (trỏ /lien-he?loai=thiet-bi).
- Nghiệm thu: danh sách đúng nguyên văn; không có chữ nào hứa «mọi hãng, mọi cảm biến».

### WEB-04 — Dịch vụ và chi phí

- Nội dung mục 5.3: hai trường hợp chi phí, quy trình dịch vụ 5 bước, giá theo liên hệ, nút «Nhận báo giá dịch vụ».
- Nghiệm thu: không xuất hiện bất kỳ con số tiền nào trên trang.

### WEB-05 — Liên hệ + API lead

- Một trang với 2 biểu mẫu (mục 5.4): «Đặt lịch xem trình diễn» và «Gửi danh sách thiết bị / nhận báo giá».
- API mới nhóm Api/CongKhai/LeadEndpoints.cs (minimal API, theo mẫu Map*Endpoints hiện có): POST công khai, không cần đăng nhập.
- Trường bắt buộc: họ tên, số điện thoại; tùy chọn: email, đơn vị, nhu cầu (enum: trinh-dien | bao-gia | thiet-bi | khac), lời nhắn, tệp đính kèm (.xlsx .pdf .png .jpg, ≤ 5 MB, lưu ngoài web root, quét đuôi tệp theo nội dung không theo tên).
- Tự ghi kèm: utm_source, utm_medium, utm_campaign, utm_content (mã video), trang nguồn, thời điểm.
- Chống lạm dụng: giới hạn tần suất theo IP (ví dụ 5 yêu cầu/giờ), trường honeypot ẩn, kiểm tra độ dài. Không dùng CAPTCHA bên thứ ba ở bước này.
- Lưu bảng mới crm.lead (migration đặt tên WEB_001_KhachLienHe; schema mới phải GRANT cho aito_app theo quy ước kho).
- Thông báo ngay qua Email (Smtp:* hiện có) và Telegram (tái dùng hạ tầng DamSafeNotifier, bot/chat riêng cấu hình Web:TelegramChatId): nội dung gồm nhu cầu, tên, SĐT, mã video nguồn. Mẫu câu cố định, không do AI sinh.
- Ghi nhật ký tiếp nhận; thất bại gửi thông báo không làm mất bản ghi lead.
- Ô đồng ý: «Tôi đồng ý cho AITOGY lưu và dùng thông tin trên để liên hệ tư vấn» — bắt buộc tick.
- Nghiệm thu: test API (hợp lệ, thiếu trường, quá tần suất, tệp sai định dạng, tệp quá cỡ); test lưu + GRANT schema; gửi thử Telegram ở môi trường dev bằng token giả lập; form hoạt động không cần JS framework (HTML form + fetch tối thiểu).

### WEB-06 — Pháp lý

- Hai trang khung theo mục 5.5, đầu trang ghi «Bản thảo — đang được rà soát pháp lý» cho đến khi luật sư duyệt. Mọi form liên kết đến /bao-mat.

### WEB-07 — SEO

- Trang công khai: bỏ noindex; <title> ≤ 60 ký tự, meta description ≤ 160 ký tự (mục 5.6); OG title/description/image (ảnh 1200×630 làm từ ảnh màn hình thật + logo, không cảnh AI); canonical.
- /app/ giữ noindex và Disallow trong robots.txt. sitemap.xml liệt kê trang công khai. Khai favicon.
- Nghiệm thu: kiểm thử tự động đọc HTML build ra và xác nhận meta từng trang; dán thử link vào trình xem OG (mô tả cách kiểm tra thủ công trong PR).

### WEB-08 — Đo lường

- Theo W-QĐ-02. Sự kiện tối thiểu: xem_trang, bam_dung_thu_tools, bam_dat_lich, gui_form_trinh_dien, gui_form_bao_gia, bam_hotline, bam_zalo, mo_khoa_tools. Lưu UTM vào localStorage phía công khai để form đọc lại.
- Nghiệm thu: sự kiện bắn đúng tên trong môi trường dev; không chặn hiển thị trang khi script đo lường lỗi.

### WEB-09 — Gỡ T01–T03 khỏi giao diện công khai

- Chuyển 3 ghi chú «Lưu ý T01/T02/T03» khỏi trang Tools công khai vào ghi chú nội bộ (mã nguồn hoặc tài liệu kho). Trang công khai chỉ giữ nhãn «Đã kiểm số học 16/12/2026».
- Riêng công cụ Ổn định đập trọng lực: cho đến khi WEB-10 được merge, thêm dòng cảnh báo trung tính: «Phiên bản đang hoàn thiện kiểm tra trường hợp hợp lực ngoài đáy móng; kết quả trường hợp này cần kỹ sư thẩm tra.» — gỡ dòng này trong cùng PR với WEB-10.

### WEB-10 — Sửa T01 (Domain/DamSafe/Stability)

- Yêu cầu: khi hợp lực nằm ngoài đáy móng (|e| > B/2 hoặc vùng nén tính ra ≤ 0), kết quả phải trả trạng thái KHÔNG HỢP LỆ với thông điệp rõ, không trả «hợp lệ».
- Test đỏ trước: ca hợp lực ngoài đáy; ca |e| = B/2 biên; ca trong lõi giữa giữ nguyên kết quả cũ (hồi quy).
- [CHỜ KỸ SƯ] xác nhận câu chữ thông điệp và ngưỡng biên trước khi merge.

### WEB-11 — γw chung

- Một hằng số HangSo.GammaW dùng chung mọi mô-đun Tools/Dam Safe; giá trị theo W-QĐ-03; test đối chiếu hai mô-đun từng lệch nhau cho cùng kết quả.

### WEB-13 — Nút gọi nổi

- Trên di động: nút gọi tel:+84867751331 và nút Zalo (W-QĐ-05) cố định góc phải dưới, không che nội dung, có aria-label.

## 4. Điều cấm nói trên toàn website (trích hồ sơ chiến dịch)

- «Đọc mọi hãng, mọi cảm biến» — chỉ nói đúng danh sách mục 5.2.
- «Giám sát 24/7», «bảo đảm an toàn tuyệt đối», «đáp ứng Nghị định …» (chưa đối chiếu điều khoản).
- Gửi SMS; đồng mức lún (đang khóa chờ kỹ sư); mọi con số giá; «nhanh hơn/rẻ hơn X lần».
- Tên khách hàng, tên công trình, lời chứng thực — chưa có quyền công bố. Danh mục công trình AITOGY chỉ được nói là dịch vụ quan trắc AITOGY đã làm, không nói là đã dùng AitoGSM.
- Không dùng cảnh AI, ảnh công trình sự cố, còi báo động. Ảnh chụp màn hình từ dự án giả lập luôn kèm nhãn «Dữ liệu thử».

## 5. Nội dung chữ (dùng nguyên văn)

### 5.1 Trang chủ /

- Câu chính: Biết sớm. Quyết đúng. Có bằng chứng.
- Câu phụ: AitoGSM — nền tảng quan trắc công trình trên web của AITOGY: một website cho cả hệ thống quan trắc.
- CTA: [Dùng thử Tools miễn phí] [Đặt lịch xem trình diễn] [Gửi danh sách thiết bị]
- Khối 1 — Mở một màn hình, biết cả công trình. Tổng quan và Bản đồ tô màu từng điểm đo theo mức cảnh báo. Cảm biến quá 3 chu kỳ không có số mới được đánh dấu «Trễ / mất kết nối», không lẫn vào số liệu bình thường.
- Khối 2 — Không cảnh báo nào rơi vào im lặng. Mỗi cảnh báo có người tiếp nhận và hạn xử lý; quá hạn thì tự chuyển bậc. Sự kiện an toàn đập gửi qua Email và Telegram.
- Khối 3 — Giữ thiết bị đã mua, bỏ việc chép số. AitoGSM đọc trực tiếp ACE ADL-200A, Huasi DCT20S, Geositer VW-RTU, Seneca Z-8AI và tính theo đúng phiếu hiệu chuẩn của hãng. Số liệu tự về, không chép tay sang Excel.
- Khối 4 — Báo cáo kỳ xong ngay trên website. Chọn kỳ, chọn điểm, xem trước rồi xuất PDF hoặc Word, tiếng Việt, tiếng Anh hoặc song ngữ. Bản nháp có người duyệt trước khi phát hành; số liệu gốc không bao giờ bị xóa.
- Khối AITOGY: AitoGSM do AITOGY — đơn vị khảo sát và quan trắc công trình tại Việt Nam và Lào — xây dựng và vận hành. Đội ngũ kỹ sư địa kỹ thuật, trắc địa và địa vật lý của chúng tôi dùng chính nền tảng này trong các hợp đồng quan trắc. Anh chị làm việc trực tiếp với kỹ sư, bằng tiếng Việt.
- Chân trang: Hotline +84 867 751 331 · aitlgycoltd@gmail.com [W-QĐ-04] · Aitogy Co., Ltd — Yên Mô, Ninh Bình · Điều khoản sử dụng · Bảo mật dữ liệu · © 2026 Aitogy Co., Ltd

### 5.2 Trang /thiet-bi

- Mở trang: Thiết bị anh chị đang có nhiều khả năng dùng được ngay. AitoGSM được thiết kế để đọc nhiều hãng datalogger trên cùng một website.
- Bảng «Đã kết nối và kiểm chứng»: Tất cả các cảm biến dây rung và Analog.
- Cảm biến: Tất cả các hãng trên toàn cầu.
- Hai đường truyền: (1) Máy thu thập AitoGSM tại công trường — máy tính Windows đọc RS-485, tự cài dịch vụ, tự chạy lại sau mất điện, đệm số liệu khi mất mạng; (2) Gateway 4G — gửi MQTT có mã hóa về máy chủ.
- Khối cuối: Thiết bị của anh chị không có trong danh sách? Gửi tài liệu giao thức để kỹ sư AITOGY đánh giá khả năng kết nối. [Gửi tài liệu thiết bị]

### 5.3 Trang /dich-vu

- Mở trang: Anh chị chọn một trong hai cách dùng AitoGSM.
- Trường hợp 1 — Thuê AITOGY trọn gói: AITOGY cung cấp thiết bị, lắp đặt, vận hành quan trắc và lập báo cáo. Xem trên web không tính phí — tài khoản xem cho chủ đầu tư và ban quản lý nằm trong dịch vụ.
- Trường hợp 2 — Anh chị tự lắp thiết bị: đơn vị đã có thiết bị và tự vận hành, chỉ đưa dữ liệu lên AitoGSM để theo dõi, cảnh báo và báo cáo. Trường hợp này tính phí sử dụng nền tảng.
- Quy trình dịch vụ: 1. Tiếp nhận nhu cầu và danh sách thiết bị → 2. Đề xuất cấu hình và báo giá → 3. Lắp đặt, kết nối, nghiệm thu kênh đo → 4. Vận hành, theo dõi, cảnh báo → 5. Báo cáo kỳ và bàn giao hồ sơ.
- Giá: Mỗi công trình khác nhau về số kênh, điều kiện hiện trường và phạm vi công việc, vì vậy AITOGY báo giá theo từng công trình. [Nhận báo giá dịch vụ] — [W-QĐ-06] cam kết phản hồi.

### 5.4 Trang /lien-he — nhãn biểu mẫu

- Form A «Đặt lịch xem trình diễn»: Họ tên* · Số điện thoại* · Email · Đơn vị · Công trình quan tâm (đập/hồ chứa, nền đắp, bồn chứa, khác) · Thời gian mong muốn · Lời nhắn.
- Form B «Gửi danh sách thiết bị / nhận báo giá»: Họ tên* · Số điện thoại* · Email · Đơn vị · Tệp danh sách thiết bị (Excel/PDF/ảnh, tối đa 5 MB) · Lời nhắn.
- Dưới cả hai form: ô đồng ý xử lý thông tin + câu «AITOGY chỉ dùng thông tin này để liên hệ tư vấn, không chia sẻ cho bên thứ ba.»

### 5.6 Meta từng trang

| Trang | Title | Description |
|---|---|---|
| / | AitoGSM — Nền tảng quan trắc công trình trên web | Theo dõi đập, hồ chứa và công trình trên một website: dữ liệu tự về, cảnh báo có người nhận, báo cáo kỳ PDF/Word. Của AITOGY, Việt Nam. |
| /thiet-bi | Thiết bị tương thích AitoGSM | AitoGSM đọc ACE ADL-200A, Huasi DCT20S, Geositer VW-RTU, Seneca Z-8AI; truyền qua máy thu thập RS-485 hoặc gateway 4G. |
| /dich-vu | Dịch vụ và chi phí — AitoGSM | Thuê AITOGY lắp đặt và quan trắc: xem web không tính phí. Tự lắp thiết bị: tính phí nền tảng. Báo giá theo công trình. |
| /lien-he | Liên hệ AITOGY — Đặt lịch trình diễn AitoGSM | Đặt lịch xem trình diễn hoặc gửi danh sách thiết bị để nhận báo giá. Hotline +84 867 751 331. |

## 6. Nghiệm thu tổng trước khi xin merge

- CI xanh (job dotnet + web + kịch bản). Mỗi PR có test cho tiêu chí nghiệm thu của mã đó.
- Ảnh chụp từng trang ở 1920 px và 375 px đính kèm PR.
- Soát toàn bộ chữ build ra so với mục 5 (kiểm thử tự động so chuỗi với tệp nội dung nguồn).
- Soát danh sách cấm (mục 4) bằng kiểm thử tìm chuỗi («mọi hãng», «24/7», «SMS», «đảm bảo an toàn», số tiền «₫», «VND», «USD»).
- Không triển khai. Bàn giao: danh sách PR + hướng dẫn triển khai một trang (dùng quy trình doi-tag.sh hiện có) để chủ dự án quyết định thời điểm, sau 22/12/2026 và sau khi tách môi trường (Cổng G3).

## 7. Lệnh giao Claude Code (dán vào phiên làm việc trong kho E:)

Đọc tệp tai-lieu/website/AITOGY_GSM_WEB_R01_YeuCau_GiaoClaudeCode_v1_0.md và CLAUDE.md. Thực hiện lần lượt WEB-01 → WEB-13 theo đúng ưu tiên P0 trước, mỗi mã một nhánh feat/WEB-xx-… và một PR nháp, test đỏ trước. Nội dung chữ lấy nguyên văn mục 5, tuân thủ mục 4 và mục 0. Các mục có nhãn [CHỜ KỸ SƯ] hoặc [CHỜ CHỦ DỰ ÁN] thì dừng ở trạng thái chuẩn bị và ghi rõ trong PR điều đang chờ. Không merge, không triển khai, không đụng gateway M100-DFCA9D8C và dữ liệu đo. Kết thúc: báo cáo tiếng Việt liệt kê PR, test đã chạy, ảnh chụp màn hình, và các điểm chờ quyết định.

