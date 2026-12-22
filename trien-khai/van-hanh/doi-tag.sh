#!/usr/bin/env bash
# Đổi API_TAG sang $1 và khởi động lại MỌI dịch vụ dùng image aitomonitoring/api; chờ API healthy (không in bí mật) – không khỏe thì quay lại bản cũ, thoát 6.
# Cách dùng trên VPS: sudo bash /opt/aitomonitoring/van-hanh/doi-tag.sh <commit> [--thu-nhan]
# AR2 (R04, 19/12/2026): tiến trình thu nhận (dịch vụ thu-nhan) có thẻ riêng API_TAG_THU_NHAN – mặc định KHÔNG đổi (triển khai API không làm
# dừng hỏi số liệu). Chỉ thêm --thu-nhan khi commit có thay đổi ở phần thu nhận (Gateway/, Ingestion/, TimeSeries/, Alarms/, Engineering/…).
# 04/12/2026: đưa vào kho mã; bản cũ chỉ "up -d api" → damsafe-worker và geoconvert-worker vẫn chạy image cũ (d828251) nhiều ngày.
set -euo pipefail
MT=${AITO_MOI_TRUONG:-kiem-thu}   # RS-25: kiem-thu | chinh-thuc – dự án compose aitomonitoring-$MT, thư mục /opt/aitomonitoring/$MT
case "$MT" in kiem-thu|chinh-thuc) ;; *) echo "AITO_MOI_TRUONG không hợp lệ: $MT (kiem-thu | chinh-thuc)" >&2; exit 2 ;; esac
SL=/var/backups/aitomonitoring; [ "$MT" = kiem-thu ] || SL=$SL/$MT   # sao lưu: môi trường kiểm thử giữ đường cũ
h=${1:?thiếu mã commit}
THU_NHAN=0; [ "${2:-}" = "--thu-nhan" ] && THU_NHAN=1
[[ "$h" =~ ^[0-9a-f]{7}$ ]] || { echo "mã commit không hợp lệ: $h" >&2; exit 2; }
docker image inspect "aitomonitoring/api:$h" >/dev/null 2>&1 || { echo "chưa có image aitomonitoring/api:$h – build trước" >&2; exit 3; }

# A1 (R04, 16/12/2026): CỔNG CHẶN – chỉ triển khai commit có CI "kiem-thu" XANH (cả job dotnet và web). Không có cách bỏ qua.
# Token đọc GitHub (quyền checks:read, kho private): biến GITHUB_TOKEN hoặc tệp /opt/aitomonitoring/van-hanh/.github-token (chmod 600, KHÔNG đưa vào kho).
REPO=${AITO_REPO:-aitogy365/AitoM}
tok=${GITHUB_TOKEN:-$(cat /opt/aitomonitoring/van-hanh/.github-token 2>/dev/null || true)}
[ -n "$tok" ] || { echo "TỪ CHỐI: thiếu token GitHub để kiểm tra CI của $h" >&2; exit 4; }
runs=$(curl -fsS -H "Authorization: Bearer $tok" -H "Accept: application/vnd.github+json" \
  "https://api.github.com/repos/$REPO/commits/$h/check-runs?per_page=100") || { echo "TỪ CHỐI: không đọc được trạng thái CI của $h" >&2; exit 4; }
for job in dotnet web; do
  c=$(printf '%s' "$runs" | python3 -c "import json,sys; r=[x for x in json.load(sys.stdin)['check_runs'] if x['name']==sys.argv[1]]; print(r[0]['conclusion'] if r else 'missing')" "$job")
  [ "$c" = success ] || { echo "TỪ CHỐI: CI job '$job' của $h = $c (phải success)" >&2; exit 5; }
done
echo "CI của $h: dotnet + web xanh – cho phép triển khai"
cd "${AITO_DIR:-/opt/aitomonitoring/$MT}"   # AITO_DIR chỉ cho kiểm thử (RS-16)
old=$(grep '^API_TAG=' .env | cut -d= -f2)
sed -i "s/^API_TAG=.*/API_TAG=$h/" .env
echo "API_TAG $old -> $(grep '^API_TAG=' .env | cut -d= -f2)"
SERVICES="api geoconvert-worker damsafe-worker"
# AR2: ghim thẻ thu-nhan trong .env (nếu chưa có thì giữ thẻ cũ) – «docker compose up -d» toàn bộ cũng không vô tình đổi tiến trình thu nhận
grep -q '^API_TAG_THU_NHAN=' .env || echo "API_TAG_THU_NHAN=$old" >> .env
old_tn=$(grep '^API_TAG_THU_NHAN=' .env | cut -d= -f2)
if [ "$THU_NHAN" = 1 ]; then
  sed -i "s/^API_TAG_THU_NHAN=.*/API_TAG_THU_NHAN=$h/" .env
  SERVICES="$SERVICES thu-nhan"
fi
echo "API_TAG_THU_NHAN = $(grep '^API_TAG_THU_NHAN=' .env | cut -d= -f2)"
docker compose up -d $SERVICES >/tmp/doi-tag.log 2>&1 || { tail -20 /tmp/doi-tag.log; exit 1; }
# RS-16 (22/12/2026): trước đây hết thời gian chờ mà API vẫn chưa healthy thì kịch bản VẪN thoát 0 (bản hỏng coi như đã triển khai, .env đã đổi,
# không quay lui). Nay: không healthy → QUAY LẠI thẻ cũ trong .env, khởi động lại bản cũ, thoát 6.
khoe() { # $1 = container, $2 = số lần thử (5 s/lần)
  local i s=none
  for i in $(seq 1 "$2"); do
    s=$(docker inspect -f '{{.State.Health.Status}}' "$1" 2>/dev/null || echo none)
    [ "$s" = healthy ] && return 0
    sleep 5
  done
  echo "$1: $s sau $(( $2 * 5 )) s" >&2
  return 1
}
loi=0
khoe aitomonitoring-$MT-api-1 30 || loi=1
if [ "$THU_NHAN" = 1 ]; then khoe aitomonitoring-$MT-thu-nhan-1 40 && echo "thu-nhan: healthy" || loi=1; fi
if [ "$loi" = 1 ]; then
  echo "LỖI: bản $h không khỏe – QUAY LẠI API_TAG=$old, API_TAG_THU_NHAN=$old_tn" >&2
  docker logs --since 5m aitomonitoring-$MT-api-1 2>&1 | grep -iE "fail|error|exception" | grep -v libgssapi | tail -10 >&2 || true
  sed -i "s/^API_TAG=.*/API_TAG=$old/" .env
  sed -i "s/^API_TAG_THU_NHAN=.*/API_TAG_THU_NHAN=$old_tn/" .env
  docker compose up -d $SERVICES >>/tmp/doi-tag.log 2>&1 || { tail -20 /tmp/doi-tag.log >&2; echo "LỖI: khởi động lại bản cũ cũng thất bại – kiểm tra ngay" >&2; }
  exit 6
fi
for s in $SERVICES; do docker ps --filter "name=aitomonitoring-$MT-$s-1" --format '{{.Names}}: {{.Image}} {{.Status}}'; done
curl -s -o /dev/null -w 'GET / -> %{http_code}\n' http://127.0.0.1:8080/
curl -s -o /dev/null -w 'GET /api/v1/projects (chua dang nhap) -> %{http_code}\n' http://127.0.0.1:8080/api/v1/projects
docker logs --since 3m aitomonitoring-$MT-api-1 2>&1 | grep -iE "fail|error|exception" | grep -v libgssapi | head -5 || true
