#!/usr/bin/env bash
# RS-17 (rà soát 22/12/2026) – giới hạn tải lên của Nginx khớp API bản vẽ.
#
# Bối cảnh: Nginx đặt client_max_body_size 16m cho MỌI đường; API cho tải bản vẽ tới 100 MB và nhận gói in bộ bản vẽ tới 170 MB → in «Tất cả tờ»
# 15–20 tờ A3 hay tải DWG > 16 MB luôn bị 413 (trang HTML, người dùng chỉ thấy «HTTP 413»). Endpoint tải lên / thay bản vẽ còn không khai
# RequestSizeLimit → Kestrel chặn ở mặc định ≈ 28,6 MB, trái giới hạn 100 MB của chính API.
#
#  G1  Nginx có location riêng cho /api/v1/projects/{id}/drawings với client_max_body_size ≥ giới hạn lớn nhất của API bản vẽ
#  G2  các đường khác vẫn 16m (không nới toàn bộ)
#  G3  API: tải lên + thay bản vẽ + in bộ bản vẽ đều khai RequestSizeLimit (≥ 3)
set -uo pipefail

GOC="$(cd "$(dirname "$0")/../.." && pwd)"
NG="$GOC/trien-khai/nginx/kiem-thu/10-https.conf"
API="$GOC/src/MayChu/AitoGSM.Api/DoHoa/DrawingEndpoints.cs"
DAT=0; HONG=0
ok()   { echo "  ĐẠT  $1"; DAT=$((DAT + 1)); }
hong() { echo "  HỎNG $1"; HONG=$((HONG + 1)); }

echo "RS-17 – giới hạn tải lên Nginx ↔ API bản vẽ"
# giới hạn lớn nhất của API bản vẽ (MB): RequestSizeLimitAttribute(N * 1024 * 1024) hoặc MaxBytes + …
api_max=$(grep -Eo 'RequestSizeLimitAttribute\([0-9]+' "$API" | grep -Eo '[0-9]+$' | sort -n | tail -1)
api_max=${api_max:-100}
khoi=$(awk '/location ~ .*\/drawings/{f=1} f{print} f&&/^    }/{exit}' "$NG")
ng=$(grep -Eo 'client_max_body_size[[:space:]]+[0-9]+m' <<<"$khoi" | grep -Eo '[0-9]+')
if [[ -n "$ng" && "$ng" -ge "$api_max" ]]; then ok "G1 location bản vẽ ${ng}m ≥ API ${api_max} MB"; else hong "G1 thiếu location bản vẽ đủ lớn (Nginx '${ng:-không có}', API ${api_max} MB)"; fi
if grep -Eq '^    client_max_body_size 16m;' "$NG"; then ok "G2 mặc định vẫn 16m"; else hong "G2 mặc định không còn 16m"; fi
n=$(grep -c 'RequestSizeLimitAttribute' "$API")
if [ "$n" -ge 3 ]; then ok "G3 API bản vẽ khai RequestSizeLimit ($n endpoint)"; else hong "G3 API bản vẽ chỉ $n endpoint khai RequestSizeLimit (cần tải lên + thay + in)"; fi

echo "Kết quả: $DAT đạt, $HONG hỏng"
[[ $HONG -eq 0 ]]
