#!/usr/bin/env bash
set -euo pipefail

if [[ $# -gt 1 ]]; then
    echo "Usage: $0 [/path/to/TSDM-<version>-win-x64.zip]" >&2
    exit 2
fi

repo=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd)

# Plain read loop and python3 path resolution keep this script working on
# macOS's bash 3.2 and BSD userland (no mapfile, no realpath -m).
release_tags=()
while IFS= read -r release_tag; do
    release_tags+=("$release_tag")
done < <(
    git -C "$repo" tag --points-at HEAD 'v*' \
        | grep -Ex 'v[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?' \
        | sort -u || true
)

if [[ ${#release_tags[@]} -eq 0 ]]; then
    echo "HEAD must be on a vX.Y.Z release tag to build the Windows portable zip." >&2
    echo "Check out a release tag (for example: git checkout v1.4.0) or tag HEAD first." >&2
    exit 1
fi

if [[ ${#release_tags[@]} -gt 1 ]]; then
    printf 'HEAD has multiple release tags (%s); keep only one release tag on HEAD.\n' "${release_tags[*]}" >&2
    exit 1
fi

tag=${release_tags[0]}
version=${tag#v}

resolve_path() {
    python3 -c 'import os, sys; print(os.path.realpath(sys.argv[1]))' "$1"
}

if [[ $# -eq 1 ]]; then
    output=$(resolve_path "$1")
else
    output=$(resolve_path "./TSDM-${version}-win-x64.zip")
fi

commit_epoch=$(git -C "$repo" show -s --format=%ct HEAD)
staging=$(mktemp -d)
trap 'rm -rf -- "$staging"' EXIT
publish_dir="$staging/publish"
bundle_dir="$staging/bundle/TSDM"
staged_zip="$staging/TSDM-${version}-win-x64.zip"

dotnet publish "$repo/src/Tsdm.App/Tsdm.App.csproj" \
    -c Release \
    -r win-x64 \
    --self-contained true \
    -p:TsdmWindowsPortable=true \
    -p:PublishReadyToRun=true \
    -p:PublishSingleFile=true \
    -p:IncludeNativeLibrariesForSelfExtract=true \
    -p:EnableCompressionInSingleFile=true \
    -p:DebugType=none \
    -p:DebugSymbols=false \
    -warnaserror \
    -o "$publish_dir"

if [[ ! -f "$publish_dir/Tsdm.App.exe" ]]; then
    echo "Publish output is missing Tsdm.App.exe." >&2
    exit 1
fi

if [[ ! -d "$publish_dir/Themes" ]]; then
    echo "Publish output is missing Themes/." >&2
    exit 1
fi

unexpected=$(find "$publish_dir" -mindepth 1 -maxdepth 1 ! -name 'Tsdm.App.exe' ! -name 'Themes' ! -name '*.pdb' -print)
if [[ -n "$unexpected" ]]; then
    printf 'Unexpected files in publish output:\n%s\n' "$unexpected" >&2
    exit 1
fi

mkdir -p "$bundle_dir"
mv -- "$publish_dir/Tsdm.App.exe" "$bundle_dir/TSDM.exe"
cp -R -- "$publish_dir/Themes" "$bundle_dir/Themes"

python3 - "$staging/bundle" "$staged_zip" "$commit_epoch" <<'PY'
import datetime
import os
import sys
import zipfile

root, zip_path, epoch_str = sys.argv[1], sys.argv[2], sys.argv[3]
epoch = max(int(epoch_str), 315532800)  # ZIP epoch minimum: 1980-01-01 00:00:00 UTC
dt = datetime.datetime.fromtimestamp(epoch, tz=datetime.timezone.utc)
zip_time = (dt.year, dt.month, dt.day, dt.hour, dt.minute, dt.second)

entries = []
for dirpath, dirnames, filenames in os.walk(root):
    dirnames.sort()
    filenames.sort()
    rel_dir = os.path.relpath(dirpath, root).replace(os.sep, "/")
    if rel_dir != ".":
        entries.append((rel_dir + "/", None))
    for filename in filenames:
        full_path = os.path.join(dirpath, filename)
        rel_path = os.path.relpath(full_path, root).replace(os.sep, "/")
        entries.append((rel_path, full_path))

entries.sort(key=lambda item: item[0])

with zipfile.ZipFile(zip_path, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as zf:
    for arcname, full_path in entries:
        info = zipfile.ZipInfo(arcname, date_time=zip_time)
        if full_path is None:
            info.external_attr = (0o40755 << 16) | 0x10
            zf.writestr(info, b"")
        else:
            mode = 0o100755 if arcname.endswith(".exe") else 0o100644
            info.external_attr = mode << 16
            info.compress_type = zipfile.ZIP_DEFLATED
            with open(full_path, "rb") as src:
                zf.writestr(info, src.read())
PY

dotnet run "$repo/packaging/windows/verify-portable.cs" -- "$staged_zip" "$version"

mkdir -p -- "$(dirname -- "$output")"
mv -- "$staged_zip" "$output"
echo "Created $output"
