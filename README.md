# AitoMonitoring

Nền tảng quan trắc tập trung của AITOGY – **một website duy nhất**, nhiều khách hàng, nhiều dự án.

> Trạng thái: **KHUNG KHỞI TẠO (QĐ-ENV-R01 – Phạm vi A).** Kho chỉ có cấu trúc thư mục và kiểm thử môi trường.
> Chưa có chức năng nghiệp vụ. Chức năng nghiệp vụ chỉ được lập trình khi có SRS/ICD tương ứng được phê duyệt.

## Căn cứ

| Tài liệu | Vai trò |
|---|---|
| PDP-R01 (đã phê duyệt) | Triết lý, công nghệ nền, hạ tầng, cấu trúc kho (§33) |
| MIA-R02 | Kiến trúc thông tin, phạm vi sản phẩm, menu |
| SANFR-R01 | Kiến trúc hệ thống và yêu cầu phi chức năng |
| ENV-R01-A1 | Danh mục hạ tầng và môi trường phát triển |
| DMD-R01 | Mô hình nghiệp vụ (đang rà soát, chưa phát hành) |

## Công nghệ nền (PDP-R01 §30)

C# / ASP.NET Core trên .NET 10 · React + TypeScript (Node.js 26 LTS, Vite) · PostgreSQL 18 + PostGIS 3.7 · ClickHouse (LTS) ·
Eclipse Mosquitto · Nginx · SignalR · MapLibre GL · Apache ECharts · Docker Compose · Git/GitHub.

## Cấu trúc

```
src/MayChu        Mã máy chủ C#/.NET (Web/API và tiến trình nền)
src/GiaoDienWeb   Giao diện React + TypeScript
src/BoThuThap     Tiến trình thu thập / bộ điều hợp thiết bị (điểm chạy riêng – QĐ-03)
src/DungChung     Hợp đồng và thành phần dùng chung
kiem-thu          Kiểm thử tự động; kiem-thu/moi-truong: kiểm thử môi trường (không phải nghiệp vụ)
co-so-du-lieu     Cấu trúc và cập nhật PostgreSQL/PostGIS, ClickHouse
trien-khai        Docker Compose, Nginx, Mosquitto, sao lưu, mẫu cấu hình
tai-lieu          Tài liệu đã phê duyệt phục vụ phát triển
cong-cu           Công cụ hỗ trợ kỹ thuật
```

## Quy tắc

- Không đưa bí mật vào kho. Mẫu cấu hình dùng tệp `*.env.mau`.
- Không tạo website Station riêng (MIA-01, MIA-02).
- Môi trường: phát triển = `localhost`; kiểm thử = `test.monitoring.aitogy.vn`; chính thức = `monitoring.aitogy.vn` (QĐ-12).
- Kho từ xa: tổ chức GitHub do AITOGY sở hữu, kho riêng tư `AitoMonitoring` – **chưa tạo**, chờ Chủ dự án xác nhận (QĐ-06).

## Kiểm tra môi trường

```powershell
pwsh -File cong-cu/kiem-tra-moi-truong.ps1     # hoặc: powershell -File ...
```
