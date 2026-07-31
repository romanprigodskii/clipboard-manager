#!/bin/bash
# Builds Clipwell and wraps the executable into a proper .app bundle.
set -euo pipefail

cd "$(dirname "$0")/.."

CONFIG="${1:-release}"

# Release builds ship to other people's Macs, so they are universal — an
# arm64-only binary simply refuses to launch on an Intel Mac. Debug builds stay
# native for a fast edit-run loop.
ARCH_FLAGS=()
[ "$CONFIG" = "release" ] && ARCH_FLAGS=(--arch arm64 --arch x86_64)

echo "==> swift build -c $CONFIG ${ARCH_FLAGS[*]}"
swift build -c "$CONFIG" "${ARCH_FLAGS[@]}"

BIN="$(swift build -c "$CONFIG" "${ARCH_FLAGS[@]}" --show-bin-path)/Clipwell"
APP="build/Clipwell.app"

# Build the app icon from the SVG (no-op if already current).
./scripts/make_icon.sh

rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp "$BIN" "$APP/Contents/MacOS/Clipwell"
[ -f Resources/Clipwell.icns ] && cp Resources/Clipwell.icns "$APP/Contents/Resources/Clipwell.icns"

# Copy localization bundles
for lproj in Resources/*.lproj; do
    [ -d "$lproj" ] && cp -r "$lproj" "$APP/Contents/Resources/"
done

cat > "$APP/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleName</key>
    <string>Clipwell</string>
    <key>CFBundleDisplayName</key>
    <string>Clipwell</string>
    <key>CFBundleExecutable</key>
    <string>Clipwell</string>
    <key>CFBundleIconFile</key>
    <string>Clipwell</string>
    <key>CFBundleIdentifier</key>
    <string>io.github.romanprigodskii.clipwell</string>
    <key>CFBundleVersion</key>
    <string>7</string>
    <key>CFBundleShortVersionString</key>
    <string>2.0.0</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>LSMinimumSystemVersion</key>
    <string>14.0</string>
    <key>LSUIElement</key>
    <true/>
    <key>NSPrincipalClass</key>
    <string>NSApplication</string>
    <key>NSHighResolutionCapable</key>
    <true/>
    <key>CFBundleDevelopmentRegion</key>
    <string>en</string>
    <key>CFBundleLocalizations</key>
    <array>
        <string>en</string>
        <string>ru</string>
    </array>
</dict>
</plist>
PLIST

# Signing. A "Developer ID Application" certificate is what public downloads
# need: it is the only identity Apple will notarize, and notarization is what
# removes the "unidentified developer" warning for everyone else. It also
# requires the hardened runtime, hence --options runtime.
#
# Without it we fall back to a local Apple Development identity (fine for this
# machine: TCC keys the Accessibility grant on the signature, so the grant
# survives rebuilds) and finally to ad-hoc.
DEV_ID="$(security find-identity -v -p codesigning 2>/dev/null \
  | awk '/Developer ID Application/{print $2; exit}')"
LOCAL_ID="$(security find-identity -v -p codesigning 2>/dev/null \
  | awk '/Apple Development|Apple Distribution/{print $2; exit}')"

if [ -n "$DEV_ID" ]; then
    echo "==> codesign with Developer ID $DEV_ID (hardened runtime)"
    codesign --force --options runtime --timestamp --sign "$DEV_ID" "$APP"
    echo "==> next: ./scripts/notarize.sh   (removes the Gatekeeper warning)"
elif [ -n "$LOCAL_ID" ]; then
    echo "==> codesign with local identity $LOCAL_ID (not distributable)"
    codesign --force --sign "$LOCAL_ID" "$APP" || codesign --force --sign - "$APP"
else
    echo "==> codesign ad-hoc (no identity found)"
    codesign --force --sign - "$APP" >/dev/null 2>&1 || true
fi

echo "==> Built $APP"
