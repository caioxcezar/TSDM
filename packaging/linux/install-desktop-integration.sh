#!/usr/bin/env bash
# Registers TSDM with the desktop for the current user (SH-001 §10): a launcher entry, the icon,
# and TSDM as a handler for .sql and .sqlplan files. Pass --uninstall to remove them again.
set -euo pipefail

usage() {
    echo "Usage: $0 /path/to/TSDM-x86_64.AppImage | --uninstall" >&2
    exit 2
}
[[ $# == 1 ]] || usage

source_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
data_home=${XDG_DATA_HOME:-}
[[ $data_home == /* ]] || data_home="$HOME/.local/share"
desktop="$data_home/applications/org.tsdm.TSDM.desktop"
icon="$data_home/icons/hicolor/scalable/apps/org.tsdm.TSDM.svg"
mime_package="$data_home/mime/packages/org.tsdm.TSDM.xml"

refresh() {
    if command -v update-mime-database >/dev/null; then update-mime-database "$data_home/mime"; fi
    if command -v update-desktop-database >/dev/null; then update-desktop-database -q "$data_home/applications"; fi
    if command -v gtk-update-icon-cache >/dev/null && [[ -f "$data_home/icons/hicolor/index.theme" ]]; then
        gtk-update-icon-cache -q -t "$data_home/icons/hicolor" || true
    fi
}

if [[ $1 == --uninstall ]]; then
    rm -f -- "$desktop" "$icon" "$mime_package"
    refresh
    echo "Removed the TSDM desktop integration from $data_home."
    exit 0
fi
[[ $1 != -* ]] || usage
[[ -f $1 && -x $1 ]] || { echo "Not an executable file: $1" >&2; exit 1; }
executable=$(realpath -- "$1")

# Desktop Entry Exec quoting: wrap in double quotes and escape ", `, $ and \.
quoted=$(printf '%s' "$executable" | sed -e 's/[\\"`$]/\\&/g')
quoted=${quoted//\\/\\\\}
quoted=${quoted//%/%%}

mkdir -p -- "$(dirname -- "$desktop")" "$(dirname -- "$icon")" "$(dirname -- "$mime_package")"
sed -e "s|^Exec=Tsdm.App |Exec=\"$(printf '%s' "$quoted" | sed -e 's/[|&\\]/\\&/g')\" |" \
    "$source_dir/org.tsdm.TSDM.desktop" > "$desktop.tmp"
mv -- "$desktop.tmp" "$desktop"
install -m 644 "$source_dir/org.tsdm.TSDM.svg" "$icon"
install -m 644 "$source_dir/org.tsdm.TSDM.xml" "$mime_package"
refresh
echo "Registered TSDM ($executable) for .sql and .sqlplan files in $data_home."
