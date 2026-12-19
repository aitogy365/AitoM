# TT2 – bộ dữ liệu kiểm thử từ phiếu hiệu chuẩn thật (Geositter)

Trạng thái: **PREPARED** (Claude, 19/12/2026) – chờ kỹ sư chuyên ngành **CHECK** (CLAUDE.md: mục đo đạc phải kèm bộ dữ liệu và kỹ sư xác nhận).

| Tệp | Nội dung |
|---|---|
| `phieu-geositer.json` | 42 phiếu: 23 piezometer GS-P01-0.5MPa (lô 23/07/2026) + 19 joint meter GS-VWJM01-50mm. Mỗi phiếu: hệ số G, A, B, C, K và 6 cấp (mốc chuẩn, 3 lần đọc, trung bình digit, cột Calculated Linear, cột Calculated Polynomial). |
| `trich-phieu.py` | Trích lại từ PDF: `python -I trich-phieu.py "<thư mục Geositer>" phieu-geositer.json` (cần `pdftotext`). |

Nguồn: `Desktop\DU LIEU PHAT TRIEN AITOMONITORING\Geositer` (nhận 30/11/2026). Số đọc = modulus f²/1000 (digit).

## Kết quả (kiem-thu/AitoGSM.UnitTests/Engineering/Tt2GeositerSheetTests.cs – 125 ca đạt)
- 41 phiếu hợp lệ: lõi tính tái lập cột «Calculated Polynomial» của hãng (sai lệch ≤ 0,0094 kPa / 0,0009 mm = độ làm tròn của phiếu) và độ chênh cột «Calculated Linear» (≤ 0,015 kPa / 0,0015 mm). Bảng Check ở màn hình khai báo chấm ĐẠT.
- **Phiếu piezometer 2226032474 – hệ số in KHÔNG khớp bảng của chính phiếu**: G in −0,0942125 kPa/digit, bảng cho ≈ −0,1085; dùng hệ số in trên phiếu sai ≈ 66 kPa ở 500 kPa. Bảng Check chấm KHÔNG ĐẠT (đúng). → Đề nghị hãng cấp lại phiếu.
- **Phiếu joint meter 1625051378 – hãng in thiếu hệ số B** (dòng «B =» để trống). Không đưa vào bộ dữ liệu. → Đề nghị hãng cấp lại phiếu.
- Phiếu áp lực đất GS-PC01, cốt thép GS-RSM01, strain gauge GS-SG02 chỉ in hệ số, không có bảng cấp tải → chưa kiểm được bằng bảng (đã có ví dụ số trong sổ tay hãng ở BrandFormulaTests).
