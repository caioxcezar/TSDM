#!/usr/bin/env bash
set -euo pipefail

# Compose exec attaches stdin by default, even with -T. When the orchestrator
# runs this script under timeout, reading its terminal can suspend the job.
# The source archive and certificate script get input from explicit redirects.
exec </dev/null

group=${1:-all}
case "$group" in
  all|unit|integration|packaging|preflight) ;;
  *)
    echo "Usage: bash scripts/ci/check.sh [all|unit|integration|packaging|preflight]" >&2
    exit 2
    ;;
esac

docker compose version >/dev/null
docker info --format '{{.ServerVersion}}' >/dev/null
if [[ "$group" == preflight ]]; then exit 0; fi

if [[ ! -f Tsdm.slnx ]]; then
  echo "Run Linux CI from the TSDM repository root." >&2
  exit 2
fi

ci_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
# Use the CI checkout for host-side Docker configuration, even when testing a PR snapshot.
fixture_dir="$ci_dir/../../spikes/f01"
read -r run_id < /proc/sys/kernel/random/uuid
fixtures=$(mktemp -d)
export TSDM_CI_CONTEXT="$ci_dir" MSSQL_SA_PASSWORD="Tsdm!${run_id//-/}"
compose=(docker compose -p "tsdm-ci-$run_id" -f "$fixtures/compose.yaml" -f "$ci_dir/compose.yaml" --profile tls)
servers=(sql2017 sql2022 sql2025 sql2022-tls sql2025-tls sql2025-untrusted)
integration_running=false

cleanup() {
  local result=$?
  trap - EXIT
  if [[ -f "$fixtures/compose.yaml" ]]; then
    if (( result != 0 )) && [[ "$integration_running" == true ]]; then
      "${compose[@]}" logs --no-color "${servers[@]}" | sed "s/$MSSQL_SA_PASSWORD/[redacted]/g" >&2 || true
    fi
    "${compose[@]}" down --volumes --timeout 5 || result=1
  fi
  rm -rf -- "$fixtures"
  exit "$result"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

mkdir -p "$fixtures/tls"
cp -a "$fixture_dir/sql" "$fixture_dir/compose.yaml" "$fixtures/"
"${compose[@]}" up -d --build --no-deps runner
echo "Copying the source snapshot into the CI container."
tar --exclude=./.git --exclude=./.agents --exclude=./.codex --exclude=./.aws \
  --exclude=./.orchestrator --exclude=./.dotnet --exclude=./.nuget --exclude=./research \
  --exclude=bin --exclude=obj --exclude=TestResults --exclude=./spikes/f01/tls/pki -cf - . |
  "${compose[@]}" exec -T runner tar -C /work -xf -

run_integration() {
  local server pid failed
  local -a pids=()
  integration_running=true
  "${compose[@]}" exec -T runner bash -e -c '
    mkdir /tmp/tsdm-ci-tls
    cat >/tmp/tsdm-ci-tls/certs.sh
    bash /tmp/tsdm-ci-tls/certs.sh
  ' < "$fixture_dir/tls/certs.sh"
  "${compose[@]}" exec -T runner tar -C /tmp/tsdm-ci-tls -cf - pki | tar -C "$fixtures/tls" -xf -
  "${compose[@]}" up -d "${servers[@]}"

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
      SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" "$sqlcmd" -S 127.0.0.1 -U sa -C -l 2 -b -Q "SELECT 1" >/dev/null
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

  "${compose[@]}" exec -T runner bash /ci/verify.sh integration
  integration_running=false
}

case "$group" in
  all)
    "${compose[@]}" exec -T runner bash /ci/verify.sh unit
    run_integration
    "${compose[@]}" exec -T runner bash /ci/verify.sh packaging
    ;;
  integration) run_integration ;;
  *) "${compose[@]}" exec -T runner bash /ci/verify.sh "$group" ;;
esac
