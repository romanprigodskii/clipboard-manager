import SwiftUI

/// Transient UI state for the bar: the current selection and search query.
/// Selection is tracked by item **id** (not position) so it stays correct when
/// the list reorders — e.g. when a used item is bumped to the top.
@MainActor
final class PasteUIState: ObservableObject {
    @Published var search: String = ""
    @Published var selectedID: UUID?

    // The bar recomputes the filtered list several times per keystroke (view
    // body, result count, key handling) — memoize so each query scans once.
    private var lastQuery = ""
    private var lastInput: [ClipboardItem] = []
    private var lastResult: [ClipboardItem] = []
    private var hasCache = false

    func filtered(_ items: [ClipboardItem]) -> [ClipboardItem] {
        let query = search.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !query.isEmpty else {
            // Drop the memo when not searching — a stale snapshot would pin
            // deleted items (and their large payloads) in memory.
            if hasCache {
                lastQuery = ""
                lastInput = []
                lastResult = []
                hasCache = false
            }
            return items
        }
        if hasCache, query == lastQuery, items == lastInput { return lastResult }
        let result = items.filter { matches($0, query) }
        lastQuery = query
        lastInput = items
        lastResult = result
        hasCache = true
        return result
    }

    /// Case-insensitive match via `range(of:)`, which scans in place —
    /// `.lowercased().contains` allocated a full copy of every payload (a
    /// Google Docs copy can be megabytes) on every keystroke.
    private func matches(_ item: ClipboardItem, _ query: String) -> Bool {
        func has(_ haystack: String?) -> Bool {
            haystack?.range(of: query, options: .caseInsensitive) != nil
        }
        if has(item.text) { return true }
        if has(item.customName) { return true }
        if has(item.sourceAppName) { return true }
        if let paths = item.filePaths, paths.contains(where: { has($0) }) { return true }
        return has(item.kind.displayLabel)
    }

    // MARK: - Selection (by id)

    func selectedIndex(in items: [ClipboardItem]) -> Int {
        guard let selectedID,
              let idx = items.firstIndex(where: { $0.id == selectedID }) else { return 0 }
        return idx
    }

    func selectedItem(in items: [ClipboardItem]) -> ClipboardItem? {
        guard let selectedID else { return items.first }
        return items.first(where: { $0.id == selectedID }) ?? items.first
    }

    func selectFirst(_ items: [ClipboardItem]) {
        selectedID = items.first?.id
    }

    /// If the current selection no longer exists, fall back to the first item.
    func ensureValidSelection(_ items: [ClipboardItem]) {
        if items.isEmpty { selectedID = nil; return }
        if selectedID == nil || !items.contains(where: { $0.id == selectedID }) {
            selectedID = items.first?.id
        }
    }

    func move(by delta: Int, in items: [ClipboardItem]) {
        guard !items.isEmpty else { return }
        let next = min(max(0, selectedIndex(in: items) + delta), items.count - 1)
        selectedID = items[next].id
    }
}
