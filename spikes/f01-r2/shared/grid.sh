#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
out=${1:-measurements}; mkdir -p "$out"
export TSDM_QUERY="$PWD/shared/query.sh" TSDM_SCROLL=1 TSDM_RUN=1 WGPU_BACKEND=vulkan
unset WAYLAND_DISPLAY
xvfb-run -a -s '-screen 0 1920x1080x24' timeout 300 ../f01/target/release/tsdm-rust-ui shared/cases/D3.sql >"$out/R-G1.log" 2>&1 &
pid=$!
wait "$pid"
xvfb-run -a -s '-screen 0 1920x1080x24' sh -ec '
  "$1" >"$2" 2>&1 & pid=$!
  trap "kill $pid 2>/dev/null || true" EXIT
  for i in $(seq 1 300); do
    kill -0 "$pid"; grep -q "^G1" "$2" && exit 0; sleep 1
  done
  exit 1' sh artifacts/csharp/TSDM "$out/C-G1.log"
