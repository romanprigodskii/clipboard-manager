import AppKit

/// Polls the general pasteboard and records new content into the store.
/// macOS has no clipboard-change notification, so polling is the standard
/// approach.
@MainActor
final class ClipboardMonitor {
    static weak var shared: ClipboardMonitor?

    private let pasteboard = NSPasteboard.general
    private var lastChangeCount: Int
    private var timer: Timer?
    private let store: ClipboardStore

    private static let concealedType = NSPasteboard.PasteboardType("org.nspasteboard.ConcealedType")
    private static let transientType = NSPasteboard.PasteboardType("org.nspasteboard.TransientType")

    init(store: ClipboardStore) {
        self.store = store
        self.lastChangeCount = pasteboard.changeCount
        ClipboardMonitor.shared = self
    }

    func start() {
        timer = Timer.scheduledTimer(withTimeInterval: 0.4, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.poll() }
        }
    }

    /// Tell the monitor that the current pasteboard contents were produced by
    /// us (e.g. during a paste). Prevents re-capturing our own writes.
    func acknowledgeCurrentChange() {
        lastChangeCount = pasteboard.changeCount
    }

    private func poll() {
        guard pasteboard.changeCount != lastChangeCount else { return }
        lastChangeCount = pasteboard.changeCount
        capture()
    }

    private func capture() {
        let types = pasteboard.types ?? []
        // Skip passwords and other concealed/transient content.
        if types.contains(Self.concealedType) || types.contains(Self.transientType) { return }

        let source = NSWorkspace.shared.frontmostApplication
        let bundleID = source?.bundleIdentifier
        let appName = source?.localizedName

        // 1. Files.
        if let urls = pasteboard.readObjects(
            forClasses: [NSURL.self],
            options: [.urlReadingFileURLsOnly: true]) as? [URL], !urls.isEmpty {
            store.add(ClipboardItem(kind: .file,
                                    filePaths: urls.map(\.path),
                                    sourceBundleID: bundleID,
                                    sourceAppName: appName))
            return
        }

        let string = pasteboard.string(forType: .string)

        // 2. Text or web link (skip whitespace-only clipboards).
        if let string, !string.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            store.add(ClipboardItem(kind: ClipboardItem.textKind(for: string),
                                    text: string,
                                    sourceBundleID: bundleID,
                                    sourceAppName: appName))
            return
        }

        // 4. Images.
        if let data = pasteboard.data(forType: .png) ?? pasteboard.data(forType: .tiff) {
            let fileName = store.saveImage(data: data)
            store.add(ClipboardItem(kind: .image,
                                    imageFileName: fileName,
                                    sourceBundleID: bundleID,
                                    sourceAppName: appName))
            return
        }
    }
}
