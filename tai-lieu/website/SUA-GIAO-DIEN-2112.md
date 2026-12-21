# Sửa giao diện trang công khai – yêu cầu 21/12/2026

Nguồn: `AITOGY_GSM_WEB_SuaGiaoDien_2112.docx` (chủ dự án gửi «edit 2112.docx» ngày 21/12/2026: «đọc, phân tích và nghiên cứu để làm lại bộ mặt trang web … đúng – đẹp – chuyên nghiệp»).
Tệp này chép **nguyên văn** phần chữ của tài liệu (chỉ bỏ dấu cách thừa) và ghi các quyết định chủ dự án trả lời cùng ngày.
Kiểm thử `src/TrangGioiThieu/kiem-thu/noi-dung.test.mjs` đối chiếu chữ hiển thị với mục 5 của R01 **hoặc** tệp này.

Mã mục: **WEB-15** (nội dung + giao diện mới), **WEB-16** (tài khoản demo), **WEB-17** (ảnh màn hình thật từ dự án giả lập).

## A. Nguyên văn yêu cầu

### Màn hình 1 – Hero
Biết sớm, Quyết định đúng và Vận hành an toàn
AitoGSM - Nền tảng quan trắc công trình trên website của Aitogy Co.,Ltd
Chưa có ảnh “Dữ liệu thử”

### Màn hình 2
Mở một màn hình, biết cả công trình.
Tổng quan và Bản đồ từng điểm đo theo mức cảnh báo.
Cảm biến quá 3 chu kỳ không có số liệu được đánh dấu «Trễ / mất kết nối», không lẫn vào số liệu bình thường.
Chưa có ảnh “Dữ liệu thử”

### Màn hình 3
Không cảnh báo nào rơi vào im lặng.
Mỗi cảnh báo có người tiếp nhận và hạn xử lý; quá hạn thì tự chuyển bậc.
Sự kiện an toàn đập gửi qua Email hoặc còi cảnh báo trực tiếp

### Màn hình 4
Giữ thiết bị đã mua, bỏ việc đo ghi thủ công.
AitoGSM đọc trực tiếp tín hiệu Dây rung và Analog của tất cả các hãng trên toàn cầu.
Số liệu tự về, không ghi chép thủ công.

### Màn hình 5
Báo cáo kỳ xong ngay trên website.
Chọn kỳ, chọn điểm, xem trước rồi xuất PDF hoặc Word, tiếng Việt, tiếng Anh hoặc song ngữ.
Bản nháp có người duyệt trước khi phát hành; số liệu gốc không bao giờ bị xóa.

### Màn hình 6
Tương thích với tín hiệu Dây rung và Analog trên toàn cầu

### Màn hình 7
AITOGY CO.,LTD
AitoGSM do AITOGY — Đơn vị khảo sát và quan trắc công trình tại Việt Nam — xây dựng và vận hành.
Đội ngũ kỹ sư địa kỹ thuật, trắc địa và địa vật lý của chúng tôi dùng chính nền tảng này trong các hợp đồng quan trắc.

### Chân trang
Thiết kế chân trang lại cho cân đối, đẹp

### Trang Thiết bị tương thích
Thiết bị tương thích
Thiết bị quý khách đang có, nhiều khả năng dùng được ngay.
AitoGSM được thiết kế để đọc nhiều hãng thiết bị trên cùng một website.
Đã kết nối và kiểm chứng
Tất cả các cảm biến dây rung và Analog.
2 đường truyền dữ liệu
Máy thu thập AitoGSM tại công trường
Máy tính Windows đọc RS-485, tự cài dịch vụ, tự chạy lại sau mất điện, đệm số liệu khi mất mạng
Gateway 4G
Thiết bị của quý khách không có trong danh sách?
Gửi tài liệu để kỹ sư AITOGY đánh giá khả năng kết nối.

### Trang Dịch vụ và chi phí
Dịch vụ và chi phí
Quý khách chọn một trong hai cách dùng AitoGSM.
Cách 1 — Thuê AITOGY trọn gói
AITOGY cung cấp thiết bị, lắp đặt, vận hành quan trắc và lập báo cáo.
Xem trên web không tính phí — tài khoản xem cho chủ đầu tư và ban quản lý nằm trong dịch vụ.
Cách 2 — Quý khách tự lắp thiết bị
Đơn vị đã có thiết bị và tự vận hành, chỉ đưa dữ liệu lên AitoGSM để theo dõi, cảnh báo và báo cáo.

### Đăng nhập
Tạo sẵn và lưu 1 tài khoản demo với số liệu giả lập để mọi khách hàng đều có thể vào xem

## B. Quyết định chủ dự án (21/12/2026)

1. **Còi cảnh báo**: AitoGSM chưa có chức năng điều khiển còi → câu Màn hình 3 giữ «Sự kiện an toàn đập gửi qua Email và Telegram.» (đúng khả năng hiện có); thêm còi khi đã lập trình.
2. **Tài khoản demo**: công khai email + mật khẩu (trên trang Đăng nhập). Tài khoản chỉ xem dự án giả lập «Hồ chứa GIẢ LẬP – Đập đất 150 VW»; máy chủ chặn đổi mật khẩu / bật MFA / ghi nhớ máy và không khóa tài khoản khi nhập sai (tránh người lạ khóa demo).
3. **Hai câu bị bỏ**: bỏ «Trường hợp này tính phí sử dụng nền tảng.» (Cách 2) và bỏ dòng mô tả dưới «Gateway 4G» – đúng như tài liệu.
4. **GitHub**: một PR tổng hợp, mỗi mục (WEB-15, WEB-16, WEB-17) một commit.
5. Cách xưng hô «anh chị» → «quý khách» theo tài liệu.

## C. Phần phiên AI soạn thêm cho khớp nội dung đã sửa (duyệt qua PR)

Meta mô tả trang (SEO) – bỏ tên 4 dòng máy và câu tính phí cho khớp nội dung mới:
- /thiet-bi: AitoGSM đọc tín hiệu dây rung và Analog của tất cả các hãng; truyền qua máy thu thập RS-485 hoặc gateway 4G.
- /dich-vu: Thuê AITOGY trọn gói: xem web không tính phí. Hoặc tự lắp thiết bị và đưa dữ liệu lên AitoGSM. Báo giá theo từng công trình.

Nhãn giao diện mới (`nhan-giao-dien.mjs`): chân trang «Khám phá», khối tài khoản demo («Tài khoản demo», «Vào xem demo», câu giới thiệu).
