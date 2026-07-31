#!/bin/bash
# Renders Resources/AppIcon.svg into Resources/Clipwell.icns using QuickLook
# (qlmanage) + iconutil. Each size is rendered straight from the SVG for
# crisp results at every scale.
set -euo pipefail
cd "$(dirname "$0")/.."

SVG="Resources/AppIcon.svg"
ICNS="Resources/Clipwell.icns"

# Skip if the icns is already up to date.
if [ -f "$ICNS" ] && [ "$ICNS" -nt "$SVG" ]; then
    echo "==> Icon up to date ($ICNS)"
    exit 0
fi

TMP="$(mktemp -d)"
ICONSET="$TMP/Clipwell.iconset"
mkdir -p "$ICONSET"

render() { # size  outfile
    local size="$1" out="$2"
    qlmanage -t -s "$size" -o "$TMP" "$SVG" >/dev/null 2>&1
    # qlmanage writes "<basename>.svg.png"
    sips -z "$size" "$size" "$TMP/AppIcon.svg.png" --out "$out" >/dev/null 2>&1
    rm -f "$TMP/AppIcon.svg.png"
}

render 16   "$ICONSET/icon_16x16.png"
render 32   "$ICONSET/icon_16x16@2x.png"
render 32   "$ICONSET/icon_32x32.png"
render 64   "$ICONSET/icon_32x32@2x.png"
render 128  "$ICONSET/icon_128x128.png"
render 256  "$ICONSET/icon_128x128@2x.png"
render 256  "$ICONSET/icon_256x256.png"
render 512  "$ICONSET/icon_256x256@2x.png"
render 512  "$ICONSET/icon_512x512.png"
render 1024 "$ICONSET/icon_512x512@2x.png"

iconutil -c icns "$ICONSET" -o "$ICNS"
rm -rf "$TMP"
echo "==> Built $ICNS"
