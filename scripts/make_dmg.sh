#!/bin/bash
# Builds a shareable disk image: build/Paste-Installer.dmg
# The DMG contains Paste.app + an "Applications" shortcut (drag to install)
# and a short instruction file for first launch.
set -euo pipefail
cd "$(dirname "$0")/.."

APP="build/Paste.app"
DMG="build/Paste-Installer.dmg"
VOL="Paste"

[ -d "$APP" ] || { echo "Build the app first: ./scripts/make_app.sh"; exit 1; }

STAGE="$(mktemp -d)/dmg"
mkdir -p "$STAGE"

cp -R "$APP" "$STAGE/Paste.app"
ln -s /Applications "$STAGE/Applications"

# One-double-click installer: copies to /Applications, removes the download
# quarantine, and launches — so after the first "right-click → Open" of this
# file, future launches are a normal double-click with no warnings.
cat > "$STAGE/Установить Paste.command" <<'CMD'
#!/bin/bash
set -e
HERE="$(cd "$(dirname "$0")" && pwd)"
echo "Устанавливаю Paste…"
rm -rf "/Applications/Paste.app"
cp -R "$HERE/Paste.app" "/Applications/Paste.app"
xattr -dr com.apple.quarantine "/Applications/Paste.app" 2>/dev/null || true
open "/Applications/Paste.app"
echo ""
echo "Готово! Paste установлен в «Программы» и запущен."
echo "Иконка — в строке меню. Горячая клавиша: Cmd+Shift+V."
echo "Не забудьте включить Paste в Системные настройки →"
echo "Конфиденциальность → Универсальный доступ (для авто-вставки)."
echo ""
echo "Можно закрыть это окно."
CMD
chmod +x "$STAGE/Установить Paste.command"

cat > "$STAGE/Прочти меня.txt" <<'TXT'
Установка Paste
================

САМЫЙ ПРОСТОЙ СПОСОБ:
  ПРАВЫЙ клик по «Установить Paste.command» → «Открыть» → «Открыть».
  Он сам скопирует Paste в «Программы», снимет блокировку и запустит.

ВРУЧНУЮ (если хотите):

1. Перетащите «Paste.app» в папку «Applications» (ярлык рядом).

2. Первый запуск: откройте Paste из папки «Программы» через
   ПРАВЫЙ клик → «Открыть» → «Открыть» (один раз).
   Это нужно, потому что приложение не из App Store.
   Если macOS всё равно не пускает — выполните в Терминале:
       xattr -dr com.apple.quarantine /Applications/Paste.app

3. Разрешите автоматическую вставку:
   Системные настройки → Конфиденциальность и безопасность →
   Универсальный доступ → включите «Paste».
   (без этого история всё равно работает, но вставлять придётся вручную ⌘V)

Использование
-------------
• Иконка появится в строке меню (сверху справа).
• Горячая клавиша:  ⌘⇧V  — показать историю буфера обмена снизу экрана.
• Стрелки — листать, Enter / двойной клик — вставить, Esc — закрыть.
• Настройки — шестерёнка на панели или меню иконки в строке меню.
TXT

rm -f "$DMG"
hdiutil create -volname "$VOL" -srcfolder "$STAGE" \
    -ov -format UDZO "$DMG" >/dev/null

# Optionally sign the DMG with the same identity (nice-to-have).
SIGN_ID="$(security find-identity -v -p codesigning 2>/dev/null \
  | awk '/Apple Development|Developer ID Application/{print $2; exit}')"
[ -n "$SIGN_ID" ] && codesign --force --sign "$SIGN_ID" "$DMG" >/dev/null 2>&1 || true

rm -rf "$(dirname "$STAGE")"
echo "==> Built $DMG"
ls -lh "$DMG"
