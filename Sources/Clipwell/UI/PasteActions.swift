import Foundation

/// Bridge from the SwiftUI views to the app controller (AppDelegate).
@MainActor
protocol PasteActions: AnyObject {
    var previousAppName: String { get }

    func paste(_ item: ClipboardItem, asPlainText: Bool)
    func copy(_ item: ClipboardItem)
    func delete(_ item: ClipboardItem)
    func togglePin(_ item: ClipboardItem)
    func rename(_ item: ClipboardItem)
    func edit(_ item: ClipboardItem)
    func preview(_ item: ClipboardItem)
    func closeBar()
    func newTextItem()
    func showSettings()
}
