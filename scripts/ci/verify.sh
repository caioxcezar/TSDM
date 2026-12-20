#!/usr/bin/env bash
set -euo pipefail

# Runs the named commands in the background, one log each under $1, then reports every group's
# summary line and prints the full log of any group that failed.
# Usage: run_parallel <log dir> <name> <command string> [<name> <command string>]...
run_parallel() {
  local dir=$1 name summary rc=0
  shift
  local -a names=() pids=()
  mkdir -p "$dir"
  while (( $# )); do
    names+=("$1")
    bash -c "$2" > "$dir/$1.log" 2>&1 &
    pids+=("$!")
    shift 2
  done
  local i
  for i in "${!names[@]}"; do
    name=${names[$i]}
    if wait "${pids[$i]}"; then
      summary=$(grep -hE 'Passed!|Failed!|Total: ' "$dir/$name.log" | tail -1 | sed -E 's/^ +//' || true)
      echo "$name: ${summary:-passed}"
    else
      echo "$name failed:" >&2
      cat "$dir/$name.log" >&2
      rc=1
    fi
  done
  return "$rc"
}

# Prints the test cases a VSTest filter selects in a test project, one per line.
list_tests() {
  dotnet test --no-build "$1" --list-tests --filter "$2" 2>/dev/null | { grep -E '^    [A-Za-z]' || true; } | sed 's/^    //'
}

ui_isolated=(
  SqlEditorTests.F12_LargeDocumentEditsStayWithinLayoutBudget
  QueryDocumentTests.Q28_PdfPaginatesLongEditorTextAndWideGrid
)

run_unit_and_ui() (
  echo "Building and running the formatting, unit, and headless UI checks."
  unset MSSQL_SA_PASSWORD TSDM_STRICT_TLS_FIXTURE
  dotnet build -warnaserror
  run_parallel /tmp/tsdm-ci-unit \
    format 'dotnet format --verify-no-changes --no-restore' \
    core 'dotnet test --no-build tests/Tsdm.Core.Tests' \
    data 'dotnet test --no-build tests/Tsdm.Data.Tests' \
    scripting 'dotnet test --no-build tests/Tsdm.Scripting.Tests'

  # Headless UI tests run on one Avalonia dispatcher thread per process, so they are split by
  # method across TSDM_CI_UI_SHARDS processes (default 4, or fewer on a host with fewer cores;
  # 8 was slower than 4 on a 16-core host). None of them reaches SQL Server: the SQL-backed ones
  # skip here and run in the integration group.
  local ui_dll=tests/Tsdm.UiTests/bin/Debug/net10.0/Tsdm.UiTests.dll shards=${TSDM_CI_UI_SHARDS:-} i test
  if [[ -z "$shards" ]]; then shards=$(( $(nproc) < 4 ? $(nproc) : 4 )); fi
  local -a shard_args=()
  dotnet "$ui_dll" -list methods -noColor | { grep -E '^Tsdm\.' || true; } | sort -u > /tmp/tsdm-ci-ui-methods
  for test in "${ui_isolated[@]}"; do
    if [[ $(grep -cE "^Tsdm\.UiTests\.${test//./\\.}\$" /tmp/tsdm-ci-ui-methods) != 1 ]]; then
      echo "verify.sh runs $test on its own, but Tsdm.UiTests has no such single test method." >&2
      exit 1
    fi
  done
  for test in "${ui_isolated[@]}"; do
    sed -i "/^Tsdm\.UiTests\.${test//./\\.}\$/d" /tmp/tsdm-ci-ui-methods
  done
  for (( i = 0; i < shards; i++ )); do
    awk -v n="$shards" -v i="$i" 'NR % n == i { print "-method"; print }' /tmp/tsdm-ci-ui-methods > "/tmp/tsdm-ci-ui-shard-$i"
    shard_args+=("ui-$i" "mapfile -t args < /tmp/tsdm-ci-ui-shard-$i && dotnet $ui_dll -noLogo -noColor \"\${args[@]}\"")
  done
  run_parallel /tmp/tsdm-ci-ui "${shard_args[@]}"
  TSDM_USE_SKIA=1 dotnet test --no-build tests/Tsdm.UiTests \
    --filter "FullyQualifiedName~QueryDocumentTests.Q28_PdfPaginatesLongEditorTextAndWideGrid"
  # The wall-clock latency test runs before any SQL fixtures are started.
  dotnet test --no-build tests/Tsdm.UiTests \
    --filter "FullyQualifiedName~SqlEditorTests.F12_LargeDocumentEditsStayWithinLayoutBudget"
)

run_integration() (
  echo "Running SQL Server, TLS, and SQL-backed UI checks."
  local target port i
  local -a proxies=()
  trap 'kill "${proxies[@]}" 2>/dev/null || true' EXIT
  for target in sql2017:15417 sql2022:15422 sql2025:15425 sql2022-tls:15432 sql2025-tls:15435 sql2025-untrusted:15436; do
    port=${target#*:}
    socat "TCP4-LISTEN:$port,bind=127.0.0.1,reuseaddr,fork" "TCP4:${target%:*}:1433" &
    proxies+=("$!")
  done
  export SSL_CERT_FILE=/tmp/tsdm-ci-tls/pki/trust-bundle.pem TSDM_STRICT_TLS_FIXTURE=1
  if [[ "${TSDM_CI_SOLUTION_BUILT:-0}" != 1 ]]; then
    dotnet build tests/Tsdm.IntegrationTests/Tsdm.IntegrationTests.csproj -warnaserror
    dotnet build tests/Tsdm.UiTests/Tsdm.UiTests.csproj -warnaserror
  fi
  kill -0 "${proxies[@]}"

  # Integration tests run in three phases so that no server sees more concurrent work than with one
  # xUnit run, where SQL-side races (ROLLBACK IMMEDIATE kills, error 596) make tests flaky:
  #   1. everything without a CiGroup trait, in parallel collections as usual;
  #   2. the SMO tests (CiGroup=Smo), one process per fixture server, so each server runs one SMO
  #      test at a time and nothing else;
  #   3. the server-wide HAS_DBACCESS scans (CiGroup=DatabaseScan), alone.
  # tests/Tsdm.IntegrationTests/CiGroupTests.cs keeps every SMO test's first argument a fixture port.
  local project=tests/Tsdm.IntegrationTests group
  local -a groups=(
    main 'CiGroup!=Smo&CiGroup!=DatabaseScan'
    smo-2017 'CiGroup=Smo&DisplayName~port: 15417'
    smo-2022 'CiGroup=Smo&DisplayName~port: 15422'
    smo-2025 'CiGroup=Smo&DisplayName~port: 15425'
    scan 'CiGroup=DatabaseScan'
  )
  local -a list_args=(all "list_tests $project FullyQualifiedName~Tsdm > /tmp/tsdm-ci-it/all.txt")
  mkdir -p /tmp/tsdm-ci-it
  for (( i = 0; i < ${#groups[@]}; i += 2 )); do
    list_args+=("list-${groups[i]}" "list_tests $project '${groups[i + 1]}' > /tmp/tsdm-ci-it/${groups[i]}.txt")
  done
  export -f list_tests
  run_parallel /tmp/tsdm-ci-it/list "${list_args[@]}" > /dev/null
  # Every test must fall into exactly one group, or a test would be skipped or run twice.
  if ! diff <(sort /tmp/tsdm-ci-it/all.txt) \
      <(for (( i = 0; i < ${#groups[@]}; i += 2 )); do cat "/tmp/tsdm-ci-it/${groups[i]}.txt"; done | sort); then
    echo "The integration test groups above do not cover every test exactly once." >&2
    exit 1
  fi
  echo "Integration test groups: $(wc -l < /tmp/tsdm-ci-it/all.txt) tests."
  run_it() { echo "dotnet test --no-build $project --filter '$1'"; }
  run_parallel /tmp/tsdm-ci-it/run main "$(run_it "${groups[1]}")"
  run_parallel /tmp/tsdm-ci-it/run \
    smo-2017 "$(run_it "${groups[3]}")" smo-2022 "$(run_it "${groups[5]}")" smo-2025 "$(run_it "${groups[7]}")"
  run_parallel /tmp/tsdm-ci-it/run scan "$(run_it "${groups[9]}")"
  dotnet test --no-build tests/Tsdm.UiTests \
    --filter "FullyQualifiedName~ConnectDialogTests.DLG001_10_WrongPasswordPreservesInputsAndFocusesPassword|FullyQualifiedName~ConnectDialogTests.C03_CertificatePromptRetriesOnlyWhenAccepted|FullyQualifiedName~QueryDocumentTests.QE003_CancelMenuStopsSqlServerWaitAndSkipsRemainingBatches"
)

run_packaging() (
  echo "Running the X11 and AppImage smoke checks."
  local temp tool image
  temp=$(mktemp -d)
  trap 'rm -rf -- "$temp"' EXIT
  trap 'exit 130' INT
  trap 'exit 143' TERM
  export XDG_CONFIG_HOME="$temp/config" XDG_STATE_HOME="$temp/state"
  export XDG_DATA_HOME="$temp/data" XDG_CACHE_HOME="$temp/cache"
  unset WAYLAND_DISPLAY AVALONIA_GLOBAL_SCALE_FACTOR
  export TSDM_NATIVE_WAYLAND=0

  if [[ "${TSDM_CI_SOLUTION_BUILT:-0}" != 1 ]]; then
    dotnet build src/Tsdm.App/Tsdm.App.csproj -warnaserror
  fi
  timeout --kill-after=5s 40s xvfb-run -a dbus-run-session -- bash -e -c '
    dotnet src/Tsdm.App/bin/Debug/net10.0/Tsdm.App.dll &
    app_pid=$!
    trap "kill $app_pid 2>/dev/null || true; wait $app_pid 2>/dev/null || true" EXIT
    timeout 30 xdotool search --sync --onlyvisible --all --pid "$app_pid" --name "^TSDM$"
    kill -0 "$app_pid"
  '

  image="$temp/TSDM-x86_64.AppImage"
  if [[ -x /usr/local/bin/appimagetool ]]; then
    tool=/usr/local/bin/appimagetool
  else
    tool="$temp/appimagetool"
    curl -fsSL https://github.com/AppImage/appimagetool/releases/download/1.9.1/appimagetool-x86_64.AppImage -o "$tool"
    printf '%s  %s\n' ed4ce84f0d9caff66f50bcca6ff6f35aae54ce8135408b3fa33abfc3cb384eb0 "$tool" | sha256sum --check
    chmod +x "$tool"
  fi
  # F-32: the CI image has appstreamcli and gpg, so any appimagetool warning is a regression.
  packaging/linux/build-appimage.sh "$tool" "$image" 2>&1 | tee "$temp/appimage-build.log"
  if grep -n 'WARNING' "$temp/appimage-build.log"; then
    echo "appimagetool printed warnings." >&2
    exit 1
  fi
  timeout --kill-after=5s 180s xvfb-run -a -s '-screen 0 3200x2200x24' dbus-run-session -- \
    packaging/linux/smoke-appimage.sh "$image"
)

case "${1:?Pass a check group}" in
  unit) run_unit_and_ui ;;
  integration) run_integration ;;
  packaging) run_packaging ;;
esac
