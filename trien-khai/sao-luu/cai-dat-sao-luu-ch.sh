#!/bin/bash
# Cài sao lưu ClickHouse hằng ngày + chạy lần đầu (G5-C). Chạy: sudo bash -s < cai-dat-sao-luu-ch.sh (đã chép các tệp lên /tmp/aito-sao-luu/)
set -euo pipefail
S=/tmp/aito-sao-luu
install -m 750 -o root -g root "$S/aito-sao-luu-ch" /usr/local/sbin/aito-sao-luu-ch
install -m 644 "$S/aito-sao-luu-ch.service" "$S/aito-sao-luu-ch.timer" /etc/systemd/system/
install -m 750 -o root -g root "$S/dien-tap-khoi-phuc.sh" /usr/local/sbin/aito-dien-tap-khoi-phuc
systemctl daemon-reload
systemctl enable --now aito-sao-luu-ch.timer
echo "== Chạy sao lưu ClickHouse lần đầu"; /usr/local/sbin/aito-sao-luu-ch
systemctl list-timers --all | grep aito-sao-luu
