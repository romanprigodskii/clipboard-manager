# Clipwell for Windows

The Windows port of [Clipwell](../README.md) — a clipboard manager that keeps
everything you copy in a bar you summon with a hotkey. Native C#/WPF, no
Electron, no account, no subscription, nothing leaves the machine.

It behaves like the macOS build: same bar pinned to the bottom of the screen,
same cards, same keys (with `Ctrl` where the Mac uses `⌘`), same history format,
same two languages.

![Windows 10 1809+](https://img.shields.io/badge/Windows-10%201809%2B-blue)
![.NET 8](https://img.shields.io/badge/.NET-8-512BD4)
![License MIT](https://img.shields.io/badge/license-MIT-green)

## Features

- **Ctrl+Shift+V** — open / close the clipboard bar from anywhere
- Captures **Text · Link · Image · File** items automatically, with the source
  app's icon and a timestamp
- **Click the search field** or just start typing to filter your history —
  works in any keyboard layout, Cyrillic included
- Navigate with **← →**, select with **click**, paste with **Enter** or
  **double-click**
- **Backspace** — delete the highlighted item (while typing a query Backspace
  edits the query; **Ctrl+Backspace** and **Delete** always delete)
- **Shift+Enter** — paste as plain text (strips formatting / pastes file paths
  as text)
- **Ctrl+1…Ctrl+9** — paste item by number
- **Space** — full-size preview
- **Esc** — close the bar (or clear the search)
- Right-click a card: Paste · Paste as Plain Text · Copy · Edit · Rename ·
  Pin · Preview · Delete
- **Skips passwords**: content a password manager marks as excluded
  (`ExcludeClipboardContentFromMonitorProcessing`, `CanIncludeInClipboardHistory=0`,
  `ClipboardViewerIgnore`) is never stored — the same opt-outs Windows' own
  clipboard history honours. `CanUploadToCloudClipboard` is deliberately *not*
  treated as an opt-out: it is about syncing to Microsoft, not about local
  history
- Settings: history retention (1 day … forever), item cap, launch at login,
  automatic paste on/off
- Follows the **system light/dark theme and accent colour**, with acrylic blur
  on Windows 11 (and on Windows 10 1803+)
- Multilingual: **English** and **Russian** UI, following the Windows display
  language

## Install

### From a release

Download `Clipwell-Setup.exe` and run it. It installs per-user into
`%LOCALAPPDATA%\Programs\Clipwell` and never asks for administrator rights.

> Because the build is not signed with a code-signing certificate, Windows
> SmartScreen shows *"Windows protected your PC"* on first run. Click
> **More info → Run anyway**. This is the Windows equivalent of the Gatekeeper
> warning on macOS: it is about the missing certificate, not about anything the
> app does. A signed build removes it.

A portable build (`Clipwell-win-x64-portable.zip`) needs no installer at all —
unzip it and run `Clipwell.exe`.

### From source

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
.\scripts\run.ps1                 # build, restart, launch (Debug)
.\scripts\build.ps1 -Configuration Release
.\scripts\test.ps1                # unit tests for the core
.\scripts\publish.ps1             # dist\win-x64-selfcontained\Clipwell.exe
.\scripts\publish.ps1 -Mode Framework   # smaller; needs the .NET Desktop Runtime
.\scripts\make-installer.ps1      # dist\Clipwell-Setup.exe (needs Inno Setup 6)
.\scripts\sign.ps1 -Thumbprint ... # optional: code signing (clears SmartScreen)
```

On first launch the app lives in the notification area. Press **Ctrl+Shift+V**
to open the bar.

### Building from macOS or Linux

The project is developed from a Mac, so it builds (and its tests run) there:

```bash
./scripts/build-from-unix.sh
```

`EnableWindowsTargeting` in `Directory.Build.props` is what lets the WPF project
and its XAML compile off Windows. The resulting `Clipwell.exe` still only *runs*
on Windows.

## Keyboard reference

| Key | Action |
|-----|--------|
| Ctrl+Shift+V | Open / close the bar |
| ← → | Navigate cards |
| Enter | Paste selected item |
| Shift+Enter | Paste as plain text |
| Ctrl+1…9 | Paste by position |
| Space | Preview |
| Esc | Close the bar / clear search |
| Backspace | Delete highlighted item (edits the query while searching) |
| Ctrl+Backspace / Delete | Delete item, search or not |
| Ctrl+N | New text item |
| Ctrl+, | Settings |
| Ctrl+C | Copy to clipboard |
| Ctrl+E | Edit item |
| Ctrl+R | Rename item |
| Ctrl+W | Close the bar |
| Ctrl+Q | Quit Clipwell |

## Command line

A second launch is a remote control for the running instance — the Windows
counterpart of the Mac build's `kill -USR1` hook, and handy for scripting or for
binding to your own shortcut:

```powershell
Clipwell.exe --toggle     # show / hide the bar
Clipwell.exe --show       # show the bar
Clipwell.exe --settings   # open Settings
Clipwell.exe --quit       # flush history and exit
Clipwell.exe --lang ru    # force a language (ru / en)
```

## Where your data lives

| What | Where |
|------|-------|
| History | `%APPDATA%\Clipwell\items.json` |
| Clipboard images | `%APPDATA%\Clipwell\images\` |
| Settings | `HKCU\Software\Clipwell` |
| Launch at login | `HKCU\…\CurrentVersion\Run\Clipwell` |
| Log | `%LOCALAPPDATA%\Clipwell\clipwell.log` |

No network calls, no telemetry, no sync. Uninstalling leaves the history in
place (it is your data); the settings key is removed.

The history file uses the same JSON shape as the macOS build, so you can copy
the folder between machines.

## Windows-specific behaviour

Things that differ because the platform differs, not because the port cut
corners:

- **No accessibility permission needed.** macOS requires an Accessibility grant
  to synthesise ⌘V; Windows lets any app call `SendInput`. Automatic paste works
  out of the box, and there is a switch in Settings to turn it off.
- **Elevated windows.** Windows blocks synthetic keystrokes sent to a window
  running as administrator (UIPI). Pasting into Task Manager, an elevated
  terminal or an installer therefore puts the item on the clipboard and tells
  you to press Ctrl+V yourself. The hotkey itself is also inert while an
  elevated window has the focus — a limitation of every unelevated clipboard
  manager on Windows.
- **The bar covers the taskbar**, flush with the bottom edge of the monitor
  under your pointer, the same way it slides over the Dock on macOS.
- **Win+V** (Windows' own clipboard history) keeps working and is independent.
  Clipwell does not disable it and does not read from it.
- **Per-monitor DPI** is handled properly: the bar is placed in device pixels
  using the target monitor's scale, so it lands correctly on mixed-DPI setups.
- **Explorer restarts** (or crashes) are handled: the tray icon is re-added when
  Windows broadcasts `TaskbarCreated`.

## How it is put together

```
src/Clipwell.Core/         platform-neutral and unit-tested
  ClipboardItem.cs           the model, dedup and preview rules
  ClipboardStore.cs          history, persistence, retention, pruning
  SearchState.cs             filtering (memoised) and selection by item id
  Localization.cs + Strings/ the two-language string table
tests/Clipwell.Core.Tests/ 67 tests; they run on Windows, macOS and Linux

src/Clipwell/              the Windows app
  AppController.cs           the app itself: hotkey, tray, bar, paste flow
  Clipboard/                 reading (raw Win32), writing (OLE), DIB decoding
  Interop/                   hotkey, tray icon, foreground/focus, DPI, backdrop
  UI/                        bar, cards, preview, settings, dialogs
  Themes/                    light + dark palettes and control styles
```

The parts most likely to bite on Windows have comments explaining why they are
written the way they are: `KeyboardPaste` (releasing modifiers the user is still
holding), `ClipboardReader` (retrying `OpenClipboard`, and avoiding OLE so a
busy source app cannot freeze the UI), `BarPlacement` (per-monitor DPI),
`AppController.OnPasteTick` (waiting for the target window to take the focus
back before pressing Ctrl+V) and `TrayIcon` (surviving an Explorer restart).

## Differences from the macOS build

| macOS | Windows |
|-------|---------|
| ⌘⇧V | Ctrl+Shift+V |
| Accessibility permission for auto-paste | not needed; on/off switch instead |
| Polls `NSPasteboard.changeCount` every 0.4 s | event-driven `WM_CLIPBOARDUPDATE` |
| `NSVisualEffectView` | DWM system backdrop / acrylic, opaque fallback |
| Menu-bar item | notification-area icon |
| `kill -USR1 <pid>` toggles the bar | `Clipwell.exe --toggle` |
| Clear history is immediate | asks for confirmation first |

## License

MIT, like the rest of the project.
