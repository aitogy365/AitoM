#!/usr/bin/env bash
# RS-14 (rà soát 22/12/2026) – sao lưu ClickHouse không được báo «OK» khi không xuất được gì.
#
# Bối cảnh: aito-sao-luu-ch lặp `for t in $(q …)` và `done < <(q …)` – set -e KHÔNG bắt lỗi của lệnh trong hai dạng này → ClickHouse đang
# khởi động lại / sai mật khẩu: vòng lặp chạy 0 lần, ghi manifest rỗng, in «OK … 0 phân vùng», thoát 0 → timer coi là thành công; diễn tập
# khôi phục sau đó dùng chính bảng kê rỗng.
#
# Tiêu chí nghiệm thu (docker / install / chgrp giả trong PATH – không cần ClickHouse thật):
#  S1  clickhouse-client lỗi ngay từ danh sách bảng → thoát ≠ 0, không in «OK», không có manifest mới
#  S2  danh sách bảng được nhưng truy vấn phân vùng lỗi → thoát ≠ 0, không in «OK», không có manifest mới
#  S3  ClickHouse bình thường (1 bảng, 1 phân vùng) → thoát 0, in «OK», manifest 1 dòng
set -uo pipefail

GOC="$(cd "$(dirname "$0")/../.." && pwd)"
KB="$GOC/trien-khai/sao-luu/aito-sao-luu-ch"
DAT=0; HONG=0
ok()   { echo "  ĐẠT  $1"; DAT=$((DAT + 1)); }
hong() { echo "  HỎNG $1"; HONG=$((HONG + 1)); }

chay() { # $1 = kịch bản lỗi (bang | phanvung | khong)
  local tam; tam="$(mktemp -d)"
  mkdir -p "$tam/bin" "$tam/d"
  cat > "$tam/bin/docker" <<STUB
#!/usr/bin/env bash
a="\$*"; loi="$1"
case "\$a" in
  *clickhouse-client*system.tables*) [ "\$loi" = bang ] && { echo "Code: 516. Authentication failed" >&2; exit 1; }; echo raw_reading ;;
  *clickhouse-client*system.parts*)  [ "\$loi" = phanvung ] && { echo "Connection refused" >&2; exit 210; }; printf '202612\t202612\t10\t2026-12-22 01:00:00\n' ;;
  *clickhouse-client*"SHOW CREATE"*) echo "CREATE TABLE x" ;;
  *clickhouse-client*"count()"*)     echo 10 ;;
  *clickhouse-client*)               exit 0 ;;
  cp*) out="\${@: -1}"; printf 'x' | gzip > "\$out" ;;
  *) exit 0 ;;
esac
STUB
  printf '#!/usr/bin/env bash\nfor x in "$@"; do d="$x"; done; mkdir -p "$d"\n' > "$tam/bin/install"
  printf '#!/usr/bin/env bash\nexit 0\n' > "$tam/bin/chgrp"
  chmod +x "$tam/bin/"*
  KQ="$(PATH="$tam/bin:$PATH" AITO_SAO_LUU_CH_DIR="$tam/d" bash "$KB" 2>&1)"; MA=$?
  MF="$(find "$tam/d" -maxdepth 1 -name 'manifest-*.tsv' | head -1)"
  DONG=0; [ -n "$MF" ] && DONG=$(wc -l < "$MF")
  rm -rf "$tam"
}

echo "RS-14 – sao lưu ClickHouse báo lỗi đúng"
for loi in bang phanvung; do
  chay "$loi"
  if [ "$MA" -ne 0 ] && ! grep -q '^OK ' <<<"$KQ" && [ -z "$MF" ]; then ok "S ClickHouse lỗi ($loi) → thoát $MA, không OK, không manifest"
  else hong "S ClickHouse lỗi ($loi) → thoát $MA, manifest='${MF:-}' – $(tail -1 <<<"$KQ")"; fi
done
chay khong
if [ "$MA" -eq 0 ] && grep -q '^OK ' <<<"$KQ" && [ "$DONG" -eq 1 ]; then ok "S3 bình thường → OK, manifest 1 dòng"; else hong "S3 bình thường → thoát $MA, $DONG dòng – $(tail -2 <<<"$KQ")"; fi

echo "Kết quả: $DAT đạt, $HONG hỏng"
[[ $HONG -eq 0 ]]
