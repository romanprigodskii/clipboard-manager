#!/bin/bash
# Builds a shareable disk image: build/Clipwell-Installer.dmg
# The DMG contains Clipwell.app + an "Applications" shortcut (drag to install)
# and a one-click installer for the un-notarized case.
set -euo pipefail
cd "$(dirname "$0")/.."

APP="build/Clipwell.app"
DMG="build/Clipwell-Installer.dmg"
VOL="Clipwell"

[ -d "$APP" ] || { echo "Build the app first: ./scripts/make_app.sh"; exit 1; }

STAGE="$(mktemp -d)/dmg"
mkdir -p "$STAGE"

cp -R "$APP" "$STAGE/Clipwell.app"
ln -s /Applications "$STAGE/Applications"

# One-double-click installer: copies to /Applications, removes the download
# quarantine, and launches — so after the first "right-click → Open" of this
# file, future launches are a normal double-click with no warnings.
cat > "$STAGE/Install Clipwell.command" <<'CMD'
#!/bin/bash
set -e
HERE="$(cd "$(dirname "$0")" && pwd)"
echo "Installing Clipwell…"
rm -rf "/Applications/Clipwell.app"
cp -R "$HERE/Clipwell.app" "/Applications/Clipwell.app"
xattr -dr com.apple.quarantine "/Applications/Clipwell.app" 2>/dev/null || true
open "/Applications/Clipwell.app"
echo ""
echo "Done — Clipwell is in your Applications folder and running."
echo "Look for the icon in the menu bar. Hot key: Cmd+Shift+V."
echo ""
echo "For automatic pasting, enable Clipwell in System Settings →"
echo "Privacy & Security → Accessibility."
echo ""
echo "You can close this window."
CMD
chmod +x "$STAGE/Install Clipwell.command"

cat > "$STAGE/Read me first.txt" <<'TXT'
Installing Clipwell
===================

EASIEST WAY
  RIGHT-click "Install Clipwell.command" -> Open -> Open.
  It copies Clipwell to Applications, clears the download flag and launches it.

MANUALLY
  1. Drag "Clipwell.app" onto the "Applications" shortcut next to it.

  2. First launch: open it from Applications with a RIGHT-click -> Open -> Open
     (once). This is only needed while the build is not notarized by Apple.
     If macOS still refuses, run in Terminal:
         xattr -dr com.apple.quarantine /Applications/Clipwell.app

  3. For automatic pasting: System Settings -> Privacy & Security ->
     Accessibility -> enable Clipwell. Without it the history still works;
     you just paste manually with Cmd+V.

USING IT
  - The icon sits in the menu bar (top right).
  - Cmd+Shift+V shows the clipboard bar at the bottom of the screen.
  - Arrow keys to move, Enter to paste, Backspace to delete, Esc to close.
  - Settings: the gear in the bar, or the menu bar icon.
TXT

rm -f "$DMG"
hdiutil create -volname "$VOL" -srcfolder "$STAGE" \
    -ov -format UDZO "$DMG" >/dev/null

# Optionally sign the DMG with the same identity (nice-to-have).
SIGN_ID="$(security find-identity -v -p codesigning 2>/dev/null \
  | awk '/Developer ID Application|Apple Development/{print $2; exit}')"
[ -n "$SIGN_ID" ] && codesign --force --sign "$SIGN_ID" "$DMG" >/dev/null 2>&1 || true

rm -rf "$(dirname "$STAGE")"
echo "==> Built $DMG"
ls -lh "$DMG"
