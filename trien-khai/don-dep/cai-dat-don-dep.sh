#!/usr/bin/env bash
# Cài tự động dọn dẹp ổ đĩa lên VPS. Chạy từ thư mục chứa các tệp này: sudo bash cai-dat-don-dep.sh
set -euo pipefail
cd "$(dirname "$0")"
install -m 755 -o root -g root aito-don-dep /usr/local/sbin/aito-don-dep
install -m 644 -o root -g root aito-don-dep.service aito-don-dep.timer /etc/systemd/system/
systemctl daemon-reload
systemctl enable --now aito-don-dep.timer
systemctl list-timers aito-don-dep.timer --no-pager
