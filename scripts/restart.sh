#!/bin/bash
# Relaunch the SAME build without recompiling — preserves the Accessibility
# grant (rebuilding changes the code signature and loses it).
set -euo pipefail
cd "$(dirname "$0")/.."

pkill -f "Paste.app/Contents/MacOS/Paste" 2>/dev/null || true
sleep 1
open build/Paste.app
echo "==> Paste перезапущен (та же сборка, разрешение сохранено)."
