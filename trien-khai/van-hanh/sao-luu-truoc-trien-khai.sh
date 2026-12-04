#!/usr/bin/env bash
# Sao lưu CSDL + .env trước khi triển khai commit $1 (không in bí mật).
# Cách dùng trên VPS: sudo bash /opt/aitomonitoring/van-hanh/sao-luu-truoc-trien-khai.sh <commit>
# 04/12/2026: đưa vào kho mã (trước nằm ở /tmp); sửa vòng tự dọn – bản cũ dùng "[[ … ]] && rm" làm cả chuỗi lệnh báo lỗi
# khi gặp tệp không khớp mẫu (set -o pipefail) → script trả mã 1 và không xóa bản cũ (từng tích 17 bản, 4,8 GB).
set -euo pipefail
h=${1:?thiếu mã commit}
[[ "$h" =~ ^[0-9a-f]{7}$ ]] || { echo "mã commit không hợp lệ: $h" >&2; exit 2; }
cd /opt/aitomonitoring/kiem-thu
set -a; . ./.env; set +a
dir=/var/backups/aitomonitoring/pg
ts=$(date +%Y%m%d-%H%M%S)
f=$dir/truoc-$h-$ts.dump
docker exec aitomonitoring-kiem-thu-postgis-1 pg_dump -Fc -U "$POSTGRES_USER" "$POSTGRES_DB" > "$f"
echo "dump: $f ($(stat -c %s "$f") byte, $(docker exec -i aitomonitoring-kiem-thu-postgis-1 pg_restore -l < "$f" | grep -c 'TABLE DATA') bảng dữ liệu)"
cp -p .env ".env.bak-$ts"
echo "env: .env.bak-$ts"

# Tự dọn: giữ 8 bản truoc-*.dump và 10 tệp .env.bak-* mới nhất (bản sao lưu tự động hằng đêm do dịch vụ riêng quản lý).
giu_moi_nhat() { # $1 = số bản giữ, $2 = mẫu glob, $3 = biểu thức chính quy tên tệp được phép xóa
  local n=$1 pat=$2 re=$3 x
  ls -1t $pat 2>/dev/null | tail -n +$((n + 1)) | while read -r x; do
    if [[ "$x" =~ $re ]]; then rm -f -- "$x" && echo "đã xóa bản cũ: $x"; fi
  done
}
giu_moi_nhat 8 "$dir/truoc-*.dump" '^/var/backups/aitomonitoring/pg/truoc-[0-9a-f]{7}-[0-9]{8}-[0-9]{6}\.dump$'
giu_moi_nhat 10 "/opt/aitomonitoring/kiem-thu/.env.bak-*" '^/opt/aitomonitoring/kiem-thu/\.env\.bak-[0-9]{8}-[0-9]{6}$'
exit 0
