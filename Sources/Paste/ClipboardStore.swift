import AppKit

/// The single source of truth for clipboard history. Persists to disk and
/// enforces the retention policy.
@MainActor
final class ClipboardStore: ObservableObject {
    @Published private(set) var items: [ClipboardItem] = []

    private let baseDir: URL
    private let imagesDir: URL
    private var itemsFile: URL { baseDir.appendingPathComponent("items.json") }

    init() {
        let support = FileManager.default.urls(for: .applicationSupportDirectory,
                                               in: .userDomainMask)[0]
        baseDir = support.appendingPathComponent("Paste", isDirectory: true)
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

    // MARK: - Persistence

    private func load() {
        // A missing file is a legitimately-empty history.
        guard FileManager.default.fileExists(atPath: itemsFile.path) else { return }
        do {
            let data = try Data(contentsOf: itemsFile)
            items = try JSONDecoder().decode([ClipboardItem].self, from: data)
            resort()
        } catch {
            // Don't silently destroy a corrupt file — back it up so the data
            // (and any orphaned images) remain diagnosable.
            NSLog("Paste: failed to load history (\(error)); backing up corrupt file.")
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

    private func save() {
        guard let data = try? JSONEncoder().encode(items) else { return }
        try? data.write(to: itemsFile, options: .atomic)
    }

    /// Flush to disk on demand (e.g. on app termination). History is already
    /// saved after every mutation, so this is a belt-and-suspenders safety net.
    func flush() {
        save()
    }

    // MARK: - Mutations

    func add(_ incoming: ClipboardItem) {
        var item = incoming

        // Deduplicate text / link / file content: drop the old copy, keep its
        // pinned state and custom name, and re-insert at the top.
        if item.kind != .image,
           let idx = items.firstIndex(where: { $0.contentSignature == item.contentSignature }) {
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
        // Merge any pre-existing item that now shares this content signature.
        let editedID = items[idx].id
        let signature = items[idx].contentSignature
        if let dup = items.firstIndex(where: { $0.id != editedID && $0.contentSignature == signature }) {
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

    func saveImage(data: Data) -> String {
        let name = UUID().uuidString + ".png"
        let url = imagesDir.appendingPathComponent(name)
        if let rep = NSBitmapImageRep(data: data),
           let png = rep.representation(using: .png, properties: [:]) {
            try? png.write(to: url)
        } else {
            try? data.write(to: url)
        }
        return name
    }

    func imageURL(for item: ClipboardItem) -> URL? {
        guard let name = item.imageFileName else { return nil }
        return imagesDir.appendingPathComponent(name)
    }

    private func deleteImageFile(for item: ClipboardItem) {
        ThumbnailCache.remove(item.imageFileName)
        guard let url = imageURL(for: item) else { return }
        try? FileManager.default.removeItem(at: url)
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
