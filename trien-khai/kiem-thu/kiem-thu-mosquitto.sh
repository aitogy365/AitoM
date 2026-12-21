#!/usr/bin/env bash
# VH1 (19/12/2026) – kiểm thử kịch bản vận hành Mosquitto bằng lệnh docker/install GIẢ (không cần VPS, không cần root).
#
# Bối cảnh: 16/12/2026 nhà cung cấp tắt VPS; khi khởi động lại Docker bật mọi container TRỪ mosquitto
# → DEMO6 mất số liệu 14:00–15:05. Nguyên nhân: cap-nhat-chung-chi.sh dùng «docker kill -s HUP» để nạp lại
# chứng chỉ; Docker coi mọi «docker kill» là dừng thủ công (HasBeenManuallyStopped=true, tắt restart-manager)
# nên chính sách restart unless-stopped không còn hiệu lực – kể cả khi mosquitto tự sập.
#
# Tiêu chí nghiệm thu:
#  T1  cap-nhat-chung-chi.sh KHÔNG gọi «docker kill»; nạp lại bằng HUP gửi từ BÊN TRONG container (docker exec … kill -HUP 1).
#  T2  aito-giam-sat-mqtt: container không chạy (exited/created/không tồn tại) → «docker compose up -d mosquitto».
#  T3  container đang chạy, healthy/starting/không có healthcheck → không làm gì.
#  T4  unhealthy lần 1 → chỉ ghi cảnh báo; unhealthy lần 2 liên tiếp → «docker restart»; healthy trở lại → xóa bộ đếm.
#  T5  giám sát không bao giờ dùng «docker kill».
#  T6  bộ hẹn giờ chạy sau khởi động và định kỳ ≤ 5 phút.
#
# QM-01 (21/12/2026, quy mô 1000 cảm biến – quy tắc C1 «không mất số liệu đo gốc»): mosquitto.conf phải giữ được hàng đợi bản tin
# QoS 1 của tiến trình thu-nhan trong lúc thu-nhan / PostgreSQL dừng. Mặc định Mosquitto chỉ giữ 1000 bản tin/client (vượt thì BỎ)
# và chỉ ghi đĩa mỗi 1800 s (môi giới sập giữa chừng → mất tới 30 phút hàng đợi).
#  T7a persistence true (phiên bền + hàng đợi sống qua khởi động lại môi giới)
#  T7b max_queued_messages = 0 (không giới hạn số bản tin) hoặc ≥ 200000
#  T7c max_queued_bytes có giới hạn (0 < x ≤ 1 GiB – hàng đợi nằm trong RAM của Mosquitto)
#  T7d autosave_interval trong (0; 60] giây + autosave_on_changes false (để autosave_interval tính bằng giây)
#  T7e giữ nguyên bảo mật: allow_anonymous false + dynamic-security + TLS 8883
set -uo pipefail

GOC="$(cd "$(dirname "$0")/../.." && pwd)"
CAP_NHAT="$GOC/trien-khai/mosquitto/cap-nhat-chung-chi.sh"
GIAM_SAT="$GOC/trien-khai/mosquitto/aito-giam-sat-mqtt"
HEN_GIO="$GOC/trien-khai/mosquitto/aito-giam-sat-mqtt.timer"

TAM="$(mktemp -d)"; trap 'rm -rf "$TAM"' EXIT
mkdir -p "$TAM/bin" "$TAM/thu-muc/certbot/conf/live/mqtt.aitogy.vn" "$TAM/thu-muc/mosquitto/certs"
LOG="$TAM/lenh.log"

# docker giả: ghi lại lệnh; trạng thái container lấy từ biến GIA_TRANG_THAI / GIA_SUC_KHOE.
cat > "$TAM/bin/docker" <<'EOF'
#!/usr/bin/env bash
echo "docker $*" >> "$GIA_LOG"
if [ "${1:-}" = inspect ]; then
  [ "${GIA_TRANG_THAI:-}" = khong-co ] && { echo "Error: No such object" >&2; exit 1; }
  case "$*" in
    *Health*) echo "${GIA_SUC_KHOE:-}";;
    *) echo "${GIA_TRANG_THAI:-running}";;
  esac
fi
exit 0
EOF
cat > "$TAM/bin/install" <<'EOF'
#!/usr/bin/env bash
echo "install $*" >> "$GIA_LOG"
EOF
chmod +x "$TAM/bin/docker" "$TAM/bin/install"

export PATH="$TAM/bin:$PATH" GIA_LOG="$LOG" AITO_THU_MUC="$TAM/thu-muc" AITO_TRANG_THAI="$TAM/dem"

DAT=0; HONG=0
kiem() { # kiem <tên> <điều kiện bash>
  if eval "$2"; then echo "ĐẠT  $1"; DAT=$((DAT+1)); else echo "HỎNG $1"; echo "      lệnh đã gọi:"; sed 's/^/        /' "$LOG" 2>/dev/null; HONG=$((HONG+1)); fi
}
khong_chu_thich() { grep -vE '^[[:space:]]*#' "$1"; }  # bỏ dòng chú thích khi kiểm tra tĩnh
chay_giam_sat() { : > "$LOG"; GIA_TRANG_THAI="$1" GIA_SUC_KHOE="$2" bash "$GIAM_SAT" > "$TAM/ra.txt" 2>&1; }

# ---------- T1 ----------
: > "$LOG"
bash "$CAP_NHAT" > /dev/null 2>&1
kiem "T1a cap-nhat-chung-chi không chứa và không gọi docker kill" '! khong_chu_thich "$CAP_NHAT" | grep -qE "docker[[:space:]]+kill" && ! grep -q "^docker kill" "$LOG"'
kiem "T1b nạp lại bằng HUP gửi trong container" 'grep -q "^docker exec aitomonitoring-kiem-thu-mosquitto-1 kill -HUP 1$" "$LOG"'
kiem "T1c vẫn chép đủ 2 tệp chứng chỉ" '[ "$(grep -c "^install " "$LOG")" -eq 2 ]'

# ---------- T2 ----------
if [ ! -f "$GIAM_SAT" ]; then
  kiem "T2–T6 có kịch bản aito-giam-sat-mqtt" 'false'
else
  for tt in exited created dead khong-co; do
    rm -f "$TAM/dem"; chay_giam_sat "$tt" ""
    kiem "T2 trạng thái '$tt' → compose up -d mosquitto" 'grep -q "^docker compose up -d mosquitto$" "$LOG"'
  done

  # ---------- T3 ----------
  for sk in healthy starting ""; do
    rm -f "$TAM/dem"; chay_giam_sat running "$sk"
    kiem "T3 running/'${sk:-không healthcheck}' → không can thiệp" '! grep -qE "^docker (compose|restart|start|stop|kill)" "$LOG"'
  done

  # ---------- T4 ----------
  rm -f "$TAM/dem"
  chay_giam_sat running unhealthy
  kiem "T4a unhealthy lần 1 → chưa khởi động lại" '! grep -qE "^docker (restart|compose)" "$LOG"'
  chay_giam_sat running unhealthy
  kiem "T4b unhealthy lần 2 liên tiếp → docker restart" 'grep -q "^docker restart aitomonitoring-kiem-thu-mosquitto-1$" "$LOG"'
  chay_giam_sat running unhealthy
  kiem "T4c sau khi restart bộ đếm về 0 (lần kế chỉ cảnh báo)" '! grep -q "^docker restart" "$LOG"'
  chay_giam_sat running healthy
  chay_giam_sat running unhealthy
  kiem "T4d healthy xen giữa → xóa bộ đếm" '! grep -q "^docker restart" "$LOG"'

  # ---------- T5 ----------
  kiem "T5 giám sát không chứa docker kill" '! khong_chu_thich "$GIAM_SAT" | grep -qE "docker[[:space:]]+kill"'

  # ---------- T6 ----------
  kiem "T6a hẹn giờ chạy sau khởi động" 'grep -qE "^OnBootSec=" "$HEN_GIO"'
  kiem "T6b chu kỳ ≤ 5 phút" 'v=$(sed -n "s/^OnUnitActiveSec=\([0-9]*\)min$/\1/p" "$HEN_GIO"); [ -n "$v" ] && [ "$v" -le 5 ]'
fi

# ---------- T7 (QM-01) ----------
CONF="$GOC/trien-khai/mosquitto/mosquitto.conf"
gia_tri() { khong_chu_thich "$CONF" | sed -n "s/^[[:space:]]*$1[[:space:]][[:space:]]*\([^[:space:]]*\).*$/\1/p" | tail -n 1; }
kiem "T7a persistence true" '[ "$(gia_tri persistence)" = true ]'
kiem "T7b max_queued_messages = 0 hoặc ≥ 200000" 'v=$(gia_tri max_queued_messages); [ -n "$v" ] && { [ "$v" -eq 0 ] || [ "$v" -ge 200000 ]; }'
kiem "T7c max_queued_bytes có giới hạn (0 < x ≤ 1 GiB)" 'v=$(gia_tri max_queued_bytes); [ -n "$v" ] && [ "$v" -gt 0 ] && [ "$v" -le 1073741824 ]'
kiem "T7d autosave_interval trong (0; 60] giây" 'v=$(gia_tri autosave_interval); [ -n "$v" ] && [ "$v" -gt 0 ] && [ "$v" -le 60 ]'
kiem "T7d autosave_on_changes false" '[ "$(gia_tri autosave_on_changes)" = false ]'
kiem "T7e giữ bảo mật: allow_anonymous false" '[ "$(gia_tri allow_anonymous)" = false ]'
kiem "T7e giữ bảo mật: dynamic-security" 'khong_chu_thich "$CONF" | grep -qE "^plugin[[:space:]]+/usr/lib/mosquitto_dynamic_security\.so$"'
kiem "T7e giữ bảo mật: TLS 8883" 'khong_chu_thich "$CONF" | grep -qE "^listener[[:space:]]+8883$" && [ -n "$(gia_tri certfile)" ] && [ -n "$(gia_tri keyfile)" ]'

echo "---- Tổng: $DAT đạt, $HONG hỏng"
[ "$HONG" -eq 0 ]
