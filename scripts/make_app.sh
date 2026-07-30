#!/bin/bash
# Builds Paste and wraps the executable into a proper .app bundle.
set -euo pipefail

cd "$(dirname "$0")/.."

CONFIG="${1:-release}"
echo "==> swift build -c $CONFIG"
swift build -c "$CONFIG"

BIN="$(swift build -c "$CONFIG" --show-bin-path)/Paste"
APP="build/Paste.app"

# Build the app icon from the SVG (no-op if already current).
./scripts/make_icon.sh

rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp "$BIN" "$APP/Contents/MacOS/Paste"
[ -f Resources/Paste.icns ] && cp Resources/Paste.icns "$APP/Contents/Resources/Paste.icns"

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
    <string>Paste</string>
    <key>CFBundleDisplayName</key>
    <string>Paste</string>
    <key>CFBundleExecutable</key>
    <string>Paste</string>
    <key>CFBundleIconFile</key>
    <string>Paste</string>
    <key>CFBundleIdentifier</key>
    <string>com.paste.clipboard</string>
    <key>CFBundleVersion</key>
    <string>6</string>
    <key>CFBundleShortVersionString</key>
    <string>1.2.3</string>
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

# Prefer a real signing identity so the TCC (Accessibility) grant survives
# rebuilds — TCC keys on the signature's designated requirement, not the
# per-build hash. Falls back to ad-hoc if no identity exists.
SIGN_ID="$(security find-identity -v -p codesigning 2>/dev/null \
  | awk '/Apple Development|Developer ID Application|Apple Distribution/{print $2; exit}')"
if [ -n "$SIGN_ID" ]; then
    echo "==> codesign with $SIGN_ID"
    codesign --force --sign "$SIGN_ID" "$APP" || codesign --force --sign - "$APP"
else
    echo "==> codesign ad-hoc (no identity found)"
    codesign --force --sign - "$APP" >/dev/null 2>&1 || true
fi

echo "==> Built $APP"
