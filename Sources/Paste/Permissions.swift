import AppKit
import ApplicationServices

enum Permissions {
    /// Returns whether the process is trusted for Accessibility (needed to
    /// synthesize the ⌘V keystroke). Pass `prompt: true` to show the system
    /// dialog that deep-links into System Settings.
    @discardableResult
    static func ensureAccessibility(prompt: Bool) -> Bool {
        let key = kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String
        let options = [key: prompt] as CFDictionary
        return AXIsProcessTrustedWithOptions(options)
    }
}
