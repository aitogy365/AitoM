#!/usr/bin/env bash
# QM-14 – Dọn hàng đợi ingest.outbox DONE quá N ngày trên VPS (PostgreSQL trong container postgis). KHÔNG tự chạy, KHÔNG cài timer.
# Chỉ chạy khi chủ dự án cho phép. Không đụng lô, sổ mẫu, bản tin gốc, dòng PENDING/FAILED (xem don-outbox-done.sql).
#
# Dùng:  sudo bash don-outbox-done.sh [xem|don] [SO_NGAY=30] [LO=5000]
#   xem (mặc định) – chỉ đếm số dòng sẽ dọn;  don – xóa theo lô nhỏ, COMMIT từng lô.
# Biến môi trường: KT (thư mục compose, mặc định /opt/aitomonitoring/kiem-thu).
set -euo pipefail
CHE_DO=${1:-xem}
SO_NGAY=${2:-30}
LO=${3:-5000}
KT=${KT:-/opt/aitomonitoring/kiem-thu}
DIR=$(cd "$(dirname "$0")" && pwd)

case "$CHE_DO" in xem|don) ;; *) echo "Chế độ phải là xem hoặc don" >&2; exit 2 ;; esac
[[ "$SO_NGAY" =~ ^[0-9]+$ ]] && [ "$SO_NGAY" -ge 2 ] || { echo "SO_NGAY phải là số nguyên ≥ 2 (cửa sổ đối soát 24 giờ)" >&2; exit 2; }
[[ "$LO" =~ ^[0-9]+$ ]] && [ "$LO" -ge 100 ] && [ "$LO" -le 20000 ] || { echo "LO phải trong 100..20000" >&2; exit 2; }
[ -f "$DIR/don-outbox-done.sql" ] || { echo "Thiếu $DIR/don-outbox-done.sql" >&2; exit 2; }

# Không dọn khi đang triển khai / build (tránh tranh tài nguyên với migration)
if pgrep -f 'docker compose (build|up)|dotnet ef' >/dev/null; then echo "Đang triển khai – bỏ qua"; exit 0; fi

echo "$(date '+%F %T') dọn outbox DONE: chế độ=$CHE_DO, quá $SO_NGAY ngày, lô $LO dòng"
cd "$KT"
docker compose exec -T postgis sh -c \
  'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -X -v ON_ERROR_STOP=1 -v so_ngay="$1" -v lo="$2" -v che_do="$3" -f -' \
  _ "$SO_NGAY" "$LO" "$CHE_DO" < "$DIR/don-outbox-done.sql"
echo "$(date '+%F %T') xong"
