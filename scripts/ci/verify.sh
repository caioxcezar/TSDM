#!/usr/bin/env bash
set -euo pipefail

run_unit_and_ui() (
  echo "Building and running the formatting, unit, and headless UI checks."
  unset MSSQL_SA_PASSWORD TSDM_STRICT_TLS_FIXTURE
  dotnet build -warnaserror
  dotnet format --verify-no-changes --no-restore
  dotnet test --no-build tests/Tsdm.Core.Tests
  dotnet test --no-build tests/Tsdm.Data.Tests
  dotnet test --no-build tests/Tsdm.Scripting.Tests
  dotnet test --no-build tests/Tsdm.UiTests \
    --filter "FullyQualifiedName!~SqlEditorTests.F12_LargeDocumentEditsStayWithinLayoutBudget&FullyQualifiedName!~QueryDocumentTests.Q28_PdfPaginatesLongEditorTextAndWideGrid"
  TSDM_USE_SKIA=1 dotnet test --no-build tests/Tsdm.UiTests \
    --filter "FullyQualifiedName~QueryDocumentTests.Q28_PdfPaginatesLongEditorTextAndWideGrid"
  # The wall-clock latency test runs before any SQL fixtures are started.
  dotnet test --no-build tests/Tsdm.UiTests \
    --filter "FullyQualifiedName~SqlEditorTests.F12_LargeDocumentEditsStayWithinLayoutBudget"
)

run_integration() (
  echo "Running SQL Server, TLS, and SQL-backed UI checks."
  local target port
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

  dotnet test --no-build tests/Tsdm.IntegrationTests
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
