import AppKit

// Entry point. We intentionally don't use @main so we can control the
// activation policy ourselves (agent app, lives in the menu bar).
// Top-level code in main.swift runs on the main thread; assert that for the
// MainActor-isolated AppKit calls below.
MainActor.assumeIsolated {
    let app = NSApplication.shared
    let delegate = AppDelegate()
    app.delegate = delegate
    app.run()
}
