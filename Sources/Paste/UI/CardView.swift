import AppKit
import SwiftUI

struct CardView: View {
    let item: ClipboardItem
    let index: Int
    let selected: Bool
    let store: ClipboardStore

    static let width: CGFloat = 240
    static let height: CGFloat = 232

    var body: some View {
        VStack(spacing: 0) {
            header
            body_
            footer
        }
        .frame(width: Self.width, height: Self.height)
        .background(Color(nsColor: .textBackgroundColor))
        .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 12, style: .continuous)
                .stroke(selected ? Color.accentColor : Color.black.opacity(0.08),
                        lineWidth: selected ? 3 : 1)
        )
        .shadow(color: .black.opacity(selected ? 0.18 : 0.08),
                radius: selected ? 8 : 3, y: 2)
    }

    // MARK: - Header

    private var header: some View {
        HStack(alignment: .top) {
            VStack(alignment: .leading, spacing: 2) {
                Text(title)
                    .font(.system(size: 14, weight: .semibold))
                    .foregroundStyle(.white)
                    .lineLimit(1)
                Text(RelativeTime.string(from: item.createdAt))
                    .font(.system(size: 11))
                    .foregroundStyle(.white.opacity(0.85))
                    .lineLimit(1)
            }
            Spacer(minLength: 4)
            if let icon = AppIconCache.icon(forBundleID: item.sourceBundleID) {
                Image(nsImage: icon)
                    .resizable()
                    .frame(width: 26, height: 26)
            }
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 10)
        .frame(height: 56)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(item.kind.headerColor)
    }

    private var title: String {
        item.customName ?? item.kind.displayLabel
    }

    // MARK: - Body

    @ViewBuilder
    private var body_: some View {
        Group {
            switch item.kind {
            case .text, .link, .color:
                Text(item.text ?? "")
                    .font(.system(size: 13))
                    .foregroundStyle(Color(nsColor: .labelColor))
                    .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
                    .lineLimit(8)

            case .file:
                fileBody

            case .image:
                imageBody
            }
        }
        .padding(12)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }

    private var fileBody: some View {
        VStack(spacing: 8) {
            Spacer()
            if let path = item.filePaths?.first {
                Image(nsImage: NSWorkspace.shared.icon(forFile: path))
                    .resizable()
                    .frame(width: 64, height: 64)
                Text((path as NSString).lastPathComponent)
                    .font(.system(size: 12))
                    .foregroundStyle(.secondary)
                    .lineLimit(2)
                    .multilineTextAlignment(.center)
            }
            Spacer()
        }
        .frame(maxWidth: .infinity)
    }

    @ViewBuilder
    private var imageBody: some View {
        if let name = item.imageFileName,
           let url = store.imageURL(for: item),
           let image = ThumbnailCache.image(named: name, url: url) {
            Image(nsImage: image)
                .resizable()
                .aspectRatio(contentMode: .fit)
                .frame(maxWidth: .infinity, maxHeight: .infinity)
        } else {
            Image(systemName: "photo")
                .font(.system(size: 40))
                .foregroundStyle(.secondary)
        }
    }

    // MARK: - Footer

    private var footer: some View {
        HStack(spacing: 4) {
            Text(footerLeft)
                .font(.system(size: 11))
                .foregroundStyle(.secondary)
                .lineLimit(1)
            Spacer()
            if item.pinned {
                Image(systemName: "pin.fill")
                    .font(.system(size: 10))
                    .foregroundStyle(.secondary)
            }
            Image(systemName: "line.3.horizontal")
                .font(.system(size: 9))
                .foregroundStyle(.secondary)
            Text("\(index)")
                .font(.system(size: 11, weight: .medium))
                .foregroundStyle(.secondary)
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 8)
        .background(Color(nsColor: .textBackgroundColor))
    }

    private var footerLeft: String {
        switch item.kind {
        case .text, .color:
            return RussianPlural.characters(item.characterCount)
        case .link:
            return URL(string: item.text ?? "")?.host ?? RussianPlural.characters(item.characterCount)
        case .file:
            return item.filePaths?.first.map { ($0 as NSString).lastPathComponent } ?? "Файл"
        case .image:
            return "Изображение"
        }
    }
}
