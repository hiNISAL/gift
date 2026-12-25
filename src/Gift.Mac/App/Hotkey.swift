import AppKit
import Carbon.HIToolbox

struct Shortcut: Equatable {
    let keyCode: UInt16
    let modifiers: NSEvent.ModifierFlags
    let keyName: String

    static let standard = Shortcut(keyCode: UInt16(kVK_ANSI_G), modifiers: [.control, .option])!
    private static let modifierKeys: [(NSEvent.ModifierFlags, Int, String, String)] = [
        (.control, controlKey, "⌃", "Control"), (.option, optionKey, "⌥", "Option"),
        (.shift, shiftKey, "⇧", "Shift"), (.command, cmdKey, "⌘", "Command")
    ]
    private static let letters = [
        kVK_ANSI_A, kVK_ANSI_B, kVK_ANSI_C, kVK_ANSI_D, kVK_ANSI_E, kVK_ANSI_F, kVK_ANSI_G,
        kVK_ANSI_H, kVK_ANSI_I, kVK_ANSI_J, kVK_ANSI_K, kVK_ANSI_L, kVK_ANSI_M, kVK_ANSI_N,
        kVK_ANSI_O, kVK_ANSI_P, kVK_ANSI_Q, kVK_ANSI_R, kVK_ANSI_S, kVK_ANSI_T, kVK_ANSI_U,
        kVK_ANSI_V, kVK_ANSI_W, kVK_ANSI_X, kVK_ANSI_Y, kVK_ANSI_Z,
        kVK_ANSI_0, kVK_ANSI_1, kVK_ANSI_2, kVK_ANSI_3, kVK_ANSI_4,
        kVK_ANSI_5, kVK_ANSI_6, kVK_ANSI_7, kVK_ANSI_8, kVK_ANSI_9
    ]
    private static let functions = [
        kVK_F1, kVK_F2, kVK_F3, kVK_F4, kVK_F5, kVK_F6, kVK_F7, kVK_F8, kVK_F9, kVK_F10, kVK_F11, kVK_F12
    ]

    init?(keyCode: UInt16, modifiers flags: NSEvent.ModifierFlags) {
        let modifiers = flags.intersection([.control, .option, .shift, .command])
        if let index = Self.functions.firstIndex(of: Int(keyCode)) {
            keyName = "F\(index + 1)"
        } else {
            guard !modifiers.intersection([.control, .option, .command]).isEmpty,
                  let index = Self.letters.firstIndex(of: Int(keyCode)) else { return nil }
            keyName = String(Array("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789")[index])
            // Keep Gift's Copy, Save and Quit commands available.
            if modifiers == .command && ["C", "S", "Q"].contains(keyName) { return nil }
        }
        self.keyCode = keyCode
        self.modifiers = modifiers
    }

    var keyNames: [String] {
        Self.modifierKeys.compactMap { modifiers.contains($0.0) ? $0.2 : nil } + [keyName]
    }

    var accessibilityLabel: String {
        (Self.modifierKeys.compactMap { modifiers.contains($0.0) ? $0.3 : nil } + [keyName]).joined(separator: " ")
    }

    fileprivate var carbonFlags: UInt32 {
        Self.modifierKeys.reduce(0) { modifiers.contains($1.0) ? $0 | UInt32($1.1) : $0 }
    }

    static func load(from defaults: UserDefaults) -> Shortcut {
        guard let value = defaults.dictionary(forKey: "shortcut") as? [String: Int],
              let code = value["keyCode"].flatMap(UInt16.init(exactly:)),
              let flags = value["modifiers"].flatMap(UInt.init(exactly:)) else { return .standard }
        return Shortcut(keyCode: code, modifiers: NSEvent.ModifierFlags(rawValue: flags)) ?? .standard
    }

    func save(to defaults: UserDefaults) {
        defaults.set(["keyCode": Int(keyCode), "modifiers": Int(modifiers.rawValue)], forKey: "shortcut")
    }
}

/// Register a single shortcut without monitoring global keystrokes or needing Accessibility access.
@MainActor final class Hotkey {
    private var key: EventHotKeyRef?
    private var handler: EventHandlerRef?
    private var identifier: UInt32 = 0
    private(set) var current: Shortcut?
    private let action: () -> Void

    init(action: @escaping () -> Void) {
        self.action = action
    }

    private func installHandler() -> Bool {
        var type = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        return InstallEventHandler(GetApplicationEventTarget(), { _, event, context in
            guard let context, let event else { return OSStatus(eventNotHandledErr) }
            var id = EventHotKeyID()
            guard GetEventParameter(event, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID),
                                    nil, MemoryLayout<EventHotKeyID>.size, nil, &id) == noErr,
                  id.signature == 0x47696674 else { return OSStatus(eventNotHandledErr) }
            let identifier = id.id
            return MainActor.assumeIsolated {
                let manager = Unmanaged<Hotkey>.fromOpaque(context).takeUnretainedValue()
                guard manager.identifier == identifier else { return OSStatus(eventNotHandledErr) }
                manager.action()
                return noErr
            }
        }, 1, &type, Unmanaged.passUnretained(self).toOpaque(), &handler) == noErr
    }

    func register(_ shortcut: Shortcut) -> Bool {
        if current == shortcut { return true }
        guard handler != nil || installHandler() else { return false }
        // Keep the working registration until the OS accepts its replacement.
        let next = identifier &+ 1
        var replacement: EventHotKeyRef?
        guard RegisterEventHotKey(UInt32(shortcut.keyCode), shortcut.carbonFlags,
                                  EventHotKeyID(signature: 0x47696674, id: next),
                                  GetApplicationEventTarget(), OptionBits(kEventHotKeyExclusive), &replacement) == noErr
        else { return false }
        if let key { UnregisterEventHotKey(key) }
        identifier = next
        key = replacement
        current = shortcut
        return true
    }

    func unregister() {
        if let key { UnregisterEventHotKey(key) }
        if let handler { RemoveEventHandler(handler) }
        key = nil
        handler = nil
        current = nil
    }
}
