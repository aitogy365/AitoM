#!/usr/bin/env bash
# RS-20 (rà soát 22/12/2026) – header bảo mật của Nginx (HTTPS kiểm thử).
#
# Bối cảnh: Nginx KHÔNG kế thừa add_header cấp server vào location có add_header riêng → /cam/hls/ (đặt Cache-Control) mất HSTS,
# X-Frame-Options, Referrer-Policy, Permissions-Policy. Cổng 443 không có server mặc định riêng → truy cập bằng IP / tên miền lạ được
# phục vụ bởi khối monitoring.aitogy.vn (cổng 80 thì trả 444).
#
#  H1  mọi location có add_header đều tự đặt đủ 4 header bảo mật (HSTS, X-Frame-Options, Referrer-Policy, Permissions-Policy) + nosniff
#  H2  có server 443 default_server từ chối bắt tay TLS với tên lạ (ssl_reject_handshake on)
set -uo pipefail

GOC="$(cd "$(dirname "$0")/../.." && pwd)"
NG="$GOC/trien-khai/nginx/kiem-thu/10-https.conf"
DAT=0; HONG=0
ok()   { echo "  ĐẠT  $1"; DAT=$((DAT + 1)); }
hong() { echo "  HỎNG $1"; HONG=$((HONG + 1)); }

echo "RS-20 – header bảo mật Nginx"
# tách từng location (thụt 4 dấu cách) có add_header
mapfile -t LOC < <(grep -n '^    location ' "$NG" | cut -d: -f1)
for ln in "${LOC[@]}"; do
  khoi=$(awk -v L="$ln" 'NR>=L{print} NR>L && /^    }/{exit}' "$NG")
  ten=$(head -1 <<<"$khoi" | sed 's/^ *location *//; s/ *{.*//')
  grep -q 'add_header' <<<"$khoi" || continue
  thieu=""
  for h in Strict-Transport-Security X-Frame-Options Referrer-Policy Permissions-Policy X-Content-Type-Options; do grep -q "add_header $h" <<<"$khoi" || thieu="$thieu $h"; done
  if [ -z "$thieu" ]; then ok "H1 location $ten đủ header"; else hong "H1 location $ten thiếu:$thieu"; fi
done
if awk '/^server/{s=""} {s=s"\n"$0} /^}/{print s}' "$NG" | tr '\n' ' ' | grep -Eq 'listen 443 ssl default_server;.*ssl_reject_handshake on;'; then ok "H2 server 443 mặc định từ chối tên lạ"
else hong "H2 thiếu server 443 default_server + ssl_reject_handshake on"; fi

echo "Kết quả: $DAT đạt, $HONG hỏng"
[[ $HONG -eq 0 ]]
