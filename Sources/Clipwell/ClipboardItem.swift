import Foundation

enum ClipboardItemKind: String, Codable, Sendable {
    case text
    case link
    case image
    case file
    case color
}

/// A single entry in the clipboard history.
struct ClipboardItem: Identifiable, Codable, Equatable, Sendable {
    var id: UUID
    var kind: ClipboardItemKind
    var createdAt: Date
    var pinned: Bool

    /// Plain string payload for `.text` / `.link` / `.color`.
    var text: String?
    /// File system paths for `.file`.
    var filePaths: [String]?
    /// File name (inside the images directory) for `.image`.
    var imageFileName: String?

    var sourceBundleID: String?
    var sourceAppName: String?

    /// User-provided name (via "Rename"). Overrides the default title.
    var customName: String?

    /// Bounded excerpt of `text` for card rendering. A copy from Google Docs
    /// or an IDE can be megabytes; laying that out per frame froze the bar.
    var textPreview: String?
    /// Cached `text.count` — counting grapheme clusters of a huge string on
    /// every footer render is O(n).
    var charCount: Int?

    init(id: UUID = UUID(),
         kind: ClipboardItemKind,
         createdAt: Date = Date(),
         pinned: Bool = false,
         text: String? = nil,
         filePaths: [String]? = nil,
         imageFileName: String? = nil,
         sourceBundleID: String? = nil,
         sourceAppName: String? = nil,
         customName: String? = nil) {
        self.id = id
        self.kind = kind
        self.createdAt = createdAt
        self.pinned = pinned
        self.text = text
        self.filePaths = filePaths
        self.imageFileName = imageFileName
        self.sourceBundleID = sourceBundleID
        self.sourceAppName = sourceAppName
        self.customName = customName
        refreshTextDerivatives()
    }

    /// Content equality for dedup. Compares cached counts before payloads so
    /// scanning the whole history doesn't allocate signature strings (the old
    /// `contentSignature` built a copy of every item's full text per capture).
    func matchesContent(of other: ClipboardItem) -> Bool {
        guard kind == other.kind else { return false }
        switch kind {
        case .text, .link, .color:
            return characterCount == other.characterCount && text == other.text
        case .file:
            return filePaths == other.filePaths
        case .image:
            return false
        }
    }

    var characterCount: Int { charCount ?? text?.count ?? 0 }

    /// Excerpt to show on a card (8 visible lines), never the full payload.
    var preview: String { textPreview ?? text ?? "" }

    /// Recompute the cached preview/count. Call after `text` changes; also
    /// used to migrate items persisted before these fields existed.
    mutating func refreshTextDerivatives() {
        charCount = text?.count ?? 0
        textPreview = text.map(Self.makePreview)
    }

    private static func makePreview(_ text: String) -> String {
        let excerpt = String(text.prefix(700))
        let lines = excerpt.split(separator: "\n", omittingEmptySubsequences: false)
        guard lines.count > 9 else { return excerpt }
        return lines.prefix(9).joined(separator: "\n")
    }

    /// Classify a plain string as `.link` (a bare http/https URL) or `.text`.
    static func textKind(for string: String) -> ClipboardItemKind {
        let trimmed = string.trimmingCharacters(in: .whitespacesAndNewlines)
        if let url = URL(string: trimmed),
           let scheme = url.scheme?.lowercased(),
           scheme == "http" || scheme == "https",
           !trimmed.contains(where: { $0.isWhitespace || $0.isNewline }) {
            return .link
        }
        return .text
    }
}
