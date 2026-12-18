#!/usr/bin/env bash
# Regenerates the TSDM application icon renditions from the launcher SVG.
#
#   packaging/generate-app-icons.sh
#
# Writes src/Tsdm.App/Assets/AppIcon/tsdm-N.png (window icon and custom title bar, S-39)
# and src/Tsdm.App/Assets/AppIcon/tsdm.ico (Windows executable icon, F-29). The .ico
# holds the same PNG bytes as the matching tsdm-N.png files, so the executable,
# taskbar and title-bar icons stay identical. Requires rsvg-convert and python3.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
svg="$root/packaging/linux/org.tsdm.TSDM.svg"
out="$root/src/Tsdm.App/Assets/AppIcon"
png_sizes=(16 24 32 48 64 128 256)
ico_sizes=(16 24 32 48 64 256)

for size in "${png_sizes[@]}"; do
    rsvg-convert -w "$size" -h "$size" "$svg" -o "$out/tsdm-$size.png"
done

ico_inputs=()
for size in "${ico_sizes[@]}"; do
    ico_inputs+=("$out/tsdm-$size.png")
done

# ICO container: ICONDIR, one ICONDIRENTRY per frame, then the PNG payloads.
python3 -I - "$out/tsdm.ico" "${ico_inputs[@]}" <<'PY'
import struct
import sys

target, *inputs = sys.argv[1:]
frames = []
for path in inputs:
    with open(path, "rb") as f:
        data = f.read()
    if data[:8] != b"\x89PNG\r\n\x1a\n" or data[12:16] != b"IHDR":
        sys.exit(f"{path}: not a PNG")
    width, height = struct.unpack(">II", data[16:24])
    frames.append((width, height, data))

header = struct.pack("<HHH", 0, 1, len(frames))
offset = len(header) + 16 * len(frames)
entries = b""
for width, height, data in frames:
    # A 256 px dimension is stored as 0.
    entries += struct.pack("<BBBBHHII", width % 256, height % 256, 0, 0, 1, 32, len(data), offset)
    offset += len(data)

with open(target, "wb") as f:
    f.write(header + entries + b"".join(data for _, _, data in frames))
PY
