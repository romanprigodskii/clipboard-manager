import AppKit
import Carbon.HIToolbox

/// Registers a single system-wide hot key using the Carbon Events API.
/// (NSEvent global monitors cannot reliably swallow a shortcut; Carbon hot
/// keys can.)
final class HotKey {
    static var shared: HotKey?

    private var hotKeyRef: EventHotKeyRef?
    private var handlerRef: EventHandlerRef?
    var onPressed: (() -> Void)?

    init() {
        HotKey.shared = self
    }

    /// `keyCode` is a Carbon virtual key code (e.g. kVK_ANSI_V).
    /// `modifiers` is a Carbon modifier mask (e.g. cmdKey | shiftKey).
    /// Returns `noErr` on success. A non-`noErr` result — notably
    /// `eventHotKeyExistsErr` (-9878) — means another app already owns the
    /// combo and the hot key will be dead, so the caller should surface it.
    @discardableResult
    func register(keyCode: UInt32, modifiers: UInt32) -> OSStatus {
        var eventType = EventTypeSpec(eventClass: OSType(kEventClassKeyboard),
                                      eventKind: UInt32(kEventHotKeyPressed))

        // A closure with no captures converts to a C function pointer.
        let installStatus = InstallEventHandler(GetApplicationEventTarget(), { _, _, _ -> OSStatus in
            HotKey.shared?.onPressed?()
            return noErr
        }, 1, &eventType, nil, &handlerRef)
        guard installStatus == noErr else { return installStatus }

        let hotKeyID = EventHotKeyID(signature: OSType(0x50415354 /* 'PAST' */), id: 1)
        return RegisterEventHotKey(keyCode, modifiers, hotKeyID,
                                   GetApplicationEventTarget(), 0, &hotKeyRef)
    }

    deinit {
        if let hotKeyRef { UnregisterEventHotKey(hotKeyRef) }
        if let handlerRef { RemoveEventHandler(handlerRef) }
    }
}
