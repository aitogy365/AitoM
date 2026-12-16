# Quy định cho phiên phát triển AI (Claude) – AitoGSM

Áp dụng theo R04 (AITOGY-GSM-KT-R04, mục 3) và R02 mục A4. Chủ dự án: Dương Văn Tuấn.

- Phiên AI **chỉ PREPARE / CHECK**: soạn mã, viết test, mở PR. **Không tự merge, không tự triển khai** lên VPS (test hoặc chính thức).
- Mỗi mục làm trên **một nhánh và một PR riêng**, đặt tên theo mã mục (vd. `fix/B1-ack-due`). Mô tả PR ghi mã mục và tiêu chí nghiệm thu.
- Viết test hỏng trước, sửa mã sau. PR thiếu test cho tiêu chí nghiệm thu không được duyệt.
- Làm theo thứ tự Đợt 0 → Đợt 1 → Đợt 2 của R04; chưa làm tính năng mới khi Đợt 0 chưa được nghiệm thu.
- Mục chuyên môn đo đạc / địa kỹ thuật (TT1–TT4, B1, B2, E1) phải kèm bộ dữ liệu kiểm thử và có kỹ sư chuyên ngành xác nhận.
- Không thay đổi topic MQTT, tài khoản gateway M100-DFCA9D8C và dự án DEMO6 trong đợt chạy thử 15–22/12/2026.
- Không xóa số liệu đo gốc (C1). Không đưa bí mật vào kho.
