import AppKit

/// The single source of truth for clipboard history. Persists to disk and
/// enforces the retention policy.
@MainActor
final class ClipboardStore: ObservableObject {
    @Published private(set) var items: [ClipboardItem] = []

    private let baseDir: URL
    private let imagesDir: URL
    private var itemsFile: URL { baseDir.appendingPathComponent("items.json") }

    /// Serial queue for all disk work. Encoding a history that holds
    /// multi-megabyte text items after every capture stalled the main thread,
    /// which read as system-wide lag while copying.
    private let ioQueue = DispatchQueue(label: "io.clipwell.store-io", qos: .utility)
    private var pendingSave: DispatchWorkItem?

    init() {
        let support = FileManager.default.urls(for: .applicationSupportDirectory,
                                               in: .userDomainMask)[0]
        baseDir = support.appendingPathComponent("Clipwell", isDirectory: true)
        Self.migrateLegacyStore(to: baseDir, in: support)
        imagesDir = baseDir.appendingPathComponent("images", isDirectory: true)
        try? FileManager.default.createDirectory(at: imagesDir,
                                                 withIntermediateDirectories: true)
        load()
        prune()
        sweepOrphanImages()

        // Apply a changed retention / item cap immediately.
        NotificationCenter.default.addObserver(
            forName: .pasteRetentionChanged, object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.prune() }
        }
    }

    /// The app shipped as "Paste" until 2.0. Carry that history over on first
    /// launch under the new name so the rename doesn't look like data loss.
    /// Only ever runs when the new folder does not exist yet.
    private static func migrateLegacyStore(to baseDir: URL, in support: URL) {
        let fm = FileManager.default
        let legacy = support.appendingPathComponent("Paste", isDirectory: true)
        guard !fm.fileExists(atPath: baseDir.path),
              fm.fileExists(atPath: legacy.path) else { return }
        do {
            try fm.moveItem(at: legacy, to: baseDir)
            NSLog("Clipwell: migrated history from the previous 'Paste' folder.")
        } catch {
            NSLog("Clipwell: could not migrate the old history (\(error)).")
        }
    }

    // MARK: - Persistence

    private func load() {
        // A missing file is a legitimately-empty history.
        guard FileManager.default.fileExists(atPath: itemsFile.path) else { return }
        do {
            let data = try Data(contentsOf: itemsFile)
            items = try JSONDecoder().decode([ClipboardItem].self, from: data)
            // Items persisted before preview/count caching existed lack the
            // derived fields — fill them once so renders stay O(1).
            for i in items.indices
            where items[i].text != nil && (items[i].charCount == nil || items[i].textPreview == nil) {
                items[i].refreshTextDerivatives()
            }
            // Heal crash inconsistencies: deletes unlink image files right
            // away while the history write is debounced, so a hard kill can
            // resurrect items whose file is gone — dead cards forever.
            items.removeAll { item in
                guard item.kind == .image, let name = item.imageFileName else { return false }
                return !FileManager.default.fileExists(
                    atPath: imagesDir.appendingPathComponent(name).path)
            }
            resort()
        } catch {
            // Don't silently destroy a corrupt file — back it up so the data
            // (and any orphaned images) remain diagnosable.
            NSLog("Clipwell: failed to load history (\(error)); backing up corrupt file.")
            let backup = baseDir.appendingPathComponent("items.json.corrupt")
            try? FileManager.default.removeItem(at: backup)
            try? FileManager.default.moveItem(at: itemsFile, to: backup)
            items = []
        }
    }

    /// Remove image files in images/ that no item references (e.g. left behind
    /// by a corrupt load or an interrupted write).
    private func sweepOrphanImages() {
        let referenced = Set(items.compactMap { $0.imageFileName })
        guard let files = try? FileManager.default.contentsOfDirectory(
            at: imagesDir, includingPropertiesForKeys: nil) else { return }
        for file in files where !referenced.contains(file.lastPathComponent) {
            try? FileManager.default.removeItem(at: file)
        }
    }

    /// Debounced, off-main persistence: mutations often come in bursts (add +
    /// prune, bump + reorder), and JSON-encoding a large history is too slow
    /// for the main thread. Snapshot now, encode and write ~0.25 s later on
    /// the serial IO queue.
    private func save() {
        pendingSave?.cancel()
        let snapshot = items
        let url = itemsFile
        let work = DispatchWorkItem { Self.write(snapshot, to: url) }
        pendingSave = work
        ioQueue.asyncAfter(deadline: .now() + 0.25, execute: work)
    }

    private nonisolated static func write(_ items: [ClipboardItem], to url: URL) {
        guard let data = try? JSONEncoder().encode(items) else { return }
        try? data.write(to: url, options: .atomic)
    }

    /// Synchronous flush for app termination — a debounced save pending at
    /// quit must not be lost.
    func flush() {
        pendingSave?.cancel()
        pendingSave = nil
        let snapshot = items
        let url = itemsFile
        ioQueue.sync { Self.write(snapshot, to: url) }
    }

    // MARK: - Mutations

    func add(_ incoming: ClipboardItem) {
        var item = incoming

        // Deduplicate text / link / file content: drop the old copy, keep its
        // pinned state and custom name, and re-insert at the top.
        if item.kind != .image,
           let idx = items.firstIndex(where: { $0.matchesContent(of: item) }) {
            let old = items[idx]
            item.pinned = old.pinned
            if item.customName == nil { item.customName = old.customName }
            items.remove(at: idx)
        }

        items.insert(item, at: 0)
        resort()
        prune()
        save()
    }

    /// Using an item (copy/paste from history) moves it back to the top, so
    /// recently-used content stays first — like a real clipboard manager.
    func bump(_ item: ClipboardItem) {
        guard let idx = items.firstIndex(where: { $0.id == item.id }) else { return }
        items[idx].createdAt = Date()
        resort()
        save()
    }

    func delete(_ item: ClipboardItem) {
        guard let idx = items.firstIndex(where: { $0.id == item.id }) else { return }
        deleteImageFile(for: items[idx])
        items.remove(at: idx)
        save()
    }

    func togglePin(_ item: ClipboardItem) {
        guard let idx = items.firstIndex(where: { $0.id == item.id }) else { return }
        items[idx].pinned.toggle()
        resort()
        save()
    }

    func rename(_ item: ClipboardItem, to name: String) {
        guard let idx = items.firstIndex(where: { $0.id == item.id }) else { return }
        let trimmed = name.trimmingCharacters(in: .whitespacesAndNewlines)
        items[idx].customName = trimmed.isEmpty ? nil : trimmed
        save()
    }

    func updateText(_ item: ClipboardItem, to text: String) {
        guard let idx = items.firstIndex(where: { $0.id == item.id }) else { return }
        items[idx].text = text
        // Re-derive link vs text so an edited URL gets the right kind/header.
        if items[idx].kind == .text || items[idx].kind == .link {
            items[idx].kind = ClipboardItem.textKind(for: text)
        }
        items[idx].refreshTextDerivatives()
        // Merge any pre-existing item that now shares this content.
        let edited = items[idx]
        if let dup = items.firstIndex(where: { $0.id != edited.id && $0.matchesContent(of: edited) }) {
            if items[dup].pinned { items[idx].pinned = true }
            items.remove(at: dup)
        }
        resort()
        save()
    }

    func clearAll() {
        for item in items where !item.pinned { deleteImageFile(for: item) }
        items.removeAll { !$0.pinned }
        save()
    }

    // MARK: - Images

    /// PNG-encoding a large screenshot takes hundreds of ms, so it runs on
    /// the IO queue — and the item is only added once the file is on disk.
    /// Publishing the name before the write landed let a paste of the fresh
    /// item read a missing file (wiping the pasteboard) and left its card
    /// rendering a placeholder.
    func addImage(data: Data, sourceBundleID: String?, sourceAppName: String?) {
        let name = UUID().uuidString + ".png"
        let url = imagesDir.appendingPathComponent(name)
        ioQueue.async {
            if let rep = NSBitmapImageRep(data: data),
               let png = rep.representation(using: .png, properties: [:]) {
                try? png.write(to: url, options: .atomic)
            } else {
                try? data.write(to: url, options: .atomic)
            }
            DispatchQueue.main.async {
                MainActor.assumeIsolated {
                    self.add(ClipboardItem(kind: .image,
                                           imageFileName: name,
                                           sourceBundleID: sourceBundleID,
                                           sourceAppName: sourceAppName))
                }
            }
        }
    }

    func imageURL(for item: ClipboardItem) -> URL? {
        guard let name = item.imageFileName else { return nil }
        return imagesDir.appendingPathComponent(name)
    }

    private func deleteImageFile(for item: ClipboardItem) {
        ThumbnailCache.remove(item.imageFileName)
        guard let url = imageURL(for: item) else { return }
        ioQueue.async { try? FileManager.default.removeItem(at: url) }
    }

    // MARK: - Housekeeping

    /// Pinned first, then newest first.
    private func resort() {
        items.sort { a, b in
            if a.pinned != b.pinned { return a.pinned && !b.pinned }
            return a.createdAt > b.createdAt
        }
    }

    func prune() {
        var changed = false

        if let maxAge = AppSettings.shared.retention.maxAge {
            let cutoff = Date().addingTimeInterval(-maxAge)
            let expired = items.filter { !$0.pinned && $0.createdAt < cutoff }
            if !expired.isEmpty {
                for item in expired { deleteImageFile(for: item) }
                items.removeAll { !$0.pinned && $0.createdAt < cutoff }
                changed = true
            }
        }

        let cap = AppSettings.shared.maxItems
        let unpinned = items.filter { !$0.pinned }
        if unpinned.count > cap {
            let toRemove = Set(unpinned.suffix(unpinned.count - cap).map(\.id))
            for item in items where toRemove.contains(item.id) { deleteImageFile(for: item) }
            items.removeAll { toRemove.contains($0.id) }
            changed = true
        }

        if changed { save() }
    }
}
