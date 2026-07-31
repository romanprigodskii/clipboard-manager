#!/bin/bash
# Relaunch the SAME build without recompiling — preserves the Accessibility
# grant (rebuilding changes the code signature and loses it).
set -euo pipefail
cd "$(dirname "$0")/.."

pkill -f "Clipwell.app/Contents/MacOS/Clipwell" 2>/dev/null || true
sleep 1
open build/Clipwell.app
echo "==> Clipwell перезапущен (та же сборка, разрешение сохранено)."
