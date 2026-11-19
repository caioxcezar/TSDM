#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
c=$(docker create --network tsdm-f01_default tsdm-r2-desktop sleep infinity)
trap 'docker rm -f "$c" >/dev/null' EXIT
docker start "$c" >/dev/null
docker cp artifacts/csharp "$c:/csharp"
# Jammy binaries run against Ubuntu's older glibc.
docker cp artifacts/jammy/rust/tsdm-rust-ui "$c:/tmp/tsdm-rust-ui"
docker cp artifacts/jammy/rust/driver-probe "$c:/tmp/r-driver"
docker cp artifacts/jammy/csharp/. "$c:/driver/"
docker cp shared/pki/ca.crt "$c:/usr/local/share/ca-certificates/tsdm.crt"
docker exec "$c" update-ca-certificates >/dev/null
docker exec tsdm-f01-sql2022-1 printenv MSSQL_SA_PASSWORD | docker exec -i "$c" sh -c 'umask 077; cat >/tmp/password; chown ubuntu /tmp/password'
docker exec -i "$c" sh -c 'cat >/tmp/query; chmod 755 /tmp/query' <<'SH'
#!/bin/sh
p=/tmp/r-driver
[ "$1" = C ] && p=/driver/driver-probe
{ cat /tmp/password; cat; } | "$p" sql2022 -
SH
docker cp shared/desktop-tests.sh "$c:/tmp/desktop-tests.sh"
for backend in X11 Wayland; do
  docker exec -u ubuntu -e BACKEND="$backend" "$c" dbus-run-session -- bash /tmp/desktop-tests.sh
done
mkdir -p measurements
for backend in X11 Wayland; do
  for lang in R C; do
    docker cp "$c:/tmp/$lang-$backend.png" "measurements/$lang-$backend.png" || true
  done
done
