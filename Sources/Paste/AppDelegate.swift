import AppKit
import SwiftUI
import Carbon.HIToolbox

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate, PasteActions {

    private let store = ClipboardStore()
    private let ui = PasteUIState()
    private var monitor: ClipboardMonitor!
    private let hotKey = HotKey()

    private var statusItem: NSStatusItem!
    private var statusMenu: NSMenu!
    private var panel: PasteBarPanel?
    private var previewPanel: NSPanel?
    private var settingsWindow: NSWindow?

    private var keyMonitor: Any?
    private var clickMonitor: Any?
    private var escMonitor: Any?
    private var pruneTimer: Timer?
    private var signalSource: DispatchSourceSignal?
    private var pasteWorkItem: DispatchWorkItem?

    private(set) var isBarVisible = false
    private var previousApp: NSRunningApplication?

    // MARK: - Lifecycle

    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.setActivationPolicy(.accessory)

        // Use the bundled icon at runtime (About panel, alerts, etc.).
        if let iconURL = Bundle.main.url(forResource: "Paste", withExtension: "icns"),
           let icon = NSImage(contentsOf: iconURL) {
            NSApp.applicationIconImage = icon
        }

        monitor = ClipboardMonitor(store: store)
        monitor.start()

        hotKey.onPressed = { [weak self] in self?.toggleBar() }
        let hotKeyStatus = hotKey.register(keyCode: UInt32(kVK_ANSI_V),
                                           modifiers: UInt32(cmdKey | shiftKey))
        if hotKeyStatus != noErr {
            NSLog("[Paste] ⌘⇧V hot key registration failed (OSStatus \(hotKeyStatus)). " +
                  "Another app may already own this shortcut.")
        }

        setupStatusItem()

        // Prune expired items periodically even if the bar is never opened.
        pruneTimer = Timer.scheduledTimer(withTimeInterval: 300, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.store.prune() }
        }

        // Allow toggling the bar via `kill -USR1 <pid>` (handy for scripting).
        signal(SIGUSR1, SIG_IGN)
        let source = DispatchSource.makeSignalSource(signal: SIGUSR1, queue: .main)
        source.setEventHandler { [weak self] in
            MainActor.assumeIsolated { self?.toggleBar() }
        }
        source.resume()
        signalSource = source

        // The bar joins every Space (.canJoinAllSpaces), so switching desktops
        // dragged it along with no way to dismiss it but Esc/click. Flipping
        // Spaces means the user is done with the bar — close it.
        NSWorkspace.shared.notificationCenter.addObserver(
            forName: NSWorkspace.activeSpaceDidChangeNotification,
            object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.hideBar(restoreFocus: false) }
        }

        // Likewise when another app takes over without a click: ⌘Tab to a
        // chat and start typing, or open Mission Control (which activates the
        // Dock) — the bar shouldn't linger over it. Our own (re)activation is
        // ignored, e.g. around the paste flow's previousApp handoff.
        NSWorkspace.shared.notificationCenter.addObserver(
            forName: NSWorkspace.didActivateApplicationNotification,
            object: nil, queue: .main) { [weak self] note in
            MainActor.assumeIsolated {
                guard let self, self.isBarVisible else { return }
                let app = note.userInfo?[NSWorkspace.applicationUserInfoKey]
                    as? NSRunningApplication
                guard app?.bundleIdentifier != Bundle.main.bundleIdentifier else { return }
                self.hideBar(restoreFocus: false)
            }
        }

        // Ask for Accessibility access (needed to synthesize ⌘V) once, the
        // first time the app is run. The user can re-trigger it from the menu.
        let promptedKey = "didPromptAccessibility"
        if !Permissions.ensureAccessibility(prompt: false),
           !UserDefaults.standard.bool(forKey: promptedKey) {
            Permissions.ensureAccessibility(prompt: true)
            UserDefaults.standard.set(true, forKey: promptedKey)
        }
    }

    func applicationWillTerminate(_ notification: Notification) {
        store.flush()
    }

    @objc private func requestAccessibility() {
        // The bar/preview float above the modal-panel level; a dialog shown
        // while they are open would be painted behind them.
        hideBar(restoreFocus: false)
        if Permissions.ensureAccessibility(prompt: true) {
            NSApp.activate()
            let alert = NSAlert()
            alert.messageText = L("alert.auto_paste_on.title")
            alert.informativeText = L("alert.auto_paste_on.body")
            alert.runModal()
        }
    }

    // MARK: - Status item

    private func setupStatusItem() {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        if let button = statusItem.button {
            button.image = NSImage(systemSymbolName: "doc.on.clipboard",
                                   accessibilityDescription: "Paste")
            // Single (left) click toggles the bar; right / two-finger click
            // opens the menu. We therefore drive the button via an action and
            // attach the menu on demand instead of `statusItem.menu`.
            button.action = #selector(statusItemClicked)
            button.target = self
            button.sendAction(on: [.leftMouseUp, .rightMouseUp])
        }

        let menu = NSMenu()
        menu.addItem(withTitle: L("menu.show"),
                     action: #selector(showBarFromMenu), keyEquivalent: "")
        menu.addItem(.separator())
        menu.addItem(withTitle: L("menu.new_item"),
                     action: #selector(newTextItemFromMenu), keyEquivalent: "n")
        menu.addItem(withTitle: L("menu.settings"),
                     action: #selector(openSettings), keyEquivalent: ",")
        menu.addItem(withTitle: L("menu.allow_paste"),
                     action: #selector(requestAccessibility), keyEquivalent: "")
        menu.addItem(.separator())
        menu.addItem(withTitle: L("menu.about"),
                     action: #selector(showAbout), keyEquivalent: "")
        menu.addItem(.separator())
        menu.addItem(withTitle: L("menu.quit"),
                     action: #selector(quit), keyEquivalent: "q")
        for item in menu.items { item.target = self }
        statusMenu = menu
    }

    @objc private func statusItemClicked() {
        let event = NSApp.currentEvent
        let isSecondary = event?.type == .rightMouseUp
            || event?.type == .rightMouseDown
            || (event?.modifierFlags.contains(.control) ?? false)

        if isSecondary {
            // Show the menu only for this click, then detach it again so the
            // next left click goes back to the action.
            statusItem.menu = statusMenu
            statusItem.button?.performClick(nil)
            statusItem.menu = nil
        } else {
            toggleBar()
        }
    }

    @objc private func showBarFromMenu() { showBar() }
    @objc private func newTextItemFromMenu() { newTextItem() }
    @objc private func quit() { NSApp.terminate(nil) }

    @objc private func showAbout() {
        hideBar(restoreFocus: false)   // an alert must not open under the bar
        NSApp.activate()
        let alert = NSAlert()
        alert.messageText = "Paste"
        alert.informativeText = L("alert.about.body")
        alert.runModal()
    }

    @objc private func openSettings() {
        hideBar()
        if settingsWindow == nil {
            let view = SettingsView(
                onClear: { [weak self] in self?.store.clearAll() },
                onRequestAccessibility: { [weak self] in self?.requestAccessibility() })
            // NSWindow(contentViewController:) sizes the window to the SwiftUI
            // view's fitting size, so nothing gets clipped.
            let window = NSWindow(contentViewController: NSHostingController(rootView: view))
            window.styleMask = [.titled, .closable]
            window.title = L("window.settings")
            window.center()
            window.isReleasedWhenClosed = false
            settingsWindow = window
        }
        // An accessory app can present and focus a window without switching to
        // the .regular activation policy (which would add a stray Dock icon).
        NSApp.activate()
        settingsWindow?.center()
        settingsWindow?.makeKeyAndOrderFront(nil)
    }

    // MARK: - Bar show / hide

    func toggleBar() {
        isBarVisible ? hideBar() : showBar()
    }

    private func buildPanel() {
        let panel = PasteBarPanel(contentRect:
            NSRect(x: 0, y: 0, width: 800, height: PasteBarPanel.height))
        panel.contentViewController = NSHostingController(
            rootView: PasteBarView(store: store, ui: ui, actions: self))
        self.panel = panel
    }

    /// The screen to present on: the one under the mouse — that's where the
    /// user summoned the bar. `NSScreen.main` follows the key window, which
    /// for a background accessory app is usually stale or the primary screen,
    /// so on multi-monitor setups the bar opened on the wrong display.
    private var activeScreen: NSScreen? {
        let mouse = NSEvent.mouseLocation
        return NSScreen.screens.first { NSMouseInRect(mouse, $0.frame, false) }
            ?? NSScreen.main ?? NSScreen.screens.first
    }

    private func positionPanel() {
        guard let panel, let screen = activeScreen else { return }
        // Flush to the very bottom edge, full frame width — the bar slides
        // over a pinned Dock (bottom or side) instead of stacking above it,
        // like the original Paste. visibleFrame would inset it, leaving the
        // bar floating mid-air over a bottom Dock and chopped off by a side
        // one.
        let frame = NSRect(x: screen.frame.minX,
                           y: screen.frame.minY,
                           width: screen.frame.width,
                           height: PasteBarPanel.height)
        // With an auto-hiding Dock its reveal strip sits under the bar, and at
        // `.statusBar` level the Dock would slide up invisible *behind* the
        // bar. Nothing pinned can cover the bar in that setup, so the lower
        // `.floating` level (under the Dock) is safe there.
        panel.level = dockAutoHides ? .floating : .statusBar
        panel.setFrame(frame, display: true)
    }

    private var dockAutoHides: Bool {
        UserDefaults(suiteName: "com.apple.dock")?.bool(forKey: "autohide") ?? false
    }

    func showBar() {
        // Idempotent: re-requesting the bar while it's open must not recapture
        // previousApp (which would then be Paste itself).
        guard !isBarVisible else { return }
        if panel == nil { buildPanel() }
        closePreview()
        cancelPendingPaste()
        captureFrontmostAsPrevious()

        store.prune()
        ui.search = ""
        ui.focus = .list          // ⌫ deletes right away on a fresh open
        ui.selectFirst(ui.filtered(store.items))
        positionPanel()

        // macOS 14+ uses cooperative activation: a background accessory app can
        // no longer force itself frontmost (`activate(ignoringOtherApps:)` is
        // now ignored), which is why the bar failed to open over a browser. The
        // panel is a `.nonactivatingPanel`, so it becomes key and receives
        // keyboard events *without* our app winning activation. We still call
        // the modern `activate()` (a harmless cooperative request), then use
        // `orderFrontRegardless()` — which places the panel above the frontmost
        // app even while we stay an inactive accessory.
        NSApp.activate()
        panel?.makeKeyAndOrderFront(nil)
        panel?.orderFrontRegardless()
        isBarVisible = true

        installKeyMonitor()
        installDismissMonitor()
    }

    func closeBar() { hideBar() }

    /// `restoreFocus` reactivates the app the bar was opened over. That's correct
    /// for explicit dismissal (Esc / paste / copy), but wrong when the user is
    /// leaving for a *different* app (resign-active auto-hide) — there we must
    /// not yank focus back.
    func hideBar(restoreFocus: Bool = true) {
        guard isBarVisible else { return }
        isBarVisible = false
        closePreview()
        removeKeyMonitor()
        removeDismissMonitor()
        panel?.orderOut(nil)
        if restoreFocus { previousApp?.activate() }
    }

    /// Remember the frontmost app so we can paste back into it — but never
    /// capture Paste itself (e.g. when re-showing after a modal dialog).
    private func captureFrontmostAsPrevious() {
        guard let front = NSWorkspace.shared.frontmostApplication else { return }
        if front.bundleIdentifier == Bundle.main.bundleIdentifier { return }
        previousApp = front
    }

    private func cancelPendingPaste() {
        pasteWorkItem?.cancel()
        pasteWorkItem = nil
    }

    // MARK: - Event monitors

    private func installKeyMonitor() {
        guard keyMonitor == nil else { return }
        keyMonitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] event in
            guard let self else { return event }
            return self.handleKey(event) ? nil : event
        }
    }

    private func removeKeyMonitor() {
        if let keyMonitor { NSEvent.removeMonitor(keyMonitor) }
        keyMonitor = nil
    }

    /// Dismiss the bar when the user clicks into another app. We deliberately do
    /// NOT hide on `didResignActiveNotification`: the bar is a non-activating
    /// panel, so our app never becomes frontmost — the app underneath stays
    /// active, which would make resign fire immediately and flash the bar shut
    /// (the bug that stopped it opening over a browser). A global mouse-down
    /// monitor only fires for clicks in *other* apps (clicks inside our own
    /// panel are never reported to a global monitor), so it's the correct
    /// dismissal signal. Esc is handled separately in `handleKey`. Global mouse
    /// monitors need no Accessibility/Input-Monitoring grant.
    private func installDismissMonitor() {
        guard clickMonitor == nil else { return }
        clickMonitor = NSEvent.addGlobalMonitorForEvents(
            matching: [.leftMouseDown, .rightMouseDown, .otherMouseDown]) { [weak self] _ in
            MainActor.assumeIsolated { self?.hideBar(restoreFocus: false) }
        }

        // Esc fallback: macOS can deny key status to a non-activating panel
        // over some apps — keystrokes then go to the app underneath and the
        // local monitor never sees them, so Esc "didn't close the bar". A
        // global monitor still sees those keystrokes (with the Accessibility
        // grant the app already requests; without it this is simply inert).
        // It never fires for our own events, so no double handling when the
        // panel *is* key.
        guard escMonitor == nil else { return }
        escMonitor = NSEvent.addGlobalMonitorForEvents(matching: .keyDown) { [weak self] event in
            guard Int(event.keyCode) == kVK_Escape else { return }
            MainActor.assumeIsolated { self?.hideBar(restoreFocus: false) }
        }
    }

    private func removeDismissMonitor() {
        if let clickMonitor { NSEvent.removeMonitor(clickMonitor) }
        clickMonitor = nil
        if let escMonitor { NSEvent.removeMonitor(escMonitor) }
        escMonitor = nil
    }

    // MARK: - Keyboard handling

    /// Returns true if the event was consumed.
    private func handleKey(_ event: NSEvent) -> Bool {
        let items = ui.filtered(store.items)
        let flags = event.modifierFlags.intersection(.deviceIndependentFlagsMask)
        let cmd = flags.contains(.command)
        let shift = flags.contains(.shift)

        // Preview is modal-ish: Esc / Space close it first.
        if previewPanel != nil, event.keyCode == 53 || event.keyCode == 49 {
            closePreview()
            return true
        }

        switch Int(event.keyCode) {
        case kVK_Escape:
            if !ui.search.isEmpty {
                ui.search = ""
                ui.focus = .list
                ui.selectFirst(ui.filtered(store.items))
            } else { hideBar() }
            return true

        case kVK_LeftArrow:
            ui.focus = .list        // arrows mean "I'm picking a card" — ⌫ now deletes
            ui.move(by: -1, in: items)
            return true

        case kVK_RightArrow:
            ui.focus = .list
            ui.move(by: 1, in: items)
            return true

        case kVK_UpArrow, kVK_DownArrow:
            return true

        case kVK_Return, kVK_ANSI_KeypadEnter:
            if let item = ui.selectedItem(in: items) {
                paste(item, asPlainText: shift)
            }
            return true

        case kVK_Space:
            if let item = ui.selectedItem(in: items) {
                preview(item)
            }
            return true

        // ⌫ — delete the selected item. While the user is typing a query it
        // edits the query instead (deleting a card mid-search would be a nasty
        // surprise); ⌘⌫ deletes regardless of where the focus is.
        case kVK_Delete:
            if cmd || ui.focus == .list {
                if let item = ui.selectedItem(in: items) { delete(item) }
            } else if !ui.search.isEmpty {
                ui.search.removeLast()
                ui.selectFirst(ui.filtered(store.items))
            }
            return true

        // Forward delete (fn+⌫ on a laptop) never types, so it always deletes.
        case kVK_ForwardDelete:
            if let item = ui.selectedItem(in: items) { delete(item) }
            return true

        default:
            break
        }

        // ⌘-based shortcuts.
        if cmd {
            switch Int(event.keyCode) {
            case kVK_ANSI_Q: NSApp.terminate(nil); return true
            case kVK_ANSI_W: hideBar(); return true
            case kVK_ANSI_N: newTextItem(); return true
            case kVK_ANSI_C:
                if let item = ui.selectedItem(in: items) { copy(item) }
                return true
            case kVK_ANSI_E:
                if let item = ui.selectedItem(in: items) { edit(item) }
                return true
            case kVK_ANSI_R:
                if let item = ui.selectedItem(in: items) { rename(item) }
                return true
            case kVK_ANSI_Comma: openSettings(); return true
            default:
                if let n = digit(forKeyCode: Int(event.keyCode)) {
                    let idx = n - 1
                    if items.indices.contains(idx) { paste(items[idx], asPlainText: shift) }
                    return true
                }
                return false
            }
        }

        // Type-to-search. Typing hands focus to the query field, so the next ⌫
        // fixes a typo instead of deleting the card under the selection.
        if let chars = event.charactersIgnoringModifiers, chars.count == 1,
           let scalar = chars.unicodeScalars.first, scalar.value >= 32 {
            ui.focus = .search
            ui.search.append(chars)
            ui.selectFirst(ui.filtered(store.items))
            return true
        }

        return true
    }

    private func digit(forKeyCode keyCode: Int) -> Int? {
        switch keyCode {
        case kVK_ANSI_1: return 1
        case kVK_ANSI_2: return 2
        case kVK_ANSI_3: return 3
        case kVK_ANSI_4: return 4
        case kVK_ANSI_5: return 5
        case kVK_ANSI_6: return 6
        case kVK_ANSI_7: return 7
        case kVK_ANSI_8: return 8
        case kVK_ANSI_9: return 9
        default: return nil
        }
    }

    // MARK: - PasteActions

    var previousAppName: String {
        previousApp?.localizedName ?? L("fallback.app")
    }

    func paste(_ item: ClipboardItem, asPlainText: Bool) {
        PasteService.writeToPasteboard(item, store: store, asPlainText: asPlainText)
        store.bump(item)                 // using an item moves it to the top
        hideBar(restoreFocus: true)

        // Auto-paste needs Accessibility. Without it the keystroke is silently
        // dropped by the OS, so tell the user instead of failing invisibly.
        guard Permissions.ensureAccessibility(prompt: false) else {
            showAccessibilityHintIfNeeded()
            return
        }

        cancelPendingPaste()
        scheduleAutoPaste(attempt: 0)
    }

    /// Synthesize ⌘V into the target app. The target (especially a heavy app
    /// like a browser) may take a few dozen ms to regain focus after we hide,
    /// so we retry until Paste is no longer frontmost instead of firing once
    /// and giving up — otherwise the keystroke would be dropped while we're
    /// still the active app.
    private func scheduleAutoPaste(attempt: Int) {
        let maxAttempts = 15
        let work = DispatchWorkItem { [weak self] in
            guard let self else { return }
            guard !self.isBarVisible else { return }   // bar reopened → abort

            let frontIsSelf = NSWorkspace.shared.frontmostApplication?.bundleIdentifier
                == Bundle.main.bundleIdentifier
            if frontIsSelf {
                // Target hasn't taken focus yet — nudge it and try again.
                guard attempt < maxAttempts else { return }
                self.previousApp?.activate()
                self.scheduleAutoPaste(attempt: attempt + 1)
                return
            }
            PasteService.simulatePasteKeystroke()
        }
        pasteWorkItem = work
        let delay = attempt == 0 ? 0.12 : 0.04
        DispatchQueue.main.asyncAfter(deadline: .now() + delay, execute: work)
    }

    func copy(_ item: ClipboardItem) {
        PasteService.writeToPasteboard(item, store: store, asPlainText: false)
        store.bump(item)                 // copying from history bumps it to top
        hideBar(restoreFocus: true)
    }

    private var didShowAccessibilityHint = false
    private func showAccessibilityHintIfNeeded() {
        guard !didShowAccessibilityHint else { return }
        didShowAccessibilityHint = true
        NSApp.activate()
        let alert = NSAlert()
        alert.messageText = L("alert.allow_paste.title")
        alert.informativeText = L("alert.allow_paste.body")
        alert.addButton(withTitle: L("btn.open_settings"))
        alert.addButton(withTitle: L("btn.later"))
        if alert.runModal() == .alertFirstButtonReturn {
            Permissions.ensureAccessibility(prompt: true)
        }
    }

    func delete(_ item: ClipboardItem) {
        // Remember where it sat so the selection lands on the neighbour that
        // takes its place — otherwise every ⌫ would bounce back to card #1.
        let index = ui.filtered(store.items).firstIndex { $0.id == item.id }
        store.delete(item)
        let remaining = ui.filtered(store.items)
        if let index {
            ui.selectAfterRemoval(at: index, in: remaining)
        } else {
            ui.ensureValidSelection(remaining)
        }
    }

    func togglePin(_ item: ClipboardItem) {
        store.togglePin(item)
        ui.ensureValidSelection(ui.filtered(store.items))
    }

    func rename(_ item: ClipboardItem) {
        let wasVisible = isBarVisible
        hideBar(restoreFocus: false)
        if let name = promptLine(title: L("dlg.rename"),
                                 initial: item.customName ?? "") {
            store.rename(item, to: name)
        }
        if wasVisible { showBar() }
    }

    func edit(_ item: ClipboardItem) {
        guard item.kind == .text || item.kind == .link else { return }
        let wasVisible = isBarVisible
        hideBar(restoreFocus: false)
        if let text = promptMultiline(title: L("dlg.edit"),
                                      initial: item.text ?? "") {
            store.updateText(item, to: text)
        }
        if wasVisible { showBar() }
    }

    func preview(_ item: ClipboardItem) {
        if previewPanel != nil { closePreview(); return }
        let host = NSHostingController(rootView: PreviewView(item: item, store: store))
        let p = NSPanel(contentViewController: host)
        p.styleMask = [.borderless, .nonactivatingPanel]
        // Same level as the bar: any lower and the preview would sit *under*
        // the bar where the two overlap.
        p.level = panel?.level ?? .statusBar
        p.isOpaque = false
        p.backgroundColor = .clear
        p.hasShadow = true
        // Mirrors the bar: joins the Space it opens on without riding along
        // (and flashing) during a Space swipe.
        p.collectionBehavior = [.moveToActiveSpace, .fullScreenAuxiliary]
        // Anchor to the bar's screen, not the mouse — the bar is keyboard-
        // driven, so the mouse may have drifted to another display.
        if let screen = panel?.screen ?? activeScreen {
            let size = NSSize(width: 560, height: 460)
            let visible = screen.visibleFrame
            let origin = NSPoint(x: visible.midX - size.width / 2,
                                 y: visible.midY - size.height / 2)
            p.setFrame(NSRect(origin: origin, size: size), display: true)
        }
        p.orderFront(nil)
        previewPanel = p
    }

    private func closePreview() {
        previewPanel?.orderOut(nil)
        previewPanel = nil
    }

    func showSettings() {
        openSettings()
    }

    func newTextItem() {
        let wasVisible = isBarVisible
        hideBar(restoreFocus: false)
        if let text = promptMultiline(title: L("dlg.new_item"), initial: ""),
           !text.isEmpty {
            store.add(ClipboardItem(kind: .text, text: text, sourceAppName: "Paste"))
        }
        if wasVisible { showBar() }
    }

    // MARK: - Dialog helpers

    private func promptLine(title: String, initial: String) -> String? {
        NSApp.activate()
        let alert = NSAlert()
        alert.messageText = title
        alert.addButton(withTitle: "OK")
        alert.addButton(withTitle: L("btn.cancel"))
        let field = NSTextField(frame: NSRect(x: 0, y: 0, width: 280, height: 24))
        field.stringValue = initial
        alert.accessoryView = field
        alert.window.initialFirstResponder = field
        let response = alert.runModal()
        return response == .alertFirstButtonReturn ? field.stringValue : nil
    }

    private func promptMultiline(title: String, initial: String) -> String? {
        NSApp.activate()
        let alert = NSAlert()
        alert.messageText = title
        alert.addButton(withTitle: "OK")
        alert.addButton(withTitle: L("btn.cancel"))

        let scroll = NSScrollView(frame: NSRect(x: 0, y: 0, width: 360, height: 160))
        let textView = NSTextView(frame: scroll.bounds)
        textView.string = initial
        textView.font = .systemFont(ofSize: 13)
        textView.isRichText = false
        textView.autoresizingMask = [.width, .height]
        scroll.documentView = textView
        scroll.hasVerticalScroller = true
        scroll.borderType = .bezelBorder
        alert.accessoryView = scroll
        alert.window.initialFirstResponder = textView

        let response = alert.runModal()
        return response == .alertFirstButtonReturn ? textView.string : nil
    }
}
