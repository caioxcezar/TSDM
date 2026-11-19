#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
out=${1:-../measurements}
mkdir -p "$out"
client=tsdm-r2-client
run() {
  local case=$1 server=$2 query=$3
  shift 3
  local vars=()
  for setting in "$@"; do vars+=(-e "$setting"); done
  local status=0
  docker exec tsdm-f01-sql2022-1 printenv MSSQL_SA_PASSWORD |
    timeout 180 docker exec -i "${vars[@]}" "$client" "$probe" "$server" "/work/cases/$query.sql" >"$out/$lang-$case.jsonl" 2>"$out/$lang-$case.log" || status=$?
  echo "$status" >"$out/$lang-$case.exit"
}
for lang in R C; do
  probe=/work/rust/target/release/driver-probe
  [[ $lang == C ]] && probe=/work/c-bin/driver-probe
  for server in sql2017 sql2022 sql2025; do
    run "D1-$server" "$server" D1
    for mode in Optional Mandatory Strict; do
      for trust in 0 1; do
        run "D2-$server-$mode-$trust" "$server" D2 "TLS=$mode" "TRUST=$trust"
      done
    done
  done
  for case in D5 D6 D8 D12; do run "$case" sql2022 "$case"; done
  run D7 sql2025 D7 TSDM_CULTURE=pt-BR
  run D9-timeout sql2022 D4 MODE=timeout
  run D12-estimated sql2022 D1 MODE=estimated
  run D4-delay sql2022 D4 MODE=cancel-delay
  run D4-stream sql2022 D3 MODE=cancel-stream SUMMARY=1
  run D3 sql2022 D3 SUMMARY=1
done
