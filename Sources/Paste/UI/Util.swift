import AppKit
import SwiftUI

/// Caches application icons by bundle identifier.
@MainActor
enum AppIconCache {
    private static var cache: [String: NSImage] = [:]

    static func icon(forBundleID bundleID: String?) -> NSImage? {
        guard let bundleID else { return nil }
        if let cached = cache[bundleID] { return cached }
        guard let url = NSWorkspace.shared.urlForApplication(withBundleIdentifier: bundleID) else {
            return nil
        }
        let icon = NSWorkspace.shared.icon(forFile: url.path)
        cache[bundleID] = icon
        return icon
    }
}

enum RelativeTime {
    private static let formatter: RelativeDateTimeFormatter = {
        let f = RelativeDateTimeFormatter()
        f.locale = Locale.current
        f.unitsStyle = .full
        return f
    }()

    static func string(from date: Date) -> String {
        if Date().timeIntervalSince(date) < 5 { return L("time.just_now") }
        return formatter.localizedString(for: date, relativeTo: Date())
    }
}

/// Decodes and downscales clipboard images once, then serves them from memory.
/// SwiftUI re-evaluates card bodies frequently (selection, search, new
/// captures); decoding the full PNG inline each time causes visible jank.
@MainActor
enum ThumbnailCache {
    private static var cache: [String: NSImage] = [:]

    static func image(named name: String, url: URL, maxDimension: CGFloat = 600) -> NSImage? {
        if let cached = cache[name] { return cached }
        guard let full = NSImage(contentsOf: url) else { return nil }

        let size = full.size
        let longest = max(size.width, size.height)
        let scale = longest > maxDimension ? maxDimension / longest : 1
        let target = NSSize(width: max(1, size.width * scale),
                            height: max(1, size.height * scale))

        let thumb = NSImage(size: target)
        thumb.lockFocus()
        full.draw(in: NSRect(origin: .zero, size: target),
                  from: NSRect(origin: .zero, size: size),
                  operation: .copy, fraction: 1)
        thumb.unlockFocus()

        cache[name] = thumb
        return thumb
    }

    static func remove(_ name: String?) {
        guard let name else { return }
        cache[name] = nil
    }
}

enum Plural {
    static func characters(_ count: Int) -> String {
        if preferRussian {
            return "\(count) " + ruForm(count, "символ", "символа", "символов")
        }
        return count == 1 ? "1 character" : "\(count) characters"
    }

    static func results(_ count: Int) -> String {
        if preferRussian {
            return "\(count) " + ruForm(count, "результат", "результата", "результатов")
        }
        return count == 1 ? "1 result" : "\(count) results"
    }

    private static var preferRussian: Bool {
        Locale.preferredLanguages.first?.hasPrefix("ru") == true
    }

    private static func ruForm(_ count: Int, _ one: String, _ few: String, _ many: String) -> String {
        let n = abs(count) % 100
        let n1 = n % 10
        if n > 10 && n < 20 { return many }
        if n1 == 1 { return one }
        if n1 >= 2 && n1 <= 4 { return few }
        return many
    }
}

extension ClipboardItemKind {
    var displayLabel: String {
        switch self {
        case .text:  return L("kind.text")
        case .link:  return L("kind.link")
        case .image: return L("kind.image")
        case .file:  return L("kind.file")
        case .color: return L("kind.color")
        }
    }

    var headerColor: Color {
        switch self {
        case .text:  return Color(red: 0.49, green: 0.51, blue: 0.55)
        case .link:  return Color(red: 0.93, green: 0.31, blue: 0.27)
        case .image: return Color(red: 0.55, green: 0.40, blue: 0.85)
        case .file:  return Color(red: 0.27, green: 0.55, blue: 0.97)
        case .color: return Color(red: 0.20, green: 0.65, blue: 0.55)
        }
    }
}

/// Hosts an NSVisualEffectView so the bar gets the native translucent look.
struct VisualEffectBackground: NSViewRepresentable {
    var material: NSVisualEffectView.Material = .menu
    var blending: NSVisualEffectView.BlendingMode = .behindWindow

    func makeNSView(context: Context) -> NSVisualEffectView {
        let view = NSVisualEffectView()
        view.material = material
        view.blendingMode = blending
        view.state = .active
        return view
    }

    func updateNSView(_ nsView: NSVisualEffectView, context: Context) {
        nsView.material = material
        nsView.blendingMode = blending
    }
}
