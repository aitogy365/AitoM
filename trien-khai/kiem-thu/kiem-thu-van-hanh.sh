#!/usr/bin/env bash
# RS-16 (rà soát 22/12/2026) – kịch bản triển khai trên VPS (trien-khai/van-hanh) báo đúng kết quả.
#
#  V1  doi-tag.sh: API không «healthy» sau thời gian chờ → thoát ≠ 0, .env QUAY LẠI thẻ cũ, khởi động lại bản cũ
#      (trước: vẫn thoát 0 – bản hỏng được coi là đã triển khai, .env đã đổi, không quay lui)
#  V2  doi-tag.sh: API healthy → thoát 0, .env thẻ mới
#  V3  sao-luu-truoc-trien-khai.sh: KHÔNG thực thi .env như mã shell (mật khẩu chứa $(…) / dấu `) – trước: «. ./.env» chạy với quyền root
#  V4  sao-luu-truoc-trien-khai.sh: pg_dump lỗi → thoát ≠ 0, không để lại tệp truoc-*.dump dở dang (trước: tệp dở dang được tính vào 8 bản giữ)
# docker / curl / sleep giả trong PATH – không cần VPS.
set -uo pipefail

GOC="$(cd "$(dirname "$0")/../.." && pwd)"
VH="$GOC/trien-khai/van-hanh"
DAT=0; HONG=0
ok()   { echo "  ĐẠT  $1"; DAT=$((DAT + 1)); }
hong() { echo "  HỎNG $1"; HONG=$((HONG + 1)); }

moi_truong() { # $1 = trạng thái sức khỏe API (healthy | unhealthy); $2 = pg_dump lỗi (0/1)
  T="$(mktemp -d)"; mkdir -p "$T/bin" "$T/env" "$T/pg"
  printf 'API_TAG=1111111\nAPI_TAG_THU_NHAN=1111111\nPOSTGRES_USER=aito\nPOSTGRES_DB=aito\nPOSTGRES_PASSWORD=ab$(touch %s/DA-CHAY)cd\n' "$T" > "$T/env/.env"
  cat > "$T/bin/docker" <<STUB
#!/usr/bin/env bash
a="\$*"; echo "\$a" >> "$T/docker.log"
case "\$a" in
  "image inspect"*) exit 0 ;;
  "compose up"*) exit 0 ;;
  "inspect -f {{.State.Health.Status}}"*) echo "$1" ;;
  exec*pg_dump*) [ "$2" = 1 ] && { printf 'PGDMP-do-dang'; echo "pg_dump: error: connection lost" >&2; exit 1; }; printf 'PGDMP-day-du' ;;
  exec*pg_restore*) echo "1; TABLE DATA x" ;;
  *) exit 0 ;;
esac
STUB
  cat > "$T/bin/curl" <<'STUB'
#!/usr/bin/env bash
case "$*" in
  *api.github.com*) echo '{"check_runs":[{"name":"dotnet","conclusion":"success"},{"name":"web","conclusion":"success"}]}' ;;
  *) echo "200" ;;
esac
STUB
  printf '#!/usr/bin/env bash\nexit 0\n' > "$T/bin/sleep"
  python3 -c 1 >/dev/null 2>&1 || printf '#!/usr/bin/env bash\nexec python "$@"\n' > "$T/bin/python3"   # máy Windows: python3 = lối tắt Store
  chmod +x "$T/bin/"*
}
env_tag() { grep '^API_TAG=' "$T/env/.env" | cut -d= -f2; }

echo "RS-16 – kịch bản triển khai VPS"
moi_truong unhealthy 0
KQ="$(cd "$T" && PATH="$T/bin:$PATH" GITHUB_TOKEN=x AITO_DIR="$T/env" bash "$VH/doi-tag.sh" 2222222 2>&1)"; MA=$?
up_cu=$(grep -c 'compose up' "$T/docker.log")
if [ "$MA" -ne 0 ] && [ "$(env_tag)" = 1111111 ] && [ "$up_cu" -ge 2 ]; then ok "V1 API không khỏe → thoát $MA, .env quay về 1111111, khởi động lại bản cũ"
else hong "V1 API không khỏe → thoát $MA, .env API_TAG=$(env_tag), compose up $up_cu lần – $(tail -1 <<<"$KQ")"; fi
rm -rf "$T"

moi_truong healthy 0
KQ="$(cd "$T" && PATH="$T/bin:$PATH" GITHUB_TOKEN=x AITO_DIR="$T/env" bash "$VH/doi-tag.sh" 2222222 2>&1)"; MA=$?
if [ "$MA" -eq 0 ] && [ "$(env_tag)" = 2222222 ]; then ok "V2 API khỏe → thoát 0, thẻ mới"; else hong "V2 API khỏe → thoát $MA, API_TAG=$(env_tag) – $(tail -1 <<<"$KQ")"; fi
rm -rf "$T"

moi_truong healthy 0
KQ="$(PATH="$T/bin:$PATH" AITO_DIR="$T/env" AITO_PG_BACKUP_DIR="$T/pg" bash "$VH/sao-luu-truoc-trien-khai.sh" 2222222 2>&1)"; MA=$?
if [ ! -e "$T/DA-CHAY" ]; then ok "V3 không thực thi .env như mã shell"; else hong "V3 .env bị thực thi (\$(touch …) đã chạy)"; fi
if [ "$MA" -eq 0 ] && [ -n "$(find "$T/pg" -name 'truoc-2222222-*.dump' -size +0)" ]; then ok "V3 sao lưu bình thường → tệp dump"; else hong "V3 sao lưu bình thường → thoát $MA – $(tail -1 <<<"$KQ")"; fi
rm -rf "$T"

moi_truong healthy 1
KQ="$(PATH="$T/bin:$PATH" AITO_DIR="$T/env" AITO_PG_BACKUP_DIR="$T/pg" bash "$VH/sao-luu-truoc-trien-khai.sh" 2222222 2>&1)"; MA=$?
if [ "$MA" -ne 0 ] && [ -z "$(find "$T/pg" -name 'truoc-*' 2>/dev/null)" ]; then ok "V4 pg_dump lỗi → thoát $MA, không để lại tệp dở dang"
else hong "V4 pg_dump lỗi → thoát $MA, còn: $(find "$T/pg" -name 'truoc-*' 2>/dev/null | xargs -r basename -a)"; fi
rm -rf "$T"

echo "Kết quả: $DAT đạt, $HONG hỏng"
[[ $HONG -eq 0 ]]
