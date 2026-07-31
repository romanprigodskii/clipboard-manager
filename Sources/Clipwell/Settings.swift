import Foundation
import ServiceManagement

extension Notification.Name {
    /// Posted when a setting that affects pruning (retention / item cap) changes,
    /// so the store can apply it immediately instead of waiting for the timer.
    static let pasteRetentionChanged = Notification.Name("pasteRetentionChanged")
}

/// How long non-pinned items are kept before being pruned.
enum Retention: Int, CaseIterable, Identifiable, Hashable {
    case oneDay = 1
    case threeDays = 3
    case sevenDays = 7
    case twoWeeks = 14
    case forever = 0

    var id: Int { rawValue }

    var title: String {
        switch self {
        case .oneDay:    return L("ret.1d")
        case .threeDays: return L("ret.3d")
        case .sevenDays: return L("ret.7d")
        case .twoWeeks:  return L("ret.14d")
        case .forever:   return L("ret.forever")
        }
    }

    /// Maximum age in seconds, or nil for "keep forever".
    var maxAge: TimeInterval? {
        rawValue == 0 ? nil : TimeInterval(rawValue) * 86_400
    }
}

@MainActor
final class AppSettings: ObservableObject {
    static let shared = AppSettings()

    private let defaults = UserDefaults.standard

    @Published var retention: Retention {
        didSet {
            defaults.set(retention.rawValue, forKey: Keys.retention)
            NotificationCenter.default.post(name: .pasteRetentionChanged, object: nil)
        }
    }

    @Published var maxItems: Int {
        didSet {
            defaults.set(maxItems, forKey: Keys.maxItems)
            NotificationCenter.default.post(name: .pasteRetentionChanged, object: nil)
        }
    }

    @Published var launchAtLogin: Bool {
        didSet { applyLaunchAtLogin() }
    }

    private enum Keys {
        static let retention = "retention"
        static let maxItems = "maxItems"
    }

    /// Settings lived under the old `com.paste.clipboard` bundle id before the
    /// 2.0 rename, and a new bundle id starts with an empty domain — so pull
    /// the stored values across once instead of silently resetting them.
    private static func migrateLegacyDefaults() {
        let defaults = UserDefaults.standard
        guard defaults.object(forKey: Keys.retention) == nil,
              defaults.object(forKey: Keys.maxItems) == nil,
              let legacy = UserDefaults(suiteName: "com.paste.clipboard") else { return }
        if let retention = legacy.object(forKey: Keys.retention) as? Int {
            defaults.set(retention, forKey: Keys.retention)
        }
        if let maxItems = legacy.object(forKey: Keys.maxItems) as? Int {
            defaults.set(maxItems, forKey: Keys.maxItems)
        }
    }

    private init() {
        Self.migrateLegacyDefaults()

        let storedRetention = defaults.object(forKey: Keys.retention) as? Int
        retention = Retention(rawValue: storedRetention ?? Retention.sevenDays.rawValue) ?? .sevenDays

        let storedMax = defaults.object(forKey: Keys.maxItems) as? Int
        maxItems = storedMax ?? 200

        launchAtLogin = (SMAppService.mainApp.status == .enabled)
    }

    private func applyLaunchAtLogin() {
        do {
            if launchAtLogin {
                if SMAppService.mainApp.status != .enabled {
                    try SMAppService.mainApp.register()
                }
            } else {
                if SMAppService.mainApp.status == .enabled {
                    try SMAppService.mainApp.unregister()
                }
            }
        } catch {
            NSLog("Clipwell: launch-at-login change failed: \(error)")
        }
    }
}
