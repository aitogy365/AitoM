#!/usr/bin/env bash
# RS-15 (rà soát 22/12/2026) – kịch bản dọn đĩa không được dừng hẳn khi không có container giả lập.
#
# Bối cảnh: aito-don-dep đọc ảnh của container «mau-thiet-bi» dưới set -e -o pipefail → tắt profile «mau» (hoặc môi trường chính thức – không có
# giả lập theo AR1) là kịch bản thoát lỗi TRƯỚC mọi bước dọn; ảnh / mã nguồn / bộ đệm build tích tụ (VPS từng đầy 99 %).
#
# Tiêu chí nghiệm thu (docker / pgrep giả trong PATH, chế độ «xem» – không xóa gì):
#  D1  không có container giả lập → thoát 0, vẫn liệt kê ảnh API cũ cần xóa, KHÔNG xóa ảnh giả lập nào
#  D2  có container giả lập → như cũ: giữ ảnh giả lập đang chạy, liệt kê ảnh giả lập cũ
#  D3  không xác định được ảnh API đang chạy → vẫn dừng (an toàn)
set -uo pipefail

GOC="$(cd "$(dirname "$0")/../.." && pwd)"
KB="$GOC/trien-khai/don-dep/aito-don-dep"
DAT=0; HONG=0
ok()   { echo "  ĐẠT  $1"; DAT=$((DAT + 1)); }
hong() { echo "  HỎNG $1"; HONG=$((HONG + 1)); }

chay() { # $1 = co-gia-lap | khong-gia-lap | khong-api
  local tam; tam="$(mktemp -d)"; mkdir -p "$tam/bin"
  cat > "$tam/bin/docker" <<STUB
#!/usr/bin/env bash
a="\$*"; kb="$1"
case "\$a" in
  "inspect -f {{.Config.Image}} aitomonitoring-kiem-thu-api-1") [ "\$kb" = khong-api ] && { echo "Error: No such object" >&2; exit 1; }; echo "aitomonitoring/api:aaaaaaa" ;;
  "inspect -f {{.Config.Image}} aitomonitoring-kiem-thu-mau-thiet-bi-1") [ "\$kb" = co-gia-lap ] || { echo "Error: No such object" >&2; exit 1; }; echo "aitomonitoring/gia-lap-mau:1111111" ;;
  "images aitomonitoring/api "*) printf '2026-12-22|aaaaaaa\n2026-12-21|bbbbbbb\n2026-12-20|ccccccc\n2026-12-19|ddddddd\n2026-12-18|eeeeeee\n' ;;
  "images aitomonitoring/gia-lap-mau "*) printf '1111111\n2222222\n' ;;
  *) exit 0 ;;
esac
STUB
  printf '#!/usr/bin/env bash\nexit 1\n' > "$tam/bin/pgrep"
  chmod +x "$tam/bin/"*
  KQ="$(PATH="$tam/bin:$PATH" bash "$KB" xem 2>&1)"; MA=$?
  rm -rf "$tam"
}

echo "RS-15 – dọn đĩa khi không có giả lập"
chay khong-gia-lap
if [ "$MA" -eq 0 ] && grep -q 'aitomonitoring/api:eeeeeee' <<<"$KQ" && ! grep -q 'gia-lap-mau:' <<<"$KQ"; then ok "D1 không giả lập → vẫn dọn ảnh API, không xóa ảnh giả lập"
else hong "D1 không giả lập → thoát $MA – $(tail -2 <<<"$KQ")"; fi
chay co-gia-lap
if [ "$MA" -eq 0 ] && grep -q 'gia-lap-mau:2222222' <<<"$KQ" && ! grep -q 'gia-lap-mau:1111111$' <<<"$KQ"; then ok "D2 có giả lập → giữ bản đang chạy, liệt kê bản cũ"
else hong "D2 có giả lập → thoát $MA – $(tail -3 <<<"$KQ")"; fi
chay khong-api
if [ "$MA" -ne 0 ]; then ok "D3 không xác định được ảnh API → dừng"; else hong "D3 không xác định được ảnh API mà vẫn chạy"; fi

echo "Kết quả: $DAT đạt, $HONG hỏng"
[[ $HONG -eq 0 ]]
