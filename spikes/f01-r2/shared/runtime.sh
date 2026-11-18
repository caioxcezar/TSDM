#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
for distro in ubuntu:24.04 debian:12; do
  for lang in R C; do
    tag="tsdm-r2-${distro%:*}-${lang,,}"
    docker build --build-arg BASE="$distro" --build-arg DIST="${distro%:*}" --build-arg VERSION="${distro#*:}" --build-arg CANDIDATE="$lang" -t "$tag" - <shared/Dockerfile.runtime
    c=$(docker create --network tsdm-f01_default "$tag" sleep infinity)
    trap 'docker rm -f "$c" >/dev/null' EXIT
    docker start "$c" >/dev/null
    dir=rust; app=tsdm-rust-ui
    if [[ $lang == C ]]; then dir=csharp; app=TSDM; fi
    docker cp "artifacts/jammy/$dir" "$c:/app"
    docker cp shared/pki/ca.crt "$c:/usr/local/share/ca-certificates/tsdm.crt"
    docker exec "$c" update-ca-certificates
    docker exec -i "$c" sh -c 'cat >/app/query; chmod 755 /app/query' <<'SH'
#!/bin/sh
{ cat /tmp/fixture-password; cat; } | /app/driver-probe sql2022 -
SH
    docker exec tsdm-f01-sql2022-1 printenv MSSQL_SA_PASSWORD | docker exec -i "$c" sh -c 'umask 077; cat >/tmp/fixture-password'
    docker exec -e APP="$app" -e TSDM_QUERY=/app/query -e TSDM_RUN=1 -e WGPU_BACKEND=vulkan "$c" xvfb-run -a sh -ec '
      cd /app; du -sb .; ldd "./$APP"; ldd driver-probe
      ./"$APP" >/tmp/ui.log 2>&1 & pid=$!
      timeout 25 xdotool search --sync --onlyvisible --name "^TSDM$" || { cat /tmp/ui.log; exit 1; }
      for i in $(seq 1 100); do if [ "$(grep -c "batch 0" /tmp/ui.log)" -ge 2 ]; then break; fi; sleep .25; done
      cat /tmp/ui.log; test "$(grep -c "batch 0" /tmp/ui.log)" -ge 2
      kill -0 "$pid"; kill "$pid"'
    docker rm -f "$c" >/dev/null
    trap - EXIT
  done
done
