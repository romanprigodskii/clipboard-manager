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
    /// Header (40) + divider (1) + cards row with padding (260), plus a point
    /// of slack. Must match what `PasteBarView` lays out, or the cards get
    /// clipped at the bottom.
    static let height: CGFloat = 302

    init(contentRect: NSRect) {
        super.init(contentRect: contentRect,
                   styleMask: [.borderless, .nonactivatingPanel],
                   backing: .buffered,
                   defer: false)
        isFloatingPanel = true
        // Above the Dock's window level: the bar spans the full screen width,
        // so with a left/right Dock a `.floating` panel had its edge painted
        // over by the Dock (it looked chopped off).
        level = .statusBar
        backgroundColor = .clear
        isOpaque = false
        hasShadow = true
        hidesOnDeactivate = false
        // Three flags from three mutually-exclusive groups (Spaces / Exposé /
        // full-screen), so no conflict. .fullScreenAuxiliary is what lets the
        // panel appear over an app that is in full screen.
        // .moveToActiveSpace (not .canJoinAllSpaces): the panel joins the
        // current Space each time it's ordered front, but does NOT travel
        // during a Space swipe — with .canJoinAllSpaces it rode along onto
        // the new desktop and flashed there before the space-change handler
        // hid it.
        collectionBehavior = [.moveToActiveSpace, .fullScreenAuxiliary, .stationary]
        isMovable = false
        isReleasedWhenClosed = false
    }

    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { false }
}
