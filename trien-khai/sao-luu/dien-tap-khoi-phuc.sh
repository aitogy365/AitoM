#!/bin/bash
# AitoGSM – DIỄN TẬP KHÔI PHỤC (G5-C, G5-03; SANFR §16 "phải kiểm thử restore, không chỉ kiểm tra file tồn tại").
# Khôi phục bản sao lưu MỚI NHẤT vào CSDL TẠM `aito_dien_tap` (PostgreSQL + ClickHouse) – KHÔNG đụng dữ liệu đang chạy – rồi kiểm:
#   1. SHA-256 tệp sao lưu PG và từng tệp tháng ClickHouse khớp bảng kê;
#   2. pg_restore không lỗi; số dòng các bảng cấu hình/ưu tiên phục hồi (SANFR §16: cấu hình, tài khoản, công thức, hiệu chuẩn, ngưỡng, kiểm toán);
#   3. ClickHouse: số dòng từng tháng khớp bảng kê;
#   4. Lineage: mọi kết quả kỹ thuật truy được số đo gốc (input_sample_ids có trong raw_reading đã khôi phục); mọi mẫu trong sổ mẫu PG
#      (ACCEPTED, lưu trước thời điểm sao lưu CH) có trong raw_reading đã khôi phục;
#   5. RPO thực = tuổi bản sao lưu cũ nhất được dùng; RTO thực = thời gian khôi phục (giờ, phút, giây).
# Xong thì XÓA CSDL tạm. In báo cáo; thoát 0 = ĐẠT, khác 0 = KHÔNG ĐẠT.
# Chạy: sudo bash dien-tap-khoi-phuc.sh   (giờ thấp điểm)
set -uo pipefail
MT=${AITO_MOI_TRUONG:-kiem-thu}   # RS-25: kiem-thu | chinh-thuc – dự án compose aitomonitoring-$MT, thư mục /opt/aitomonitoring/$MT
case "$MT" in kiem-thu|chinh-thuc) ;; *) echo "AITO_MOI_TRUONG không hợp lệ: $MT (kiem-thu | chinh-thuc)" >&2; exit 2 ;; esac
SL=/var/backups/aitomonitoring; [ "$MT" = kiem-thu ] || SL=$SL/$MT   # sao lưu: môi trường kiểm thử giữ đường cũ
KT=/opt/aitomonitoring/$MT
PGC=aitomonitoring-$MT-postgis-1
CHC=aitomonitoring-$MT-clickhouse-1
DPG=$SL/pg
DCH=$SL/ch
TMP=aito_dien_tap
LOI=0
t0=$(date +%s)
say() { echo "$(date '+%H:%M:%S') $*"; }
fail() { echo "  ✗ $*"; LOI=$((LOI+1)); }
ok() { echo "  ✓ $*"; }
# KHÔNG dùng -i trong vòng `while read` (lệnh đọc mất phần còn lại của danh sách); chqi chỉ dùng khi cần đưa dữ liệu vào qua ống
psqlq() { docker exec "$PGC" sh -c 'psql -U "$POSTGRES_USER" -d "$1" -tAX -v ON_ERROR_STOP=1 -c "$2"' _ "$1" "$2"; }
chq() { docker exec "$CHC" sh -c 'clickhouse-client --user "$CLICKHOUSE_USER" --password "$CLICKHOUSE_PASSWORD" "$@"' _ "$@"; }
chqi() { docker exec -i "$CHC" sh -c 'clickhouse-client --user "$CLICKHOUSE_USER" --password "$CLICKHOUSE_PASSWORD" "$@"' _ "$@"; }
don_dep() { psqlq postgres "DROP DATABASE IF EXISTS $TMP WITH (FORCE)" >/dev/null 2>&1; chq --query "DROP DATABASE IF EXISTS $TMP" >/dev/null 2>&1; docker exec "$CHC" rm -rf /var/lib/clickhouse/user_files/aito_dien_tap; }
trap don_dep EXIT

echo "=== DIỄN TẬP KHÔI PHỤC AitoGSM – $(date -Is) ==="
# ------------------------------------------------------------------ chọn bản sao lưu
PGF=$(ls -1t "$DPG"/aitomonitoring-*.dump 2>/dev/null | head -1)
MAN=$(ls -1t "$DCH"/manifest-*.tsv 2>/dev/null | head -1)
[ -n "$PGF" ] || { echo "Không có bản sao lưu PostgreSQL"; exit 2; }
[ -n "$MAN" ] || { echo "Không có bảng kê sao lưu ClickHouse"; exit 2; }
say "PG: $(basename "$PGF")  ·  CH: $(basename "$MAN")"
pg_age=$(( $(date +%s) - $(stat -c %Y "$PGF") )); ch_age=$(( $(date +%s) - $(stat -c %Y "$MAN") ))

say "1. Kiểm SHA-256"
( cd "$DPG" && sha256sum -c "$(basename "$PGF").sha256" --quiet ) && ok "PG khớp" || fail "PG SHA-256 không khớp"
while IFS=$'\t' read -r t part rows sha raw; do
  [ "$(sha256sum "$DCH/$t/$part.native.gz" | cut -d' ' -f1)" = "$sha" ] || fail "CH $t/$part SHA-256 không khớp"
done < "$MAN"
[ $LOI -eq 0 ] && ok "CH $(wc -l < "$MAN") tệp tháng khớp"

say "2. Khôi phục PostgreSQL vào $TMP"
don_dep
psqlq postgres "CREATE DATABASE $TMP" >/dev/null
docker exec -i "$PGC" sh -c 'pg_restore -U "$POSTGRES_USER" -d '"$TMP"' --no-owner --no-privileges --exit-on-error' < "$PGF" \
  && ok "pg_restore không lỗi" || fail "pg_restore lỗi"
for tb in core.project core.customer auth.account core.measurement core.datalogger eng.formula_version eng.calibration_version alm.threshold_rule ops.audit_event ingest.sample_ledger; do
  printf "  · %-28s %s dòng\n" "$tb" "$(psqlq $TMP "SELECT count(*) FROM $tb" 2>/dev/null || echo LỖI)"
done
[ "$(psqlq $TMP "SELECT count(*) FROM core.project")" -gt 0 ] && ok "Có dự án" || fail "Không có dự án sau khôi phục"

say "3. Khôi phục ClickHouse vào $TMP"
chq --query "CREATE DATABASE $TMP" >/dev/null
docker exec "$CHC" mkdir -p /var/lib/clickhouse/user_files/aito_dien_tap
for t in $(cut -f1 "$MAN" | sort -u); do
  sed "s/CREATE TABLE aitomonitoring\./CREATE TABLE $TMP./" "$DCH/$t/schema.sql" | chqi --multiquery >/dev/null || fail "Tạo bảng $t lỗi"
done
while IFS=$'\t' read -r t part rows sha raw; do
  docker cp "$DCH/$t/$part.native.gz" "$CHC:/var/lib/clickhouse/user_files/aito_dien_tap/$t-$part.native.gz" >/dev/null
  docker exec "$CHC" chmod 644 "/var/lib/clickhouse/user_files/aito_dien_tap/$t-$part.native.gz"   # tệp sao lưu chỉ root đọc → mở cho ClickHouse
  chq --query "INSERT INTO $TMP.$t SELECT * FROM file('aito_dien_tap/$t-$part.native.gz', 'Native')" || fail "Nạp $t/$part lỗi"
done < "$MAN"
while IFS=$'\t' read -r t sum; do
  want=$(awk -F'\t' -v t="$t" '$1==t{s+=$3} END{print s+0}' "$MAN")
  [ "$sum" = "$want" ] && ok "$t: $sum dòng = bảng kê" || fail "$t: khôi phục $sum dòng, bảng kê $want"
done < <(for t in $(cut -f1 "$MAN" | sort -u); do printf '%s\t%s\n' "$t" "$(chq --query "SELECT count() FROM $TMP.$t")"; done)

say "4. Lineage"
mo=$(chq --query "SELECT count() FROM (SELECT arrayJoin(input_sample_ids) AS s FROM $TMP.engineering_result) WHERE s NOT IN (SELECT sample_id FROM $TMP.raw_reading)")
[ "$mo" = "0" ] && ok "Mọi kết quả kỹ thuật truy được số đo gốc" || fail "$mo mã mẫu đầu vào không có trong raw_reading đã khôi phục"
ch_ts=$(stat -c %Y "$MAN")
pg_n=$(psqlq $TMP "SELECT count(*) FROM ingest.sample_ledger WHERE status = 'ACCEPTED' AND server_received_at < to_timestamp($ch_ts) - interval '10 minutes'")
# đối chiếu mẫu ngẫu nhiên tối đa 5.000 bản ghi (đủ phát hiện mất dữ liệu có hệ thống, không quá tải khi dữ liệu lớn)
ids=$(psqlq $TMP "SELECT string_agg(quote_literal(sample_id::text), ',') FROM (SELECT sample_id FROM ingest.sample_ledger WHERE status = 'ACCEPTED' AND server_received_at < to_timestamp($ch_ts) - interval '10 minutes' ORDER BY random() LIMIT 5000) x")
pg_n=$(( pg_n > 5000 ? 5000 : pg_n ))
if [ "$pg_n" = "0" ]; then ok "Không có mẫu PG cần đối chiếu"; else
  thieu=$(echo "SELECT count() FROM (SELECT arrayJoin([$ids]) AS s) WHERE toUUID(s) NOT IN (SELECT sample_id FROM $TMP.raw_reading)" | chqi)
  [ "$thieu" = "0" ] && ok "$pg_n mẫu trong sổ mẫu PG đều có trong ClickHouse đã khôi phục" || fail "$thieu/$pg_n mẫu sổ mẫu PG thiếu trong ClickHouse"
fi

t1=$(date +%s)
say "5. Kết quả"
printf "  RPO thực (tuổi bản sao lưu): PostgreSQL %dh%02dm · ClickHouse %dh%02dm  (mục tiêu ≤ 24h)\n" $((pg_age/3600)) $((pg_age%3600/60)) $((ch_age/3600)) $((ch_age%3600/60))
printf "  RTO đo được (khôi phục + kiểm): %dm%02ds  (mục tiêu ≤ 4h)\n" $(((t1-t0)/60)) $(((t1-t0)%60))
[ $pg_age -le 86400 ] && [ $ch_age -le 86400 ] || fail "RPO vượt 24 giờ"
if [ $LOI -eq 0 ]; then echo "=== ĐẠT ==="; else echo "=== KHÔNG ĐẠT: $LOI lỗi ==="; fi
exit $LOI
