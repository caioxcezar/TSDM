#!/usr/bin/env bash
set -euo pipefail

if [[ $# != 2 ]]; then
    echo "Usage: $0 /path/to/appimagetool /path/to/TSDM-x86_64.AppImage" >&2
    exit 2
fi

tool=$(realpath "$1")
output=$(realpath -m "$2")
repo=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd)
staging=$(mktemp -d)
trap 'rm -rf -- "$staging"' EXIT
appdir="$staging/TSDM.AppDir"

dotnet publish "$repo/src/Tsdm.App/Tsdm.App.csproj" -c Release -r linux-x64 \
    --self-contained true -p:TsdmAppImage=true -warnaserror -o "$appdir/usr/lib/tsdm"
install -m 755 "$repo/packaging/linux/AppRun" "$appdir/AppRun"
install -m 644 "$repo/packaging/linux/org.tsdm.TSDM."{desktop,svg} "$appdir/"
ln -s org.tsdm.TSDM.svg "$appdir/.DirIcon"
# SH-001 §10: AppImage integrators register these copies, including the .sqlplan MIME type.
install -D -m 644 "$repo/packaging/linux/org.tsdm.TSDM.desktop" "$appdir/usr/share/applications/org.tsdm.TSDM.desktop"
install -D -m 644 "$repo/packaging/linux/org.tsdm.TSDM.svg" "$appdir/usr/share/icons/hicolor/scalable/apps/org.tsdm.TSDM.svg"
install -D -m 644 "$repo/packaging/linux/org.tsdm.TSDM.xml" "$appdir/usr/share/mime/packages/org.tsdm.TSDM.xml"

mkdir -p -- "$(dirname -- "$output")"
ARCH=x86_64 APPIMAGE_EXTRACT_AND_RUN=1 "$tool" "$appdir" "$staging/TSDM.AppImage"
mv -- "$staging/TSDM.AppImage" "$output"
