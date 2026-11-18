#!/usr/bin/env bash
set -eu
export XDG_RUNTIME_DIR=/tmp/tsdm-desktop TSDM_QUERY=/tmp/query WGPU_BACKEND=vulkan
mkdir -p -m 700 "$XDG_RUNTIME_DIR"
export TSDM_SQL=/tmp/test.sql
echo "SELECT 42 AS answer, CAST(NULL AS int) AS missing" >"$TSDM_SQL"
if [[ $BACKEND == X11 ]]; then
  Xvfb :47 -screen 0 1280x800x24 >/tmp/tsdm-x.log 2>&1 &
  compositor=$!;export DISPLAY=:47
  key(){ xdotool key "$1"; }
  click(){ xdotool mousemove "$1" "$2" click 1; }
  type(){ xdotool type "$1"; }
  clip(){ timeout 2 xclip -o -selection clipboard 2>/dev/null || true; }
else
  export WLR_BACKENDS=headless WLR_LIBINPUT_NO_DEVICES=1 WLR_RENDERER=pixman
  printf 'output * mode 1280x800\nseat seat0 fallback true\n' >/tmp/sway.conf
  sway --unsupported-gpu -c /tmp/sway.conf >/tmp/tsdm-sway.log 2>&1 &
  compositor=$!
  for i in {1..50}; do compgen -G "$XDG_RUNTIME_DIR/sway-ipc*" >/dev/null && break; sleep .1; done
  export SWAYSOCK=$(ls "$XDG_RUNTIME_DIR"/sway-ipc* |head -1)
  export WAYLAND_DISPLAY=$(basename "$(ls "$XDG_RUNTIME_DIR"/wayland-* |grep -v lock |head -1)")
  key(){ case "$1" in ctrl+*) wtype -M ctrl -k "${1#ctrl+}" -m ctrl;; *) wtype -k "$1";; esac; }
  click(){ swaymsg seat seat0 cursor set "$1" "$2" >/dev/null; swaymsg seat seat0 cursor press button1 >/dev/null; swaymsg seat seat0 cursor release button1 >/dev/null; }
  type(){ wtype "$1"; }
  clip(){ timeout 2 wl-paste --no-newline 2>/dev/null || true; }
fi
trap 'kill "$compositor" 2>/dev/null || true' EXIT
sleep .5
orca --replace --debug-file="/tmp/orca-$BACKEND.log" >/tmp/orca-console 2>&1 &
orca=$!
for lang in R C; do
  log="/tmp/$lang-$BACKEND.log"
  if [[ $lang == R ]]; then app=(/tmp/tsdm-rust-ui "$TSDM_SQL"); else app=(/csharp/TSDM); fi
  TSDM_RUN=1 "${app[@]}" >"$log" 2>&1 &
  pid=$!
  for i in {1..80}; do [[ $(grep -c 'batch 0' "$log") -ge 2 ]] && break; kill -0 "$pid" 2>/dev/null || break; sleep .1; done
  if ! kill -0 "$pid" 2>/dev/null; then echo "$lang $BACKEND startup FAIL"; head -4 "$log"; continue; fi
  sleep 1
  python3 - <<'A11Y' || true
import pyatspi
def walk(node,depth=0):
    if depth>9:return
    try:
        role=node.getRoleName()
        if role in ("push button","tree item") and node.name: print("AT-SPI",role,node.name[:30])
        for child in node: walk(child,depth+1)
    except Exception: pass
walk(pyatspi.Registry.getDesktop(0))
A11Y
  echo "$lang $BACKEND completed batches $(grep -c 'batch 0' "$log")"
  if [[ $BACKEND == X11 ]]; then
    wid=$(xdotool search --onlyvisible --name '^TSDM$' | head -1); xdotool windowfocus "$wid"
  fi
  if [[ $lang == R ]]; then y=97; else y=128; fi
  [[ $BACKEND == Wayland ]] && y=$((y+20))
  click 360 "$y";key ctrl+a;type 'SELECT 12345';key ctrl+a;key ctrl+c;sleep .2
  echo "$lang $BACKEND editor copy [$(clip)]"
  key Right;type 'x';key ctrl+z;key ctrl+a;key ctrl+c;sleep .2
  echo "$lang $BACKEND undo [$(clip)]"
  key Right;key ctrl+space;key Down;key Return;key ctrl+a;key ctrl+c;sleep .2
  echo "$lang $BACKEND completion [$(clip)]"
  if [[ $BACKEND == Wayland ]]; then
    for scale in 1 1.5 2; do swaymsg output '*' scale "$scale" >/dev/null; sleep .4; kill -0 "$pid"; done
    swaymsg output '*' scale 1 >/dev/null
    echo "$lang scale transitions completed"
  fi
  kill "$pid"; wait "$pid" || true
done

kill "$orca" 2>/dev/null || true
