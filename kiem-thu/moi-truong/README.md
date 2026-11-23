# kiem-thu/moi-truong – Kiểm thử môi trường phát triển

**Không phải mã nghiệp vụ.** Dùng để chứng minh máy phát triển biên dịch/chạy được công nghệ nền PDP-R01 (QĐ-ENV-R01 §3 A3).

| Thành phần | Lệnh kiểm tra | Kết quả mong đợi |
|---|---|---|
| .NET 10 | `dotnet build KiemTraMoiTruong.slnx -c Release` rồi `dotnet test KiemTraMoiTruong.slnx -c Release --no-build` | Build succeeded; 1 test Passed |
| ASP.NET Core | chạy `KiemTraDotnet` rồi gọi `http://127.0.0.1:5051/suc-khoe` | JSON `trangThai: OK`, `dotnet: 10.0.x` |
| React + TypeScript + Vite | `cd kiem-tra-giao-dien && npm ci && npm run build` | Tạo `dist/` không lỗi |

Có thể xóa thư mục này khi khung `src/` thật được duyệt và có kiểm thử riêng.
