#!/bin/bash
# Chép chứng chỉ mqtt.aitogy.vn cho Mosquitto (khóa riêng 600, chủ 1883) rồi nạp lại. Gọi sau mỗi lần gia hạn chứng chỉ
# (ExecStartPost của aito-gia-han-chung-chi.service, chạy 2 lần/ngày).
#
# VH1 (19/12/2026): KHÔNG dùng «docker kill -s HUP <container>». Docker coi mọi lệnh «docker kill», kể cả chỉ gửi HUP,
# là dừng thủ công: bật cờ HasBeenManuallyStopped và tắt restart-manager. Khi đó restart: unless-stopped mất tác dụng,
# nên sau lần VPS khởi động lại 16/12/2026 mosquitto không tự chạy lại và DEMO6 mất số liệu 14:00–15:05.
# Gửi HUP từ BÊN TRONG container (PID 1 là mosquitto) thì Docker không biết, chính sách restart vẫn giữ nguyên.
set -euo pipefail
THU_MUC="${AITO_THU_MUC:-/opt/aitomonitoring/kiem-thu}"
CONTAINER="${AITO_MQTT_CONTAINER:-aitomonitoring-kiem-thu-mosquitto-1}"
cd "$THU_MUC"
install -o 1883 -g 1883 -m 644 certbot/conf/live/mqtt.aitogy.vn/fullchain.pem mosquitto/certs/fullchain.pem
install -o 1883 -g 1883 -m 600 certbot/conf/live/mqtt.aitogy.vn/privkey.pem mosquitto/certs/privkey.pem
docker exec "$CONTAINER" kill -HUP 1 >/dev/null 2>&1 || echo "cap-nhat-chung-chi: không gửi được HUP tới $CONTAINER (container không chạy?)" >&2
