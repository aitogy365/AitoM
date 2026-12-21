# QM-03 – bộ dữ liệu kiểm thử Asaoka với số liệu đo hằng ngày

Trạng thái: **PREPARED** (Claude, 21/12/2026) – chờ kỹ sư chuyên ngành **CHECK** (CLAUDE.md: mục địa kỹ thuật phải kèm bộ dữ liệu và kỹ sư xác nhận).

| Tệp | Nội dung |
|---|---|
| `chuoi-lun-hang-ngay.json` | 151 lần đo lún hằng ngày (01/01/2026 → 31/05/2026), hai bản: `chinhXac` (00:00 UTC, đúng hàm mũ) và `coNhieu` (quanh 08:00 UTC lệch ±2 h, nhiễu đều ±0,3 mm). |
| `tao-chuoi.py` | Sinh lại tệp trên (tất định): `python -I tao-chuoi.py chuoi-lun-hang-ngay.json`. |

Mô hình đã biết (nghiệm đúng của Asaoka): S(t) = S∞ − (S∞ − S0)·β1^t, t tính bằng ngày; S0 = 50 mm, **S∞ = 250 mm**, **β1 = 0,97 / ngày** → với Δt = 1 ngày: S_k = β0 + β1·S_(k−1), β0 = S∞·(1 − β1) = 7,5 mm.

## Kết quả (kiem-thu/AitoGSM.UnitTests/Forecast/AsaokaHangNgayTests.cs)
- Bản chính xác, Δt = 1 ngày, τ để trống: 150 cặp đo thật, β1 = 0,97 (±1e-7), S∞ = 250 mm (±0,001 mm).
- Bản có nhiễu + giờ đo lệch: 150 cặp, S∞ trong ±1 % (đối chiếu OLS độc lập bằng Python: 250,06 mm cả chuỗi; 250,09 mm nửa sau).
- Tools «Dự báo lún cố kết»: tự chọn Δt = 1 ngày, hoặc người dùng nhập Δt = 1 → chạy được, S∞ = 250 mm.
- Người dùng tự đặt τ = 0,5 với Δt = 1 → vẫn báo lỗi «τ phải nhỏ hơn Δt/2» (giữ kiểm tra).

Cần kỹ sư xác nhận: quy tắc τ mặc định = min(0,5; 0,45·Δt) ngày (dung sai ghép lần đo vào nút lưới) phù hợp thực hành quan trắc lún.
