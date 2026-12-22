#!/usr/bin/env bash
# RS-25 (rà soát 22/12/2026) – kịch bản vận hành dùng được cho cả môi trường kiểm thử và chính thức.
#
# Bối cảnh: sao lưu, dọn đĩa, đổi thẻ, sao lưu trước triển khai, diễn tập khôi phục… ghi cứng «aitomonitoring-kiem-thu-…» và
# /opt/aitomonitoring/kiem-thu → bật compose.chinh-thuc.yaml (dự án «aitomonitoring-chinh-thuc») thì không có sao lưu, doi-tag không áp được.
#
#  M1  không kịch bản nào trong sao-luu/, don-dep/, van-hanh/ còn ghi cứng tên container / thư mục của môi trường kiểm thử
#  M2  mọi kịch bản đó đọc AITO_MOI_TRUONG (mặc định kiem-thu) và từ chối giá trị lạ
#  M3  doi-tag.sh với AITO_MOI_TRUONG=chinh-thuc hỏi sức khỏe container aitomonitoring-chinh-thuc-api-1 (docker / curl giả)
set -uo pipefail

GOC="$(cd "$(dirname "$0")/../.." && pwd)"
DAT=0; HONG=0
ok()   { echo "  ĐẠT  $1"; DAT=$((DAT + 1)); }
hong() { echo "  HỎNG $1"; HONG=$((HONG + 1)); }

echo "RS-25 – kịch bản vận hành theo môi trường"
for f in sao-luu/aito-sao-luu-pg sao-luu/aito-sao-luu-ch sao-luu/dien-tap-khoi-phuc.sh don-dep/aito-don-dep \
         van-hanh/doi-tag.sh van-hanh/sao-luu-truoc-trien-khai.sh van-hanh/kiem-thu-tich-hop.sh; do
  F="$GOC/trien-khai/$f"
  cung=$(grep -nE 'aitomonitoring-kiem-thu[-_]|/opt/aitomonitoring/kiem-thu' "$F" | grep -v '^[0-9]*:[[:space:]]*#' || true)
  if [ -z "$cung" ]; then ok "M1 $f"; else hong "M1 $f còn ghi cứng: $(head -1 <<<"$cung")"; fi
  if grep -q 'AITO_MOI_TRUONG:-kiem-thu' "$F" && grep -q 'kiem-thu|chinh-thuc' "$F"; then ok "M2 $f"; else hong "M2 $f chưa đọc / kiểm AITO_MOI_TRUONG"; fi
done

T="$(mktemp -d)"; mkdir -p "$T/bin" "$T/env"
printf 'API_TAG=1111111\nAPI_TAG_THU_NHAN=1111111\n' > "$T/env/.env"
cat > "$T/bin/docker" <<STUB
#!/usr/bin/env bash
echo "\$*" >> "$T/docker.log"
case "\$*" in "inspect -f {{.State.Health.Status}}"*) echo healthy ;; *) exit 0 ;; esac
STUB
printf '#!/usr/bin/env bash\ncase "$*" in *api.github.com*) echo %s ;; *) echo 200 ;; esac\n' "'{\"check_runs\":[{\"name\":\"dotnet\",\"conclusion\":\"success\"},{\"name\":\"web\",\"conclusion\":\"success\"}]}'" > "$T/bin/curl"
printf '#!/usr/bin/env bash\nexit 0\n' > "$T/bin/sleep"
python3 -c 1 >/dev/null 2>&1 || printf '#!/usr/bin/env bash\nexec python "$@"\n' > "$T/bin/python3"
chmod +x "$T/bin/"*
(cd "$T" && PATH="$T/bin:$PATH" GITHUB_TOKEN=x AITO_DIR="$T/env" AITO_MOI_TRUONG=chinh-thuc bash "$GOC/trien-khai/van-hanh/doi-tag.sh" 2222222 >/dev/null 2>&1); MA=$?
if [ "$MA" -eq 0 ] && grep -q 'aitomonitoring-chinh-thuc-api-1' "$T/docker.log" && ! grep -q 'kiem-thu' "$T/docker.log"; then ok "M3 doi-tag chính thức → container chinh-thuc"
else hong "M3 doi-tag chính thức → thoát $MA; $(grep -o 'aitomonitoring-[a-z-]*-api-1' "$T/docker.log" 2>/dev/null | head -1)"; fi
rm -rf "$T"

echo "Kết quả: $DAT đạt, $HONG hỏng"
[[ $HONG -eq 0 ]]
