#!/bin/bash
# Chép chứng chỉ mqtt.aitogy.vn cho Mosquitto (khóa riêng 600, chủ 1883) rồi nạp lại. Gọi sau mỗi lần gia hạn chứng chỉ.
set -euo pipefail
cd /opt/aitomonitoring/kiem-thu
install -o 1883 -g 1883 -m 644 certbot/conf/live/mqtt.aitogy.vn/fullchain.pem mosquitto/certs/fullchain.pem
install -o 1883 -g 1883 -m 600 certbot/conf/live/mqtt.aitogy.vn/privkey.pem mosquitto/certs/privkey.pem
docker kill -s HUP aitomonitoring-kiem-thu-mosquitto-1 >/dev/null 2>&1 || true
