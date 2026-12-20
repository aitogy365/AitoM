# Trang giới thiệu tĩnh monitoring.aitogy.vn (AITOGY-GSM-WEB-R01)

Phần công khai của website (trang chủ, Thiết bị, Dịch vụ, Liên hệ, pháp lý) – HTML thuần sinh lúc build, **không framework, không thư viện ngoài**.
Ứng dụng quan trắc (SPA React) chạy ở `/app/`; liên kết cũ dạng `/#/…` được `js/chuyen-huong.js` chuyển sang `/app/#/…`.

```bash
node --test "kiem-thu/*.test.mjs"     # kiểm thử (node:test có sẵn)
node xay-dung.mjs         # build → dist/
```

- `cau-hinh.mjs` – giá trị dễ thay (logo, tên miền, đường dẫn ứng dụng).
- `noi-dung.mjs` – chữ **nguyên văn mục 5** của yêu cầu (`tai-lieu/website/…v1_0.md`); không viết chữ hiển thị ở chỗ khác.
- `khung.mjs` – đầu trang / chân trang / vỏ HTML; `trang.mjs` – danh mục trang; `tai-nguyen/` – CSS chung + JS nhỏ.

Triển khai: `trien-khai/docker/api.Dockerfile` build cùng image API – `dist/` → `wwwroot/`, SPA → `wwwroot/app/`.
Nginx giữ nguyên (mọi đường dẫn web vẫn proxy về API), nên quy trình `doi-tag.sh` không đổi.
