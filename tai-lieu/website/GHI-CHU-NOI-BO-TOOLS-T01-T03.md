# Ghi chú nội bộ – Phụ lục kiểm tra số học Tools (16/12/2026)

WEB-09 (AITOGY-GSM-WEB-R01): ba ghi chú dưới đây trước hiện trên thẻ Tools công khai (hồ sơ giao diện v3, trang 2 mục A và trang 51).
Từ WEB-09 chúng chỉ lưu ở tài liệu nội bộ này; trang công khai chỉ giữ nhãn «Đã kiểm số học 16/12/2026».

| Mã | Công cụ | Ghi chú (nguyên văn cũ trên thẻ) | Xử lý |
|---|---|---|---|
| T01 | Ổn định đập trọng lực (`ds-stability`) | Lưu ý T01: hợp lực ra ngoài đáy móng vẫn báo «hợp lệ» – cần sửa. | WEB-10 (Domain/DamSafe/Stability). Trong lúc chờ, trang công cụ hiện dòng cảnh báo trung tính «Phiên bản đang hoàn thiện kiểm tra trường hợp hợp lực ngoài đáy móng; kết quả trường hợp này cần kỹ sư thẩm tra.» – gỡ trong cùng PR với WEB-10. |
| T02 | FEM mặt cắt 2D / vòm 3D (`ds-fem`) | Lưu ý T02: lưới mặc định vòm 3D sai số rời rạc ~3 % – nên làm mịn. | Chưa có mã mục sửa trong WEB-R01 – cần quyết định của chủ dự án (làm mịn lưới mặc định hoặc ghi giới hạn trong báo cáo). |
| T03 | Thấm và áp lực đẩy nổi (`ds-seepage`) | Lưu ý T03: γw chưa thống nhất giữa các mô-đun (9,81 và 9,80665) – cần một hằng số chung. | WEB-11 (hằng số γw dùng chung, giá trị theo W-QĐ-03). |
