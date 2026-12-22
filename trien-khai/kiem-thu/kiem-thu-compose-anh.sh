#!/usr/bin/env bash
# RS-24 (rà soát 22/12/2026) – ảnh Docker bên ngoài ghim digest (QĐ-05) và không có mật khẩu dự phòng gõ trong kho.
#
#  A1  mọi image không phải ảnh tự build (aitomonitoring/…) đều ghim @sha256:… (trước: bluenviron/mediamtx:1.21.3 chỉ theo thẻ)
#  A2  không biến *PASSWORD* / *MAT_KHAU* nào có giá trị dự phòng «:-…» (trước: CAM_SIM_PASSWORD:-AitoSim-2026 nằm trong kho)
set -uo pipefail

GOC="$(cd "$(dirname "$0")/../.." && pwd)"
DAT=0; HONG=0
ok()   { echo "  ĐẠT  $1"; DAT=$((DAT + 1)); }
hong() { echo "  HỎNG $1"; HONG=$((HONG + 1)); }

echo "RS-24 – ghim ảnh + mật khẩu dự phòng"
for f in compose.kiem-thu.yaml compose.chinh-thuc.yaml; do
  F="$GOC/trien-khai/compose/$f"
  while read -r img; do
    case "$img" in aitomonitoring/*|*'${'*) continue ;; esac
    if [[ "$img" == *@sha256:* ]]; then ok "A1 $f $img"; else hong "A1 $f ảnh chưa ghim digest: $img"; fi
  done < <(grep -E '^[[:space:]]+image:' "$F" | sed -E 's/^[[:space:]]+image:[[:space:]]*//; s/[[:space:]]*#.*$//')
  loi=$(grep -nE '\$\{[A-Z_]*(PASSWORD|MAT_KHAU)[A-Z_]*:-[^}]+\}' "$F" || true)
  if [ -z "$loi" ]; then ok "A2 $f không có mật khẩu dự phòng"; else hong "A2 $f mật khẩu dự phòng: $loi"; fi
done

echo "Kết quả: $DAT đạt, $HONG hỏng"
[[ $HONG -eq 0 ]]
