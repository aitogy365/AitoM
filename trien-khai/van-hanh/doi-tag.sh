#!/usr/bin/env bash
# Đổi API_TAG sang $1 và khởi động lại MỌI dịch vụ dùng image aitomonitoring/api; chờ API healthy (không in bí mật).
# Cách dùng trên VPS: sudo bash /opt/aitomonitoring/van-hanh/doi-tag.sh <commit>
# 04/12/2026: đưa vào kho mã; bản cũ chỉ "up -d api" → damsafe-worker và geoconvert-worker vẫn chạy image cũ (d828251) nhiều ngày.
set -euo pipefail
h=${1:?thiếu mã commit}
[[ "$h" =~ ^[0-9a-f]{7}$ ]] || { echo "mã commit không hợp lệ: $h" >&2; exit 2; }
docker image inspect "aitomonitoring/api:$h" >/dev/null 2>&1 || { echo "chưa có image aitomonitoring/api:$h – build trước" >&2; exit 3; }
cd /opt/aitomonitoring/kiem-thu
old=$(grep '^API_TAG=' .env | cut -d= -f2)
sed -i "s/^API_TAG=.*/API_TAG=$h/" .env
echo "API_TAG $old -> $(grep '^API_TAG=' .env | cut -d= -f2)"
SERVICES="api geoconvert-worker damsafe-worker"
docker compose up -d $SERVICES >/tmp/doi-tag.log 2>&1 || { tail -20 /tmp/doi-tag.log; exit 1; }
for i in $(seq 1 30); do
  s=$(docker inspect -f '{{.State.Health.Status}}' aitomonitoring-kiem-thu-api-1 2>/dev/null || echo none)
  [ "$s" = healthy ] && break
  sleep 5
done
for s in $SERVICES; do docker ps --filter "name=aitomonitoring-kiem-thu-$s-1" --format '{{.Names}}: {{.Image}} {{.Status}}'; done
curl -s -o /dev/null -w 'GET / -> %{http_code}\n' http://127.0.0.1:8080/
curl -s -o /dev/null -w 'GET /api/v1/projects (chua dang nhap) -> %{http_code}\n' http://127.0.0.1:8080/api/v1/projects
docker logs --since 3m aitomonitoring-kiem-thu-api-1 2>&1 | grep -iE "fail|error|exception" | grep -v libgssapi | head -5 || true
