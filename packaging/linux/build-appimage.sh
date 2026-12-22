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
    --self-contained true -p:TsdmAppImage=true -p:PublishReadyToRun=true -warnaserror -o "$appdir/usr/lib/tsdm"
install -m 755 "$repo/packaging/linux/AppRun" "$appdir/AppRun"
install -m 644 "$repo/packaging/linux/org.tsdm.TSDM."{desktop,svg} "$appdir/"
ln -s org.tsdm.TSDM.svg "$appdir/.DirIcon"
# SH-001 §10: AppImage integrators register these copies, including the .sqlplan MIME type.
install -D -m 644 "$repo/packaging/linux/org.tsdm.TSDM.desktop" "$appdir/usr/share/applications/org.tsdm.TSDM.desktop"
install -D -m 644 "$repo/packaging/linux/org.tsdm.TSDM.svg" "$appdir/usr/share/icons/hicolor/scalable/apps/org.tsdm.TSDM.svg"
install -D -m 644 "$repo/packaging/linux/org.tsdm.TSDM.xml" "$appdir/usr/share/mime/packages/org.tsdm.TSDM.xml"
# F-32: appimagetool reads this name, and when appstreamcli is installed it fails the build if
# validate-tree reports an error. AS_VALIDATE_NONET skips the URL checks.
install -D -m 644 "$repo/packaging/linux/org.tsdm.TSDM.appdata.xml" "$appdir/usr/share/metainfo/org.tsdm.TSDM.appdata.xml"
# F-30: dotnet publish leaves assemblies at 0744, and current appimagetool warns about every one.
# Give everything world-readable modes, then restore the execute bit on the native executables.
find "$appdir" -type d -exec chmod 755 {} +
find "$appdir" -type f -exec chmod 644 {} +
chmod 755 "$appdir/AppRun" "$appdir/usr/lib/tsdm/Tsdm.App" "$appdir/usr/lib/tsdm/createdump"

mkdir -p -- "$(dirname -- "$output")"
ARCH=x86_64 APPIMAGE_EXTRACT_AND_RUN=1 AS_VALIDATE_NONET=1 "$tool" "$appdir" "$staging/TSDM.AppImage"
mv -- "$staging/TSDM.AppImage" "$output"
