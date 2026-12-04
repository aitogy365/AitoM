#!/usr/bin/env bash
# Kiểm thử tích hợp (bộ lọc $2) trên VPS: CSDL tạm aito_it_* (fixture tự tạo + xóa), container SDK giới hạn RAM. Không in bí mật.
# Cách dùng: sudo bash /opt/aitomonitoring/van-hanh/kiem-thu-tich-hop.sh <commit> "FullyQualifiedName~ToolsApi"  (mã nguồn ở /opt/aitomonitoring/src/<commit>)
set -euo pipefail
h=$1; f=${2:-FullyQualifiedName~ToolsApi}
cd /opt/aitomonitoring/kiem-thu
set -a; . ./.env; set +a
W=/tmp/it-src-$h
rm -rf -- "/tmp/it-src-$h"; cp -r "/opt/aitomonitoring/src/$h" "$W"
export AITO_TEST_CH=http://clickhouse:8123 AITO_TEST_CH_USER="$CLICKHOUSE_USER" AITO_TEST_CH_PASSWORD="$CLICKHOUSE_PASSWORD"
export AITO_TEST_PG="Host=postgis;Port=5432;Database=$POSTGRES_DB;Username=$POSTGRES_USER;Password=$POSTGRES_PASSWORD"
cat > "$W/run-it.sh" <<EOS
dotnet test kiem-thu/AitoMonitoring.IntegrationTests --filter '$f' --logger 'console;verbosity=normal' > /src/it.log 2>&1 || true
grep -E ' error |Exception:|Passed!|Failed!|^ *Failed ' /src/it.log | head -40
echo "--- cuối nhật ký:"; tail -8 /src/it.log
EOS
docker run --rm --network aitomonitoring-kiem-thu_default --memory 1800m --cpus 2 -e AITO_TEST_PG -e AITO_TEST_CH -e AITO_TEST_CH_USER -e AITO_TEST_CH_PASSWORD -e DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  -v "$W":/src -w /src mcr.microsoft.com/dotnet/sdk@sha256:bef136a371963aaa46ec97882845ef6f54dec15728bb4b128b1c2a400ffbc9b4 bash /src/run-it.sh
rm -rf -- "/tmp/it-src-$h"
docker exec aitomonitoring-kiem-thu-postgis-1 psql -At -U "$POSTGRES_USER" -d "$POSTGRES_DB" -c "select count(*) from pg_database where datname like 'aito_it_%'"
