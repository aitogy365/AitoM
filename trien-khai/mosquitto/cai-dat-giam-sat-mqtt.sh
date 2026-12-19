#!/usr/bin/env bash
# VH1 – cài lên VPS (chỉ chạy khi chủ dự án cho phép triển khai). Chạy từ thư mục chứa các tệp này:
#   sudo bash cai-dat-giam-sat-mqtt.sh
# 1) Thay cap-nhat-chung-chi.sh (bỏ «docker kill -s HUP»), giữ bản cũ .bak-truoc-VH1.
# 2) Cài kịch bản giám sát + bộ hẹn giờ 2 phút/lần.
# KHÔNG khởi động lại mosquitto. Cờ «dừng thủ công» đang bật trên container hiện tại chỉ được xóa khi container được
# start lại (docker restart hoặc lần giám sát đầu tiên sau một lần VPS khởi động lại) – việc đó do chủ dự án quyết định.
set -euo pipefail
cd "$(dirname "$0")"
THU_MUC=/opt/aitomonitoring/kiem-thu
cp -p "$THU_MUC/mosquitto/cap-nhat-chung-chi.sh" "$THU_MUC/mosquitto/cap-nhat-chung-chi.sh.bak-truoc-VH1"
install -m 755 -o root -g root cap-nhat-chung-chi.sh "$THU_MUC/mosquitto/cap-nhat-chung-chi.sh"
install -m 755 -o root -g root aito-giam-sat-mqtt /usr/local/sbin/aito-giam-sat-mqtt
install -m 644 -o root -g root aito-giam-sat-mqtt.service aito-giam-sat-mqtt.timer /etc/systemd/system/
systemctl daemon-reload
systemctl enable --now aito-giam-sat-mqtt.timer
systemctl start aito-giam-sat-mqtt.service
journalctl -u aito-giam-sat-mqtt -n 5 --no-pager
systemctl list-timers aito-giam-sat-mqtt.timer --no-pager
