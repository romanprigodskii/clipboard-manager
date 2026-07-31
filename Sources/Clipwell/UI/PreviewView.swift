import AppKit
import SwiftUI

/// Large preview shown when the user presses Space / chooses "Предпросмотр".
struct PreviewView: View {
    let item: ClipboardItem
    let store: ClipboardStore

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack {
                Text(item.customName ?? item.kind.displayLabel)
                    .font(.system(size: 15, weight: .semibold))
                    .foregroundStyle(.white)
                Spacer()
                Text(RelativeTime.string(from: item.createdAt))
                    .font(.system(size: 12))
                    .foregroundStyle(.white.opacity(0.85))
            }
            .padding(14)
            .background(item.kind.headerColor)

            content
                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
                .padding(18)
        }
        .frame(width: 560, height: 460)
        .background(Color(nsColor: .textBackgroundColor))
    }

    /// Text layout cost grows with length; beyond this the preview shows a
    /// truncated excerpt (a Google Docs copy can be megabytes).
    private static let textLimit = 30_000

    @ViewBuilder
    private var content: some View {
        switch item.kind {
        case .text, .link, .color:
            ScrollView {
                VStack(alignment: .leading, spacing: 10) {
                    Text(displayText)
                        .font(.system(size: 14))
                        .textSelection(.enabled)
                        .frame(maxWidth: .infinity, alignment: .topLeading)
                    if item.characterCount > Self.textLimit {
                        Text(Lf("preview.truncated", Self.textLimit, item.characterCount))
                            .font(.system(size: 11))
                            .foregroundStyle(.secondary)
                    }
                }
            }
        case .file:
            VStack(alignment: .leading, spacing: 8) {
                ForEach(item.filePaths ?? [], id: \.self) { path in
                    HStack {
                        Image(nsImage: FileIconCache.icon(forPath: path))
                            .resizable().frame(width: 28, height: 28)
                        Text(path).font(.system(size: 12)).lineLimit(1)
                    }
                }
                Spacer()
            }
        case .image:
            if let url = store.imageURL(for: item),
               let image = ThumbnailCache.previewImage(url: url) {
                Image(nsImage: image)
                    .resizable()
                    .aspectRatio(contentMode: .fit)
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            }
        }
    }

    private var displayText: String {
        let text = item.text ?? ""
        guard item.characterCount > Self.textLimit else { return text }
        return String(text.prefix(Self.textLimit))
    }
}
