#!/usr/bin/env bash
set -euo pipefail

# Compose exec attaches stdin by default, even with -T. When the orchestrator
# runs this script under timeout, reading its terminal can suspend the job.
# The source archive and certificate script get input from explicit redirects.
exec </dev/null

group=${1:-all}
case "$group" in
  all|unit|integration|packaging|preflight|reset) ;;
  *)
    echo "Usage: bash scripts/ci/check.sh [all|unit|integration|packaging|preflight|reset]" >&2
    exit 2
    ;;
esac

docker compose version >/dev/null
docker info --format '{{.ServerVersion}}' >/dev/null
if [[ "$group" == preflight ]]; then exit 0; fi

ci_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
# Use the CI checkout for host-side Docker configuration, even when testing a PR snapshot.
fixture_dir="$ci_dir/../../spikes/f01"
state_dir="${TSDM_CI_STATE_DIR:-${XDG_CACHE_HOME:-$HOME/.cache}/tsdm-ci}"
mkdir -p "$state_dir"

exec 9>"$state_dir/ci.lock"
if ! flock -n 9; then
  echo "Waiting for another local CI run to finish..."
  flock 9
fi

servers=(sql2017 sql2022 sql2025 sql2022-tls sql2025-tls sql2025-untrusted)
tls_servers=(sql2022-tls sql2025-tls sql2025-untrusted)

if [[ "$group" == reset ]]; then
  compose_base="$state_dir/compose.yaml"
  if [[ ! -f "$compose_base" ]]; then
    compose_base="$fixture_dir/compose.yaml"
  fi
  export TSDM_CI_CONTEXT="$ci_dir" MSSQL_SA_PASSWORD="reset-placeholder"
  docker compose -p tsdm-ci -f "$compose_base" -f "$ci_dir/compose.yaml" --profile tls \
    down --volumes --timeout 5 || true
  rm -rf -- "$state_dir/compose.yaml" "$state_dir/sql" "$state_dir/tls" "$state_dir/password"
  echo "Local CI SQL containers and state reset. NuGet cache volume (tsdm-ci-nuget) preserved."
  exit 0
fi

if [[ ! -f Tsdm.slnx ]]; then
  echo "Run Linux CI from the TSDM repository root." >&2
  exit 2
fi

if [[ ! -s "$state_dir/password" ]]; then
  read -r pw_id < /proc/sys/kernel/random/uuid
  umask 077
  printf '%s\n' "Tsdm!${pw_id//-/}" > "$state_dir/password"
  umask 022
fi
read -r sa_password < "$state_dir/password"
export TSDM_CI_CONTEXT="$ci_dir" MSSQL_SA_PASSWORD="$sa_password"

mkdir -p "$state_dir/tls"
rm -rf -- "$state_dir/sql"
cp -a "$fixture_dir/sql" "$fixture_dir/compose.yaml" "$state_dir/"

compose=(docker compose -p tsdm-ci -f "$state_dir/compose.yaml" -f "$ci_dir/compose.yaml" --profile tls)
integration_running=false
integration_started_at=""

cleanup() {
  local result=$?
  trap - EXIT
  if [[ -f "$state_dir/compose.yaml" ]]; then
    if (( result != 0 )) && [[ "$integration_running" == true ]]; then
      if [[ -n "$integration_started_at" ]]; then
        "${compose[@]}" logs --since "$integration_started_at" --no-color "${servers[@]}" \
          | sed "s/$MSSQL_SA_PASSWORD/[redacted]/g" >&2 || true
      else
        "${compose[@]}" logs --no-color "${servers[@]}" \
          | sed "s/$MSSQL_SA_PASSWORD/[redacted]/g" >&2 || true
      fi
    fi
    "${compose[@]}" stop --timeout 10 "${servers[@]}" >/dev/null 2>&1 || true
    "${compose[@]}" rm -f -s runner >/dev/null 2>&1 || result=1
  fi
  exit "$result"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

"${compose[@]}" up -d --build --force-recreate --no-deps runner
echo "Copying the source snapshot into the CI container."
tar --exclude=./.git --exclude=./.agents --exclude=./.codex --exclude=./.aws \
  --exclude=./.orchestrator --exclude=./.dotnet --exclude=./.nuget --exclude=./research \
  --exclude=bin --exclude=obj --exclude=TestResults --exclude=./spikes/f01/tls/pki -cf - . |
  "${compose[@]}" exec -T runner tar -C /work -xf -

run_integration() {
  local server pid failed tls_regenerated=false
  local -a pids=()
  integration_running=true
  integration_started_at=$(date -u +%Y-%m-%dT%H:%M:%SZ)

  "${compose[@]}" exec -T runner rm -rf /tmp/tsdm-ci-tls
  "${compose[@]}" exec -T runner mkdir -p /tmp/tsdm-ci-tls
  if [[ -d "$state_dir/tls/pki" ]]; then
    tar -C "$state_dir/tls" -cf - pki | "${compose[@]}" exec -T runner tar -C /tmp/tsdm-ci-tls -xf -
  fi

  if ! "${compose[@]}" exec -T runner bash -ec '
    [[ -s /tmp/tsdm-ci-tls/pki/trust-bundle.pem ]] &&
    openssl x509 -in /tmp/tsdm-ci-tls/pki/trusted/server.crt -noout -checkend 86400 >/dev/null 2>&1 &&
    openssl x509 -in /tmp/tsdm-ci-tls/pki/untrusted/server.crt -noout -checkend 86400 >/dev/null 2>&1
  '; then
    echo "Generating Strict TLS fixture certificates."
    "${compose[@]}" exec -T runner bash -e -c '
      cat >/tmp/tsdm-ci-tls/certs.sh
      bash /tmp/tsdm-ci-tls/certs.sh
    ' < "$fixture_dir/tls/certs.sh"
    rm -rf -- "$state_dir/tls/pki"
    "${compose[@]}" exec -T runner tar -C /tmp/tsdm-ci-tls -cf - pki | tar -C "$state_dir/tls" -xf -
    tls_regenerated=true
  fi

  if [[ "$tls_regenerated" == true ]]; then
    "${compose[@]}" up -d sql2017 sql2022 sql2025
    "${compose[@]}" up -d --force-recreate "${tls_servers[@]}"
  else
    "${compose[@]}" up -d "${servers[@]}"
  fi

  wait_for_server() {
    local server="$1"
    local deadline=$((SECONDS + 120))
    local restarts=0
    local cid
    until timeout 5 "${compose[@]}" exec -T "$server" sh -ec '
      sqlcmd=/opt/mssql-tools18/bin/sqlcmd
      if [ ! -x "$sqlcmd" ]; then
        sqlcmd=/opt/mssql-tools/bin/sqlcmd
      fi
      SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" "$sqlcmd" -S 127.0.0.1 -U sa -C -l 2 -b -Q \
        "IF EXISTS (SELECT 1 FROM sys.databases WHERE state IN (1, 2)) SELECT 1/0; SELECT 1" >/dev/null
    ' 2>/dev/null; do
      if (( SECONDS >= deadline )); then
        echo "$server did not accept an authenticated query." >&2
        return 1
      fi
      cid=$("${compose[@]}" ps -a -q "$server" 2>/dev/null || true)
      if [[ -n "$cid" ]] && [[ "$(docker inspect -f '{{.State.Running}}' "$cid" 2>/dev/null || true)" != "true" ]] && (( restarts < 3 )); then
        restarts=$((restarts + 1))
        echo "$server exited during startup; recreating container (attempt $restarts/3)." >&2
        "${compose[@]}" up -d --no-deps --force-recreate "$server" >/dev/null 2>&1 || true
      fi
      sleep 2
    done
    echo "$server ready"
  }

  for server in "${servers[@]}"; do
    wait_for_server "$server" &
    pids+=("$!")
  done
  failed=0
  for pid in "${pids[@]}"; do
    wait "$pid" || failed=1
  done
  if (( failed != 0 )); then return 1; fi

  "${compose[@]}" exec -T -e "TSDM_CI_SOLUTION_BUILT=${TSDM_CI_SOLUTION_BUILT:-0}" runner bash /ci/verify.sh integration
  integration_running=false
  "${compose[@]}" stop --timeout 10 "${servers[@]}" >/dev/null
}

case "$group" in
  all)
    "${compose[@]}" exec -T runner bash /ci/verify.sh unit
    TSDM_CI_SOLUTION_BUILT=1 run_integration
    "${compose[@]}" exec -T -e TSDM_CI_SOLUTION_BUILT=1 runner bash /ci/verify.sh packaging
    ;;
  integration) run_integration ;;
  *) "${compose[@]}" exec -T runner bash /ci/verify.sh "$group" ;;
esac
