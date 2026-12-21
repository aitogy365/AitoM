# Sinh bộ dữ liệu kiểm thử QM-03: chuỗi lún ĐO HẰNG NGÀY theo hàm mũ cố kết đã biết (nghiệm đúng của Asaoka).
#   S(t) = S_inf - (S_inf - S0) * beta1^(t / 1 ngày)   (t: ngày kể từ lần đo đầu)
#   => cặp Δt = 1 ngày: S_k = beta0 + beta1 * S_(k-1), beta0 = S_inf * (1 - beta1)
# Chạy lại: python -I tao-chuoi.py chuoi-lun-hang-ngay.json   (tất định – không dùng số ngẫu nhiên của hệ thống)
import json, sys

S0, SINF, BETA1, N = 50.0, 250.0, 0.97, 150        # mm, mm, 1/ngày, số ngày đo (151 lần đo)
NOISE_MM, JITTER_H = 0.3, 2.0                       # nhiễu đo ±0,3 mm; giờ đo lệch ±2 h quanh 08:00


def s(t):
    return SINF - (SINF - S0) * BETA1 ** t


state = 20261221


def u():  # LCG tất định trong [-1; 1)
    global state
    state = (1103515245 * state + 12345) % 2**31
    return state / 2**30 - 1.0


exact = [{"ngay": k, "s": round(s(k), 6)} for k in range(N + 1)]
noisy = []
for k in range(N + 1):
    dh = round(JITTER_H * u(), 2)                   # giờ lệch so với 08:00
    noisy.append({"ngay": k, "gioLech": dh, "s": round(s(k + dh / 24.0) + NOISE_MM * u(), 3)})

doc = {
    "ma": "QM-03",
    "moTa": "Chuỗi lún đo hằng ngày (Δt = 1 ngày) theo hàm mũ cố kết đã biết – kiểm Asaoka chạy được với số liệu hằng ngày và S∞ khớp lý thuyết.",
    "congThuc": "S(t) = S∞ − (S∞ − S0)·β1^t (t: ngày từ lần đo đầu) ; S_k = β0 + β1·S_(k−1), β0 = S∞·(1 − β1)",
    "thamSo": {"S0_mm": S0, "SInf_mm": SINF, "beta1": BETA1, "beta0_mm": round(SINF * (1 - BETA1), 6), "buocNgay": 1, "soLanDo": N + 1,
               "ngayDau": "2026-01-01", "nhieuMm": NOISE_MM, "gioLechH": JITTER_H},
    "trangThai": "PREPARED (Claude, 21/12/2026) – chờ kỹ sư chuyên ngành CHECK",
    "chinhXac": {"ghiChu": "Lần đo lúc 00:00 UTC mỗi ngày, giá trị đúng hàm mũ (làm tròn 1e-6 mm).", "doLun": exact},
    "coNhieu": {"ghiChu": "Lần đo quanh 08:00 UTC (lệch ±2 h, cột gioLech – giá trị lấy đúng tại giờ đo thật), cộng nhiễu đều ±0,3 mm (LCG tất định, hạt giống 20261221).",
                "doLun": noisy},
}
with open(sys.argv[1] if len(sys.argv) > 1 else "chuoi-lun-hang-ngay.json", "w", encoding="utf-8") as f:
    json.dump(doc, f, ensure_ascii=False, indent=1)
    f.write("\n")
