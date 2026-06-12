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

    @ViewBuilder
    private var content: some View {
        switch item.kind {
        case .text, .link, .color:
            ScrollView {
                Text(item.text ?? "")
                    .font(.system(size: 14))
                    .textSelection(.enabled)
                    .frame(maxWidth: .infinity, alignment: .topLeading)
            }
        case .file:
            VStack(alignment: .leading, spacing: 8) {
                ForEach(item.filePaths ?? [], id: \.self) { path in
                    HStack {
                        Image(nsImage: NSWorkspace.shared.icon(forFile: path))
                            .resizable().frame(width: 28, height: 28)
                        Text(path).font(.system(size: 12)).lineLimit(1)
                    }
                }
                Spacer()
            }
        case .image:
            if let name = item.imageFileName,
               let url = store.imageURL(for: item),
               let image = ThumbnailCache.image(named: name, url: url) {
                Image(nsImage: image)
                    .resizable()
                    .aspectRatio(contentMode: .fit)
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            }
        }
    }
}
