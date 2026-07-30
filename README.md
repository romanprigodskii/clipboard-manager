# Paste

A native macOS clipboard manager built with Swift and SwiftUI. Keeps your copy history in a slide-up panel you summon with a hotkey — no Electron, no subscriptions.

![macOS 14+](https://img.shields.io/badge/macOS-14%2B-blue)
![Swift 5.9](https://img.shields.io/badge/Swift-5.9-orange)
![License MIT](https://img.shields.io/badge/license-MIT-green)

## Features

- **⌘⇧V** — open / close the clipboard panel from anywhere
- Captures **Text · Link · Image · File** items automatically, with source app icon and timestamp
- **Click the search field** or just start typing to filter your history
- Navigate with **← →**, select with **click**, paste with **Enter** or **double-click**
- **⌫** — delete the highlighted item (while typing a query ⌫ edits the query; **⌘⌫** always deletes)
- **Shift+Enter** — paste as plain text (strips formatting)
- **⌘1…⌘9** — paste item by number
- **Space** — full-size preview
- **Esc** — close panel (or clear search)
- Right-click context menu: Paste · Paste as Plain Text · Copy · Edit · Rename · Pin · Preview · Delete
- Settings: history retention (1 day … forever), item cap, launch at login, accessibility grant
- Multilingual: **English** and **Russian** UI (follows system language)

## Installation

Download `Paste-Installer.dmg` from the [latest release](../../releases/latest), open it, and copy **Paste.app** to `/Applications`.

On first launch the app lives in the menu bar. Press **⌘⇧V** to open the panel.

## Build from source

```bash
# Build and run (wraps the binary in a .app bundle automatically)
./scripts/run.sh

# Build only
./scripts/make_app.sh          # → build/Paste.app
./scripts/make_app.sh debug    # debug build
```

Requires **Xcode Command Line Tools** (`xcode-select --install`) and macOS 14+.

## Permissions

**Automatic paste** (simulating ⌘V into the target app) requires Accessibility access:

> System Settings → Privacy & Security → Accessibility → enable Paste

A prompt appears on first launch. Without it the panel still works — the chosen item is written to the clipboard and you paste manually with ⌘V.

> **Note:** Each rebuild changes the code signature, so macOS may ask again. For a permanent install copy `build/Paste.app` to `/Applications`.

## Data storage

`~/Library/Application Support/Paste/` — `items.json` and an `images/` folder.

## Keyboard reference

| Key | Action |
|-----|--------|
| ⌘⇧V | Open / close panel |
| ← → | Navigate cards |
| Enter | Paste selected item |
| Shift+Enter | Paste as plain text |
| ⌘1–9 | Paste by position |
| Space | Preview |
| Esc | Close panel / clear search |
| ⌘N | New text item |
| ⌘, | Settings |
| ⌘C | Copy to clipboard |
| ⌘E | Edit item |
| ⌘R | Rename item |
| ⌫ | Delete highlighted item (edits the query while searching) |
| ⌘⌫ / fn⌫ | Delete item, search or not |
