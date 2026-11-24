#!/bin/bash
# Bước 3: xem tiến độ / kết quả việc cài bản đồ nền (chỉ đọc).
echo "Trạng thái: $(systemctl is-active aito-ban-do-nen 2>/dev/null || true)"
journalctl -u aito-ban-do-nen --no-pager -o cat -n 40 2>/dev/null | grep -v "^$" | tail -40
echo "--- Thư mục bản đồ nền:"
ls -la /var/lib/aitomonitoring/ban-do-nen 2>/dev/null
ls -la /var/tmp/aito-ban-do-nen/vn-lao.pmtiles.tam 2>/dev/null || true
