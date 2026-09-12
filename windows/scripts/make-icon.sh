#!/bin/bash
# Builds src/Clipwell/Resources/Clipwell.ico from the shared
# ../Resources/AppIcon.svg, so the Windows app and the macOS app wear the same
# icon. The .ico is committed, so this only needs re-running when the SVG
# changes — and it needs macOS (QuickLook renders the SVG).
set -euo pipefail
cd "$(dirname "$0")/.."

SVG="../Resources/AppIcon.svg"
ICO="src/Clipwell/Resources/Clipwell.ico"

if ! command -v qlmanage >/dev/null || ! command -v sips >/dev/null; then
    echo "This script needs macOS (qlmanage + sips). The committed $ICO is already current." >&2
    exit 1
fi

TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

# Windows wants these sizes: 16/20/24/32/40/48 for the tray, list views and the
# taskbar at 100-250% scaling, 64/128/256 for Explorer's large views.
SIZES=(16 20 24 32 40 48 64 128 256)

for size in "${SIZES[@]}"; do
    qlmanage -t -s "$size" -o "$TMP" "$SVG" >/dev/null 2>&1
    sips -z "$size" "$size" "$TMP/AppIcon.svg.png" --out "$TMP/$size.png" >/dev/null 2>&1
    rm -f "$TMP/AppIcon.svg.png"
done

python3 - "$TMP" "$ICO" "${SIZES[@]}" <<'PY'
import struct, sys, os

tmp, out = sys.argv[1], sys.argv[2]
sizes = [int(s) for s in sys.argv[3:]]

images = []
for size in sizes:
    with open(os.path.join(tmp, f"{size}.png"), "rb") as handle:
        images.append((size, handle.read()))

# ICONDIR: reserved, type=1 (icon), image count.
header = struct.pack("<HHH", 0, 1, len(images))
offset = len(header) + 16 * len(images)

entries, payloads = b"", b""
for size, data in images:
    # A width/height byte of 0 means 256.
    dimension = 0 if size >= 256 else size
    entries += struct.pack("<BBBBHHII", dimension, dimension, 0, 0, 1, 32, len(data), offset)
    payloads += data
    offset += len(data)

os.makedirs(os.path.dirname(out), exist_ok=True)
with open(out, "wb") as handle:
    handle.write(header + entries + payloads)
print(f"==> wrote {out} ({len(header + entries + payloads)} bytes, {len(images)} sizes)")
PY
