#!/usr/bin/env bash
# RS-13 (rà soát 22/12/2026) – PostgreSQL không được chiếm RAM vô hạn trên VPS 4 GB chạy chung.
#
# Bối cảnh: PG từng bị OOM 2 lần (30/11, 19/12) khi xóa dữ liệu lớn; dịch vụ postgis KHÔNG có mem_limit trong khi tổng giới hạn các container
# khác đã ≈ 5 GB; tệp gợi ý trien-khai/luu-tru/postgresql.4gb.conf.mau (QM-14) ghi «CHƯA ÁP».
#
# Tiêu chí nghiệm thu (cả compose kiểm thử và chính thức):
#  T1  postgis có mem_limit, ≤ 1536m
#  T2  postgis áp các thông số bộ nhớ của QM-14: shared_buffers, effective_cache_size, work_mem, maintenance_work_mem, autovacuum_work_mem, jit=off
#  T3  shared_buffers < mem_limit / 3 (chừa RAM cho tiến trình phục vụ + bộ đệm hệ điều hành)
set -uo pipefail

GOC="$(cd "$(dirname "$0")/../.." && pwd)"
DAT=0; HONG=0
ok()   { echo "  ĐẠT  $1"; DAT=$((DAT + 1)); }
hong() { echo "  HỎNG $1"; HONG=$((HONG + 1)); }

# khối dịch vụ postgis: từ dòng "  postgis:" tới dịch vụ kế tiếp (2 dấu cách + tên + ":")
khoi() { awk '/^  postgis:/{f=1; print; next} f && /^  [a-z0-9_-]+:/{exit} f{print}' "$1"; }
mb() { case "$1" in *g|*G) echo $(( ${1%[gG]} * 1024 ));; *m|*M|*MB) v="${1%MB}"; v="${v%[mM]}"; echo "$v";; *) echo 0;; esac; }

echo "RS-13 – giới hạn RAM PostgreSQL"
for f in compose.kiem-thu.yaml compose.chinh-thuc.yaml; do
  K="$(khoi "$GOC/trien-khai/compose/$f")"
  lim="$(grep -Eo 'mem_limit:[[:space:]]*[0-9]+[mMgG]' <<<"$K" | awk '{print $2}')"
  if [[ -n "$lim" && "$(mb "$lim")" -le 1536 ]]; then ok "T1 $f postgis mem_limit $lim"; else hong "T1 $f postgis thiếu mem_limit (≤ 1536m)"; fi
  for k in shared_buffers effective_cache_size work_mem maintenance_work_mem autovacuum_work_mem; do
    if grep -Eq "\"$k=[0-9]+(MB|GB)\"" <<<"$K"; then ok "T2 $f $k"; else hong "T2 $f thiếu $k"; fi
  done
  if grep -q '"jit=off"' <<<"$K"; then ok "T2 $f jit=off"; else hong "T2 $f thiếu jit=off"; fi
  sb="$(grep -Eo '"shared_buffers=[0-9]+MB"' <<<"$K" | grep -Eo '[0-9]+')"
  if [[ -n "$sb" && -n "$lim" && $(( sb * 3 )) -lt "$(mb "$lim")" ]]; then ok "T3 $f shared_buffers ${sb}MB < mem_limit/3"; else hong "T3 $f shared_buffers không hợp lý"; fi
done

echo "Kết quả: $DAT đạt, $HONG hỏng"
[[ $HONG -eq 0 ]]
