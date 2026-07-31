import AppKit
import Carbon.HIToolbox

/// Writes an item to the system pasteboard and (optionally) simulates ⌘V into
/// whatever app is now frontmost.
enum PasteService {

    @MainActor
    static func writeToPasteboard(_ item: ClipboardItem,
                                  store: ClipboardStore,
                                  asPlainText: Bool) {
        let pb = NSPasteboard.general

        switch item.kind {
        case .text, .link, .color:
            pb.clearContents()
            pb.setString(item.text ?? "", forType: .string)

        case .file:
            let paths = item.filePaths ?? []
            pb.clearContents()
            if asPlainText {
                pb.setString(paths.joined(separator: "\n"), forType: .string)
            } else {
                let urls = paths.map { URL(fileURLWithPath: $0) as NSURL }
                pb.writeObjects(urls)
            }

        case .image:
            // Load before clearing: a missing or corrupt file must not wipe
            // whatever the user currently has on the pasteboard.
            guard let url = store.imageURL(for: item),
                  let image = NSImage(contentsOf: url) else { return }
            pb.clearContents()
            pb.writeObjects([image])
        }

        // Don't let the monitor re-capture this as a new entry.
        ClipboardMonitor.shared?.acknowledgeCurrentChange()
    }

    /// Posts a synthetic ⌘V. Requires Accessibility permission.
    /// macOS automatically uses an ASCII-capable layout for ⌘-shortcuts, so a
    /// plain keycode-V + command works even when a non-Latin layout (Russian)
    /// is active — we must NOT override the unicode string, which breaks the
    /// shortcut recognition.
    static func simulatePasteKeystroke() {
        let source = CGEventSource(stateID: .combinedSessionState)
        let vKey = CGKeyCode(kVK_ANSI_V)

        let down = CGEvent(keyboardEventSource: source, virtualKey: vKey, keyDown: true)
        let up = CGEvent(keyboardEventSource: source, virtualKey: vKey, keyDown: false)
        down?.flags = .maskCommand
        up?.flags = .maskCommand

        // Post at the HID level — the most reliable path for a synthetic
        // keystroke to reach the frontmost app's focused field.
        down?.post(tap: .cghidEventTap)
        up?.post(tap: .cghidEventTap)
    }
}
