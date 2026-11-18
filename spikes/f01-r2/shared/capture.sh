#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
root=$PWD
dest="$root/../../docs/decisions/adr-0001"
scratch=$(mktemp -d)
Xvfb -displayfd 3 -screen 0 1280x800x24 3>"$scratch/display" >"$scratch/x.log" 2>&1 &
xpid=$!
trap 'kill "$xpid" 2>/dev/null || true' EXIT
for i in {1..50}; do [[ -s "$scratch/display" ]] && break; sleep .1; done
export DISPLAY=:$(cat "$scratch/display")
unset WAYLAND_DISPLAY
export TSDM_QUERY="$root/shared/query.sh" TSDM_RUN=1 WGPU_BACKEND=vulkan
for lang in R C; do
  app="$root/../f01/target/release/tsdm-rust-ui"
  [[ $lang == C ]] && app="$root/artifacts/csharp/TSDM"
  for theme in light dark; do
    XDG_DATA_HOME="$scratch/$lang-$theme" TSDM_THEME=$theme "$app" >"$scratch/$lang-$theme.log" 2>&1 &
    pid=$!
    for i in {1..100}; do
      kill -0 "$pid" || { cat "$scratch/$lang-$theme.log"; exit 1; }
      if xprop -root -notype _NET_CLIENT_LIST 2>/dev/null | grep -q '0x'; then break; fi
      if grep -q 'batch 0' "$scratch/$lang-$theme.log"; then break; fi
      sleep .1
    done
    sleep 3
    import -window root "$dest/round2-$lang-$theme.png"
    kill "$pid"; wait "$pid" || true
  done
done
