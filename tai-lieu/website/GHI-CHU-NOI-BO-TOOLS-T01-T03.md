# Ghi chú nội bộ – Phụ lục kiểm tra số học Tools (16/12/2026)

WEB-09 (AITOGY-GSM-WEB-R01): ba ghi chú dưới đây trước hiện trên thẻ Tools công khai (hồ sơ giao diện v3, trang 2 mục A và trang 51).
Từ WEB-09 chúng chỉ lưu ở tài liệu nội bộ này; trang công khai chỉ giữ nhãn «Đã kiểm số học 16/12/2026».

| Mã | Công cụ | Ghi chú (nguyên văn cũ trên thẻ) | Xử lý |
|---|---|---|---|
| T01 | Ổn định đập trọng lực (`ds-stability`) | Lưu ý T01: hợp lực ra ngoài đáy móng vẫn báo «hợp lệ» – cần sửa. | WEB-10 (Domain/DamSafe/Stability): hợp lực ngoài đáy móng (|e| ≥ B/2, vùng nén = 0) → trạng thái MODEL_INVALID «KHÔNG HỢP LỆ», không phát hành hệ số trượt; dòng cảnh báo tạm của WEB-09 đã gỡ trong cùng PR. **[CHỜ KỸ SƯ]** xác nhận câu chữ thông điệp và ngưỡng biên (|e| = B/2 tính là không hợp lệ). Bộ dữ liệu kiểm thử: mục dưới. |
| T02 | FEM mặt cắt 2D / vòm 3D (`ds-fem`) | Lưu ý T02: lưới mặc định vòm 3D sai số rời rạc ~3 % – nên làm mịn. | Chưa có mã mục sửa trong WEB-R01 – cần quyết định của chủ dự án (làm mịn lưới mặc định hoặc ghi giới hạn trong báo cáo). |
| T03 | Thấm và áp lực đẩy nổi (`ds-seepage`) | Lưu ý T03: γw chưa thống nhất giữa các mô-đun (9,81 và 9,80665) – cần một hằng số chung. | WEB-11 (hằng số γw dùng chung, giá trị theo W-QĐ-03). |

## Bộ dữ liệu kiểm thử T01 (WEB-10) – kiem-thu/AitoGSM.UnitTests/DamSafe/StabilityT01Tests.cs

Mặt cắt chữ nhật (bề rộng 1 m), bê tông γ = 24 kN/m³, γw = 9,81 kN/m³, c = 0, φ = 45°, không thoát nước, không hạ lưu. xr = khoảng cách hợp lực tới mũi hạ lưu, e = B/2 − xr.

| Ca | Hình học | Mực nước thượng lưu | Kết quả mong đợi |
|---|---|---|---|
| Ngoài đáy | B = 2 m, H = 20 m | 20 m | xr < 0 (|e| > B/2) → MODEL_INVALID, thông điệp «ngoài đáy móng … KHÔNG HỢP LỆ», FS = NaN, vùng nén 0, vẫn trả bảng lực |
| Biên (hàm BaseContact) | B = 10 m | – | xr = 0 hoặc xr = B (|e| = B/2) → không hợp lệ, vùng nén 0; xr = −0,5 / 10,5 → không hợp lệ |
| Sát biên trong đáy | B = 10 m | – | xr = 0,01 → vùng nén 0,03 m, hợp lệ; xr = 9,99 → 0,03 m; xr = 2 → 6 m |
| Lõi giữa (hồi quy, tính tay) | B = 10 m, H = 20 m | 15 m | ΣH = 1 103,625 kN; U = 735,75 kN; N' = 4 064,25 kN; xr = 3,340561 m; FS = 3,682637; σgót = 1,7625 kPa; σmũi = 811,0875 kPa; VALID |
| Ngoài lõi trong đáy (hồi quy) | B = 12 m, H = 30 m | 20 m | đáy nứt, 0 < vùng nén < B, VALID (như cũ) |
