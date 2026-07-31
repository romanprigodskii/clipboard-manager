#!/bin/bash
# Rebuilds the app bundle and (re)launches it.
set -euo pipefail

cd "$(dirname "$0")/.."

# Stop any running instance.
pkill -f "Clipwell.app/Contents/MacOS/Clipwell" 2>/dev/null || true

./scripts/make_app.sh "${1:-release}"

open build/Clipwell.app
echo "==> Clipwell запущен. Иконка в строке меню. Горячая клавиша: ⌘⇧V"
