import SwiftUI

/// Transient UI state for the bar: the current selection and search query.
/// Selection is tracked by item **id** (not position) so it stays correct when
/// the list reorders — e.g. when a used item is bumped to the top.
@MainActor
final class PasteUIState: ObservableObject {
    @Published var search: String = ""
    @Published var selectedID: UUID?

    func filtered(_ items: [ClipboardItem]) -> [ClipboardItem] {
        let query = search.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        guard !query.isEmpty else { return items }
        return items.filter { item in
            if let text = item.text, text.lowercased().contains(query) { return true }
            if let name = item.customName, name.lowercased().contains(query) { return true }
            if let app = item.sourceAppName, app.lowercased().contains(query) { return true }
            if let paths = item.filePaths, paths.contains(where: { $0.lowercased().contains(query) }) { return true }
            if item.kind.displayLabel.lowercased().contains(query) { return true }
            return false
        }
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
