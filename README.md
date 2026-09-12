# Clipwell

A native clipboard manager. Everything you copy stays in a bar you summon with a hotkey — no Electron, no account, no subscription.

The macOS app is Swift and SwiftUI; the **Windows** app is C# and WPF and lives in [`windows/`](windows/README.md). Same bar, same cards, same keys, same history format.

**Website:** https://romanprigodskii.github.io/clipwell/

![macOS 14+](https://img.shields.io/badge/macOS-14%2B-blue)
![Swift 5.9](https://img.shields.io/badge/Swift-5.9-orange)
![License MIT](https://img.shields.io/badge/license-MIT-green)

## Features

- **⌘⇧V** — open / close the clipboard bar from anywhere
- Captures **Text · Link · Image · File** items automatically, with the source app icon and a timestamp
- **Click the search field** or just start typing to filter your history
- Navigate with **← →**, select with **click**, paste with **Enter** or **double-click**
- **⌫** — delete the highlighted item (while typing a query ⌫ edits the query; **⌘⌫** always deletes)
- **Shift+Enter** — paste as plain text (strips formatting)
- **⌘1…⌘9** — paste item by number
- **Space** — full-size preview
- **Esc** — close the bar (or clear the search)
- Right-click context menu: Paste · Paste as Plain Text · Copy · Edit · Rename · Pin · Preview · Delete
- Skips passwords: content marked concealed or transient (1Password, Bitwarden, …) is never stored
- Settings: history retention (1 day … forever), item cap, launch at login, accessibility grant
- Multilingual: **English** and **Russian** UI (follows the system language)

## Windows

A full port with the same behaviour: `Ctrl+Shift+V` opens the bar, the same
cards and keys, the same two languages, per-monitor DPI, acrylic blur, and the
history in `%APPDATA%\Clipwell`. Automatic paste needs no permission on Windows.

See **[windows/README.md](windows/README.md)** to install, build or read how it
is put together.

```powershell
cd windows
.\scripts\run.ps1        # build and launch
.\scripts\publish.ps1    # dist\win-x64-selfcontained\Clipwell.exe
```

## Installation (macOS)

**Homebrew**

```bash
brew install --cask romanprigodskii/tap/clipwell
```

Until the build is notarized by Apple, macOS asks once on first launch: right-click the app in Finder and choose Open, or run `xattr -dr com.apple.quarantine /Applications/Clipwell.app`.

**Or download** `Clipwell-Installer.dmg` from the [latest release](../../releases/latest), open it, and run `Install Clipwell.command` (right-click → Open the first time) or drag **Clipwell.app** to `/Applications`.

On first launch the app lives in the menu bar. Press **⌘⇧V** to open the bar.

## Build from source

```bash
# Build and run (wraps the binary in a .app bundle automatically)
./scripts/run.sh

# Build only
./scripts/make_app.sh          # → build/Clipwell.app
./scripts/make_app.sh debug    # debug build
./scripts/make_dmg.sh          # → build/Clipwell-Installer.dmg
./scripts/notarize.sh          # notarize + staple (needs a Developer ID cert)
```

Requires **Xcode Command Line Tools** (`xcode-select --install`) and macOS 14+.

## Permissions

**Automatic paste** (simulating ⌘V into the target app) requires Accessibility access:

> System Settings → Privacy & Security → Accessibility → enable Clipwell

A prompt appears on first launch. Without it the bar still works — the chosen item is written to the clipboard and you paste manually with ⌘V.

> **Note:** Each rebuild changes the code signature, so macOS may ask again. For a permanent install copy `build/Clipwell.app` to `/Applications`.

## Data storage

`~/Library/Application Support/Clipwell/` — `items.json` and an `images/` folder. Nothing leaves the machine: no network calls, no telemetry, no sync.

Upgrading from the 1.x releases (when the app was called *Paste*) moves the old
`~/Library/Application Support/Paste/` folder over automatically on first launch.

## Keyboard reference

| Key | Action |
|-----|--------|
| ⌘⇧V | Open / close the bar |
| ← → | Navigate cards |
| Enter | Paste selected item |
| Shift+Enter | Paste as plain text |
| ⌘1–9 | Paste by position |
| Space | Preview |
| Esc | Close the bar / clear search |
| ⌫ | Delete highlighted item (edits the query while searching) |
| ⌘⌫ / fn⌫ | Delete item, search or not |
| ⌘N | New text item |
| ⌘, | Settings |
| ⌘C | Copy to clipboard |
| ⌘E | Edit item |
| ⌘R | Rename item |

## License

MIT. An independent open-source project, not affiliated with or endorsed by any other clipboard app.
