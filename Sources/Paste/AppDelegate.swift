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
    private var resignObserver: Any?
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
        hotKey.register(keyCode: UInt32(kVK_ANSI_V),
                        modifiers: UInt32(cmdKey | shiftKey))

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
        if Permissions.ensureAccessibility(prompt: true) {
            NSApp.activate()
            let alert = NSAlert()
            alert.messageText = "Автоматическая вставка включена"
            alert.informativeText = "Универсальный доступ уже предоставлен."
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
        menu.addItem(withTitle: "Показать буфер обмена  (⌘⇧V)",
                     action: #selector(showBarFromMenu), keyEquivalent: "")
        menu.addItem(.separator())
        menu.addItem(withTitle: "Новый текстовый элемент",
                     action: #selector(newTextItemFromMenu), keyEquivalent: "n")
        menu.addItem(withTitle: "Настройки…",
                     action: #selector(openSettings), keyEquivalent: ",")
        menu.addItem(withTitle: "Разрешить автоматическую вставку…",
                     action: #selector(requestAccessibility), keyEquivalent: "")
        menu.addItem(.separator())
        menu.addItem(withTitle: "О программе Paste",
                     action: #selector(showAbout), keyEquivalent: "")
        menu.addItem(.separator())
        menu.addItem(withTitle: "Завершить Paste",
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
        NSApp.activate()
        let alert = NSAlert()
        alert.messageText = "Paste"
        alert.informativeText = "Менеджер буфера обмена для macOS.\nГорячая клавиша: ⌘⇧V"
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
            window.title = "Настройки Paste"
            window.center()
            window.isReleasedWhenClosed = false
            settingsWindow = window
        }
        // An accessory app can present and focus a window without switching to
        // the .regular activation policy (which would add a stray Dock icon).
        NSApp.activate(ignoringOtherApps: true)
        settingsWindow?.center()
        settingsWindow?.makeKeyAndOrderFront(nil)
    }

    // MARK: - Bar show / hide

    func toggleBar() {
        isBarVisible ? hideBar() : showBar()
    }

    private func buildPanel() {
        let panel = PasteBarPanel(contentRect: NSRect(x: 0, y: 0, width: 800, height: 332))
        panel.contentViewController = NSHostingController(
            rootView: PasteBarView(store: store, ui: ui, actions: self))
        self.panel = panel
    }

    private func positionPanel() {
        guard let panel else { return }
        let screen = NSScreen.main ?? NSScreen.screens.first!
        let visible = screen.visibleFrame
        let height: CGFloat = 300
        // Pin to the bottom of the visible area (above the Dock), full width.
        let frame = NSRect(x: visible.minX,
                           y: visible.minY,
                           width: visible.width,
                           height: height)
        panel.setFrame(frame, display: true)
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
        ui.selectFirst(ui.filtered(store.items))
        positionPanel()

        // Force activation so the borderless panel becomes key and hardware
        // keyboard events route to it.
        NSApp.activate(ignoringOtherApps: true)
        panel?.makeKeyAndOrderFront(nil)
        isBarVisible = true

        installKeyMonitor()
        installResignObserver()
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
        removeResignObserver()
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

    /// Auto-hide the bar when the user switches to another app (clicks
    /// elsewhere, presses ⌘Tab, etc.). Mirrors Spotlight's behaviour.
    private func installResignObserver() {
        guard resignObserver == nil else { return }
        resignObserver = NotificationCenter.default.addObserver(
            forName: NSApplication.didResignActiveNotification,
            object: nil, queue: .main) { [weak self] _ in
            // User switched to another app — hide, but don't steal focus back.
            MainActor.assumeIsolated { self?.hideBar(restoreFocus: false) }
        }
    }

    private func removeResignObserver() {
        if let resignObserver { NotificationCenter.default.removeObserver(resignObserver) }
        resignObserver = nil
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
                ui.selectFirst(ui.filtered(store.items))
            } else { hideBar() }
            return true

        case kVK_LeftArrow:
            ui.move(by: -1, in: items)
            return true

        case kVK_RightArrow:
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

        case kVK_Delete:
            if cmd {
                if let item = ui.selectedItem(in: items) { delete(item) }
            } else if !ui.search.isEmpty {
                ui.search.removeLast()
                ui.selectFirst(ui.filtered(store.items))
            }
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

        // Type-to-search.
        if let chars = event.charactersIgnoringModifiers, chars.count == 1,
           let scalar = chars.unicodeScalars.first, scalar.value >= 32 {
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
        previousApp?.localizedName ?? "приложение"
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
        NSApp.activate(ignoringOtherApps: true)
        let alert = NSAlert()
        alert.messageText = "Разрешите автоматическую вставку"
        alert.informativeText = "Элемент скопирован в буфер обмена — пока вставьте вручную (⌘V).\n\nЧтобы Paste вставлял сам, включите его в Системные настройки → Конфиденциальность и безопасность → Универсальный доступ, затем перезапустите Paste."
        alert.addButton(withTitle: "Открыть настройки")
        alert.addButton(withTitle: "Позже")
        if alert.runModal() == .alertFirstButtonReturn {
            Permissions.ensureAccessibility(prompt: true)
        }
    }

    func delete(_ item: ClipboardItem) {
        store.delete(item)
        ui.ensureValidSelection(ui.filtered(store.items))
    }

    func togglePin(_ item: ClipboardItem) {
        store.togglePin(item)
        ui.ensureValidSelection(ui.filtered(store.items))
    }

    func rename(_ item: ClipboardItem) {
        let wasVisible = isBarVisible
        hideBar(restoreFocus: false)
        if let name = promptLine(title: "Переименовать",
                                 initial: item.customName ?? "") {
            store.rename(item, to: name)
        }
        if wasVisible { showBar() }
    }

    func edit(_ item: ClipboardItem) {
        guard item.kind == .text || item.kind == .link else { return }
        let wasVisible = isBarVisible
        hideBar(restoreFocus: false)
        if let text = promptMultiline(title: "Редактировать",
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
        p.level = .floating
        p.isOpaque = false
        p.backgroundColor = .clear
        p.hasShadow = true
        p.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        if let screen = NSScreen.main {
            let size = NSSize(width: 560, height: 460)
            let origin = NSPoint(x: screen.frame.midX - size.width / 2,
                                 y: screen.frame.midY - size.height / 2)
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
        if let text = promptMultiline(title: "Новый текстовый элемент", initial: ""),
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
        alert.addButton(withTitle: "Отмена")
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
        alert.addButton(withTitle: "Отмена")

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
