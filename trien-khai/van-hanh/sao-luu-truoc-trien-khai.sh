#!/usr/bin/env bash
# Sao lưu CSDL + .env trước khi triển khai commit $1 (không in bí mật).
# Cách dùng trên VPS: sudo bash /opt/aitomonitoring/van-hanh/sao-luu-truoc-trien-khai.sh <commit>
# 04/12/2026: đưa vào kho mã (trước nằm ở /tmp); sửa vòng tự dọn – bản cũ dùng "[[ … ]] && rm" làm cả chuỗi lệnh báo lỗi
# khi gặp tệp không khớp mẫu (set -o pipefail) → script trả mã 1 và không xóa bản cũ (từng tích 17 bản, 4,8 GB).
# RS-16 (22/12/2026): KHÔNG nạp .env bằng «. ./.env» (chạy với quyền root – mật khẩu chứa $(…) / dấu ` bị thực thi, Docker Compose đọc .env theo
# cú pháp khác); pg_dump lấy tài khoản từ biến môi trường SẴN CÓ trong container postgis. Dump ra tệp tạm, kiểm rồi mới đổi tên – lỗi giữa chừng
# không để lại tệp dở dang bị tính vào 8 bản giữ.
set -euo pipefail
MT=${AITO_MOI_TRUONG:-kiem-thu}   # RS-25: kiem-thu | chinh-thuc – dự án compose aitomonitoring-$MT, thư mục /opt/aitomonitoring/$MT
case "$MT" in kiem-thu|chinh-thuc) ;; *) echo "AITO_MOI_TRUONG không hợp lệ: $MT (kiem-thu | chinh-thuc)" >&2; exit 2 ;; esac
SL=/var/backups/aitomonitoring; [ "$MT" = kiem-thu ] || SL=$SL/$MT   # sao lưu: môi trường kiểm thử giữ đường cũ
h=${1:?thiếu mã commit}
[[ "$h" =~ ^[0-9a-f]{7}$ ]] || { echo "mã commit không hợp lệ: $h" >&2; exit 2; }
cd "${AITO_DIR:-/opt/aitomonitoring/$MT}"   # AITO_DIR / AITO_PG_BACKUP_DIR chỉ cho kiểm thử (RS-16)
env_dir=$PWD
dir=${AITO_PG_BACKUP_DIR:-$SL/pg}
C=aitomonitoring-$MT-postgis-1
ts=$(date +%Y%m%d-%H%M%S)
f=$dir/truoc-$h-$ts.dump
docker exec "$C" sh -c 'pg_dump -Fc -U "$POSTGRES_USER" "$POSTGRES_DB"' > "$f.tmp" || { echo "LỖI: pg_dump thất bại – không triển khai" >&2; rm -f "$f.tmp"; exit 1; }
[ -s "$f.tmp" ] || { echo "LỖI: tệp sao lưu rỗng – không triển khai" >&2; rm -f "$f.tmp"; exit 1; }
mv "$f.tmp" "$f"
echo "dump: $f ($(stat -c %s "$f") byte, $(docker exec -i "$C" pg_restore -l < "$f" | grep -c 'TABLE DATA') bảng dữ liệu)"
cp -p .env ".env.bak-$ts"
echo "env: .env.bak-$ts"

# Tự dọn: giữ 8 bản truoc-*.dump và 10 tệp .env.bak-* mới nhất (bản sao lưu tự động hằng đêm do dịch vụ riêng quản lý).
giu_moi_nhat() { # $1 = số bản giữ, $2 = thư mục, $3 = mẫu glob tên tệp, $4 = biểu thức chính quy TÊN tệp được phép xóa
  local n=$1 d=$2 pat=$3 re=$4 x
  ( cd "$d" && ls -1t -- $pat 2>/dev/null || true ) | tail -n +$((n + 1)) | while read -r x; do
    if [[ "$x" =~ $re ]]; then rm -f -- "$d/$x" && echo "đã xóa bản cũ: $d/$x"; fi
  done
}
giu_moi_nhat 8 "$dir" 'truoc-*.dump' '^truoc-[0-9a-f]{7}-[0-9]{8}-[0-9]{6}\.dump$'
giu_moi_nhat 10 "$env_dir" '.env.bak-*' '^\.env\.bak-[0-9]{8}-[0-9]{6}$'
exit 0
