#!/bin/bash
# Bước 2: cắt bản đồ nền VN + Lào (~1,8 GB), tải phông chữ + biểu tượng (đã ghim + kiểm SHA-256),
# rồi đặt vào /var/lib/aitomonitoring/ban-do-nen (container api gắn CHỈ ĐỌC).
# Chạy NỀN bằng systemd-run để không phụ thuộc phiên SSH. Xem tiến độ: buoc-3-kiem-tra.sh
set -euo pipefail
W=/var/tmp/aito-ban-do-nen
[ -x "$W/pmtiles" ] || { echo "Chưa có $W/pmtiles – chạy bước 1 trước"; exit 1; }
if systemctl is-active --quiet aito-ban-do-nen; then echo "Đang chạy rồi – dùng buoc-3-kiem-tra.sh để xem"; exit 0; fi

cat > "$W/cai-dat.sh" <<'JOB'
#!/bin/bash
set -euo pipefail
W=/var/tmp/aito-ban-do-nen
DICH=/var/lib/aitomonitoring/ban-do-nen
BUILD=20261120
BBOX=97.3,6.4,117.9,23.6
ASSETS_COMMIT=028c18f713baecad011301ff7a69acc39bcc2ae7
ASSETS_SHA=57e40e8c512bd8042d0a3a251f19d0d1c8523ad963c666c3c6643bada4dc92d0
cd "$W"
echo "== $(date -Iseconds) 1/4 Cắt bản đồ (bản dựng Protomaps $BUILD, vùng $BBOX)"
rm -f "$W/vn-lao.pmtiles.tam"
./pmtiles extract "https://build.protomaps.com/$BUILD.pmtiles" "$W/vn-lao.pmtiles.tam" --bbox=$BBOX --download-threads=4
./pmtiles verify "$W/vn-lao.pmtiles.tam"
./pmtiles show "$W/vn-lao.pmtiles.tam" | head -20

echo "== $(date -Iseconds) 2/4 Phông chữ + biểu tượng (basemaps-assets $ASSETS_COMMIT)"
curl -fsSL -o "$W/assets.tar.gz" "https://codeload.github.com/protomaps/basemaps-assets/tar.gz/$ASSETS_COMMIT"
echo "$ASSETS_SHA  $W/assets.tar.gz" | sha256sum -c -
rm -rf "$W/assets" && mkdir -p "$W/assets"
tar -xzf "$W/assets.tar.gz" -C "$W/assets" --strip-components=1 "basemaps-assets-$ASSETS_COMMIT/fonts" "basemaps-assets-$ASSETS_COMMIT/sprites/v4"

echo "== $(date -Iseconds) 3/4 Đặt vào $DICH"
install -d -m 755 "$DICH/fonts" "$DICH/sprites"
cp -r "$W/assets/fonts/." "$DICH/fonts/"
cp "$W/assets/sprites/v4/"* "$DICH/sprites/"
install -m 644 "$W/vn-lao.pmtiles.tam" "$DICH/vn-lao.pmtiles.moi"
mv -f "$DICH/vn-lao.pmtiles.moi" "$DICH/vn-lao.pmtiles"
chmod -R a+rX "$DICH"

echo "== $(date -Iseconds) 4/4 Kết quả"
du -sh "$DICH" "$DICH/fonts" "$DICH/sprites"
ls -la "$DICH" "$DICH/sprites"
sha256sum "$DICH/vn-lao.pmtiles"
docker exec aitomonitoring-kiem-thu-api-1 ls -la /var/lib/aitomonitoring/ban-do-nen
rm -f "$W/vn-lao.pmtiles.tam"
echo "== $(date -Iseconds) HOÀN TẤT"
JOB
chmod 700 "$W/cai-dat.sh"
systemd-run --unit=aito-ban-do-nen --collect --description="AitoMonitoring – cài bản đồ nền VN+Lào" bash "$W/cai-dat.sh"
echo "Đã khởi chạy nền. Khoảng 3–15 phút. Xem tiến độ bằng buoc-3-kiem-tra.sh"
