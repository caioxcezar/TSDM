#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
out=${1:-../measurements}
mkdir -p "$out"
fresh=$(docker create --network tsdm-f01_default tsdm-r2-client sleep infinity)
temp=$(mktemp -d)
restore() { docker start tsdm-f01-sql2017-1 >/dev/null; docker rm -f "$fresh" >/dev/null; }
trap restore EXIT
docker start "$fresh" >/dev/null
docker cp tsdm-r2-client:/work/c-bin "$temp/c-bin"
docker cp tsdm-r2-client:/work/rust/target/release/driver-probe "$temp/rust-probe"
docker cp "$temp/." "$fresh:/work/"
docker cp cases "$fresh:/work/"
for lang in R C; do
  probe=/work/rust-probe
  [[ $lang == C ]] && probe=/work/c-bin/driver-probe
  for server in sql2022 sql2025; do
  for mode in Optional Mandatory Strict; do
    for trust in 0 1; do
      file="$out/$lang-D2-untrusted-$server-$mode-$trust"
      status=0
      docker exec tsdm-f01-sql2022-1 printenv MSSQL_SA_PASSWORD | docker exec -i -e TLS="$mode" -e TRUST="$trust" "$fresh" "$probe" "$server" /work/cases/D2.sql >"$file.jsonl" 2>"$file.log" || status=$?
      echo "$status" >"$file.exit"
    done
  done
  done
  [[ $lang == R ]] && probe=/work/rust/target/release/driver-probe
  ready=false
  for i in {1..60}; do
    if docker exec tsdm-f01-sql2017-1 sh -ec 'export SQLCMDPASSWORD="$MSSQL_SA_PASSWORD"; /opt/mssql-tools/bin/sqlcmd -S localhost -C -U sa -Q "SELECT 1"' >/dev/null 2>&1; then ready=true; break; fi
    sleep 1
  done
  "$ready"
  file="$out/$lang-D9-loss"
  docker exec tsdm-f01-sql2022-1 printenv MSSQL_SA_PASSWORD | timeout 30 docker exec -i tsdm-r2-client "$probe" sql2017 /work/cases/D4.sql >"$file.jsonl" 2>"$file.log" &
  pid=$!
  sleep 2
  docker stop -t 2 tsdm-f01-sql2017-1 >/dev/null
  status=0; wait "$pid" || status=$?; echo "$status" >"$file.exit"
  docker start tsdm-f01-sql2017-1 >/dev/null
done
