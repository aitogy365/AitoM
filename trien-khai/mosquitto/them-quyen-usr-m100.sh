#!/bin/bash
# Thêm quyền cho tài khoản MQTT của máy chủ (aito-api): gửi lệnh ACE xuống USR-M100 (QĐ chủ dự án 26/11/2026) + gửi cấu hình xuống WECON:
#   publishClientSend aitomonitoring/v1/+/+/+/+/down   (chủ đề .../{gateway}/comN/down)
# Đọc (…/comN/up, …/will) đã có sẵn nhờ subscribePattern aitomonitoring/#.
# Idempotent: quyền đã có → mosquitto_ctrl báo lỗi "already exists", bỏ qua. Không in mật khẩu.
# Chạy trên VPS: sudo bash them-quyen-usr-m100.sh   (thư mục /opt/aitomonitoring/kiem-thu)
set -euo pipefail
cd /opt/aitomonitoring/kiem-thu
set -a; . ./.env; set +a
docker compose exec -T -e P="$APP_MQTT_PASSWORD" mosquitto sh -c \
  'mosquitto_ctrl -h 127.0.0.1 -p 1883 -u aito-api -P "$P" dynsec addRoleACL aito-api publishClientSend "aitomonitoring/v1/+/+/+/+/down" allow 5' \
  || echo "(đã có hoặc lỗi – xem kiểm tra bên dưới)"
# Sửa 26/11 (chủ dự án duyệt): quyền cũ "aitomonitoring/+/+/+/config" thiếu một cấp – topic cấu hình WECON là
# aitomonitoring/v1/{dự án}/{trạm}/{gateway}/config → máy chủ không đẩy được cấu hình qua MQTT (gateway chỉ nhận qua HTTPS mỗi 10 phút).
docker compose exec -T -e P="$APP_MQTT_PASSWORD" mosquitto sh -c   'mosquitto_ctrl -h 127.0.0.1 -p 1883 -u aito-api -P "$P" dynsec addRoleACL aito-api publishClientSend "aitomonitoring/v1/+/+/+/config" allow 5'   || echo "(đã có hoặc lỗi – xem kiểm tra bên dưới)"
docker compose exec -T -e P="$APP_MQTT_PASSWORD" mosquitto sh -c \
  'mosquitto_ctrl -h 127.0.0.1 -p 1883 -u aito-api -P "$P" dynsec getRole aito-api' | grep -E "publishClientSend|subscribePattern" || true  # chỉ để xem, không làm dừng triển khai
