import AppKit
import Carbon.HIToolbox
import Testing
@testable import Gift

@Test func shortcutValidationAndLabels() throws {
    #expect(Shortcut.standard.keyNames == ["⌃", "⌥", "G"])
    #expect(Shortcut.standard.accessibilityLabel == "Control Option G")
    for flags: NSEvent.ModifierFlags in [[], .shift, .capsLock, .function] {
        #expect(Shortcut(keyCode: UInt16(kVK_ANSI_A), modifiers: flags) == nil)
    }
    for code in [kVK_ANSI_C, kVK_ANSI_S, kVK_ANSI_Q] {
        #expect(Shortcut(keyCode: UInt16(code), modifiers: .command) == nil)
    }
    let number = try #require(Shortcut(keyCode: UInt16(kVK_ANSI_4), modifiers: [.shift, .command, .capsLock]))
    #expect(number.keyNames == ["⇧", "⌘", "4"])
    let function = try #require(Shortcut(keyCode: UInt16(kVK_F9), modifiers: .function))
    #expect(function.keyNames == ["F9"])
    #expect(Shortcut(keyCode: UInt16(kVK_Return), modifiers: .command) == nil)
}

@Test func shortcutSettingsRoundTripAndFallback() throws {
    let name = "GiftTests.\(UUID())"
    let defaults = try #require(UserDefaults(suiteName: name))
    defer { defaults.removePersistentDomain(forName: name) }
    #expect(Shortcut.load(from: defaults) == .standard)
    let custom = try #require(Shortcut(keyCode: UInt16(kVK_ANSI_R), modifiers: [.command, .shift]))
    custom.save(to: defaults)
    #expect(Shortcut.load(from: defaults) == custom)
    defaults.set(["keyCode": -1, "modifiers": 0], forKey: "shortcut")
    #expect(Shortcut.load(from: defaults) == .standard)
}

@MainActor private func press(_ key: Int, _ flags: NSEvent.ModifierFlags = []) throws -> NSEvent {
    try #require(NSEvent.keyEvent(with: .keyDown, location: .zero, modifierFlags: flags, timestamp: 0,
                                  windowNumber: 0, context: nil, characters: "", charactersIgnoringModifiers: "",
                                  isARepeat: false, keyCode: UInt16(key)))
}

@Test @MainActor func shortcutEditRejectsTypingAndCancels() throws {
    _ = NSApplication.shared
    let app = GiftApp()
    let original = app.shortcut
    app.editShortcut()
    app.handleShortcutKey(try press(kVK_ANSI_A))
    #expect(app.shortcutPrompt == "ShortcutInvalid")
    app.handleShortcutKey(try press(kVK_Escape))
    #expect(!app.editingShortcut)
    #expect(app.shortcut == original)
    app.editShortcut()
    app.windowDidResignKey(Notification(name: NSWindow.didResignKeyNotification))
    #expect(!app.editingShortcut)
}

@Test(.enabled(if: ProcessInfo.processInfo.environment["GIFT_TEST_WINDOW"] == "1"))
@MainActor func hotkeyConflictKeepsOriginalRegistrationAndSettings() throws {
    _ = NSApplication.shared
    let name = "GiftTests.\(UUID())"
    let defaults = try #require(UserDefaults(suiteName: name))
    let app = GiftApp(defaults: defaults)
    let other = Hotkey {}
    defer {
        other.unregister()
        app.applicationWillTerminate(Notification(name: NSApplication.willTerminateNotification))
        defaults.removePersistentDomain(forName: name)
    }
    let flags: NSEvent.ModifierFlags = [.control, .option, .shift, .command]
    let original = try #require(Shortcut(keyCode: UInt16(kVK_ANSI_J), modifiers: flags))
    let occupied = try #require(Shortcut(keyCode: UInt16(kVK_ANSI_K), modifiers: flags))
    app.editShortcut()
    app.handleShortcutKey(try press(kVK_ANSI_J, flags))
    try #require(app.shortcutRegistered && app.shortcut == original)
    try #require(other.register(occupied))
    app.editShortcut()
    app.handleShortcutKey(try press(kVK_ANSI_K, flags))
    #expect(app.shortcutPrompt == "ShortcutConflict")
    #expect(app.shortcut == original)
    #expect(GiftApp(defaults: defaults).shortcut == original)
    #expect(!other.register(original))
    other.unregister()
    app.handleShortcutKey(try press(kVK_ANSI_K, flags))
    #expect(!app.editingShortcut)
    #expect(GiftApp(defaults: defaults).shortcut == occupied)
    #expect(other.register(original))
}
