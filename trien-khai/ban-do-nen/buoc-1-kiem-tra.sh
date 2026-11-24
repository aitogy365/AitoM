#!/bin/bash
# Bước 1: tải go-pmtiles và ước lượng bản cắt VN + Lào (dry-run). Chưa ghi tệp bản đồ nào.
# SHA-256 lấy từ trường "digest" do GitHub ghi cho tệp phát hành v1.31.2 (bản này không kèm checksums.txt).
set -euo pipefail
V=1.31.2
TEP="go-pmtiles_${V}_Linux_x86_64.tar.gz"
SHA="3ed7dbf4ec2e6dfe5e25b6f70d1ffc932729f93c86db353bf514dd71010a312f"
W=/var/tmp/aito-ban-do-nen
install -d -m 755 "$W"
cd "$W"
curl -fsSLO "https://github.com/protomaps/go-pmtiles/releases/download/v$V/$TEP"
echo "$SHA  $TEP" | sha256sum -c -
tar -xzf "$TEP" pmtiles
./pmtiles version
# Vùng: Việt Nam (gồm Hoàng Sa, Trường Sa) + Lào. lon 97.3–117.9, lat 6.4–23.6
./pmtiles extract https://build.protomaps.com/20261120.pmtiles vn-lao.pmtiles --bbox=97.3,6.4,117.9,23.6 --dry-run 2>&1 | tail -8
