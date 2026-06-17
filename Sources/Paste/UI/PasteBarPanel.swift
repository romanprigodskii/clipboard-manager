import AppKit

/// Borderless floating panel that can become key so it receives keyboard
/// events while shown.
///
/// `.nonactivatingPanel` is essential: macOS 14+ uses a cooperative activation
/// model where a background accessory app (this app) can be *denied* the right
/// to bring itself frontmost over another foreground app (e.g. a browser). A
/// plain borderless panel only receives hardware keystrokes once the owning app
/// wins activation, so it failed to open over other apps. A non-activating
/// panel becomes key and receives keyboard input via the WindowServer *without*
/// the app activating — so it works over any frontmost app. The style mask must
/// be set at construction; changing it afterwards does not update WindowServer.
final class PasteBarPanel: NSPanel {
    init(contentRect: NSRect) {
        super.init(contentRect: contentRect,
                   styleMask: [.borderless, .nonactivatingPanel],
                   backing: .buffered,
                   defer: false)
        isFloatingPanel = true
        level = .floating
        backgroundColor = .clear
        isOpaque = false
        hasShadow = true
        hidesOnDeactivate = false
        // Three flags from three mutually-exclusive groups (Spaces / Exposé /
        // full-screen), so no conflict. .fullScreenAuxiliary is what lets the
        // panel appear over an app that is in full screen.
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary]
        isMovable = false
        isReleasedWhenClosed = false
    }

    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { false }
}
