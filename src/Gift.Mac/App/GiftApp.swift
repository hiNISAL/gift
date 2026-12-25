import Carbon.HIToolbox
import GiftCore
import SwiftUI
import UniformTypeIdentifiers

@main
@MainActor final class GiftApp: NSObject, NSApplicationDelegate, NSWindowDelegate, ObservableObject {
    static func main() {
        let app = NSApplication.shared
        let delegate = GiftApp()
        app.delegate = delegate
        app.setActivationPolicy(.regular)
        withExtendedLifetime(delegate) { app.run() }
    }

    private var window: NSWindow!
    private var status: NSStatusItem!
    private var selector: Selection?
    private var recorder: ScreenRecorder?
    private let defaults: UserDefaults
    private lazy var hotkey = Hotkey { [weak self] in
        guard let self else { return }
        if editingShortcut { cancelShortcutEdit() } else { toggle() }
    }
    private var keyMonitor: Any?
    @Published private(set) var shortcut: Shortcut
    @Published private(set) var shortcutRegistered = false
    @Published private(set) var shortcutPrompt: String?
    var editingShortcut: Bool { shortcutPrompt != nil }
    @Published private(set) var startedAt: Date?
    @Published private(set) var result: Recording?
    @Published private(set) var message = ""
    @Published private(set) var strings: Strings

    init(strings: Strings? = nil, result: Recording? = nil, defaults: UserDefaults = .standard) {
        self.defaults = defaults
        shortcut = Shortcut.load(from: defaults)
        self.result = result
        self.strings = strings ?? Strings(language: UserDefaults.standard.string(forKey: "language") ?? "system")
    }

    @Published var language = UserDefaults.standard.string(forKey: "language") ?? "system" {
        didSet {
            UserDefaults.standard.set(language, forKey: "language")
            strings = Strings(language: language)
            refreshMenus()
        }
    }
    @Published var theme = UserDefaults.standard.string(forKey: "theme") ?? "System" {
        didSet {
            UserDefaults.standard.set(theme, forKey: "theme")
            applyTheme()
        }
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        applyTheme()
        shortcutRegistered = hotkey.register(shortcut)
        status = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        window = makeWindow()
        window.center()
        show()
    }

    func makeWindow() -> NSWindow {
        let window = NSWindow(contentRect: .zero, styleMask: [.titled, .closable, .miniaturizable],
                          backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        window.delegate = self
        window.title = "Gift"
        window.titleVisibility = .hidden
        window.titlebarAppearsTransparent = true
        let content = NSHostingView(rootView: GiftView(app: self))
        window.contentView = content
        window.setContentSize(content.fittingSize)
        return window
    }

    private func applyTheme() {
        switch theme {
        case "Dark": NSApp.appearance = NSAppearance(named: .darkAqua)
        case "Light": NSApp.appearance = NSAppearance(named: .aqua)
        default: NSApp.appearance = nil
        }
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        show()
        return true
    }

    func applicationWillTerminate(_ notification: Notification) {
        cancelShortcutEdit()
        hotkey.unregister()
    }

    func windowDidResignKey(_ notification: Notification) { cancelShortcutEdit() }
    func windowWillClose(_ notification: Notification) { cancelShortcutEdit() }

    func editShortcut() {
        guard !editingShortcut else { return }
        shortcutPrompt = "ShortcutInput"
        // Capture only events sent to Gift's key window, including menu equivalents.
        keyMonitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] event in
            guard let self, let window = self.window, window.isKeyWindow, event.window === window
            else { return event }
            self.handleShortcutKey(event)
            return nil
        }
    }

    func cancelShortcutEdit() {
        guard editingShortcut else { return }
        if let keyMonitor { NSEvent.removeMonitor(keyMonitor) }
        keyMonitor = nil
        shortcutPrompt = nil
    }

    func handleShortcutKey(_ event: NSEvent) {
        guard editingShortcut, !event.isARepeat else { return }
        if event.keyCode == kVK_Escape { cancelShortcutEdit(); return }
        guard let candidate = Shortcut(keyCode: event.keyCode, modifiers: event.modifierFlags) else {
            shortcutPrompt = "ShortcutInvalid"
            return
        }
        setShortcut(candidate)
    }

    func setShortcut(_ candidate: Shortcut) {
        guard hotkey.register(candidate) else {
            shortcutPrompt = "ShortcutConflict"
            return
        }
        shortcut = candidate
        shortcutRegistered = true
        candidate.save(to: defaults)
        cancelShortcutEdit()
        if status != nil { refreshMenus() }
    }

    private func refreshMenus() {
        func makeMenu() -> NSMenu {
            let menu = NSMenu()
            func item(_ key: String, _ action: Selector, _ equivalent: String = "") {
                menu.addItem(withTitle: strings(key), action: action, keyEquivalent: equivalent).target = self
            }
            if recorder != nil {
                item("Stop", #selector(stop))
                item("Discard", #selector(discard))
            } else if selector != nil {
                item("Cancel", #selector(cancel))
            } else {
                item("OpenGift", #selector(show))
                item("ChooseArea", #selector(toggle))
                if result != nil {
                    menu.addItem(.separator())
                    item("Copy", #selector(copyGIF), "c")
                    item("Save", #selector(saveGIF), "s")
                }
            }
            menu.addItem(.separator())
            item("Exit", #selector(quit), "q")
            return menu
        }
        let mainMenu = NSMenu()
        let item = NSMenuItem()
        item.submenu = makeMenu()
        mainMenu.addItem(item)
        NSApp.mainMenu = mainMenu
        status.menu = makeMenu()
        status.button?.image = NSImage(systemSymbolName: recorder == nil ? "rectangle.dashed" : "stop.circle.fill",
                                       accessibilityDescription: "Gift")
        status.button?.contentTintColor = recorder == nil ? nil : .systemRed
        let title = recorder == nil ? "Gift" : strings("RecordingTitle")
        status.button?.toolTip = shortcutRegistered ? title + "  " + shortcut.keyNames.joined() : title
    }

    @objc private func quit() { NSApp.terminate(nil) }

    @objc private func show() {
        guard selector == nil, recorder == nil else { return }
        refreshMenus()
        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)
    }

    @objc func toggle() {
        cancelShortcutEdit()
        if recorder != nil { stop(); return }
        guard selector == nil else { return }
        guard CGPreflightScreenCaptureAccess() || CGRequestScreenCaptureAccess() else {
            show()
            let alert = NSAlert()
            alert.messageText = strings("ScreenPermission")
            alert.addButton(withTitle: strings("OpenSettings"))
            alert.addButton(withTitle: strings("Cancel"))
            if alert.runModal() == .alertFirstButtonReturn,
               let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture") {
                NSWorkspace.shared.open(url)
            }
            return
        }
        message = ""
        NSApp.activate(ignoringOtherApps: true)
        window.orderOut(nil)
        selector = Selection(strings: strings, confirm: { [weak self] display, rect in
            self?.start(display: display, region: rect)
        }, cancel: { [weak self] in self?.cancel() })
        refreshMenus()
    }

    @objc private func cancel() {
        selector?.close()
        selector = nil
        show()
    }

    private func start(display: Display, region: CGRect) {
        guard let selector, recorder == nil else { return }
        selector.close()
        self.selector = nil
        let session = ScreenRecorder()
        recorder = session
        refreshMenus()
        let controls = RecordingControls(app: self, display: display, region: region)
        controls?.show()
        Task {
            do {
                if let recording = try await session.run(display: display, region: region, onStart: { startedAt = Date() }) {
                    result = recording
                }
            } catch {
                message = strings("RecordingError", error.localizedDescription)
            }
            controls?.hide()
            startedAt = nil
            recorder = nil
            show()
        }
    }

    @objc func stop() { recorder?.stop() }
    @objc func discard() { recorder?.stop(discard: true) }

    func home() {
        message = ""
        result = nil
        refreshMenus()
    }

    @objc func copyGIF() {
        guard let result else { return }
        do {
            try result.copy()
            message = strings("Copied")
        } catch {
            message = strings("CopyError", error.localizedDescription)
        }
    }

    @objc func saveGIF() {
        guard let result else { return }
        let panel = NSSavePanel()
        panel.allowedContentTypes = [.gif]
        panel.nameFieldStringValue = "Gift.gif"
        panel.title = strings("SaveTitle")
        guard panel.runModal() == .OK, let url = panel.url else { return }
        do {
            // NSSavePanel obtains confirmation before replacing an existing file.
            let data = try Data(contentsOf: result.url, options: .mappedIfSafe)
            try data.write(to: url, options: .atomic)
            message = strings("Saved", url.lastPathComponent)
        } catch {
            message = strings("SaveError", error.localizedDescription)
        }
    }
}
