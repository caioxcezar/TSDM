#!/usr/bin/env bash
set -Eeuo pipefail

image=$(realpath "${1:?Pass the built AppImage path}")
script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
profile=$(mktemp -d)
launcher=
clipboard_pid=
cleanup() {
    if [[ -n "$clipboard_pid" ]]; then kill "$clipboard_pid" 2>/dev/null || true; fi
    if [[ -n "$launcher" ]]; then
        kill "$launcher" 2>/dev/null || true
        wait "$launcher" 2>/dev/null || true
    fi
    rm -rf -- "$profile"
}
trap cleanup EXIT
trap 'if [[ -f "$profile/app.log" ]]; then cat "$profile/app.log" >&2; fi' ERR

export ATSPI_DBUS_IMPLEMENTATION=dbus-daemon
dbus-update-activation-environment ATSPI_DBUS_IMPLEMENTATION
export LANG=C.UTF-8 LC_ALL=C.UTF-8 TSDM_NATIVE_WAYLAND=0
export XDG_CONFIG_HOME="$profile/config" XDG_STATE_HOME="$profile/state"
export XDG_DATA_HOME="$profile/data" XDG_CACHE_HOME="$profile/cache"
gdbus call --session --dest org.a11y.Bus --object-path /org/a11y/bus \
    --method org.freedesktop.DBus.Properties.Set org.a11y.Status IsEnabled '<true>' >/dev/null

cd "$profile"
# F-30: read modes from the squashfs itself, because --appimage-extract creates directories as 0700.
# Only the native executables keep the execute bit; directories are 0755 and other files 0644.
unsquashfs -o "$("$image" --appimage-offset)" -lln "$image" | awk '
    $NF ~ /^squashfs-root/ && $1 !~ /^l/ {
        path = $NF
        if ($1 ~ /^d/) expected = "drwxr-xr-x"
        else if (path ~ /^squashfs-root\/(AppRun|usr\/lib\/tsdm\/(Tsdm\.App|createdump))$/) expected = "-rwxr-xr-x"
        else expected = "-rw-r--r--"
        checked++
        if ($1 != expected) { printf "%s has mode %s, expected %s\n", path, $1, expected; bad++ }
    }
    END { if (!checked) print "unsquashfs listed no entries"; exit (bad || !checked) }' >&2
"$image" --appimage-extract >/dev/null

# SH-001 §10: the bundle carries the desktop entry and the .sqlplan MIME package, and the
# installer registers TSDM as a handler for .sql and .sqlplan files.
desktop-file-validate squashfs-root/org.tsdm.TSDM.desktop squashfs-root/usr/share/applications/org.tsdm.TSDM.desktop
cmp squashfs-root/usr/share/mime/packages/org.tsdm.TSDM.xml "$script_dir/org.tsdm.TSDM.xml"
test -f squashfs-root/usr/share/icons/hicolor/scalable/apps/org.tsdm.TSDM.svg
"$script_dir/install-desktop-integration.sh" "$profile/squashfs-root/AppRun" >/dev/null
entry="$XDG_DATA_HOME/applications/org.tsdm.TSDM.desktop"
desktop-file-validate "$entry"
grep -Fx '50:application/x-sqlplan:*.sqlplan' "$XDG_DATA_HOME/mime/globs2" >/dev/null
for type in application/sql text/x-sql application/x-sqlplan; do
    grep -Ex "${type//./\\.}=([^;]*;)*org\.tsdm\.TSDM\.desktop;.*" "$XDG_DATA_HOME/applications/mimeinfo.cache" >/dev/null
done

expected="SELECT N'Olá 日本語';"
printf '%s' "$expected" > expected.txt

launch() {
    AVALONIA_GLOBAL_SCALE_FACTOR="$1" ./squashfs-root/AppRun >app.log 2>&1 &
    launcher=$!
    window=$(timeout 30 xdotool search --sync --onlyvisible --all --pid "$launcher" --name '^TSDM$')
    width=$(xdotool getwindowgeometry --shell "$window" | awk -F= '$1 == "WIDTH" { print $2 }')
}

launch 1
width_at_100=$width
grep -E '/squashfs-root/usr/lib/tsdm/libcoreclr\.so$' "/proc/$launcher/maps" >/dev/null
for library in icuuc icui18n icudata; do
    grep -F "/squashfs-root/usr/lib/tsdm/lib${library}.so." "/proc/$launcher/maps" >/dev/null
done
/usr/bin/python3 "$script_dir/check-atspi.py" "$launcher"

# A fresh profile opens the default (modern) connection dialog at startup (P2-017).
connect_dialog=$(timeout 30 xdotool search --sync --onlyvisible --all --pid "$launcher" --name '^Connect$')
xdotool windowfocus --sync "$connect_dialog" key Escape
sleep 0.2
# SH-003: New Query asks for a connection when none is open, so paste into a
# disconnected text file (same editor control) from File > New > File instead.
xdotool windowfocus --sync "$window" key ctrl+alt+n
new_file_dialog=$(timeout 30 xdotool search --sync --onlyvisible --all --pid "$launcher" --name '^New File$')
xdotool windowfocus --sync "$new_file_dialog"
sleep 0.3
xdotool key Down Return
for attempt in {1..50}; do
    if ! xdotool search --onlyvisible --all --pid "$launcher" --name '^New File$' >/dev/null 2>&1; then break; fi
    sleep 0.1
done
if xdotool search --onlyvisible --all --pid "$launcher" --name '^New File$' >/dev/null 2>&1; then
    printf 'New File dialog did not close after Down, Return.\n' >&2
    false
fi
# Xvfb has no window manager, so closing the modal does not hand X focus back
# to its owner. Refocus the main window; Avalonia restores the editor's focus.
xdotool windowfocus --sync "$window"
sleep 0.5
xclip -quiet -selection clipboard -in < expected.txt >clipboard.log 2>&1 &
clipboard_pid=$!
for attempt in {1..20}; do
    if timeout 2 xclip -selection clipboard -target UTF8_STRING -out 2>/dev/null | cmp -s expected.txt; then break; fi
    sleep 0.1
done
if ! timeout 2 xclip -selection clipboard -target UTF8_STRING -out | cmp expected.txt; then
    printf 'xclip did not take clipboard ownership of the test text.\n' >&2
    false
fi
xdotool key ctrl+v
# The paste is asynchronous. Keep its owner alive while the editor requests UTF-8.
sleep 0.5
kill "$clipboard_pid"
wait "$clipboard_pid" 2>/dev/null || true
clipboard_pid=
xdotool key ctrl+a ctrl+c
for attempt in {1..20}; do
    if timeout 2 xclip -selection clipboard -target UTF8_STRING -out 2>/dev/null | cmp -s expected.txt; then break; fi
    sleep 0.1
done
if ! timeout 2 xclip -selection clipboard -target UTF8_STRING -out | cmp expected.txt; then
    printf 'Copy from the text editor did not return the pasted text.\n' >&2
    false
fi
kill "$launcher"
wait "$launcher" 2>/dev/null || true
launcher=

for scale in 1.5 2; do
    launch "$scale"
    width_at_scale=$width
    awk -v initial="$width_at_100" -v scaled="$width_at_scale" -v factor="$scale" \
        'BEGIN { difference = scaled - initial * factor; exit (difference < -2 || difference > 2) }'
    printf 'X11 scale %s: %s px (100%%: %s px)\n' "$scale" "$width_at_scale" "$width_at_100"
    kill "$launcher"
    wait "$launcher" 2>/dev/null || true
    launcher=
done
# Open a plan file through the installed entry, as a file manager would. The comma in the name
# must not split the path (SH-001 Command line).
printf '<?xml version="1.0" encoding="utf-8"?>\n<ShowPlanXML />\n' > 'plan, v2.sqlplan'
gio launch "$entry" "$profile/plan, v2.sqlplan" >app.log 2>&1
window=$(timeout 30 xdotool search --sync --onlyvisible --all --name '^plan, v2\.sqlplan - TSDM$')
launcher=$(xdotool getwindowpid "$window")
kill "$launcher"
wait "$launcher" 2>/dev/null || true
launcher=
"$script_dir/install-desktop-integration.sh" --uninstall >/dev/null
test ! -e "$entry"
printf 'Packaged .NET and ICU loaded; Unicode clipboard round trip passed; .sql/.sqlplan registration opened a plan file.\n'
