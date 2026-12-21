#!/usr/bin/env bash
# QM-18 (21/12/2026) – nhật ký hệ thống ClickHouse không được phình vô hạn trên VPS.
#
# Bối cảnh: dọn VPS 21/12/2026 thấy system.processors_profile_log 3,5 GiB + query_log 3,4 GiB + part_log 248 MiB
# + opentelemetry_span_log 47 MiB (≈ 7,2 GiB, gấp ~20 lần số liệu đo thật 355 MiB). Tệp cấu hình chỉ tắt 5 loại log,
# sót các loại trên; ClickHouse mặc định KHÔNG đặt hạn giữ cho nhật ký hệ thống.
#
# Tiêu chí nghiệm thu (tệp trien-khai/clickhouse/config.d/aito-kiem-thu.xml – dùng cho cả compose kiểm thử và chính thức):
#  N1  tắt (remove="1") các log chẩn đoán không dùng: processors_profile_log, opentelemetry_span_log, query_metric_log,
#      cùng 5 loại đã tắt từ trước (query_thread_log, trace_log, text_log, asynchronous_metric_log, metric_log)
#  N2  query_log, part_log, asynchronous_insert_log, error_log: còn giữ để chẩn đoán nhưng có TTL ≤ 7 ngày
#  N3  tệp là XML hợp lệ
#  N4  cả hai compose (kiểm thử + chính thức) đều gắn tệp này vào config.d
set -uo pipefail

GOC="$(cd "$(dirname "$0")/../.." && pwd)"
CAU_HINH="$GOC/trien-khai/clickhouse/config.d/aito-kiem-thu.xml"
DAT=0; HONG=0
ok()   { echo "  ĐẠT  $1"; DAT=$((DAT + 1)); }
hong() { echo "  HỎNG $1"; HONG=$((HONG + 1)); }

echo "QM-18 – nhật ký hệ thống ClickHouse"

# Bỏ chú thích XML trước khi dò để chữ trong chú thích không làm test đạt giả.
NOI_DUNG="$(sed -e ':a' -e 'N' -e '$!ba' -e 's/<!--[^>]*-->//g' "$CAU_HINH")"

for log in processors_profile_log opentelemetry_span_log query_metric_log query_thread_log trace_log text_log asynchronous_metric_log metric_log; do
  if grep -Eq "<$log[[:space:]]+remove=\"1\"[[:space:]]*/>" <<<"$NOI_DUNG"; then ok "N1 tắt $log"; else hong "N1 chưa tắt $log"; fi
done

for log in query_log part_log asynchronous_insert_log error_log; do
  khoi="$(tr -d '\n' <<<"$NOI_DUNG" | grep -Eo "<$log>.*</$log>" | head -1)"
  ngay="$(grep -Eo '<ttl>[^<]*INTERVAL[[:space:]]+[0-9]+[[:space:]]+DAY[^<]*</ttl>' <<<"$khoi" | grep -Eo '[0-9]+[[:space:]]+DAY' | grep -Eo '[0-9]+' | head -1)"
  if [ -n "$ngay" ] && [ "$ngay" -ge 1 ] && [ "$ngay" -le 7 ]; then ok "N2 $log giữ $ngay ngày"; else hong "N2 $log chưa có TTL ≤ 7 ngày"; fi
done

if python3 -c "pass" >/dev/null 2>&1; then  # Windows: python3 có thể chỉ là lối tắt Microsoft Store
  if python3 -c "import sys, xml.dom.minidom as m; m.parse(sys.argv[1])" "$CAU_HINH" 2>/dev/null; then ok "N3 XML hợp lệ"; else hong "N3 XML không hợp lệ"; fi
else
  echo "  BỎ QUA N3 (không có python3)"
fi

for c in compose.kiem-thu.yaml compose.chinh-thuc.yaml; do
  if grep -q 'clickhouse/config.d/aito-kiem-thu.xml:/etc/clickhouse-server/config.d/' "$GOC/trien-khai/compose/$c"; then ok "N4 $c gắn tệp cấu hình"; else hong "N4 $c thiếu tệp cấu hình"; fi
done

echo "Kết quả: $DAT đạt, $HONG hỏng"
[ "$HONG" -eq 0 ]
