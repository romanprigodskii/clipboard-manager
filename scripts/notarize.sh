#!/bin/bash
# Notarizes the app and the installer DMG with Apple, then staples the tickets
# so a downloaded Clipwell opens with a plain double-click — no right-click
# dance, no "unidentified developer" warning, works offline.
#
# One-time setup (needs a paid Apple Developer Program membership):
#
#   1. Create a "Developer ID Application" certificate:
#      Xcode → Settings → Accounts → your Apple ID → Manage Certificates → +
#
#   2. Create an app-specific password at appleid.apple.com
#      (Sign-In and Security → App-Specific Passwords), then store it once:
#
#      xcrun notarytool store-credentials clipwell-notary \
#          --apple-id "you@example.com" \
#          --team-id "YOURTEAMID" \
#          --password "abcd-efgh-ijkl-mnop"
#
# Then just run: ./scripts/make_app.sh && ./scripts/notarize.sh
set -euo pipefail
cd "$(dirname "$0")/.."

PROFILE="${NOTARY_PROFILE:-clipwell-notary}"
APP="build/Clipwell.app"
ZIP="build/Clipwell.zip"
DMG="build/Clipwell-Installer.dmg"

[ -d "$APP" ] || { echo "Build the app first: ./scripts/make_app.sh"; exit 1; }

# Refuse to submit a build Apple will reject anyway: notarization requires a
# Developer ID signature with the hardened runtime enabled.
if ! codesign -dv --verbose=4 "$APP" 2>&1 | grep -q "Authority=Developer ID Application"; then
    echo "ERROR: $APP is not signed with a Developer ID Application certificate."
    echo "       Create one in Xcode → Settings → Accounts → Manage Certificates,"
    echo "       then rebuild with ./scripts/make_app.sh"
    exit 1
fi

echo "==> Submitting the app for notarization (a few minutes)…"
rm -f "$ZIP"
ditto -c -k --keepParent "$APP" "$ZIP"
xcrun notarytool submit "$ZIP" --keychain-profile "$PROFILE" --wait
rm -f "$ZIP"

echo "==> Stapling the ticket to the app"
xcrun stapler staple "$APP"

echo "==> Rebuilding the DMG around the stapled app"
./scripts/make_dmg.sh >/dev/null

echo "==> Submitting the DMG for notarization"
xcrun notarytool submit "$DMG" --keychain-profile "$PROFILE" --wait
xcrun stapler staple "$DMG"

echo "==> Verifying as Gatekeeper sees it"
spctl -a -vvv -t install "$APP" || true
xcrun stapler validate "$DMG"

echo "==> Done. $DMG is notarized — it opens with a normal double-click."
