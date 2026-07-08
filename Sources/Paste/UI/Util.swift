import AppKit
import ImageIO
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

/// Downsampled clipboard-image thumbnails, served from a bounded cache.
/// SwiftUI re-evaluates card bodies frequently (selection, search, new
/// captures); decoding the full PNG inline each time causes visible jank.
@MainActor
enum ThumbnailCache {
    private static let cache: NSCache<NSString, NSImage> = {
        let cache = NSCache<NSString, NSImage>()
        cache.countLimit = 80   // bounds memory; evicts under pressure too
        return cache
    }()

    static func image(named name: String, url: URL) -> NSImage? {
        if let cached = cache.object(forKey: name as NSString) { return cached }
        guard let thumb = downsampled(url: url, maxPixelSize: 640) else { return nil }
        cache.setObject(thumb, forKey: name as NSString)
        return thumb
    }

    /// Larger one-off decode for the preview window (not cached — one image
    /// per open, and caching both sizes under one key would clash).
    static func previewImage(url: URL) -> NSImage? {
        downsampled(url: url, maxPixelSize: 1600)
    }

    static func remove(_ name: String?) {
        guard let name else { return }
        cache.removeObject(forKey: name as NSString)
    }

    /// ImageIO decodes straight to the target size — far cheaper in CPU and
    /// memory than decoding the full bitmap and redrawing it scaled.
    private static func downsampled(url: URL, maxPixelSize: Int) -> NSImage? {
        let sourceOptions = [kCGImageSourceShouldCache: false] as CFDictionary
        guard let source = CGImageSourceCreateWithURL(url as CFURL, sourceOptions) else {
            return nil
        }
        let thumbOptions = [
            kCGImageSourceCreateThumbnailFromImageAlways: true,
            kCGImageSourceCreateThumbnailWithTransform: true,
            kCGImageSourceShouldCacheImmediately: true,
            kCGImageSourceThumbnailMaxPixelSize: maxPixelSize
        ] as CFDictionary
        guard let cg = CGImageSourceCreateThumbnailAtIndex(source, 0, thumbOptions) else {
            return nil
        }
        return NSImage(cgImage: cg, size: NSSize(width: cg.width, height: cg.height))
    }
}

/// Caches file icons by path — `NSWorkspace.icon(forFile:)` hits the disk,
/// and card bodies re-render often.
@MainActor
enum FileIconCache {
    private static var cache: [String: NSImage] = [:]

    static func icon(forPath path: String) -> NSImage {
        if let cached = cache[path] { return cached }
        let icon = NSWorkspace.shared.icon(forFile: path)
        cache[path] = icon
        return icon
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
