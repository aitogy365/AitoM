# trien-khai
- `compose/`: Docker Compose theo môi trường (phat-trien / kiem-thu / chinh-thuc).
- `nginx/`, `mosquitto/`: cấu hình máy chủ trung gian và bộ môi giới MQTT.
- `sao-luu/`: kịch bản sao lưu/khôi phục.
- `don-dep/`: tự dọn ổ đĩa hằng ngày 04:00 (ảnh cũ, mã nguồn cũ, build cache ≤ 2 GB; cảnh báo nhật ký khi ≥ 80 %). Cài: `sudo bash cai-dat-don-dep.sh`; xem trước: `sudo aito-don-dep xem`.
- `mau-cau-hinh/`: mẫu `*.env.mau` – **không chứa bí mật**.

Mọi thay đổi VPS thuộc Phạm vi B – chưa được phép (QĐ-ENV-R01 §4).
